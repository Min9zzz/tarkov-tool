using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace TarkovQuestOpsHelper
{
    // Real EFT stash/container icons print their short item name at the top of
    // the footprint. Windows OCR is far more discriminating than shape matching
    // for keys and ammunition, so labels are the primary recogniser and artwork
    // matching is only the fallback. Every OCR label becomes its own price item;
    // there is deliberately no per-type de-duplication.
    internal static class StashLabelDetector
    {
        private sealed class ShortEntry
        {
            public string Id, ShortName, FullName, Normalized;
            public int W, H;
        }

        private static readonly object Sync = new object();
        private static List<ShortEntry> _entries;
        private static Dictionary<string, List<ShortEntry>> _byName;
        private static List<string> _names;

        private static void Load()
        {
            if (_entries != null) return;
            lock (Sync)
            {
                if (_entries != null) return;
                Assembly asm = typeof(StashLabelDetector).Assembly;
                Dictionary<string, string> full = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                using (Stream s = asm.GetManifestResourceStream("TarkovQuestOpsItemNames.tsv"))
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        int tab = line.IndexOf('\t');
                        if (tab > 0) full[line.Substring(0, tab)] = line.Substring(tab + 1).Trim();
                    }
                }
                List<ShortEntry> entries = new List<ShortEntry>();
                Dictionary<string, List<ShortEntry>> byName = new Dictionary<string, List<ShortEntry>>();
                using (Stream s = asm.GetManifestResourceStream("TarkovQuestOpsStashShortNames.tsv"))
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        string[] parts = line.Split('\t');
                        if (parts.Length < 4) continue;
                        ShortEntry e = new ShortEntry { Id = parts[0].Trim(), ShortName = parts[1].Trim(), W = Math.Max(1, int.Parse(parts[2])), H = Math.Max(1, int.Parse(parts[3])) };
                        string fn;
                        e.FullName = full.TryGetValue(e.Id, out fn) ? fn : e.ShortName;
                        e.Normalized = Normalize(e.ShortName);
                        if (e.Normalized.Length == 0) continue;
                        entries.Add(e);
                        List<ShortEntry> list;
                        if (!byName.TryGetValue(e.Normalized, out list)) byName[e.Normalized] = list = new List<ShortEntry>();
                        list.Add(e);
                    }
                }
                _byName = byName;
                _names = new List<string>(byName.Keys);
                _entries = entries;
            }
        }

        internal static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static int Distance(string a, string b, int max)
        {
            if (Math.Abs(a.Length - b.Length) > max) return max + 1;
            int[] prev = new int[b.Length + 1], cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i; int rowMin = cur[0];
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                    if (cur[j] < rowMin) rowMin = cur[j];
                }
                if (rowMin > max) return max + 1;
                int[] tmp = prev; prev = cur; cur = tmp;
            }
            return prev[b.Length];
        }

        private sealed class TextMatch
        {
            public string Normalized;
            public List<ShortEntry> Entries;
            public int Distance;
        }

        private static TextMatch MatchText(string text)
        {
            string norm = Normalize(text);
            if (norm.Length == 0 || norm.Length > 64) return null;
            bool hasLetter = false;
            foreach (char c in norm) { if (char.IsLetter(c)) { hasLetter = true; break; } }
            if (!hasLetter) return null;
            List<ShortEntry> exact;
            if (_byName.TryGetValue(norm, out exact)) return new TextMatch { Normalized = norm, Entries = exact, Distance = 0 };
            // OCR often reads only the visible prefix of a long name (for example
            // "GPS" for "GPS放大器"). Prefer that over a same-distance shorter typo.
            if (norm.Length >= 2)
            {
                string prefix = null;
                foreach (string name in _names)
                {
                    if (name.Length <= norm.Length || !name.StartsWith(norm, StringComparison.Ordinal)) continue;
                    if (prefix == null || name.Length < prefix.Length) prefix = name;
                }
                if (prefix != null) return new TextMatch { Normalized = prefix, Entries = _byName[prefix], Distance = 1 };
            }
            int bestDist = int.MaxValue, bestLen = 0;
            string bestName = null;
            foreach (string name in _names)
            {
                int longest = Math.Max(name.Length, norm.Length);
                if (Math.Abs(name.Length - norm.Length) > 2 || name.Length < 2) continue;
                int allowed = longest <= 2 ? 0 : (longest <= 4 ? 1 : 2);
                int d = Distance(norm, name, allowed);
                if (d > allowed) continue;
                if (d < bestDist || (d == bestDist && name.Length > bestLen))
                { bestDist = d; bestLen = name.Length; bestName = name; }
            }
            if (bestName == null) return null;
            return new TextMatch { Normalized = bestName, Entries = _byName[bestName], Distance = bestDist };
        }

        internal static string DebugMatch(string text)
        {
            Load();
            TextMatch m = MatchText(text);
            if (m == null) return "NULL";
            return m.Normalized + " dist=" + m.Distance + " choices=" + m.Entries.Count + " first=" + m.Entries[0].ShortName + " " + m.Entries[0].W + "x" + m.Entries[0].H;
        }

        private sealed class MappedLabel
        {
            public int GridIndex, LineIndex, Col, Row, W, H, Distance;
            public ShortEntry Entry;
            public double CenterError;
        }

        public static List<StashFoundItem> Detect(byte[] png, out string error)
        {
            error = "";
            List<StashFoundItem> output = new List<StashFoundItem>();
            try
            {
                Load();
                string ocrError;
                List<ScreenOcrLine> lines = ScreenOcr.ReadLines(png, out ocrError);
                if (!string.IsNullOrEmpty(ocrError)) { error = ocrError; return output; }
                int W, H;
                List<StashGridInfo> grids = StashScanner.DetectGridInfos(png, out W, out H);
                List<TextMatch> texts = new List<TextMatch>();
                foreach (ScreenOcrLine line in lines) texts.Add(MatchText(line.Text));
                // Pick grids whose detected phase aligns with the OCR labels.
                // A wrong/overlapping grid phase will match only a handful.
                int maxAligned = 0; int[] aligned = new int[grids.Count];
                for (int gi = 0; gi < grids.Count; gi++)
                {
                    foreach (int li in EnumerableLines(lines, texts, grids[gi]))
                    { MappedLabel tmp; if (MapLine(lines[li], texts[li], grids[gi], li, gi, out tmp)) aligned[gi]++; }
                    if (aligned[gi] > maxAligned) maxAligned = aligned[gi];
                }
                List<MappedLabel> mapped = new List<MappedLabel>();
                Dictionary<string, MappedLabel> byCell = new Dictionary<string, MappedLabel>();
                for (int gi = 0; gi < grids.Count; gi++)
                {
                    if (aligned[gi] < 2 || aligned[gi] < Math.Max(2, maxAligned * 60 / 100)) continue;
                    foreach (int li in EnumerableLines(lines, texts, grids[gi]))
                    {
                        MappedLabel m = null;
                        if (!MapLine(lines[li], texts[li], grids[gi], li, gi, out m)) continue;
                        string key = gi + ":" + m.Col + ":" + m.Row;
                        MappedLabel old;
                        if (byCell.TryGetValue(key, out old))
                        {
                            if (m.Distance >= old.Distance) continue;
                            mapped.Remove(old);
                        }
                        byCell[key] = m; mapped.Add(m);
                    }
                }
                // Drop cross-grid duplicates of the same OCR label (the two detected
                // grids overlap), preferring the tighter center alignment.
                mapped.Sort(delegate(MappedLabel a, MappedLabel b)
                {
                    int d = a.Distance.CompareTo(b.Distance);
                    return d != 0 ? d : a.CenterError.CompareTo(b.CenterError);
                });
                List<MappedLabel> unique = new List<MappedLabel>();
                foreach (MappedLabel m in mapped)
                {
                    StashGridInfo gm = grids[m.GridIndex];
                    System.Drawing.RectangleF rm = new System.Drawing.RectangleF((float)(gm.X + m.Col * gm.CellSize), (float)(gm.Y + m.Row * gm.CellSize), (float)(m.W * gm.CellSize), (float)(m.H * gm.CellSize));
                    bool over = false;
                    foreach (MappedLabel old in unique)
                    {
                        StashGridInfo go = grids[old.GridIndex];
                        System.Drawing.RectangleF ro = new System.Drawing.RectangleF((float)(go.X + old.Col * go.CellSize), (float)(go.Y + old.Row * go.CellSize), (float)(old.W * go.CellSize), (float)(old.H * go.CellSize));
                        System.Drawing.RectangleF inter = System.Drawing.RectangleF.Intersect(rm, ro);
                        if (inter.Width > 0 && inter.Height > 0 && inter.Width * inter.Height > 0.25f * Math.Min(rm.Width * rm.Height, ro.Width * ro.Height)) { over = true; break; }
                    }
                    if (!over) unique.Add(m);
                }
                foreach (MappedLabel m in unique)
                {
                    StashGridInfo g = grids[m.GridIndex];
                    output.Add(new StashFoundItem
                    {
                        ItemId = m.Entry.Id, ItemName = m.Entry.FullName, Col = m.Col, Row = m.Row,
                        CellsW = m.W, CellsH = m.H, CellSize = (float)g.CellSize, Score = m.Distance, Quality = m.Distance,
                        Ambiguous = m.Distance, Correlation = 1.0,
                        Bounds = new System.Drawing.RectangleF((float)(g.X + m.Col * g.CellSize), (float)(g.Y + m.Row * g.CellSize), (float)(m.W * g.CellSize), (float)(m.H * g.CellSize))
                    });
                }
            }
            catch (Exception ex) { error = ex.Message; }
            return output;
        }

        private static IEnumerable<int> EnumerableLines(List<ScreenOcrLine> lines, List<TextMatch> texts, StashGridInfo g)
        {
            for (int i = 0; i < lines.Count; i++) if (texts[i] != null) yield return i;
        }

        private static bool MapLine(ScreenOcrLine line, TextMatch text, StashGridInfo g, int lineIndex, int gi, out MappedLabel result)
        {
            result = null;
            if (text == null) return false;
            double cs = g.CellSize;
            double cx = (line.Left + line.Right) / 2.0;
            double offX = (cx - g.X) / cs;
            double offY = (line.Top - g.Y) / cs;
            // Find the best fitting footprint size for this OCR label center.
            ShortEntry best = null; int bestCol = 0, bestRow = 0; double bestErr = double.MaxValue;
            foreach (ShortEntry e in text.Entries)
            {
                int col = (int)Math.Round(offX - e.W / 2.0);
                int row = (int)Math.Round(offY);
                if (col < 0 || row < 0 || col + e.W > g.Cols || row + e.H > g.Rows) continue;
                double err = Math.Abs(offX - (col + e.W / 2.0));
                // The short name sits in the top band of the footprint.
                double localY = line.Top - (g.Y + row * cs);
                // The detected grid phase can differ a few pixels from OCR boxes;
                // allow the name to straddle the top border slightly.
                if (localY < -cs * 0.18 || localY > Math.Max(24, e.H * cs * 0.38)) continue;
                if (line.Width > e.W * cs * 1.06 + 12) continue;
                if (err < bestErr) { bestErr = err; best = e; bestCol = col; bestRow = row; }
            }
            if (best == null || bestErr > 0.62) return false;
            result = new MappedLabel { GridIndex = gi, LineIndex = lineIndex, Col = bestCol, Row = bestRow, W = best.W, H = best.H, Distance = text.Distance, Entry = best };
            result.CenterError = bestErr;
            return true;
        }

    }
}
