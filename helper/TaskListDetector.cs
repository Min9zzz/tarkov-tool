using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace TarkovQuestOpsHelper
{
    public class TaskListRowResult
    {
        public string text { get; set; }
        public string status { get; set; }
        public int y { get; set; }
    }

    // Reads the left-hand task list on a trader task page. Orange rows are in-progress tasks,
    // blue rows are completed tasks; the selected row is pale (and its real status is shown
    // in the detail header instead). Windows OCR supplies the line text and its vertical
    // position, then the original row color is sampled at the right side of that same row.
    internal static class TaskListDetector
    {
        private class OcrLineInfo
        {
            public string Text;
            public string Language;
            public double MinX;
            public double MinY;
            public double MaxX;
            public double MaxY;
        }

        public static List<TaskListRowResult> Detect(byte[] png, out string error, bool preferEnglish = false)
        {
            error = null;
            List<TaskListRowResult> rows = new List<TaskListRowResult>();
            try
            {
                if (png == null || png.Length == 0)
                {
                    error = "截图为空";
                    return rows;
                }
                using (MemoryStream source = new MemoryStream(png))
                using (Bitmap full = new Bitmap(source))
                {
                    int wFull = full.Width;
                    int hFull = full.Height;
                    double ratio = (double)wFull / hFull;
                    if (wFull < 1800 || Math.Abs(ratio - (16.0 / 9.0)) > 0.03)
                    {
                        error = "任务列表识别需要 16:9 的全屏截图（当前 " + wFull + "x" + hFull + "）";
                        return rows;
                    }

                    int cropX = 0;
                    int cropY = (int)Math.Round(400.0 / 1440.0 * hFull);
                    int cropW = (int)Math.Round(760.0 / 2560.0 * wFull);
                    int cropH = (int)Math.Round(1000.0 / 1440.0 * hFull);
                    const double scale = 2.0;

                    using (Bitmap up = new Bitmap((int)Math.Round(cropW * scale), (int)Math.Round(cropH * scale)))
                    {
                        using (Graphics g = Graphics.FromImage(up))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(full, new Rectangle(0, 0, up.Width, up.Height), new Rectangle(cropX, cropY, cropW, cropH), GraphicsUnit.Pixel);
                        }
                        byte[] cropPng = EncodePng(up);
                        List<OcrLineInfo> lines = ReadOcrLines(cropPng, preferEnglish);
                        int sampleX = (int)Math.Round(600.0 / 2560.0 * wFull);
                        int rowCropX = 0;
                        int rowCropW = (int)Math.Round(760.0 / 2560.0 * wFull);
                        int rowCropH = (int)Math.Round(100.0 / 1440.0 * hFull);
                        foreach (OcrLineInfo line in lines)
                        {
                            if (string.IsNullOrWhiteSpace(line.Text)) continue;
                            if (CountScript(line.Text, preferEnglish) < 2) continue;
                            double centerYUp = (line.MinY + line.MaxY) / 2.0;
                            int fullY = (int)Math.Round(cropY + centerYUp / scale);
                            string status = ClassifyColor(full, sampleX, fullY);
                            // The selected row is pale because of the selection highlight; its
                            // true status is shown in the detail header, not as an orange/blue row.
                            if (status != "in_progress" && status != "completed") continue;

                            string refinedText = null;
                            int rowCropY = fullY - rowCropH / 2;
                            int maxY = Math.Min(full.Height, rowCropY + rowCropH) - rowCropY;
                            if (rowCropY >= 0 && maxY > 0 && rowCropW > 0)
                            {
                                using (Bitmap rowBmp = new Bitmap((int)Math.Round(rowCropW * 3.0), (int)Math.Round(maxY * 3.0)))
                                {
                                    using (Graphics rg = Graphics.FromImage(rowBmp))
                                    {
                                        rg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                        rg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                        rg.DrawImage(full, new Rectangle(0, 0, rowBmp.Width, rowBmp.Height),
                                            new Rectangle(rowCropX, rowCropY, rowCropW, maxY), GraphicsUnit.Pixel);
                                    }
                                    // For Chinese rows also run English OCR: Windows OCR can
                                    // read a numeric tail such as "-13" in English but miss it
                                    // (or misread it as "弓") in the Chinese pass.
                                    List<OcrLineInfo> rowLines = ReadOcrLines(EncodePng(rowBmp), preferEnglish, !preferEnglish);
                                    refinedText = ChooseRowText(rowLines, preferEnglish, rowBmp.Height / 2.0);
                                }
                            }
                            rows.Add(new TaskListRowResult { text = refinedText ?? line.Text, status = status, y = fullY });
                        }
                    }
                }
                rows.Sort(delegate(TaskListRowResult a, TaskListRowResult b) { return a.y.CompareTo(b.y); });
                return rows;
            }
            catch (Exception ex)
            {
                error = "任务列表识别失败：" + ex.Message;
                rows.Clear();
                return rows;
            }
        }

        private static byte[] EncodePng(Bitmap bmp)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private static int CountScript(string text, bool preferEnglish)
        {
            int count = 0;
            if (string.IsNullOrEmpty(text)) return 0;
            foreach (char c in text)
            {
                if (preferEnglish)
                {
                    if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) count++;
                }
                else if (c >= '\u4e00' && c <= '\u9fff') count++;
            }
            return count;
        }

        private static string ChooseRowText(List<OcrLineInfo> rowLines, bool preferEnglish, double center)
        {
            int bestCount = -1;
            double bestDistance = double.MaxValue;
            string bestText = null;
            string suffixHint = null;
            foreach (OcrLineInfo rl in rowLines)
            {
                if (string.IsNullOrWhiteSpace(rl.Text)) continue;
                if (!preferEnglish && rl.Language == "en")
                {
                    string hint = ExtractNumericSuffix(rl.Text);
                    if (hint != null) suffixHint = hint;
                    continue;
                }
                if (preferEnglish && rl.Language != "en") continue;
                int count = CountScript(rl.Text, preferEnglish);
                if (count < 2) continue;
                double lineCenter = (rl.MinY + rl.MaxY) / 2.0;
                double distance = Math.Abs(lineCenter - center);
                if (count > bestCount || (count == bestCount && distance < bestDistance))
                {
                    bestCount = count; bestDistance = distance; bestText = rl.Text;
                }
            }
            if (bestText == null || preferEnglish) return bestText;
            if (suffixHint != null)
            {
                string compact = Regex.Replace(bestText, @"\s+", "");
                if (!compact.Contains(suffixHint))
                {
                    string trimmed = compact.TrimEnd("0123456789-\u2013\u2014\u4e00\u5f13\u4e86\u53f7eEoO".ToCharArray());
                    if (trimmed.Length >= 2) bestText = trimmed + " - " + suffixHint;
                }
            }
            return bestText;
        }

        private static string ExtractNumericSuffix(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string s = Regex.Replace(text, @"\s+", "");
            while (s.Length > 0 && (s[0] == '-' || s[0] == '\u2013' || s[0] == '\u2014' || s[0] == '\u4e00')) s = s.Substring(1);
            if (s.Length < 1 || s.Length > 3) return null;
            foreach (char c in s) if (c < '0' || c > '9') return null;
            return s;
        }

        private static List<OcrLineInfo> ReadOcrLines(byte[] png, bool preferEnglish, bool includeBothLanguages = false)
        {
            List<OcrLineInfo> lines = new List<OcrLineInfo>();
            using (InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream())
            using (DataWriter writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(png);
                Wait(writer.StoreAsync());
                Wait(writer.FlushAsync());
                writer.DetachStream();
                stream.Seek(0);
                BitmapDecoder decoder = Wait(BitmapDecoder.CreateAsync(stream));
                SoftwareBitmap bitmap = Wait(decoder.GetSoftwareBitmapAsync());
                try
                {
                    foreach (Language language in OcrEngine.AvailableRecognizerLanguages)
                    {
                        string tag = language.LanguageTag ?? "";
                        bool isZh = tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                        bool isEn = tag.StartsWith("en", StringComparison.OrdinalIgnoreCase);
                        if (includeBothLanguages)
                        {
                            if (!isZh && !isEn) continue;
                        }
                        else if (preferEnglish)
                        {
                            if (!isEn) continue;
                        }
                        else
                        {
                            if (!isZh) continue;
                        }
                        OcrEngine engine = OcrEngine.TryCreateFromLanguage(language);
                        if (engine == null) continue;
                        OcrResult result = Wait(engine.RecognizeAsync(bitmap));
                        foreach (OcrLine line in result.Lines)
                        {
                            double minX = double.MaxValue, minY = double.MaxValue, maxX = 0, maxY = 0;
                            foreach (OcrWord word in line.Words)
                            {
                                Rect r = word.BoundingRect;
                                if (r.X < minX) minX = r.X;
                                if (r.Y < minY) minY = r.Y;
                                if (r.X + r.Width > maxX) maxX = r.X + r.Width;
                                if (r.Y + r.Height > maxY) maxY = r.Y + r.Height;
                            }
                            if (minX == double.MaxValue) continue;
                            lines.Add(new OcrLineInfo { Text = line.Text, Language = isZh ? "zh" : "en", MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY });
                        }
                    }
                }
                finally
                {
                    try { bitmap.Dispose(); } catch { }
                }
            }
            return lines;
        }

        private static string ClassifyColor(Bitmap bmp, int x, int y)
        {
            if (x < 0 || y < 0 || x >= bmp.Width || y >= bmp.Height) return "other";
            int r = 0, g = 0, b = 0, n = 0;
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    int px = x + dx, py = y + dy;
                    if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) continue;
                    Color c = bmp.GetPixel(px, py);
                    r += c.R; g += c.G; b += c.B; n++;
                }
            }
            if (n == 0) return "other";
            r /= n; g /= n; b /= n;
            int max = Math.Max(r, Math.Max(g, b));
            int min = Math.Min(r, Math.Min(g, b));
            if (max < 80)
            {
                if (r > 20 && r > b + 6 && r >= g) return "in_progress";
                if (b > 20 && b > r + 6 && b >= g) return "completed";
                return "other";
            }
            if (max > 100 && max - min < 30) return "selected";
            return "other";
        }

        private static T Wait<T>(IAsyncOperation<T> op)
        {
            using (ManualResetEventSlim done = new ManualResetEventSlim(false))
            {
                op.Completed = delegate(IAsyncOperation<T> info, AsyncStatus status) { done.Set(); };
                if (!done.Wait(15000)) throw new Exception("Windows OCR 超时");
                if (op.Status != AsyncStatus.Completed) throw new Exception("Windows OCR 未完成：" + op.Status);
                return op.GetResults();
            }
        }
    }
}
