using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;

namespace TarkovQuestOpsHelper
{
    internal sealed class StashIcon
    {
        public string Id;
        public int CellsW, CellsH;
        public byte[] Pixels;
        public byte[] Alpha, Opacity;
        public bool Rotated;
        public double Reliability;
    }

    internal sealed class StashScoredIcon
    {
        public StashIcon Icon;
        public double Score;
        public double Quality;
        public double Correlation;
    }

    internal sealed class StashCandidate
    {
        public int Row, Col, W, H;
        public List<StashScoredIcon> Top = new List<StashScoredIcon>();
    }

    internal sealed class StashFoundItem
    {
        public string ItemId = "";
        public string ItemName = "";
        public int Col, Row, CellsW, CellsH;
        public RectangleF Bounds;
        public double Score;
        public double Quality;
        public double Correlation;
        public int Ambiguous;
        public float CellSize;
    }

    internal sealed class StashScanResult
    {
        public int ImageWidth, ImageHeight;
        public double CellSize, GridX, GridY;
        public int Cols, Rows;
        public List<StashFoundItem> Items = new List<StashFoundItem>();
        public string Error = "";
    }

    internal sealed class StashGridInfo
    {
        public double X, Y, CellSize;
        public int Cols, Rows;
    }

    // Reads a stash/inventory screenshot without touching game memory. Only item
    // art from the bundled tarkov.dev-derived catalog is used for recognition.
    internal static class StashScanner
    {
        private const int S = 16;
        private const double MaxQuality = 34;
        private static readonly object Sync = new object();
        private static volatile List<StashIcon> _icons;
        private static Dictionary<string, List<StashIcon>> _bySize;
        private static Dictionary<string, string> _names;
        private static HashSet<string> _configurable;
        internal static bool IsConfigurable(string id) { Load(); return _configurable.Contains(id); }

        private static void Load()
        {
            if (_icons != null) return;
            lock (Sync)
            {
                if (_icons != null) return;
                List<StashIcon> icons = new List<StashIcon>();
                HashSet<string> configurable = new HashSet<string>();
                Assembly asm = typeof(StashScanner).Assembly;
                using (Stream input = asm.GetManifestResourceStream("TarkovQuestOpsStashIcons.bin"))
                {
                    if (input == null) throw new InvalidOperationException("缺少仓库图标资源");
                    using (BinaryReader br = new BinaryReader(input, Encoding.ASCII))
                    {
                        string magic = Encoding.ASCII.GetString(br.ReadBytes(5));
                        if (magic != "TQSI1" && magic != "TQSI2" && magic != "TQSI3") throw new InvalidOperationException("仓库图标资源版本不匹配");
                        int count = br.ReadInt32();
                        for (int i = 0; i < count; i++)
                        {
                            int len = br.ReadUInt16();
                            string id = Encoding.ASCII.GetString(br.ReadBytes(len));
                            int w = br.ReadByte(), h = br.ReadByte();
                            if (magic != "TQSI1" && br.ReadByte() != 0) configurable.Add(id);
                            int width = w * S, height = h * S;
                            byte[] rgb = br.ReadBytes(width * height * 3);
                            if (rgb.Length != width * height * 3) throw new InvalidOperationException("仓库图标资源不完整");
                            StashIcon upright = MakeIcon(id, w, h, rgb, false);
                            if (magic == "TQSI3")
                            {
                                upright.Opacity = br.ReadBytes(width * height);
                                if (upright.Opacity.Length != width * height) throw new InvalidDataException("缺少图标透明度");
                            }
                            icons.Add(upright);
                            if (w != h)
                            {
                                StashIcon rotated = MakeIcon(id, w, h, Rotate90(rgb, width, height), true);
                                if (upright.Opacity != null)
                                {
                                    rotated.Opacity = new byte[width * height];
                                    for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                                        rotated.Opacity[x * height + height - 1 - y] = upright.Opacity[y * width + x];
                                }
                                icons.Add(rotated);
                            }
                        }
                    }
                }
                Dictionary<string, List<StashIcon>> groups = new Dictionary<string, List<StashIcon>>();
                foreach (StashIcon icon in icons)
                {
                    string key = icon.CellsW + "x" + icon.CellsH;
                    List<StashIcon> group;
                    if (!groups.TryGetValue(key, out group)) groups[key] = group = new List<StashIcon>();
                    group.Add(icon);
                }
                Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                using (Stream stream = asm.GetManifestResourceStream("TarkovQuestOpsItemNames.tsv"))
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        int tab = line.IndexOf('\t');
                        if (tab > 0) names[line.Substring(0, tab)] = line.Substring(tab + 1).Trim();
                    }
                }
                _configurable = configurable;
                _names = names;
                _bySize = groups;
                _icons = icons;
            }
        }

        private static StashIcon MakeIcon(string id, int w, int h, byte[] rgb, bool rotated)
        {
            StashIcon icon = new StashIcon();
            icon.Id = id; icon.CellsW = rotated ? h : w; icon.CellsH = rotated ? w : h;
            icon.Rotated = rotated; icon.Pixels = rgb; icon.Alpha = new byte[rgb.Length / 3];
            int strong = 0;
            for (int i = 0, j = 0; i < rgb.Length; i += 3, j++)
            {
                int mx = Math.Max(rgb[i], Math.Max(rgb[i + 1], rgb[i + 2]));
                icon.Alpha[j] = (byte)Math.Min(255, mx * 255 / 70);
                if (mx >= 36) strong++;
            }
            icon.Reliability = (double)strong / Math.Max(1, rgb.Length / 3);
            return icon;
        }

        private static byte[] Rotate90(byte[] rgb, int W, int H)
        {
            byte[] result = new byte[rgb.Length];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int src = (y * W + x) * 3;
                    int dst = (x * H + (H - 1 - y)) * 3;
                    result[dst] = rgb[src]; result[dst + 1] = rgb[src + 1]; result[dst + 2] = rgb[src + 2];
                }
            return result;
        }

        internal sealed class Frame
        {
            public int W, H, Stride;
            public int[] IR, IG, IB;
            public byte[] Luma;
            public byte[] Rgb;
            public int[] Sum(int x0, int y0, int x1, int y1)
            {
                // x1/y1 are exclusive.
                return new int[]
                {
                    IR[y1 * Stride + x1] - IR[y0 * Stride + x1] - IR[y1 * Stride + x0] + IR[y0 * Stride + x0],
                    IG[y1 * Stride + x1] - IG[y0 * Stride + x1] - IG[y1 * Stride + x0] + IG[y0 * Stride + x0],
                    IB[y1 * Stride + x1] - IB[y0 * Stride + x1] - IB[y1 * Stride + x0] + IB[y0 * Stride + x0]
                };
            }
        }

        internal static Frame ReadFrame(byte[] png)
        {
            using (MemoryStream ms = new MemoryStream(png))
            using (Bitmap source = new Bitmap(ms))
            {
                int W = source.Width, H = source.Height;
                if (W < 640 || H < 360) throw new InvalidOperationException("截图分辨率过小");
                Frame f = new Frame { W = W, H = H, Stride = W + 1 };
                f.Rgb = new byte[W * H * 3];
                using (Bitmap bmp = new Bitmap(W, H, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.DrawImageUnscaled(source, 0, 0);
                    }
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                    try
                    {
                        byte[] row = new byte[W * 3];
                        for (int y = 0; y < H; y++)
                        {
                            System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, row.Length);
                            int d = y * W * 3;
                            for (int x = 0; x < W; x++)
                            {
                                // Format24bppRgb is BGR in memory.
                                f.Rgb[d++] = row[x * 3 + 2];
                                f.Rgb[d++] = row[x * 3 + 1];
                                f.Rgb[d++] = row[x * 3];
                            }
                        }
                    }
                    finally { bmp.UnlockBits(bd); }
                }
                f.Luma = new byte[W * H];
                for (int i = 0, j = 0; i < f.Rgb.Length; i += 3, j++)
                    f.Luma[j] = (byte)((299 * f.Rgb[i] + 587 * f.Rgb[i + 1] + 114 * f.Rgb[i + 2]) / 1000);
                f.IR = new int[(W + 1) * (H + 1)]; f.IG = new int[f.IR.Length]; f.IB = new int[f.IR.Length];
                for (int y = 1; y <= H; y++)
                {
                    int rr = 0, gg = 0, bb = 0;
                    for (int x = 1; x <= W; x++)
                    {
                        int p = ((y - 1) * W + x - 1) * 3;
                        rr += f.Rgb[p]; gg += f.Rgb[p + 1]; bb += f.Rgb[p + 2];
                        f.IR[y * f.Stride + x] = f.IR[(y - 1) * f.Stride + x] + rr;
                        f.IG[y * f.Stride + x] = f.IG[(y - 1) * f.Stride + x] + gg;
                        f.IB[y * f.Stride + x] = f.IB[(y - 1) * f.Stride + x] + bb;
                    }
                }
                return f;
            }
        }

        private sealed class GridInfo { public double Cs, X0, Y0; public int Cols, Rows; }

        public static List<StashGridInfo> DetectGridInfos(byte[] png, out int imageWidth, out int imageHeight)
        {
            return DetectGridInfos(ReadFrame(png), out imageWidth, out imageHeight);
        }

        internal static List<StashGridInfo> DetectGridInfos(Frame f, out int imageWidth, out int imageHeight)
        {
            imageWidth = f.W; imageHeight = f.H;
            List<StashGridInfo> grids = new List<StashGridInfo>();
            double[][] regions = new double[][]
            {
                new double[] { 0.659, 0.0735, 0.989, 0.882 },
                new double[] { 0.255, 0.075, 0.735, 0.925 }
            };
            foreach (double[] q in regions)
            {
                int rx0 = (int)Math.Round(q[0] * f.W), ry0 = (int)Math.Round(q[1] * f.H);
                int rx1 = Math.Min(f.W - 1, (int)Math.Round(q[2] * f.W)), ry1 = Math.Min(f.H - 1, (int)Math.Round(q[3] * f.H));
                GridInfo g = DetectGrid(f, rx0, ry0, rx1, ry1);
                grids.Add(new StashGridInfo { X = g.X0, Y = g.Y0, CellSize = g.Cs, Cols = g.Cols, Rows = g.Rows });
            }
            return grids;
        }

        private static GridInfo DetectGrid(Frame f, int rx0, int ry0, int rx1, int ry1)
        {
            int W = f.W;
            double[] colP = new double[rx1 - rx0 + 1], rowP = new double[ry1 - ry0 + 1];
            for (int y = ry0; y < ry1; y += 2)
                for (int x = rx0; x < rx1; x++)
                    colP[x - rx0] += Math.Abs(f.Luma[y * W + x + 1] - f.Luma[y * W + x]);
            for (int x = rx0; x < rx1; x += 2)
                for (int y = ry0; y < ry1; y++)
                    rowP[y - ry0] += Math.Abs(f.Luma[(y + 1) * W + x] - f.Luma[y * W + x]);
            double cs0 = 63.0 * f.H / 1080.0;
            double bxS = -1, byS = -1;
            double bxCs = cs0, byCs = cs0, bxOff = 0, byOff = 0;
            for (double cs = cs0 * 0.94; cs <= cs0 * 1.06; cs += 0.1)
            {
                for (double off = 0; off < cs; off += 0.5)
                {
                    double sx = 0, sy = 0; int n = 0, m = 0;
                    for (int k = 0; off + k * cs < colP.Length - 1; k++) { sx += colP[(int)Math.Round(off + k * cs)]; n++; }
                    for (int k = 0; off + k * cs < rowP.Length - 1; k++) { sy += rowP[(int)Math.Round(off + k * cs)]; m++; }
                    if (n > 0) sx /= n;
                    if (m > 0) sy /= m;
                    if (sx > bxS) { bxS = sx; bxCs = cs; bxOff = off; }
                    if (sy > byS) { byS = sy; byCs = cs; byOff = off; }
                }
            }
            Func<double, double, double> wrap = (o, c) => o > c - 6 ? o - c : o;
            GridInfo grid = new GridInfo();
            grid.Cs = bxCs;
            grid.X0 = rx0 + wrap(bxOff, bxCs);
            grid.Y0 = ry0 + wrap(byOff, byCs);
            grid.Cols = Math.Max(1, (int)Math.Round((rx1 - rx0) / bxCs));
            grid.Rows = Math.Max(1, (int)Math.Floor((ry1 - grid.Y0) / byCs));
            return grid;
        }

        internal static bool CellIsEmpty(Frame f, double x0, double y0, double cs)
        {
            double sum = 0, sq = 0; int n = 0;
            for (double y = y0 + 4; y < y0 + cs - 4; y += 3)
                for (double x = x0 + 4; x < x0 + cs - 4; x += 3)
                {
                    double v = f.Luma[(int)Math.Round(y) * f.W + (int)Math.Round(x)];
                    sum += v; sq += v * v; n++;
                }
            if (n == 0) return true;
            double mean = sum / n;
            return (sq / n - mean * mean) < 60;
        }

        private static byte[] Resample(Frame f, double ax, double ay, double aw, double ah, int dw, int dh)
        {
            // Area-average through summed-area tables: equivalent to a high-quality
            // downscale, without allocating GDI+ bitmaps for every candidate.
            byte[] result = new byte[dw * dh * 3];
            double sx = aw / dw, sy = ah / dh;
            int d = 0;
            for (int y = 0; y < dh; y++)
            {
                int y0 = Math.Max(0, (int)Math.Floor(ay + y * sy));
                int y1 = Math.Min(f.H, Math.Max(y0 + 1, (int)Math.Ceiling(ay + (y + 1) * sy)));
                for (int x = 0; x < dw; x++)
                {
                    int x0 = Math.Max(0, (int)Math.Floor(ax + x * sx));
                    int x1 = Math.Min(f.W, Math.Max(x0 + 1, (int)Math.Ceiling(ax + (x + 1) * sx)));
                    int[] sums = f.Sum(x0, y0, x1, y1);
                    int area = Math.Max(1, (x1 - x0) * (y1 - y0));
                    result[d++] = (byte)((sums[0] + area / 2) / area);
                    result[d++] = (byte)((sums[1] + area / 2) / area);
                    result[d++] = (byte)((sums[2] + area / 2) / area);
                }
            }
            return result;
        }

        private static byte[] RingBackground(byte[] crop, int W, int H)
        {
            List<byte>[] values = { new List<byte>(), new List<byte>(), new List<byte>() };
            Action<int> add = p => { values[0].Add(crop[p]); values[1].Add(crop[p + 1]); values[2].Add(crop[p + 2]); };
            for (int x = 0; x < W; x++) { add(x * 3); add(((H - 1) * W + x) * 3); }
            for (int y = 1; y < H - 1; y++) { add((y * W) * 3); add((y * W + W - 1) * 3); }
            byte[] bg = new byte[3];
            for (int c = 0; c < 3; c++) { values[c].Sort(); bg[c] = values[c][values[c].Count / 2]; }
            return bg;
        }

        private static double Score(byte[] crop, StashIcon icon, int W, int H, byte[] bg, out double contrast, out double correlation, bool artwork = false)
        {
            const int T = 48;
            int sum = 0, n = 0, deviation = 0;
            double predEnergy = 0, actualEnergy = 0, dot = 0;
            artwork = artwork && icon.Opacity != null;
            int brightRows = (int)(S * 0.26);
            int bottomStart = (int)(H - S * 0.34), rightStart = (int)(W - S * 0.75);
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    if (artwork ? (y == 0 || y == H - 1 || x == 0 || x == W - 1) : y < brightRows) continue;
                    if (!artwork && y > bottomStart && x > rightStart) continue;
                    int p = (y * W + x) * 3;
                    // Catalog RGB is premultiplied on black. Add only the uncovered background.
                    int A = artwork ? 256 : icon.Alpha[y * W + x];
                    int B = artwork ? 255 - icon.Opacity[y * W + x] : 255 - A;
                    int e0 = (icon.Pixels[p] * A + bg[0] * B) >> 8;
                    int e1 = (icon.Pixels[p + 1] * A + bg[1] * B) >> 8;
                    int e2 = (icon.Pixels[p + 2] * A + bg[2] * B) >> 8;
                    deviation += Math.Abs(e0 - bg[0]) + Math.Abs(e1 - bg[1]) + Math.Abs(e2 - bg[2]);
                    double p0 = e0 - bg[0], p1 = e1 - bg[1], p2 = e2 - bg[2];
                    double a0 = crop[p] - bg[0], a1 = crop[p + 1] - bg[1], a2 = crop[p + 2] - bg[2];
                    predEnergy += p0 * p0 + p1 * p1 + p2 * p2;
                    actualEnergy += a0 * a0 + a1 * a1 + a2 * a2;
                    dot += p0 * a0 + p1 * a1 + p2 * a2;
                    int dlt = Math.Abs(crop[p] - e0) + Math.Abs(crop[p + 1] - e1) + Math.Abs(crop[p + 2] - e2);
                    sum += dlt < T ? dlt : T; n++;
                }
            }
            contrast = n > 0 ? (double)deviation / n : 0;
            correlation = predEnergy > 1 && actualEnergy > 1 ? dot / Math.Sqrt(predEnergy * actualEnergy) : 0;
            return n > 0 ? (double)sum / n : T;
        }

        // OCR-blind fallback: score only the catalog icons with one specific
        // footprint at one specific grid rectangle. This never replaces an OCR
        // result; StashLabelDetector calls it only for still-uncovered cells.
        internal static List<StashScoredIcon> RecognizeAt(byte[] png, double ax, double ay, double cs, int cellsW, int cellsH)
        {
            return RecognizeAt(ReadFrame(png), ax, ay, cs, cellsW, cellsH);
        }

        internal static double ConfirmIcon(Frame frame,string id,int x,int y,double cell,int w,int h)
        {
            Load();
            List<StashIcon> icons;
            if(!_bySize.TryGetValue(w+"x"+h,out icons))return 0;
            double best=0;
            foreach(var icon in icons)
            {
                if(icon.Id!=id || icon.Rotated)continue;
                for(int dy=-3;dy<=3;dy+=2)for(int dx=-3;dx<=3;dx+=2)
                {
                    int cw=w*S,ch=h*S;
                    var crop=Resample(frame,x+dx,y+dy,w*cell,h*cell,cw,ch);
                    var bg=RingBackground(crop,cw,ch);
                    double contrast,corr;
                    Score(crop,icon,cw,ch,bg,out contrast,out corr,true);
                    if(contrast>5) best=Math.Max(best,corr);
                }
            }
            return best;
        }
        internal static List<int[]> CatalogShapes()
        {
            Load();
            List<int[]> sizes = new List<int[]>();
            foreach (List<StashIcon> group in _bySize.Values)
                sizes.Add(new int[] { group[0].CellsW, group[0].CellsH });
            sizes.Sort(delegate(int[] a, int[] b) {
                int area = (b[0] * b[1]).CompareTo(a[0] * a[1]);
                return area != 0 ? area : b[0].CompareTo(a[0]);
            });
            return sizes;
        }

        internal static List<StashScoredIcon> RecognizeAt(Frame f, double ax, double ay, double cs, int cellsW, int cellsH, bool artwork = false)
        {
            Load();
            List<StashScoredIcon> result = new List<StashScoredIcon>();
            List<StashIcon> icons;
            if (!_bySize.TryGetValue(cellsW + "x" + cellsH, out icons)) return result;
            int cw = cellsW * S, ch = cellsH * S;
            byte[] crop = Resample(f, ax, ay, cellsW * cs, cellsH * cs, cw, ch);
            byte[] bg = RingBackground(crop, cw, ch);
            foreach (StashIcon icon in icons)
            {
                if (!artwork && icon.Reliability < 0.08) continue;
                double contrast, correlation;
                double sc = Score(crop, icon, cw, ch, bg, out contrast, out correlation, artwork);
                if (contrast < (artwork ? 4.0 : 10.0)) continue;
                double quality = sc + 30.0 * (1.0 - Math.Max(0, Math.Min(1, correlation)));
                result.Add(new StashScoredIcon { Icon = icon, Score = sc, Quality = quality, Correlation = correlation });
            }
            result.Sort((a, b) => a.Quality.CompareTo(b.Quality));
            return result;
        }

        public static StashScanResult Scan(byte[] png)
        {
            StashScanResult all = new StashScanResult();
            try
            {
                Load();
                Frame f = ReadFrame(png);
                all.ImageWidth = f.W; all.ImageHeight = f.H;
                // Right stash panel (calibrated like tarkov-wayfinder) plus the
                // inventory/container window that can open over the centre while
                // looting a case. Each area gets its own grid phase detection.
                List<StashScanResult> parts = new List<StashScanResult>();
                parts.Add(ScanRegion(f, (int)Math.Round(0.659 * f.W), (int)Math.Round(0.0735 * f.H), Math.Min(f.W - 1, (int)Math.Round(0.989 * f.W)), Math.Min(f.H - 1, (int)Math.Round(0.882 * f.H))));
                parts.Add(ScanRegion(f, (int)Math.Round(0.255 * f.W), (int)Math.Round(0.075 * f.H), Math.Min(f.W - 1, (int)Math.Round(0.735 * f.W)), Math.Min(f.H - 1, (int)Math.Round(0.925 * f.H))));
                List<StashFoundItem> accepted = new List<StashFoundItem>();
                foreach (StashScanResult part in parts)
                {
                    if (!string.IsNullOrEmpty(part.Error)) { all.Error = part.Error; continue; }
                    foreach (StashFoundItem item in part.Items)
                    {
                        bool duplicate = false;
                        foreach (StashFoundItem prior in accepted)
                        {
                            float ix = Math.Max(item.Bounds.Left, prior.Bounds.Left), iy = Math.Max(item.Bounds.Top, prior.Bounds.Top);
                            float ir = Math.Min(item.Bounds.Right, prior.Bounds.Right), ib = Math.Min(item.Bounds.Bottom, prior.Bounds.Bottom);
                            if (ir > ix && ib > iy)
                            {
                                float overlap = (ir - ix) * (ib - iy);
                                if (overlap > 0.25f * Math.Min(item.Bounds.Width * item.Bounds.Height, prior.Bounds.Width * prior.Bounds.Height)) { duplicate = true; break; }
                            }
                        }
                        if (duplicate) continue;
                        accepted.Add(item);
                    }
                    if (all.CellSize <= 0) { all.CellSize = part.CellSize; all.GridX = part.GridX; all.GridY = part.GridY; all.Cols = part.Cols; all.Rows = part.Rows; }
                }
                all.Items = accepted;
            }
            catch (Exception ex) { all.Error = ex.Message; }
            return all;
        }

        private static StashScanResult ScanRegion(Frame f, int rx0, int ry0, int rx1, int ry1)
        {
            StashScanResult result = new StashScanResult();
            try
            {
                result.ImageWidth = f.W; result.ImageHeight = f.H;
                GridInfo grid = DetectGrid(f, rx0, ry0, rx1, ry1);
                result.CellSize = grid.Cs; result.GridX = grid.X0; result.GridY = grid.Y0; result.Cols = grid.Cols; result.Rows = grid.Rows;
                List<StashCandidate> candidates = new List<StashCandidate>();
                for (int r = 0; r < grid.Rows; r++)
                {
                    for (int col = 0; col < grid.Cols; col++)
                    {
                        double ax = grid.X0 + col * grid.Cs, ay = grid.Y0 + r * grid.Cs;
                        if (ax < 0 || ay < 0 || ax + grid.Cs >= f.W || ay + grid.Cs >= f.H) continue;
                        bool emptyAnchor = CellIsEmpty(f, ax, ay, grid.Cs);
                        foreach (KeyValuePair<string, List<StashIcon>> pair in _bySize)
                        {
                            StashIcon first = pair.Value[0];
                            int w = first.CellsW, h = first.CellsH;
                            if (col + w > grid.Cols || r + h > grid.Rows) continue;
                            double aw = w * grid.Cs, ah = h * grid.Cs;
                            if (ax + aw >= f.W || ay + ah >= f.H) continue;
                            if (emptyAnchor && CellIsEmpty(f, ax + (w - 1) * grid.Cs, ay + (h - 1) * grid.Cs, grid.Cs)) continue;
                            int cw = w * S, ch = h * S;
                            byte[] crop = Resample(f, ax, ay, aw, ah, cw, ch);
                            byte[] bg = RingBackground(crop, cw, ch);
                            StashCandidate cand = new StashCandidate { Row = r, Col = col, W = w, H = h };
                            foreach (StashIcon icon in pair.Value)
                            {
                                // Very dark base art has too little visible signal
                                // and tends to match every dark stash slot.
                                if (icon.Opacity == null && icon.Reliability < 0.08) continue;
                                double contrast, correlation;
                                double sc = Score(crop, icon, cw, ch, bg, out contrast, out correlation, true);
                                // A nearly invisible/dark template can fit any flat
                                // cell background. Require actionable contrast.
                                if (contrast < 4.0) continue;
                                double quality = sc + 30.0 * (1.0 - Math.Max(0, Math.Min(1, correlation)));
                                if (cand.Top.Count < 5 || quality < cand.Top[cand.Top.Count - 1].Quality)
                                {
                                    cand.Top.Add(new StashScoredIcon { Icon = icon, Score = sc, Quality = quality, Correlation = correlation });
                                    cand.Top.Sort((a, b) => a.Quality.CompareTo(b.Quality));
                                    if (cand.Top.Count > 5) cand.Top.RemoveAt(5);
                                }
                            }
                            if (cand.Top.Count > 0) candidates.Add(cand);
                        }
                    }
                }
                // Favor the whole object over a similarly scored subrectangle.
                candidates.Sort((a, b) => (a.Top[0].Quality - Math.Min(5, a.W * a.H))
                    .CompareTo(b.Top[0].Quality - Math.Min(5, b.W * b.H)));
                bool[] taken = new bool[grid.Rows * grid.Cols];
                foreach (StashCandidate c in candidates)
                {
                    if (c.Top[0].Quality > MaxQuality) continue;
                    // Without text, shared artwork (e.g. resort keys) cannot
                    // identify a specific item. Never assign an arbitrary price.
                    if (c.Top[0].Correlation < 0.80 || (c.Top.Count > 1 &&
                        c.Top[1].Quality - c.Top[0].Quality < 1.0)) continue;
                    if (IsConfigurable(c.Top[0].Icon.Id) && (c.Top[0].Correlation < 0.90 ||
                        (c.Top.Count > 1 && c.Top[1].Quality - c.Top[0].Quality < 8))) continue;
                    bool clash = false;
                    for (int y = 0; y < c.H && !clash; y++) for (int x = 0; x < c.W; x++) if (taken[(c.Row + y) * grid.Cols + c.Col + x]) { clash = true; break; }
                    if (clash) continue;
                    for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++) taken[(c.Row + y) * grid.Cols + c.Col + x] = true;
                    StashScoredIcon best = c.Top[0];
                    StashFoundItem item = new StashFoundItem { ItemId = best.Icon.Id, ItemName = _names.ContainsKey(best.Icon.Id) ? _names[best.Icon.Id] : best.Icon.Id,
                        Col = c.Col, Row = c.Row, CellsW = c.W, CellsH = c.H, Score = best.Score, Quality = best.Quality, Correlation = best.Correlation,
                        CellSize = (float)grid.Cs,
                        Bounds = new RectangleF((float)(grid.X0 + c.Col * grid.Cs), (float)(grid.Y0 + c.Row * grid.Cs), (float)(c.W * grid.Cs), (float)(c.H * grid.Cs)) };
                    foreach (StashScoredIcon s in c.Top) if (s.Quality - best.Quality < 1.5) item.Ambiguous++;
                    result.Items.Add(item);
                }
            }
            catch (Exception ex) { result.Error = ex.Message; }
            return result;
        }
    }
}
