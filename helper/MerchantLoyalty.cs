using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace TarkovQuestOpsHelper
{
    public class TraderLoyaltyResult
    {
        public string id { get; set; }
        public string name { get; set; }
        public int level { get; set; }
    }

    // Reads the small loyalty badges on a full-screen merchant page (2560x1440 layout,
    // also tested at 1920x1080). The game draws LL4 as a crown, LL1-3 as Roman numerals.
    // Windows OCR cannot read these badges reliably, so the badge glyphs are classified
    // by connected-component count (I / II / III) and component width (crown vs I).
    internal static class MerchantLoyaltyDetector
    {
        private class Slot
        {
            public string Id;
            public string Name;
            public double X;
            public double Y;
        }

        // Badge top-left positions in the 2560x1440 merchant-page layout, in reading order.
        private static readonly Slot[] Slots = new Slot[]
        {
            new Slot { Id = "54cb50c76803fa8b248b4571", Name = "Prapor", X = 740, Y = 461 },
            new Slot { Id = "54cb57776803fa99248b456e", Name = "Therapist", X = 967, Y = 461 },
            new Slot { Id = "579dc571d53a0658a154fbec", Name = "Fence", X = 1193, Y = 461 },
            new Slot { Id = "58330581ace78e27b8b10cee", Name = "Skier", X = 1420, Y = 461 },
            new Slot { Id = "5935c25fb3acc3127c3d8cd9", Name = "Peacekeeper", X = 1647, Y = 461 },
            new Slot { Id = "5a7c2eca46aef81a7ca2145d", Name = "Mechanic", X = 853, Y = 747 },
            new Slot { Id = "5ac3b934156ae10c4430e83c", Name = "Ragman", X = 1080, Y = 747 },
            new Slot { Id = "5c0647fdd443bc2504c2d371", Name = "Jaeger", X = 1307, Y = 747 },
            new Slot { Id = "6617beeaa9cfa777ca915b7c", Name = "Ref", X = 1533, Y = 747 }
        };

        // Badge top-left positions on the trader strip at the top of a trader task page
        // (2560x1440). Same reading order as the merchant page.
        private static readonly Slot[] TaskSlots = new Slot[]
        {
            new Slot { Id = "54cb50c76803fa8b248b4571", Name = "Prapor", X = 20, Y = 80 },
            new Slot { Id = "54cb57776803fa99248b456e", Name = "Therapist", X = 187, Y = 80 },
            new Slot { Id = "579dc571d53a0658a154fbec", Name = "Fence", X = 354, Y = 80 },
            new Slot { Id = "58330581ace78e27b8b10cee", Name = "Skier", X = 520, Y = 80 },
            new Slot { Id = "5935c25fb3acc3127c3d8cd9", Name = "Peacekeeper", X = 687, Y = 80 },
            new Slot { Id = "5a7c2eca46aef81a7ca2145d", Name = "Mechanic", X = 854, Y = 80 },
            new Slot { Id = "5ac3b934156ae10c4430e83c", Name = "Ragman", X = 1020, Y = 80 },
            new Slot { Id = "5c0647fdd443bc2504c2d371", Name = "Jaeger", X = 1187, Y = 80 },
            new Slot { Id = "6617beeaa9cfa777ca915b7c", Name = "Ref", X = 1353, Y = 80 }
        };

        public static List<TraderLoyaltyResult> Detect(byte[] png, out string error)
        {
            return DetectWithLayout(png, Slots, 2.0, 2.0, 26.0, 22.0, out error);
        }

        public static List<TraderLoyaltyResult> DetectTaskStrip(byte[] png, out string error)
        {
            return DetectWithLayout(png, TaskSlots, 0.0, 2.0, 24.0, 20.0, out error);
        }

        private static List<TraderLoyaltyResult> DetectWithLayout(byte[] png, Slot[] slots, double offsetX, double offsetY, double cropWidth, double cropHeight, out string error)
        {
            error = null;
            List<TraderLoyaltyResult> results = new List<TraderLoyaltyResult>();
            try
            {
                if (png == null || png.Length == 0)
                {
                    error = "截图为空";
                    return results;
                }
                using (MemoryStream ms = new MemoryStream(png))
                using (Bitmap bmp = new Bitmap(ms))
                {
                    int wFull = bmp.Width;
                    int hFull = bmp.Height;
                    double ratio = (double)wFull / hFull;
                    if (wFull < 1800 || Math.Abs(ratio - (16.0 / 9.0)) > 0.03)
                    {
                        error = "商人等级识别需要 16:9 的全屏截图（商人页或任务页，当前 " + wFull + "x" + hFull + "）";
                        return results;
                    }
                    foreach (Slot slot in slots)
                    {
                        int x = (int)Math.Round((slot.X + offsetX) / 2560.0 * wFull);
                        int y = (int)Math.Round((slot.Y + offsetY) / 1440.0 * hFull);
                        int w = (int)Math.Round(cropWidth / 2560.0 * wFull);
                        int h = (int)Math.Round(cropHeight / 1440.0 * hFull);
                        int level;
                        if (!ReadOneBadge(bmp, x, y, w, h, out level))
                        {
                            error = "商人等级识别不完整（已识别 " + results.Count + "/9）";
                            results.Clear();
                            return results;
                        }
                        results.Add(new TraderLoyaltyResult { id = slot.Id, name = slot.Name, level = level });
                    }
                }
                return results;
            }
            catch (Exception ex)
            {
                error = "商人等级识别失败：" + ex.Message;
                results.Clear();
                return results;
            }
        }

        private static bool ReadOneBadge(Bitmap bmp, int x, int y, int w, int h, out int level)
        {
            level = 0;
            if (w < 8 || h < 6) return false;
            if (x < 0 || y < 0 || x + w > bmp.Width || y + h > bmp.Height) return false;

            bool[,] dark = new bool[h, w];
            int light = 0;
            for (int yy = 0; yy < h; yy++)
            {
                for (int xx = 0; xx < w; xx++)
                {
                    Color c = bmp.GetPixel(x + xx, y + yy);
                    int gray = (int)(0.299 * c.R + 0.587 * c.G + 0.114 * c.B);
                    if (gray > 150) light++;
                    if (gray < 120) dark[yy, xx] = true;
                }
            }
            if ((double)light / (w * h) < 0.55) return false;

            bool[,] seen = new bool[h, w];
            List<int> widths = new List<int>();
            Stack<int> stack = new Stack<int>();
            int minHeight = Math.Max(4, (int)Math.Round(h * 0.25));
            for (int yy = 0; yy < h; yy++)
            {
                for (int xx = 0; xx < w; xx++)
                {
                    if (!dark[yy, xx] || seen[yy, xx]) continue;
                    int count = 0, minX = xx, maxX = xx, minY = yy, maxY = yy;
                    stack.Clear();
                    stack.Push(yy * w + xx);
                    seen[yy, xx] = true;
                    while (stack.Count > 0)
                    {
                        int p = stack.Pop();
                        int py = p / w;
                        int px = p % w;
                        count++;
                        if (px < minX) minX = px;
                        if (px > maxX) maxX = px;
                        if (py < minY) minY = py;
                        if (py > maxY) maxY = py;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int ny = py + dy;
                                int nx = px + dx;
                                if (ny < 0 || ny >= h || nx < 0 || nx >= w) continue;
                                if (!dark[ny, nx] || seen[ny, nx]) continue;
                                seen[ny, nx] = true;
                                stack.Push(ny * w + nx);
                            }
                        }
                    }
                    if (count >= 3 && (maxY - minY + 1) >= minHeight)
                    {
                        widths.Add(maxX - minX + 1);
                    }
                }
            }

            if (widths.Count == 1)
            {
                // LL4 is a crown (wide), LL1 is one narrow vertical bar.
                double narrowThreshold = Math.Max(2.0, w * 0.4);
                level = widths[0] > narrowThreshold ? 4 : 1;
                return true;
            }
            if (widths.Count == 2) { level = 2; return true; }
            if (widths.Count == 3) { level = 3; return true; }
            return false;
        }
    }
}
