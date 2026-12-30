using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace TarkovQuestOpsHelper
{
    internal class ItemTooltipMatch
    {
        public string RawText = "";
        public string RawOcrLine = "";
        public string ItemId = "";
        public string ItemName = "";
        public double Score;
        public int BoxLeft;
        public int BoxTop;
        public int BoxRight;
        public int BoxBottom;
        public string DetectionKind = "tooltip";
    }

    internal class ItemNameEntry
    {
        public string Id = "";
        public string Name = "";
        public string Normalized = "";
    }

    internal static class ItemTooltipDetector
    {
        private static readonly object CatalogSync = new object();
        private static List<ItemNameEntry> _catalog;
        private static readonly char[] IgnoredNameChars = " \t\r\n·•.,，、:：;；'\"“”‘’()（）[]【】<>《》-–—_/\\|!！?？".ToCharArray();

        private static List<ItemNameEntry> Catalog
        {
            get
            {
                if (_catalog != null) return _catalog;
                lock (CatalogSync)
                {
                    if (_catalog != null) return _catalog;
                    List<ItemNameEntry> entries = new List<ItemNameEntry>();
                    try
                    {
                        Assembly assembly = typeof(ItemTooltipDetector).Assembly;
                        using (Stream stream = assembly.GetManifestResourceStream("TarkovQuestOpsItemNames.tsv"))
                        {
                            if (stream != null)
                            {
                                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                                {
                                    string line;
                                    while ((line = reader.ReadLine()) != null)
                                    {
                                        int tab = line.IndexOf('\t');
                                        if (tab <= 0 || tab >= line.Length - 1) continue;
                                        string id = line.Substring(0, tab).Trim();
                                        string name = line.Substring(tab + 1).Trim();
                                        string normalized = NormalizeName(name);
                                        if (id.Length == 0 || normalized.Length == 0) continue;
                                        entries.Add(new ItemNameEntry { Id = id, Name = name, Normalized = normalized });
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                    _catalog = entries;
                    return _catalog;
                }
            }
        }

        public static string NormalizeName(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c)) continue;
                if (Array.IndexOf(IgnoredNameChars, c) >= 0) continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static int Levenshtein(string a, string b, int max)
        {
            if (a == null) a = "";
            if (b == null) b = "";
            int n = a.Length, m = b.Length;
            if (Math.Abs(n - m) > max) return max + 1;
            int[] previous = new int[m + 1];
            int[] current = new int[m + 1];
            for (int j = 0; j <= m; j++) previous[j] = j;
            for (int i = 1; i <= n; i++)
            {
                current[0] = i;
                int rowMin = current[0];
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                    if (current[j] < rowMin) rowMin = current[j];
                }
                if (rowMin > max) return max + 1;
                int[] tmp = previous; previous = current; current = tmp;
            }
            return previous[m];
        }

        private static ItemNameEntry BestNameMatch(string normalizedText, out double bestScore)
        {
            bestScore = 0;
            ItemNameEntry best = null;
            if (string.IsNullOrEmpty(normalizedText)) return null;
            int length = normalizedText.Length;
            foreach (ItemNameEntry entry in Catalog)
            {
                // A brand alone (e.g. TerraGroup) does not establish an armband.
                if (entry.Name.Contains("臂带") && !normalizedText.Contains("臂带")) continue;
                if (normalizedText.Contains("钥匙") && !entry.Name.Contains("钥匙")) continue;
                if (entry.Name.Contains("钥匙") && IsLatinOnly(normalizedText) && !entry.Normalized.Equals(normalizedText)) continue;
                int otherLength = entry.Normalized.Length;
                int longest = Math.Max(length, otherLength);
                if (longest == 0) continue;
                int allowed = Math.Max(2, longest * 45 / 100);
                if (Math.Abs(length - otherLength) > allowed) continue;
                int distance = Levenshtein(normalizedText, entry.Normalized, allowed);
                if (distance > allowed) continue;
                double score = 1.0 - (double)distance / longest;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = entry;
                }
            }
            return best;
        }

        private static bool CouldBeName(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int meaningful = 0, letters = 0;
            foreach (char c in text)
            {
                if (char.IsLetterOrDigit(c) || c >= 0x3400) meaningful++;
                if (char.IsLetter(c) || c >= 0x3400) letters++;
            }
            // Pure-number OCR fragments ("0 0") are prices/quantities, not item names.
            return meaningful >= 2 && letters >= 1 && text.Length <= 80;
        }

        public static ItemTooltipMatch Detect(byte[] png, int anchorX = int.MinValue, int anchorY = int.MinValue)
        {
            if (png == null || png.Length == 0) return null;
            try
            {
                using (MemoryStream input = new MemoryStream(png))
                using (Bitmap source = new Bitmap(input))
                using (PixelGrid grid = new PixelGrid(source))
                {
                    bool hasAnchor = anchorX != int.MinValue && anchorY != int.MinValue;
                    double candidateThreshold = hasAnchor ? 0.82 : 0.56;
                    // The item name attached to the cursor is the strongest signal for
                    // what the user is pointing at. Check it before scanning the whole
                    // screen so unrelated inventory grid labels cannot win the race.
                    if (hasAnchor)
                    {
                        var full=ReadCompact(source,grid,anchorX,anchorY);
                        if(full!=null)return full;
                        ItemTooltipMatch hover = DetectHoverLabel(source, grid, anchorX, anchorY);
                        if (hover != null) return hover;
                    }
                    string error;
                    List<ScreenOcrLine> lines = ScreenOcr.ReadLines(png,out error) ?? new List<ScreenOcrLine>();
                    foreach (ScreenOcrLine line in lines)
                    {
                        if (!CouldBeName(line.Text)) continue;
                        TooltipRect box;
                        // When full-screen OCR keeps only the Latin prefix of a
                        // bilingual item, the border can be much wider/taller
                        // than that short line. Use the expanded search only for
                        // lines that really are prefixes of catalog item names;
                        // Chinese window titles must not become giant "tooltips".
                        bool wideSearch = IsLikelyLatinItemPrefix(line.Text);
                        if (!FindTooltipBox(grid, line, wideSearch, out box)) continue;
                        if (hasAnchor && DistanceToBox(box, anchorX, anchorY) > 96) continue;
                        int boxHeight = box.Bottom - box.Top + 1;
                        // A real hover name label is short. Without this check, a row
                        // of adjacent stash cells can look like a huge bordered panel
                        // and its repeated grid labels ("Zagustin", etc.) produce a
                        // confident but unrelated price.
                        if (boxHeight > Math.Max(96, line.Height * 5 + 24)) continue;
                        string rawText = line.Text;
                        string normalized = NormalizeName(rawText);
                        double score;
                        ItemNameEntry entry = BestNameMatch(normalized, out score);
                        if (wideSearch) { entry = null; score = 0; }
                        if (wideSearch || entry == null || score < candidateThreshold)
                        {
                            // The full-screen OCR sometimes drops the Chinese half of a
                            // bilingual item name (or merges text from neighboring cells).
                            // Re-run OCR on the tooltip itself to recover a clean name.
                            foreach (string cropText in ReadTooltipTextLines(source, box))
                            {
                                if (!CouldBeName(cropText)) continue;
                                if (wideSearch && !LooksLikePrefixOf(normalized, NormalizeName(cropText))) continue;
                                // Wide search exists to recover the missing half of a
                                // bilingual name. An item's short grid label ("Salewa")
                                // sits inside a larger panel that can also look like a box;
                                // only accept it when the tooltip OCR is longer than the label.
                                if (wideSearch && NormalizeName(cropText).Length < normalized.Length + 2) continue;
                                double cropScore;
                                ItemNameEntry cropEntry = BestNameMatch(NormalizeName(cropText), out cropScore);
                                if (cropEntry != null && cropScore >= candidateThreshold)
                                {
                                    rawText = cropText;
                                    entry = cropEntry;
                                    score = cropScore;
                                    break;
                                }
                            }
                        }
                        ItemTooltipMatch candidate = new ItemTooltipMatch
                        {
                            RawText = rawText,
                            RawOcrLine = line.Text,
                            Score = score,
                            BoxLeft = box.Left, BoxTop = box.Top, BoxRight = box.Right, BoxBottom = box.Bottom
                        };
                        if (entry != null)
                        {
                            candidate.ItemId = entry.Id;
                            candidate.ItemName = entry.Name;
                            if (score >= candidateThreshold) return candidate;
                        }
                    }
                    if(hasAnchor)return StashLabelDetector.AtCursor(png,source,anchorX,anchorY);
                }
            }
            catch (Exception ex) { HelperLog.Write("Price detection failed: "+ex.Message); }
            return null;
        }

        private static int DistanceToBox(TooltipRect box, int x, int y)
        {
            int dx = x < box.Left ? box.Left - x : (x > box.Right ? x - box.Right : 0);
            int dy = y < box.Top ? box.Top - y : (y > box.Bottom ? y - box.Bottom : 0);
            return dx + dy;
        }

        // Find the black name panel itself. A fixed-width crop often cuts the
        // Chinese suffix off a Latin brand or merges the text with slot labels.
        private static ItemTooltipMatch ReadCompact(Bitmap source, PixelGrid grid, int x, int y)
        {
            if(x<0 || y<0 || x>=source.Width || y>=source.Height) return null;
            foreach(double scale in new[]{source.Height/1440.0,1.0,0.75,1.5})
            foreach(int dir in new[]{1,-1})
            foreach(int vertical in new[]{-1,1})
            {
                int px=x+dir*(int)Math.Round(19*scale),py=y+vertical*(int)Math.Round(20*scale);
                if(!grid.Black(px,py)) continue;
                int l=px,r=px,u=py,d=py;
                while(grid.Black(l-1,py)) l--;
                while(grid.Black(r+1,py)) r++;
                while(grid.Black(px,u-1)) u--;
                while(grid.Black(px,d+1)) d++;
                int h=d-u+1,w=r-l+1;
                if(h<24 || h>140 || w<h || w>Math.Min(1400,source.Width*0.65) ||
                   Math.Abs((dir>0?l:r)-x)>h || Math.Abs((vertical<0?d:u)-y)>h)continue;
                if(!grid.Black(l+3,u+3)||!grid.Black(r-3,d-3))continue;
                ItemTooltipMatch best=null;
                foreach(int factor in new[]{2,1,3})
                {
                    var lines=ReadCrop(source,new Rectangle(l,u,w,h),factor);
                    if(lines==null) continue;
                    // A long tooltip can wrap into two lines. Only take a full exact match.
                    if(lines.Count==2 && lines[0].Bottom<=lines[1].Top+3*factor)
                    {
                        string both=lines[0].Text+lines[1].Text;
                        double exactScore;
                        var exact=BestNameMatch(NormalizeName(both),out exactScore);
                        if(exact!=null && exactScore==1)
                            return new ItemTooltipMatch{ItemId=exact.Id,ItemName=exact.Name,RawText=both,RawOcrLine=both,
                                BoxLeft=l,BoxRight=r,BoxTop=u,BoxBottom=d,Score=1,DetectionKind="wrapped-panel"};
                    }
                    foreach(var line in lines)
                    {
                        if(!CouldBeName(line.Text) || line.Right-line.Left < (w-h*1.25)*factor*.80) continue;
                        string norm=NormalizeName(line.Text);
                        double score;var entry=BestNameMatch(norm,out score);
                        if(entry==null || score < (norm.Length<=4?1.0:.78) || (best!=null && score<=best.Score))continue;
                        best=new ItemTooltipMatch {ItemId=entry.Id,ItemName=entry.Name,RawText=line.Text,RawOcrLine=line.Text,
                            BoxLeft=l,BoxTop=u,BoxRight=r,BoxBottom=d,Score=score,DetectionKind="name-panel"};
                    }
                    if(best!=null && best.Score>=.96) break;
                }
                if(best!=null)return best;
            }
            return null;
        }

        internal static List<ScreenOcrLine> ReadCrop(Bitmap source,Rectangle crop,int factor)
        {
            using(var enlarged=new Bitmap(crop.Width*factor,crop.Height*factor,PixelFormat.Format24bppRgb))
            using(var ms=new MemoryStream())
            {
                using(Graphics g=Graphics.FromImage(enlarged)){
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source,new Rectangle(0,0,enlarged.Width,enlarged.Height),crop,GraphicsUnit.Pixel);
                }
                enlarged.Save(ms,ImageFormat.Png);
                string error;
                return ScreenOcr.ReadLines(ms.ToArray(),out error);
            }
        }
        private static ItemTooltipMatch DetectHoverLabel(Bitmap source, PixelGrid grid, int anchorX, int anchorY)
        {
            if (anchorX < 0 || anchorY < 0 || anchorX >= source.Width || anchorY >= source.Height) return null;
            int[][] cropSizes = new int[][]
            {
                new int[] { 320, 160 },
                new int[] { 280, 140 },
                new int[] { 360, 180 }
            };
            string previousKey = "";
            ItemTooltipMatch best = null;
            double bestScore = 0;
            int bestDistance = int.MaxValue;
            foreach (int[] cropSize in cropSizes)
            {
                int cropWidth = Math.Min(source.Width, cropSize[0]);
                int cropHeight = Math.Min(source.Height, cropSize[1]);
                int left = Math.Max(0, Math.Min(source.Width - cropWidth, anchorX - cropWidth / 2));
                int top = Math.Max(0, Math.Min(source.Height - cropHeight, anchorY - cropHeight / 2));
                string key = left + "," + top + "," + cropWidth + "," + cropHeight;
                if (key == previousKey) continue;
                previousKey = key;
                List<ScreenOcrLine> lines = null;
                try
                {
                    using (Bitmap crop = source.Clone(new Rectangle(left, top, cropWidth, cropHeight), PixelFormat.Format24bppRgb))
                    using (MemoryStream stream = new MemoryStream())
                    {
                        crop.Save(stream, ImageFormat.Png);
                        string error;
                        lines = ScreenOcr.ReadLines(stream.ToArray(), out error);
                    }
                }
                catch { }
                if (lines == null) continue;
                foreach (ScreenOcrLine line in lines)
                {
                    if (!CouldBeName(line.Text)) continue;
                    int boxLeft = left + line.Left;
                    int boxTop = top + line.Top;
                    int boxRight = left + line.Right;
                    int boxBottom = top + line.Bottom;
                    if (boxLeft < 0 || boxTop < 0 || boxRight >= source.Width || boxBottom >= source.Height) continue;
                    int dx = anchorX < boxLeft ? boxLeft - anchorX : (anchorX > boxRight ? anchorX - boxRight : 0);
                    int dy = anchorY < boxTop ? boxTop - anchorY : (anchorY > boxBottom ? anchorY - boxBottom : 0);
                    if (dx > 96 || dy > 64) continue;
                    Rectangle area = Rectangle.FromLTRB(boxLeft, boxTop, boxRight + 1, boxBottom + 1);
                    area.Inflate(8, 8);
                    area.Intersect(new Rectangle(0, 0, source.Width, source.Height));
                    int mean, darkPercent;
                    grid.InteriorStats(area.Left, area.Top, area.Right - 1, area.Bottom - 1, out mean, out darkPercent);
                    // Ordinary inventory labels sit on icons/colored item slots. The
                    // hover name sits on a compact near-black rectangle attached to
                    // the cursor; requiring mostly near-black pixels filters those out.
                    if (mean > 48 || darkPercent < 55) continue;
                    double score;
                    ItemNameEntry entry = BestNameMatch(NormalizeName(line.Text), out score);
                    if (entry == null || score < 0.68) continue;
                    int distance = dx + dy;
                    if (best == null || score > bestScore + 0.01 || (Math.Abs(score - bestScore) <= 0.01 && distance < bestDistance))
                    {
                        best = new ItemTooltipMatch
                        {
                            RawText = line.Text,
                            RawOcrLine = line.Text,
                            ItemId = entry.Id,
                            ItemName = entry.Name,
                            Score = score,
                            BoxLeft = boxLeft,
                            BoxTop = boxTop,
                            BoxRight = boxRight,
                            BoxBottom = boxBottom,
                            DetectionKind = "hover-label"
                        };
                        bestScore = score;
                        bestDistance = distance;
                    }
                }
                if (best != null && bestScore >= 0.8) return best;
            }
            return best;
        }

        private static List<string> ReadTooltipTextLines(Bitmap source, TooltipRect box)
        {
            List<string> texts = new List<string>();
            try
            {
                int left = Math.Max(0, box.Left + 2);
                int top = Math.Max(0, box.Top + 2);
                int right = Math.Min(source.Width - 1, box.Right - 2);
                int bottom = Math.Min(source.Height - 1, box.Bottom - 2);
                if (right - left < 8 || bottom - top < 8) return texts;
                using (Bitmap crop = source.Clone(new Rectangle(left, top, right - left + 1, bottom - top + 1), PixelFormat.Format24bppRgb))
                using (MemoryStream ms = new MemoryStream())
                {
                    crop.Save(ms, ImageFormat.Png);
                    string error;
                    List<ScreenOcrLine> cropLines = ScreenOcr.ReadLines(ms.ToArray(), out error);
                    if (cropLines == null) return texts;
                    foreach (ScreenOcrLine cropLine in cropLines)
                    {
                        if (!CouldBeName(cropLine.Text)) continue;
                        texts.Add(cropLine.Text);
                    }
                }
            }
            catch { }
            return texts;
        }

        private struct TooltipRect { public int Left, Top, Right, Bottom; }

        private static bool IsLatinOnly(string text)
        {
            bool hasLetter = false;
            foreach (char c in text)
            {
                if (c > 0x7F) return false;
                if (char.IsLetterOrDigit(c)) hasLetter = true;
            }
            return hasLetter;
        }

        private static bool IsLikelyLatinItemPrefix(string text)
        {
            if (!IsLatinOnly(text)) return false;
            string normalized = NormalizeName(text);
            // Short labels such as "USEC" are UI text on the character screen, not
            // the Latin prefix of a bilingual item tooltip.
            if (normalized.Length < 5) return false;
            foreach (ItemNameEntry entry in Catalog)
            {
                if (entry.Normalized.StartsWith(normalized, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool LooksLikePrefixOf(string observed, string full)
        {
            if (string.IsNullOrEmpty(observed) || string.IsNullOrEmpty(full)) return false;
            if (observed.Length < 3 || observed.Length > full.Length) return false;
            int compareLength = Math.Min(full.Length, observed.Length);
            int allowed = Math.Max(1, Math.Min(3, observed.Length / 3));
            return Levenshtein(observed, full.Substring(0, compareLength), allowed) <= allowed;
        }

        private static bool FindTooltipBox(PixelGrid grid, ScreenOcrLine line, bool wide, out TooltipRect result)
        {
            result = new TooltipRect();
            int w = grid.Width, h = grid.Height;
            if (line.Left < 0 || line.Top < 0 || line.Right > w || line.Bottom > h || line.Width < 8 || line.Height < 8) return false;
            int textHeight = Math.Max(8, line.Height);
            int up = wide ? Math.Max(100, textHeight * 5 / 2 + 4) : Math.Max(30, textHeight * 5 / 2 + 4);
            int down = up;
            // Full-screen OCR may only keep the Latin prefix of a bilingual item
            // name, while the actual tooltip border can be far wider than that line.
            int maxPad = wide ? Math.Max(420, textHeight * 4) : Math.Max(80, textHeight * 4);
            int x0 = Math.Max(0, line.Left - maxPad - 12);
            int x1 = Math.Min(w - 1, line.Right + maxPad + 12);
            // OCR can merge a few characters from a neighboring cell into the line,
            // making line.Top sit above the actual tooltip border. The border can
            // therefore fall inside the OCR line's vertical range.
            for (int top = Math.Max(0, line.Top - up); top <= Math.Min(h - 2, line.Bottom - 4); top++)
            {
                // Keep the real top border run separate from adjacent inventory-cell borders.
                List<int[]> runs = BorderRuns(grid, top, x0, x1, 0, Math.Max(16, line.Width / 4));
                foreach (int[] run in runs)
                {
                    int left = run[0], right = run[1];
                    int runWidth = right - left + 1;
                    // A genuine item-name tooltip is at most a few hundred pixels
                    // wide. Larger dark panels (container windows, merchant columns)
                    // can contain the same text but are not hover tooltips.
                    if (runWidth > 520) continue;
                    int topOverlap = Math.Min(line.Right, right) - Math.Max(line.Left, left) + 1;
                    if (topOverlap <= 0 || topOverlap * 10 < Math.Min(line.Width, runWidth) * 6) continue;
                    int yStart = line.Bottom + Math.Max(2, textHeight / 5);
                    int yEnd = Math.Min(h - 1, Math.Max(top + line.Height + 8, line.Bottom + down));
                    for (int bottom = yStart; bottom <= yEnd; bottom++)
                    {
                        int borderCount = 0, total = runWidth;
                        for (int x = left; x <= right; x++) if (grid.IsBorder(x, bottom)) borderCount++;
                        if (borderCount < total * 70 / 100) continue;
                        double leftFraction, rightFraction;
                        int actualLeft = FindVerticalBorder(grid, left - 8, left + 18, top, bottom, out leftFraction);
                        int actualRight = FindVerticalBorder(grid, right - 18, right + 8, top, bottom, out rightFraction);
                        if (actualLeft < 0 || actualRight < 0) continue;
                        int boxWidth = actualRight - actualLeft + 1;
                        if (boxWidth > 520) continue;
                        int boxOverlap = Math.Min(line.Right, actualRight) - Math.Max(line.Left, actualLeft) + 1;
                        if (boxOverlap <= 0 || boxOverlap * 10 < Math.Min(line.Width, boxWidth) * 6) continue;
                        if ((bottom - top + 1) * 4 > boxWidth * 3) continue;
                        if (leftFraction < 0.62 || rightFraction < 0.62) continue;
                        int mean, darkPercent;
                        grid.InteriorStats(actualLeft + 3, top + 2, actualRight - 2, bottom - 1, out mean, out darkPercent);
                        if (mean > 58 || darkPercent < 48) continue;
                        result = new TooltipRect { Left = actualLeft, Top = top, Right = actualRight, Bottom = bottom };
                        return true;
                    }
                }
            }
            return false;
        }

        private static int FindVerticalBorder(PixelGrid grid, int fromX, int toX, int top, int bottom, out double bestFraction)
        {
            bestFraction = 0;
            int bestX = -1;
            fromX = Math.Max(0, fromX);
            toX = Math.Min(grid.Width - 1, toX);
            for (int x = fromX; x <= toX; x++)
            {
                double fraction = grid.VerticalBorderFraction(x, top, bottom);
                if (fraction > bestFraction) { bestFraction = fraction; bestX = x; }
            }
            return bestX;
        }

        private static List<int[]> BorderRuns(PixelGrid grid, int y, int x0, int x1, int maxGap, int minLength)
        {
            List<int[]> result = new List<int[]>();
            int start = -1, last = -10;
            for (int x = x0; x <= x1; x++)
            {
                if (grid.IsBorder(x, y))
                {
                    if (start < 0) start = x;
                    last = x;
                }
                else if (start >= 0 && x - last > maxGap)
                {
                    if (last - start + 1 >= minLength) result.Add(new int[] { start, last });
                    start = -1;
                }
            }
            if (start >= 0 && last - start + 1 >= minLength) result.Add(new int[] { start, last });
            return result;
        }

        private sealed class PixelGrid : IDisposable
        {
            public readonly int Width, Height;
            private readonly byte[] _lum;
            private readonly byte[] _chroma;

            public PixelGrid(Bitmap source)
            {
                Width = source.Width;
                Height = source.Height;
                _lum = new byte[Width * Height];
                _chroma = new byte[Width * Height];
                using (Bitmap copy = new Bitmap(Width, Height, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(copy)) g.DrawImageUnscaled(source, 0, 0);
                    BitmapData data = copy.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                    try
                    {
                        byte[] row = new byte[data.Stride];
                        for (int y = 0; y < Height; y++)
                        {
                            Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), row, 0, data.Stride);
                            for (int x = 0; x < Width; x++)
                            {
                                int i = y * Width + x, j = x * 3;
                                int b = row[j], g = row[j + 1], r = row[j + 2];
                                _lum[i] = (byte)((r + g + b) / 3);
                                _chroma[i] = (byte)(Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)));
                            }
                        }
                    }
                    finally { copy.UnlockBits(data); }
                }
            }

            public bool Black(int x,int y)
            {
                return x>=0 && y>=0 && x<Width && y<Height && _lum[y*Width+x]<=9;
            }
            public bool IsBorder(int x, int y)
            {
                if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
                int i = y * Width + x;
                return _lum[i] >= 52 && _lum[i] <= 158 && _chroma[i] <= 30;
            }

            public double VerticalBorderFraction(int x, int top, int bottom)
            {
                if (x < 0 || x >= Width) return 0;
                int count = 0, total = 0;
                for (int y = top + 1; y < bottom; y++) { total++; if (IsBorder(x, y)) count++; }
                return total == 0 ? 0 : (double)count / total;
            }

            public void InteriorStats(int x0, int y0, int x1, int y1, out int mean, out int darkPercent)
            {
                x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(Width - 1, x1); y1 = Math.Min(Height - 1, y1);
                long sum = 0; int dark = 0, total = 0;
                for (int y = y0; y <= y1; y += 2)
                {
                    for (int x = x0; x <= x1; x += 2)
                    {
                        int lum = _lum[y * Width + x];
                        sum += lum;
                        if (lum < 30) dark++;
                        total++;
                    }
                }
                mean = total == 0 ? 255 : (int)(sum / total);
                darkPercent = total == 0 ? 0 : dark * 100 / total;
            }

            public void Dispose() { }
        }
    }
}
