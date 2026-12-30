using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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

        // The tooltip may not have appeared yet. Require both an exact short
        // label and matching artwork under the actual pointer, not a nearby slot.
        internal static ItemTooltipMatch AtCursor(byte[] png, Bitmap source,int x,int y)
        {
            if(x<0||y<0||x>=source.Width||y>=source.Height)return null;
            Load();
            double cell=source.Height*63.0/1080;
            int radius=(int)(cell*2.35);
            Rectangle area=Rectangle.Intersect(new Rectangle(0,0,source.Width,source.Height),new Rectangle(x-radius,y-radius,radius*2,radius*3));

            StashScanner.Frame frame=null;
            ItemTooltipMatch best=null;double second=0;
            foreach(int factor in new[]{2,1})
            {
            var lines=ItemTooltipDetector.ReadCrop(source,area,factor);
            if(lines==null)continue;
            foreach(var line in lines)
            {
                List<ShortEntry> candidates;
                if(!_byName.TryGetValue(Normalize(line.Text),out candidates) || candidates.Count>12) continue;
                foreach(var entry in candidates)
                {
                    if(entry.FullName.Contains("臂带") || (entry.FullName.Contains("钥匙") && (candidates.Count!=1 || entry.Normalized.Length<3)) || entry.W>4||entry.H>4)continue;
                    int right=area.Left+line.Right/factor+3,top=area.Top+line.Top/factor-3;
                    int left=right-(int)Math.Round(cell*entry.W),bottom=top+(int)Math.Round(cell*entry.H);
                    if(x<left||x>=right||y<top||y>=bottom||left<0||top<0||right>=source.Width||bottom>=source.Height)continue;
                    if(frame==null)frame=StashScanner.ReadFrame(png);
                    double score=StashScanner.ConfirmIcon(frame,entry.Id,left,top,cell,entry.W,entry.H);
                    if(score<(entry.FullName.Contains("钥匙") ? .88 : .76)) continue;
                    if(best!=null && best.ItemId==entry.Id)continue;
                    if(best!=null && best.Score>=score){second=Math.Max(second,score);continue;}
                    if(best!=null)second=best.Score;
                    best=new ItemTooltipMatch{ItemId=entry.Id,ItemName=entry.FullName,Score=score,RawText=line.Text,RawOcrLine=line.Text,
                        BoxLeft=left,BoxRight=right,BoxTop=top,BoxBottom=bottom,DetectionKind="slot-label-icon"};
                }
            }
            if(best!=null)return best.Score-second>=.06?best:null;
            }
            // In the right-hand loot panel the top row is often too close
            // to the header to read the short caption. Check only footprints
            // containing the cursor, requiring a clear margin over runners-up.
            int gx=(int)Math.Round(source.Width*.659),gy=(int)Math.Round(source.Height*.0735);
            int col=(int)Math.Floor((x-gx)/cell),row=(int)Math.Floor((y-gy)/cell);
            if(col<0||col>=10||row<0||y>source.Height*.88)return null;
            if(frame==null)frame=StashScanner.ReadFrame(png);
            foreach(var shape in new[]{new[]{1,1},new[]{2,1},new[]{1,2},new[]{2,2},new[]{3,1}})
            {
            int w=shape[0],h=shape[1];
            for(int firstRow=Math.Max(0,row-h+1);firstRow<=row;firstRow++)
            for(int start=Math.Max(0,col-w+1);start<=col && start+w<=10;start++)
            {
                int left=gx+(int)Math.Round(start*cell),top=gy+(int)Math.Round(firstRow*cell);
                if(left+w*cell>source.Width || top+h*cell>source.Height)continue;
                var ranks=StashScanner.RecognizeAt(frame,left,top,cell,w,h,true);
                if(ranks.Count<2 || ranks[0].Quality>39 || ranks[0].Correlation<.66 ||
                   ranks[1].Quality-ranks[0].Quality<10)continue;
                ShortEntry e=_entries.Find(item=>item.Id==ranks[0].Icon.Id);
                if(e==null || (w*h>2 && ranks[0].Correlation<.82) || e.FullName.Contains("臂带")||e.FullName.Contains("钥匙")||e.FullName.Contains("钥匙卡"))continue;
                if(best!=null)return null;
                best=new ItemTooltipMatch {ItemId=e.Id,ItemName=e.FullName,Score=ranks[0].Correlation,
                    BoxLeft=left,BoxTop=top,BoxRight=left+(int)(cell*w),BoxBottom=top+(int)(cell*h),DetectionKind="loot-icon"};
            }
            }
            return best;
        }
        internal static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (!char.IsLetterOrDigit(c)) continue;
                char lc = char.ToLowerInvariant(c);
                // Canonicalize common OCR confusions (SG-C10 -> "SG;CIØ",
                // Iridium -> "lridium") equally for names and OCR text.
                if (lc == 'i' || lc == 'l') lc = '1';
                else if (lc == 'o' || lc == 'ø') lc = '0';
                sb.Append(lc);
            }
            string s = sb.ToString();
            // Windows OCR commonly reads the U in "U盘" as IJ / I-J.
            if (s.StartsWith("1j", StringComparison.Ordinal) && s.Length <= 7) return "u盘";
            if (s == "红子") return "钉子";
            if (s == "嫘母") return "螺母";
            if (s.EndsWith("卷尺", StringComparison.Ordinal) && s.Length >= 2) return "测量卷尺";
            return s;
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
            if (norm.Length >= 3)
            {
                string trailing = null;
                foreach (string name in _names)
                {
                    if (name.Length < 3 || norm.Length <= name.Length || norm.Length - name.Length > 3 || !norm.StartsWith(name, StringComparison.Ordinal)) continue;
                    if (trailing == null || name.Length > trailing.Length) trailing = name;
                }
                if (trailing != null) return new TextMatch { Normalized = trailing, Entries = _byName[trailing], Distance = 1 };
            }
            if ((norm == "髅指" || norm == "骷髅指" || norm.StartsWith("髅指环", StringComparison.Ordinal)) && _byName.ContainsKey("骷髅指环"))
                return new TextMatch { Normalized = "骷髅指环", Entries = _byName["骷髅指环"], Distance = 1 };
            // OCR often reads only the visible prefix of a long name (for example
            // "GPS" for "GPS放大器"). Prefer that over a same-distance shorter typo.
            string prefix = null; int prefixCount = 0;
            foreach (string name in _names)
            {
                if (name.Length <= norm.Length || !name.StartsWith(norm, StringComparison.Ordinal)) continue;
                prefixCount++;
                if (prefix == null || name.Length < prefix.Length) prefix = name;
            }
            // One visible character is safe only when it has a unique expansion.
            if (prefix != null && (norm.Length >= 2 || prefixCount <= 2))
                return new TextMatch { Normalized = prefix, Entries = _byName[prefix], Distance = 1 };
            int bestDist = int.MaxValue, bestLen = 0;
            string bestName = null;
            foreach (string name in _names)
            {
                int longest = Math.Max(name.Length, norm.Length);
                if (Math.Abs(name.Length - norm.Length) > 2 || name.Length < 2) continue;
                int allowed = longest <= 2 ? 1 : (longest <= 4 ? 1 : 2);
                int d = Distance(norm, name, allowed);
                if (d > allowed) continue;
                if (d < bestDist || (d == bestDist && name.Length > bestLen))
                { bestDist = d; bestLen = name.Length; bestName = name; }
            }
            if (bestName == null) return null;
            return new TextMatch { Normalized = bestName, Entries = _byName[bestName], Distance = bestDist };
        }

        private sealed class MappedLabel
        {
            public int GridIndex, LineIndex, Col, Row, W, H, Distance;
            public ShortEntry Entry;
            public double CenterError;
            public double Similarity;
            public bool Fallback;
        }

        public static List<StashFoundItem> Detect(byte[] png, out string error)
        {
            error = "";
            List<StashFoundItem> output = new List<StashFoundItem>();
            try
            {
                Load();
                ScreenOcr.LineReader reader = new ScreenOcr.LineReader();
                string ocrError;
                List<ScreenOcrLine> lines = reader.ReadLines(png, out ocrError);
                if (!string.IsNullOrEmpty(ocrError)) { error = ocrError; return output; }
                StashScanner.Frame frame = StashScanner.ReadFrame(png);
                int W, H;
                List<StashGridInfo> grids = StashScanner.DetectGridInfos(frame, out W, out H);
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
                if (maxAligned < 2) return output;
                // Enhance the aligned grid and map labels to screenshot coordinates.
                for (int gi = 0; gi < grids.Count; gi++)
                {
                    if (aligned[gi] < 2 || aligned[gi] < maxAligned) continue;
                    foreach (ScreenOcrLine extra in ReadEnhancedTop(png, grids[gi], reader))
                    {
                        lines.Add(extra);
                        texts.Add(MatchText(extra.Text));
                    }
                }
                List<MappedLabel> mapped = new List<MappedLabel>();
                Dictionary<string, MappedLabel> byCell = new Dictionary<string, MappedLabel>();
                for (int gi = 0; gi < grids.Count; gi++)
                {
                    if (aligned[gi] < 2 || aligned[gi] < maxAligned) continue;
                    foreach (int li in EnumerableLines(lines, texts, grids[gi]))
                    {
                        MappedLabel m = null;
                        if (!MapLine(lines[li], texts[li], grids[gi], li, gi, out m)) continue;
                        // The caption is aligned to the right edge in either orientation.
                        var grid=grids[gi];
                        int alternate=m.Col+m.W-m.H;
                        if(m.W!=m.H && m.W*m.H==m.Entry.W*m.Entry.H && alternate>=0 && m.Row+m.W<=grid.Rows)
                        {
                            int y=(int)Math.Round(grid.Y+m.Row*grid.CellSize);
                            double rotated=StashScanner.ConfirmIcon(frame,m.Entry.Id,(int)Math.Round(grid.X+alternate*grid.CellSize),y,grid.CellSize,m.H,m.W);
                            if(rotated>.70 && rotated>StashScanner.ConfirmIcon(frame,m.Entry.Id,(int)Math.Round(grid.X+m.Col*grid.CellSize),y,grid.CellSize,m.W,m.H)+.12)
                            {int width=m.W;m.Col=alternate;m.W=m.H;m.H=width;}
                        }
                        string key = gi + ":" + m.Col + ":" + m.Row;
                        MappedLabel old;
                        if (byCell.TryGetValue(key, out old))
                        {
                            int oldArea = old.W * old.H, newArea = m.W * m.H;
                            bool better;
                            if (m.Distance != old.Distance) better = m.Distance < old.Distance;
                            else if (Math.Abs(m.Similarity - old.Similarity) > 0.001) better = m.Similarity > old.Similarity;
                            else if (m.Fallback != old.Fallback) better = !m.Fallback;
                            else better = newArea < oldArea;
                            if (!better) continue;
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
                    if (d != 0) return d;
                    double s = b.Similarity.CompareTo(a.Similarity);
                    if (Math.Abs(s) > 0.0001) return b.Similarity.CompareTo(a.Similarity);
                    if (a.Fallback != b.Fallback) return a.Fallback ? 1 : -1;
                    int area = (b.W * b.H).CompareTo(a.W * a.H);
                    return area != 0 ? area : a.CenterError.CompareTo(b.CenterError);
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
                // Some short names refer to different items/sizes (地图 2x1 vs 1x1,
                // USEC doll 1x2 vs dog tag 1x1, 日记 1x2 vs 1x1). OCR alone cannot
                // distinguish them. Let the bundled icon artwork vote between the
                // concrete catalog variants, keeping the OCR anchor cell fixed.
                foreach (MappedLabel m in unique)
                {
                    List<ShortEntry> variants;
                    if (!_byName.TryGetValue(m.Entry.Normalized, out variants)) continue;
                    // A short OCR token such as U盘 may also come from a partially read UN tag.
                    if(m.W==1 && m.H==1 && m.Entry.Normalized.Length<=3 && m.Entry.Normalized.StartsWith("u",StringComparison.Ordinal))
                    {
                        var g=grids[m.GridIndex];
                        int x=(int)Math.Round(g.X+m.Col*g.CellSize),y=(int)Math.Round(g.Y+m.Row*g.CellSize);
                        var choices=_entries.Where(e=>e.W==1 && e.H==1 && e.Normalized.StartsWith("u",StringComparison.Ordinal))
                            .Select(e=>new {Entry=e,Score=StashScanner.ConfirmIcon(frame,e.Id,x,y,g.CellSize,1,1)})
                            .GroupBy(a=>a.Entry.FullName).Select(group=>group.OrderByDescending(a=>a.Score).First())
                            .OrderByDescending(a=>a.Score).ToArray();
                        if(choices.Length>1 && choices[0].Score>.78 && (choices[0].Score-choices[1].Score>.12 ||
                            (choices[0].Score>.88 && choices[0].Score-choices[1].Score>.025 &&
                            choices[0].Entry.FullName.Contains("狗牌") && choices[1].Entry.FullName.Contains("狗牌") &&
                            choices.Where(a=>a.Entry.Normalized==m.Entry.Normalized).All(a=>a.Score<.7))))
                        {m.Entry=choices[0].Entry;continue;}
                    }
                    // OCR can truncate a label to a valid shorter one (GPS / GPS放大器).
                    if(m.Entry.Normalized.Length>=3 && m.Entry.Normalized.Length<=8)
                    {
                        var longer=_entries.FindAll(e=>e.W==m.W && e.H==m.H &&
                            e.Normalized.Length>m.Entry.Normalized.Length &&
                            e.Normalized.StartsWith(m.Entry.Normalized,StringComparison.Ordinal));
                        if((longer.Count>0 || variants.Count>1) && longer.Count+variants.Count<=10)
                        {
                            var g=grids[m.GridIndex];
                            int x=(int)Math.Round(g.X+m.Col*g.CellSize), y=(int)Math.Round(g.Y+m.Row*g.CellSize);
                            var all=longer.Concat(variants).Where(e=>e.W==m.W && e.H==m.H)
                                .Select(e=>new {Entry=e, Score=StashScanner.ConfirmIcon(frame,e.Id,x,y,g.CellSize,m.W,m.H)})
                                .OrderByDescending(e=>e.Score).ToList();
                            if(all.Count>1 && all[0].Score>=.74 && all[0].Score-all[1].Score>=.12)
                            {m.Entry=all[0].Entry;continue;}
                        }
                    }
                    HashSet<string> dims = new HashSet<string>();
                    foreach (ShortEntry ve in variants) dims.Add(ve.W + "x" + ve.H);
                    // A strong, unique icon can resolve a weak label or an
                    // identical short name without changing its footprint.
                    if (dims.Count < 2)
                    {
                        if (variants.Count == 1 && m.Distance == 0 && !m.Fallback) continue;
                        if (variants.Count > 1)
                        {
                            var cell=grids[m.GridIndex];
                            var art=StashScanner.RecognizeAt(frame,cell.X+m.Col*cell.CellSize,cell.Y+m.Row*cell.CellSize,cell.CellSize,m.W,m.H,true);
                            var matches=art.Where(a=>variants.Any(v=>v.Id==a.Icon.Id)).ToList();
                            if(matches.Count>0 && matches[0].Correlation>=.77 && matches[0].Quality<=35 &&
                                (matches.Count==1 || matches[1].Quality-matches[0].Quality>=3))
                            {
                                m.Entry=variants.First(v=>v.Id==matches[0].Icon.Id);
                                continue;
                            }
                        }
                        StashGridInfo grid = grids[m.GridIndex];
                        List<StashScoredIcon> ranked = StashScanner.RecognizeAt(frame,
                            grid.X + m.Col * grid.CellSize, grid.Y + m.Row * grid.CellSize, grid.CellSize, m.W, m.H);
                        if (ranked.Count == 0 || ranked[0].Correlation < 0.90 || ranked[0].Quality > 29 ||
                            (ranked.Count > 1 && ranked[1].Quality - ranked[0].Quality < 9)) continue;
                        string id = ranked[0].Icon.Id;
                        ShortEntry choice = _entries.Find(e => e.Id == id);
                        if (choice != null && (variants.Contains(choice) ||
                            (m.Distance > 0 && !StashScanner.IsConfigurable(id)))) m.Entry = choice;
                        continue;
                    }
                    StashGridInfo gv = grids[m.GridIndex];
                    int rightCol = m.Col + m.W - 1, topRow = m.Row;
                    ShortEntry win = null; double winQuality = double.MaxValue;
                    foreach (ShortEntry ve in variants)
                    {
                        int sc = rightCol - ve.W + 1;
                        if (sc < 0 || sc + ve.W > gv.Cols || topRow >= gv.Rows || topRow + ve.H > gv.Rows) continue;
                        List<StashScoredIcon> scores = StashScanner.RecognizeAt(frame, gv.X + sc * gv.CellSize, gv.Y + topRow * gv.CellSize, gv.CellSize, ve.W, ve.H);
                        double q = double.MaxValue;
                        foreach (StashScoredIcon si in scores) if (si.Icon.Id == ve.Id && si.Quality < q) q = si.Quality;
                        if (q < winQuality) { winQuality = q; win = ve; }
                    }
                    if (win != null && winQuality < double.MaxValue && win.Id != m.Entry.Id)
                    {
                        m.Entry = win; m.Col = rightCol - win.W + 1; m.W = win.W; m.H = Math.Min(win.H, gv.Rows - topRow);
                    }
                }
                // OCR-blind recovery. Template matching is allowed ONLY inside cells
                // that no OCR item covers, so it can never displace a readable label.
                int fgi = -1; int bestAligned = -1;
                for (int di = 0; di < grids.Count; di++) if (aligned[di] > bestAligned) { bestAligned = aligned[di]; fgi = di; }
                List<StashFoundItem> extras = new List<StashFoundItem>();
                StashFoundItem[,] owner = new StashFoundItem[grids[fgi].Rows, grids[fgi].Cols];
                foreach (MappedLabel m in unique)
                {
                    if (m.GridIndex != fgi) continue;
                    StashGridInfo gm = grids[fgi];
                    StashFoundItem item = new StashFoundItem { ItemId = m.Entry.Id, ItemName = m.Entry.FullName, Col = m.Col, Row = m.Row, CellsW = m.W, CellsH = m.H, CellSize = (float)gm.CellSize, Score = m.Distance, Quality = m.Distance, Ambiguous = m.Distance, Correlation = 1.0,
                        Bounds = new System.Drawing.RectangleF((float)(gm.X + m.Col * gm.CellSize), (float)(gm.Y + m.Row * gm.CellSize), (float)(m.W * gm.CellSize), (float)(m.H * gm.CellSize)) };
                    for (int yy = 0; yy < m.H; yy++) for (int xx = 0; xx < m.W; xx++) owner[m.Row + yy, m.Col + xx] = item;
                }
                StashGridInfo fg = grids[fgi];
                // Fill a single OCR-blind slot enclosed by the same 1x1 neighbor before
                // template guesses: for stacks like screws/nuts this is much stronger
                // evidence than a low-contrast generic dark-icon match.
                using (MemoryStream preStream = new MemoryStream(png))
                using (Bitmap preCheck = new Bitmap(preStream))
                {
                    for (int r = 0; r < fg.Rows; r++)
                    {
                        for (int c = 1; c < fg.Cols - 1; c++)
                        {
                            if (owner[r, c] != null) continue;
                            StashFoundItem a = owner[r, c - 1], b = owner[r, c + 1];
                            if (a == null || b == null || a.ItemId != b.ItemId || a.CellsW != 1 || a.CellsH != 1) continue;
                            int lx = (int)(fg.X + c * fg.CellSize) + 3, ty = (int)(fg.Y + r * fg.CellSize) + 3;
                            int rx = (int)(fg.X + (c + 1) * fg.CellSize) - 3, by = (int)(fg.Y + (r + 1) * fg.CellSize) - 3;
                            if (!CellLooksOccupied(preCheck, lx, ty, rx, by)) continue;
                            StashFoundItem fi = new StashFoundItem { ItemId = a.ItemId, ItemName = a.ItemName, Col = c, Row = r, CellsW = 1, CellsH = 1, CellSize = (float)fg.CellSize, Score = 0.5, Quality = 0.5, Ambiguous = 0, Correlation = 1.0,
                                Bounds = new System.Drawing.RectangleF((float)(fg.X + c * fg.CellSize), (float)(fg.Y + r * fg.CellSize), (float)fg.CellSize, (float)fg.CellSize) };
                            extras.Add(fi); owner[r, c] = fi;
                        }
                    }
                }
                // Prefer bigger footprints first at each uncovered top-left cell.
                List<int[]> shapes = StashScanner.CatalogShapes();
                bool[,] empty = new bool[fg.Rows, fg.Cols];
                for (int y = 0; y < fg.Rows; y++) for (int x = 0; x < fg.Cols; x++)
                {
                    double left = fg.X + x * fg.CellSize, top = fg.Y + y * fg.CellSize;
                    empty[y, x] = owner[y, x] == null && left >= 0 && top >= 0 &&
                        left + fg.CellSize < W && top + fg.CellSize < H &&
                        StashScanner.CellIsEmpty(frame, left, top, fg.CellSize);
                }
                for (int r = 0; r < fg.Rows; r++)
                {
                    for (int c = 0; c < fg.Cols; c++)
                    {
                        if (owner[r, c] != null) continue;
                        foreach (int[] shape in shapes)
                        {
                            int w = shape[0], h = shape[1];
                            if (c + w > fg.Cols || r + h > fg.Rows) continue;
                            bool free = true, blank = true;
                            for (int yy = 0; yy < h && free; yy++) for (int xx = 0; xx < w; xx++)
                            {
                                if (owner[r + yy, c + xx] != null) { free = false; break; }
                                if (!empty[r + yy, c + xx]) blank = false;
                            }
                            if (!free || blank) continue;
                            double ax = fg.X + c * fg.CellSize, ay = fg.Y + r * fg.CellSize;
                            // Test intact artwork first. Text, counts and durability
                            // bars can mask it, so retry with UI regions excluded.
                            List<StashScoredIcon> cands = StashScanner.RecognizeAt(frame, ax, ay, fg.CellSize, w, h, true);
                            bool intact = cands.Count > 0 && cands[0].Correlation >= 0.88 && cands[0].Quality <= 26 &&
                                (cands.Count == 1 || cands[1].Quality - cands[0].Quality >= 8);
                            if (!intact)
                            {
                                var masked = StashScanner.RecognizeAt(frame, ax, ay, fg.CellSize, w, h);
                                // Keep a clear silhouette when masking the caption also removes the distinctive part.
                                bool clearArt = cands.Count > 1 && cands[0].Correlation >= .84 && cands[0].Quality <= 32 &&
                                    cands[1].Quality - cands[0].Quality >= 9;
                                if (!clearArt || (masked.Count > 0 && masked[0].Quality < cands[0].Quality))
                                    cands = masked;
                            }
                            if (cands.Count == 0) continue;
                            double q0 = cands[0].Quality;
                            int tied = 0;
                            while (tied < cands.Count && cands[tied].Quality <= q0 + 0.30) tied++;
                            double nextQ = tied < cands.Count ? cands[tied].Quality : double.MaxValue;
                            double margin = nextQ - q0;
                            bool strong = q0 <= (w * h == 1 ? 36.5 : 35.5) && cands[0].Correlation >= 0.80 && margin >= 8.0;
                            // Medium-confidence matches are allowed only in the interior
                            // of the visible grid. The last row/column often contains
                            // clipped UI glow or the right stash behind the window.
                            bool interior = c + w <= fg.Cols - 1 && r < fg.Rows - 1;
                            bool extended = w > 3 || h > 3 || (w * h > 4);
                            if (StashScanner.IsConfigurable(cands[0].Icon.Id) && cands[0].Correlation < 0.90) continue;
                            if ((extended || StashScanner.IsConfigurable(cands[0].Icon.Id)) && (tied != 1 || !strong)) continue;
                            bool medium = interior && q0 <= 50.0 && cands[0].Correlation >= 0.70 && margin >= 0.8;
                            if (!strong && !medium) continue; // reject weak generic leather/handle lookalikes
                            StashScoredIcon chosen = cands[0];
                            if (tied > 1)
                            {
                                // Only text inside this item's own label can settle a tie.
                                chosen = null;
                                for (int ti = 0; ti < tied; ti++)
                                {
                                    StashScoredIcon ci = cands[ti];
                                    ShortEntry ie = _entries.Find(e => e.Id == ci.Icon.Id);
                                    if (ie == null) continue;
                                    foreach (ScreenOcrLine line in lines)
                                    {
                                        double dx = (line.Left + line.Right) * 0.5 - fg.X - (c + w - 0.5) * fg.CellSize;
                                        double dy = line.Top - fg.Y - r * fg.CellSize;
                                        if (dy < -0.12 * fg.CellSize || dy > 0.38 * fg.CellSize) continue;
                                        string token = Normalize(line.Text);
                                        // OCR may merge adjacent labels. Check the edge of
                                        // the matching word against this cell, not the
                                        // center of the entire merged line.
                                        double left = fg.X + (c + w - 1) * fg.CellSize;
                                        bool prefix = line.Left >= left - 2 && line.Left < left + fg.CellSize &&
                                            token.StartsWith(ie.Normalized, StringComparison.Ordinal);
                                        bool suffix = line.Right > left && line.Right <= left + fg.CellSize + 2 &&
                                            token.EndsWith(ie.Normalized, StringComparison.Ordinal);
                                        if (prefix || suffix || (Math.Abs(dx) < 0.55 * fg.CellSize && token == ie.Normalized))
                                        { chosen = ci; break; }
                                    }
                                    if (chosen != null) break;
                                }
                                if (chosen == null) continue;
                            }
                            ShortEntry fe = _entries.Find(e => e.Id == chosen.Icon.Id);
                            if (fe == null) continue;
                            StashFoundItem fi = new StashFoundItem { ItemId = fe.Id, ItemName = fe.FullName, Col = c, Row = r, CellsW = w, CellsH = h, CellSize = (float)fg.CellSize, Score = chosen.Quality, Quality = chosen.Quality, Ambiguous = tied, Correlation = chosen.Correlation,
                                Bounds = new System.Drawing.RectangleF((float)(fg.X + c * fg.CellSize), (float)(fg.Y + r * fg.CellSize), (float)(w * fg.CellSize), (float)(h * fg.CellSize)) };
                            extras.Add(fi);
                            for (int yy = 0; yy < h; yy++) for (int xx = 0; xx < w; xx++) owner[r + yy, c + xx] = fi;
                            break;
                        }
                    }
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
                output.AddRange(extras);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            return output;
        }

        private static List<ScreenOcrLine> ReadEnhancedTop(byte[] png, StashGridInfo g, ScreenOcr.LineReader reader)
        {
            List<ScreenOcrLine> lines = new List<ScreenOcrLine>();
            try
            {
                using (MemoryStream input = new MemoryStream(png))
                using (Bitmap src = new Bitmap(input))
                {
                    int x0 = Math.Max(0, (int)Math.Floor(g.X - g.CellSize * 0.15));
                    int y0 = Math.Max(0, (int)Math.Floor(g.Y - g.CellSize * 0.20));
                    int x1 = Math.Min(src.Width, (int)Math.Ceiling(g.X + g.Cols * g.CellSize + g.CellSize * 0.15));
                    int y1 = Math.Min(src.Height, (int)Math.Ceiling(g.Y + g.Rows * g.CellSize + g.CellSize * 0.10));
                    int sw = x1 - x0, sh = y1 - y0;
                    if (sw < 100 || sh < 40) return lines;
                    int scale = 3;
                    using (Bitmap enlarged = new Bitmap(sw * scale, sh * scale, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics gr = Graphics.FromImage(enlarged))
                        {
                            gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            gr.CompositingQuality = CompositingQuality.HighQuality;
                            ColorMatrix cm = new ColorMatrix(new float[][]
                            {
                                new float[] {1.22f,0,0,0,0}, new float[] {0,1.22f,0,0,0}, new float[] {0,0,1.22f,0,0},
                                new float[] {0,0,0,1,0}, new float[] {-0.11f,-0.11f,-0.11f,0,1}
                            });
                            using (ImageAttributes attr = new ImageAttributes())
                            {
                                attr.SetColorMatrix(cm);
                                gr.DrawImage(src, new Rectangle(0, 0, sw * scale, sh * scale), x0, y0, sw, sh, GraphicsUnit.Pixel, attr);
                            }
                        }
                        ApplyUnsharp(enlarged, 1.2f);
                        using (MemoryStream outPng = new MemoryStream())
                        {
                            enlarged.Save(outPng, ImageFormat.Png);
                            string error;
                            List<ScreenOcrLine> found = reader.ReadLines(outPng.ToArray(), out error);
                            foreach (ScreenOcrLine line in found)
                            {
                                line.Left = x0 + line.Left / scale; line.Right = x0 + line.Right / scale;
                                line.Top = y0 + line.Top / scale; line.Bottom = y0 + line.Bottom / scale;
                                line.Text = line.Text.Replace(" ", "");
                                lines.Add(line);
                            }
                        }
                        // Adjacent labels can be glued into one OCR line or missed
                        // entirely. Recognize every cell separately; each crop
                        // contains only the short name belonging to that slot.
                        int width = enlarged.Width, height = enlarged.Height;
                        List<ScreenOcrLine>[] rows = new List<ScreenOcrLine>[g.Rows];
                        // Each worker owns its OCR engines. Serialize GDI+ access and
                        // merge rows in reading order so ties remain deterministic.
                        var options = new System.Threading.Tasks.ParallelOptions {
                            MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2))
                        };
                        System.Threading.Tasks.Parallel.For<ScreenOcr.LineReader>(0, g.Rows, options,
                            () => new ScreenOcr.LineReader(), (r, state, worker) =>
                        {
                            List<ScreenOcrLine> row = rows[r] = new List<ScreenOcrLine>();
                            for (int c = 0; c < g.Cols; c++)
                            {
                                int lx = (int)Math.Ceiling(g.X + c * g.CellSize + 1);
                                int ty = (int)Math.Floor(g.Y + r * g.CellSize - g.CellSize * 0.06);
                                int rx = (int)Math.Ceiling(g.X + (c + 1) * g.CellSize - 1);
                                int by = (int)Math.Ceiling(g.Y + r * g.CellSize + g.CellSize * 0.36);
                                int ex = (lx - x0) * scale, ey = (ty - y0) * scale;
                                int ew = (rx - lx) * scale, eh = (by - ty) * scale;
                                if (ex < 0 || ey < 0 || ex + ew > width || ey + eh > height) continue;
                                try
                                {
                                    Bitmap crop;
                                    lock (enlarged) crop = enlarged.Clone(new Rectangle(ex, ey, ew, eh), PixelFormat.Format24bppRgb);
                                    using (Bitmap one = crop)
                                    using (MemoryStream onePng = new MemoryStream())
                                    {
                                        one.Save(onePng, ImageFormat.Png);
                                        string err;
                                        List<ScreenOcrLine> cellLines = worker.ReadLines(onePng.ToArray(), out err);
                                        foreach (ScreenOcrLine line in cellLines)
                                        {
                                            line.Left = x0 + (ex + line.Left) / scale; line.Right = x0 + (ex + line.Right) / scale;
                                            line.Top = y0 + (ey + line.Top) / scale; line.Bottom = y0 + (ey + line.Bottom) / scale;
                                            line.Text = line.Text.Replace(" ", "");
                                            row.Add(line);
                                        }
                                        if (cellLines.Count == 0)
                                        {
                                            bool occupied;
                                            lock (src) occupied = CellLooksOccupied(src, lx, ty, rx, by);
                                            if (occupied) ReadStrongGrayCell(worker, src, lx, ty, rx, by, row);
                                        }
                                    }
                                }
                                catch { }
                            }
                            return worker;
                        }, worker => { });
                        foreach (List<ScreenOcrLine> row in rows) lines.AddRange(row);
                    }
                }
            }
            catch { }
            return lines;
        }

        private static bool CellLooksOccupied(Bitmap src, int lx, int ty, int rx, int by)
        {
            int bright = 0;
            for (int y = Math.Max(0, ty); y < Math.Min(src.Height, by); y += 3)
                for (int x = Math.Max(0, lx); x < Math.Min(src.Width, rx); x += 3)
                {
                    Color p = src.GetPixel(x, y);
                    if (Math.Max(p.R, Math.Max(p.G, p.B)) > 75) { bright++; if (bright >= 3) return true; }
                }
            return false;
        }

        private static void ReadStrongGrayCell(ScreenOcr.LineReader reader, Bitmap src, int lx, int ty, int rx, int by, List<ScreenOcrLine> output)
        {
            try
            {
                int fx0 = Math.Max(0, lx - 4), fy0 = Math.Max(0, ty - 4);
                int fx1, fy1;
                lock (src) { fx1 = Math.Min(src.Width, rx + 4); fy1 = Math.Min(src.Height, by + 3); }
                int sw = fx1 - fx0, sh = fy1 - fy0; if (sw < 8 || sh < 8) return;
                const int scale = 4;
                for (int variant = 0; variant < 2; variant++)
                {
                    using (Bitmap bmp = new Bitmap(sw * scale, sh * scale, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics gr = Graphics.FromImage(bmp))
                        {
                            gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            lock (src) gr.DrawImage(src, new Rectangle(0, 0, sw * scale, sh * scale), fx0, fy0, sw, sh, GraphicsUnit.Pixel);
                        }
                        if (variant == 0) MakeGrayContrast(bmp, 1.55f);
                        else MakeGrayFixedContrast(bmp, 1.55f);
                        ApplyUnsharp(bmp, 1.8f);
                        using (MemoryStream png = new MemoryStream())
                        {
                            bmp.Save(png, ImageFormat.Png);
                            string err;
                            foreach (ScreenOcrLine line in reader.ReadLines(png.ToArray(), out err))
                            {
                                line.Left = fx0 + line.Left / scale; line.Right = fx0 + line.Right / scale;
                                line.Top = fy0 + line.Top / scale; line.Bottom = fy0 + line.Bottom / scale;
                                line.Text = line.Text.Replace(" ", "");
                                line.Language = "fallback";
                                output.Add(line);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static void MakeGrayContrast(Bitmap bmp, float contrast)
        {
            int w = bmp.Width, h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            try
            {
                int len = data.Stride * h; byte[] raw = new byte[len];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, raw, 0, len);
                int min = 255, max = 0;
                for (int y = 0; y < h; y += 2)
                {
                    int row = y * data.Stride;
                    for (int x = 0; x < w; x += 2)
                    {
                        int p = row + x * 3;
                        int gray0 = (299 * raw[p + 2] + 587 * raw[p + 1] + 114 * raw[p]) / 1000;
                        if (gray0 < min) min = gray0;
                        if (gray0 > max) max = gray0;
                    }
                }
                int range = Math.Max(1, max - min);
                for (int y = 0; y < h; y++)
                {
                    int row = y * data.Stride;
                    for (int x = 0; x < w; x++)
                    {
                        int p = row + x * 3;
                        int gray0 = (299 * raw[p + 2] + 587 * raw[p + 1] + 114 * raw[p]) / 1000;
                        int gray = Math.Max(0, Math.Min(255, (gray0 - min) * 255 / range));
                        int v = (int)((gray - 128) * contrast + 128);
                        byte b = (byte)Math.Max(0, Math.Min(255, v));
                        raw[p] = b; raw[p + 1] = b; raw[p + 2] = b;
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(raw, 0, data.Scan0, len);
            }
            finally { bmp.UnlockBits(data); }
        }

        private static void MakeGrayFixedContrast(Bitmap bmp, float contrast)
        {
            int w = bmp.Width, h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            try
            {
                int len = data.Stride * h; byte[] raw = new byte[len];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, raw, 0, len);
                for (int y = 0; y < h; y++)
                {
                    int row = y * data.Stride;
                    for (int x = 0; x < w; x++)
                    {
                        int p = row + x * 3;
                        int gray = (raw[p] + raw[p + 1] + raw[p + 2]) / 3;
                        int v = (int)((gray - 128) * contrast + 128);
                        byte b = (byte)Math.Max(0, Math.Min(255, v));
                        raw[p] = b; raw[p + 1] = b; raw[p + 2] = b;
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(raw, 0, data.Scan0, len);
            }
            finally { bmp.UnlockBits(data); }
        }

        private static void ApplyUnsharp(Bitmap bmp, float amount)
        {
            int w = bmp.Width, h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            try
            {
                int stride = data.Stride, len = stride * h;
                byte[] raw = new byte[len];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, raw, 0, len);
                byte[] tmp = new byte[len], blur = new byte[len];
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int p = row + x * 3;
                        int pl = row + Math.Max(0, x - 1) * 3, pr = row + Math.Min(w - 1, x + 1) * 3;
                        tmp[p] = (byte)((raw[pl] + 2 * raw[p] + raw[pr] + 2) >> 2);
                        tmp[p + 1] = (byte)((raw[pl + 1] + 2 * raw[p + 1] + raw[pr + 1] + 2) >> 2);
                        tmp[p + 2] = (byte)((raw[pl + 2] + 2 * raw[p + 2] + raw[pr + 2] + 2) >> 2);
                    }
                }
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride, up = Math.Max(0, y - 1) * stride, down = Math.Min(h - 1, y + 1) * stride;
                    for (int x = 0; x < w * 3; x++)
                    {
                        blur[row + x] = (byte)((tmp[up + x] + 2 * tmp[row + x] + tmp[down + x] + 2) >> 2);
                        float v = raw[row + x] + amount * (raw[row + x] - blur[row + x]);
                        raw[row + x] = (byte)Math.Max(0, Math.Min(255, (int)(v + 0.5f)));
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(raw, 0, data.Scan0, len);
            }
            finally { bmp.UnlockBits(data); }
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
            ShortEntry best = null; int bestCol = 0, bestRow = 0, bestW = 0, bestH = 0; double bestErr = double.MaxValue; int bestArea = int.MaxValue;
            foreach (ShortEntry e in text.Entries)
            {
                // Items can be rotated in the stash (for example Shus is 1x3 in the
                // catalog but lies horizontally as 3x1 here). Try both orientations;
                // an unrotated fully visible footprint is preferred on a tie.
                for (int orientation = 0; orientation < 2; orientation++)
                {
                    if (orientation == 1 && e.W == e.H) continue;
                    int ew = orientation == 0 ? e.W : e.H, eh = orientation == 0 ? e.H : e.W;
                    // EFT draws the short name over the RIGHTMOST occupied cell.
                    int rightCol = (int)Math.Round(offX - 0.5);
                    int col = rightCol - ew + 1;
                    int row = (int)Math.Round(offY);
                    if (col < 0 || row < 0 || col + ew > g.Cols || row >= g.Rows) continue;
                    double err = Math.Abs(offX - (rightCol + 0.5));
                    if (row + eh > g.Rows) err += 0.12; // prefer a fully visible orientation
                    double localY = line.Top - (g.Y + row * cs);
                    if (localY < -cs * 0.18 || localY > Math.Max(24, eh * cs * 0.38)) continue;
                    if (line.Width > ew * cs * 1.06 + 12) continue;
                    int area = ew * eh;
                    if (err < bestErr - 0.01 || (Math.Abs(err - bestErr) <= 0.01 && area < bestArea)) { bestErr = err; best = e; bestCol = col; bestRow = row; bestW = ew; bestH = eh; bestArea = area; }
                }
            }
            if (best == null || bestErr > 0.62) return false;
            int visibleH = Math.Min(bestH, g.Rows - bestRow);
            result = new MappedLabel { GridIndex = gi, LineIndex = lineIndex, Col = bestCol, Row = bestRow, W = bestW, H = visibleH, Distance = text.Distance, Entry = best,
                Fallback = string.Equals(line.Language, "fallback", StringComparison.OrdinalIgnoreCase),
                Similarity = 1.0 - (double)text.Distance / Math.Max(1, Math.Max(text.Normalized.Length, best.ShortName.Length)) };
            result.CenterError = bestErr;
            return true;
        }

    }
}
