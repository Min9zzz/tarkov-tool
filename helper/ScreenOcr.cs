using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace TarkovQuestOpsHelper
{
    internal class ScreenOcrResult
    {
        public int? Level;
        public string Faction = "";
        public string RawText = "";
        public string Error = "";
        public bool Ok { get { return string.IsNullOrEmpty(Error); } }
    }

    internal class ScreenOcrLine
    {
        public string Text = "";
        public string Language = "";
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width { get { return Math.Max(0, Right - Left); } }
        public int Height { get { return Math.Max(0, Bottom - Top); } }
    }

    internal static class ScreenOcr
    {
        private class OcrPass
        {
            public string Tag = "";
            public string Text = "";
            public int? Level;
            public string Faction = "";
        }

        public static ScreenOcrResult Read(byte[] png)
        {
            return ReadCore(png, true);
        }

        public static List<ScreenOcrLine> ReadLines(byte[] png, out string error)
        {
            return new LineReader().ReadLines(png, out error);
        }

        // Reuse WinRT engines sequentially for a single screenshot only.
        internal sealed class LineReader
        {
            private readonly List<OcrEngine> engines = new List<OcrEngine>();
            public List<ScreenOcrLine> ReadLines(byte[] png, out string error)
            {
                List<ScreenOcrLine> lines = new List<ScreenOcrLine>();
                error = "";
                try
                {
                    if (png == null || png.Length == 0) { error = "截图为空"; return lines; }
                    if (engines.Count == 0)
                    {
                        List<Language> available = new List<Language>();
                        foreach (Language l in OcrEngine.AvailableRecognizerLanguages) available.Add(l);
                        foreach (Language lang in new Language[] { FindLanguage(available, "zh", "zh-Hans-CN"), FindLanguage(available, "en", "en-US") })
                        {
                            if (lang == null) continue;
                            OcrEngine e = OcrEngine.TryCreateFromLanguage(lang);
                            if (e != null) engines.Add(e);
                        }
                        if (engines.Count == 0) { error = "Windows 没有安装英文或简体中文 OCR 语言包"; return lines; }
                    }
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
                            foreach (OcrEngine engine in engines)
                            {
                                Language language = engine.RecognizerLanguage;
                                OcrResult ocr = Wait(engine.RecognizeAsync(bitmap));
                                foreach (OcrLine line in ocr.Lines)
                                {
                                    string text = (line.Text ?? "").Trim();
                                    if (text.Length == 0 || line.Words == null || line.Words.Count == 0) continue;
                                    double left = double.MaxValue, top = double.MaxValue, right = 0, bottom = 0;
                                    foreach (OcrWord word in line.Words)
                                    {
                                        Rect r = word.BoundingRect;
                                        if (r.Left < left) left = r.Left;
                                        if (r.Top < top) top = r.Top;
                                        if (r.Right > right) right = r.Right;
                                        if (r.Bottom > bottom) bottom = r.Bottom;
                                    }
                                    if (right <= left || bottom <= top) continue;
                                    lines.Add(new ScreenOcrLine
                                    {
                                        Text = text, Language = language.LanguageTag,
                                        Left = (int)Math.Floor(left), Top = (int)Math.Floor(top),
                                        Right = (int)Math.Ceiling(right), Bottom = (int)Math.Ceiling(bottom)
                                    });
                                }
                            }
                        }
                        finally { try { bitmap.Dispose(); } catch { } }
                    }
                }
                catch (Exception e) { error = "屏幕文字识别失败：" + e.Message; }
                return lines;
            }
        }

        private static ScreenOcrResult ReadCore(byte[] png, bool allowCropFallback)
        {
            ScreenOcrResult result = new ScreenOcrResult();
            try
            {
                if (png == null || png.Length == 0)
                {
                    result.Error = "截图为空";
                    return result;
                }
                List<Language> available = new List<Language>();
                foreach (Language l in OcrEngine.AvailableRecognizerLanguages) available.Add(l);
                Language zh = FindLanguage(available, "zh", "zh-Hans-CN");
                Language en = FindLanguage(available, "en", "en-US");
                if (zh == null && en == null)
                {
                    result.Error = "Windows 没有安装英文或简体中文 OCR 语言包";
                    return result;
                }

                List<OcrPass> passes = new List<OcrPass>();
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
                        if (zh != null) passes.Add(Recognize(bitmap, zh));
                        if (en != null) passes.Add(Recognize(bitmap, en));
                    }
                    finally
                    {
                        try { bitmap.Dispose(); } catch { }
                    }
                }

                StringBuilder raw = new StringBuilder();
                foreach (OcrPass pass in passes)
                {
                    if (!string.IsNullOrEmpty(pass.Text))
                    {
                        raw.Append("【").Append(pass.Tag).Append("】").AppendLine();
                        raw.AppendLine(pass.Text);
                    }
                }
                result.RawText = raw.ToString().Trim();
                OcrPass pz = null, pe = null;
                foreach (OcrPass pass in passes)
                {
                    if (pass.Tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) pz = pass;
                    else if (pass.Tag.StartsWith("en", StringComparison.OrdinalIgnoreCase)) pe = pass;
                }
                if (pz != null && pz.Level.HasValue) result.Level = pz.Level;
                else if (pe != null && pe.Level.HasValue) result.Level = pe.Level;
                if (pe != null && !string.IsNullOrEmpty(pe.Faction)) result.Faction = pe.Faction;
                else if (pz != null && !string.IsNullOrEmpty(pz.Faction)) result.Faction = pz.Faction;

                // Character overview (总览) shows the level as a large standalone number next to an
                // emblem, without a "Level"/"等级" label. Full-screen Windows OCR often misses that
                // stylized number. Crop the top-left badge, enlarge it, and recognize it separately.
                if (allowCropFallback && !result.Level.HasValue && !string.IsNullOrEmpty(result.Faction) && LooksLikeCharacterOverview(result.RawText))
                {
                    byte[] crop = CropLevelBadge(png);
                    if (crop != null)
                    {
                        ScreenOcrResult cropResult = ReadCore(crop, false);
                        if (cropResult.Ok)
                        {
                            int? croppedLevel = ExtractStandaloneLevel(cropResult.RawText);
                            if (croppedLevel.HasValue)
                            {
                                result.Level = croppedLevel;
                                result.RawText += Environment.NewLine + "【等级徽标裁切放大】" + Environment.NewLine + cropResult.RawText;
                            }
                        }
                    }
                }
                return result;
            }
            catch (Exception e)
            {
                result.Error = "屏幕文字识别失败：" + e.Message;
                return result;
            }
        }

        private static Language FindLanguage(List<Language> available, string prefix, string preferredTag)
        {
            foreach (Language l in available)
            {
                if (string.Equals(l.LanguageTag, preferredTag, StringComparison.OrdinalIgnoreCase)) return l;
            }
            foreach (Language l in available)
            {
                if (l.LanguageTag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return l;
            }
            return null;
        }

        private static OcrPass Recognize(SoftwareBitmap bitmap, Language language)
        {
            OcrPass pass = new OcrPass();
            pass.Tag = language.LanguageTag;
            OcrEngine engine = OcrEngine.TryCreateFromLanguage(language);
            if (engine == null) return pass;
            OcrResult ocr = Wait(engine.RecognizeAsync(bitmap));
            pass.Text = ocr.Text ?? "";
            pass.Level = ExtractLevel(pass.Text);
            pass.Faction = ExtractFaction(pass.Text);
            return pass;
        }

        private static T Wait<T>(IAsyncOperation<T> op)
        {
            using (ManualResetEventSlim done = new ManualResetEventSlim(false))
            {
                op.Completed = delegate(IAsyncOperation<T> info, AsyncStatus status) { done.Set(); };
                if (!done.Wait(15000)) throw new Exception("OCR 超时");
                if (op.Status != AsyncStatus.Completed) throw new Exception("Windows OCR 未完成：" + op.Status + " " + op.ErrorCode);
                return op.GetResults();
            }
        }

        private static int? ExtractLevel(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            Regex[] patterns = new Regex[]
            {
                new Regex(@"(?i)\b(?:player\s+)?(?:level|lvl|lv\.?)\s*[:\-]?\s*(\d{1,2})\b"),
                new Regex(@"角\s*色\s*等\s*[级級]\s*[：:\-]?\s*(\d{1,2})(?!\d)"),
                new Regex(@"等\s*[级級]\s*[：:\-]?\s*(\d{1,2})(?!\d)")
            };
            foreach (Regex re in patterns)
            {
                foreach (Match m in re.Matches(text))
                {
                    int v;
                    if (!int.TryParse(m.Groups[1].Value, out v)) continue;
                    if (v < 1 || v > 99) continue;
                    int start = Math.Max(0, m.Index - 36);
                    string pre = text.Substring(start, m.Index - start).ToLowerInvariant().Replace(" ", "");
                    if (pre.Contains("loyalty") || pre.Contains("忠诚") || pre.Contains("信任")) continue;
                    return v;
                }
            }
            return null;
        }

        private static string ExtractFaction(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int usec = Regex.Matches(text, @"(?i)\bUSEC\b").Count;
            int bear = Regex.Matches(text, @"(?i)\bBEAR\b").Count;
            if (usec > 0 && bear == 0) return "USEC";
            if (bear > 0 && usec == 0) return "BEAR";
            if (usec > bear) return "USEC";
            if (bear > usec) return "BEAR";
            if (usec > 0 && bear > 0)
            {
                // Both appear: choose the first faction token in the OCR reading order.
                Match first = Regex.Match(text, @"(?i)\b(USEC|BEAR)\b");
                if (first.Success) return first.Groups[1].Value.ToUpperInvariant();
            }
            return "";
        }

        private static bool LooksLikeCharacterOverview(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            string s = Regex.Replace(raw, @"\s+", "");
            if (s.Contains("总览") || s.Contains("战局数") || s.Contains("生存率") || s.Contains("存活率")) return true;
            if (s.IndexOf("OVERALL", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (s.IndexOf("PMC", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf("SCAV", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static byte[] CropLevelBadge(byte[] png)
        {
            try
            {
                using (MemoryStream input = new MemoryStream(png))
                using (Bitmap source = new Bitmap(input))
                {
                    int x = (int)Math.Round(source.Width * 0.044);
                    int y = (int)Math.Round(source.Height * 0.045);
                    int right = (int)Math.Round(source.Width * 0.113);
                    int bottom = (int)Math.Round(source.Height * 0.158);
                    if (x < 0) x = 0;
                    if (y < 0) y = 0;
                    if (right > source.Width) right = source.Width;
                    if (bottom > source.Height) bottom = source.Height;
                    int w = right - x, h = bottom - y;
                    if (w < 8 || h < 8) return null;
                    using (Bitmap crop = source.Clone(new Rectangle(x, y, w, h), source.PixelFormat))
                    using (Bitmap scaled = new Bitmap(w * 4, h * 4, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(scaled))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(crop, 0, 0, scaled.Width, scaled.Height);
                        }
                        using (MemoryStream output = new MemoryStream())
                        {
                            scaled.Save(output, ImageFormat.Png);
                            return output.ToArray();
                        }
                    }
                }
            }
            catch { return null; }
        }

        private static int? ExtractStandaloneLevel(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int? best = null;
            int bestLength = 0;
            foreach (Match m in Regex.Matches(text, @"(?<!\d)([1-9][0-9]?)(?!\d)"))
            {
                int v;
                if (!int.TryParse(m.Groups[1].Value, out v)) continue;
                if (v < 1 || v > 99) continue;
                int len = m.Groups[1].Value.Length;
                if (len > bestLength)
                {
                    best = v;
                    bestLength = len;
                }
            }
            return best;
        }
    }
}
