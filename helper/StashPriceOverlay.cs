using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TarkovQuestOpsHelper
{
    internal sealed class StashPriceLabel
    {
        public string ItemId = "";
        public string ItemName = "";
        public string PriceText = "";
        public string Winner = "none";
        public string TraderName = "";
        public string SourceText
        {
            get
            {
                if (Winner == "flea") return "跳蚤";
                if (Winner != "trader") return "";
                string name = (TraderName ?? "").Trim();
                return name.Length == 0 || (name.Length == 24 && System.Text.RegularExpressions.Regex.IsMatch(name,"^[a-fA-F0-9]+$")) ? "商人" : name;
            }
        }
        public Rectangle ScreenBounds;
    }

    // A click-through topmost overlay. Each price is painted in a rectangle clipped
    // to the inventory item's own footprint, so it can never spill onto a neighbour.
    internal class StashPriceOverlayForm : Form
    {
        private readonly Color ChromaKey = Color.FromArgb(255, 0, 255);
        private List<StashPriceLabel> _labels = new List<StashPriceLabel>();
        private readonly List<Font> _fonts = new List<Font>();
        private readonly List<Font> _sources = new List<Font>();
        private const int SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public StashPriceOverlayForm()
        {
            Text = "塔科夫仓库价格";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = ChromaKey;
            TransparencyKey = ChromaKey;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            for(int size=15; size>=8; size--)
                _fonts.Add(new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel));
            for(int size=11; size>=8; size--)
                _sources.Add(new Font("Microsoft YaHei UI", size, FontStyle.Regular, GraphicsUnit.Pixel));
        }

        // Fit complete names and amounts inside the original bottom-right cell.
        private static void DrawRow(Graphics g, string value, List<Font> fonts, Brush ink, Rectangle row, bool right)
        {
            if (row.Width<1 || row.Height<1 || string.IsNullOrEmpty(value)) return;
            using (StringFormat fmt = new StringFormat(StringFormat.GenericTypographic))
            {
                fmt.FormatFlags |= StringFormatFlags.NoWrap;
                Font font = fonts[fonts.Count-1];
                SizeF size = SizeF.Empty;
                foreach (Font f in fonts)
                {
                    font = f;
                    size = g.MeasureString(value,f,PointF.Empty,fmt);
                    if (size.Width<=row.Width && size.Height<=row.Height+2) break;
                }
                float scale = Math.Min(1f,row.Width/Math.Max(1f,size.Width));
                float left = row.X + (row.Width-size.Width*scale)*(right?1f:0.5f);
                var state = g.Save();
                try
                {
                    g.TranslateTransform(left,row.Y+(row.Height-size.Height)*0.5f);
                    g.ScaleTransform(scale,1f);
                    g.DrawString(value,font,ink,PointF.Empty,fmt);
                }
                finally { g.Restore(state); }
            }
        }

        private Color _trader, _flea;
        public void SetColors(string trader, string flea)
        {
            _trader = VisibleColor(trader);
            _flea = VisibleColor(flea);
            Invalidate();
        }

        private Color VisibleColor(string hex)
        {
            Color color = ColorTranslator.FromHtml(hex);
            // Exact magenta is transparent in this window.
            return color.ToArgb() == ChromaKey.ToArgb() ? Color.FromArgb(255, 0, 254) : color;
        }

        private static double Linear(byte channel)
        {
            double x = channel / 255.0;
            return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }

        private static Color Ink(Color bg)
        {
            double l = 0.2126 * Linear(bg.R) + 0.7152 * Linear(bg.G) + 0.0722 * Linear(bg.B);
            return l > 0.179 ? Color.Black : Color.White;
        }

        public void SetLabels(List<StashPriceLabel> labels)
        {
            _labels = labels ?? new List<StashPriceLabel>();
            Invalidate();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // Tool window, no activation, click-through, no taskbar.
                cp.ExStyle |= 0x00000080 | 0x08000000 | 0x00000020;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { SetWindowPos(Handle, HWND_TOPMOST, Left, Top, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW); } catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(ChromaKey);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            foreach (StashPriceLabel label in _labels)
            {
                Rectangle bounds = label.ScreenBounds;
                bounds.Offset(-Left, -Top);
                if (bounds.Width < 16 || bounds.Height < 12) continue;
                // The clip is the item's own footprint only. Do not expand it.
                Rectangle clip = Rectangle.Inflate(bounds, -1, -1);
                if (clip.Width < 8 || clip.Height < 8) continue;
                System.Drawing.Drawing2D.GraphicsState state = g.Save();
                try
                {
                    g.SetClip(clip);
                    string source = label.SourceText;
                    int priceHeight = Math.Max(12, Math.Min(18, bounds.Height * 24 / 100));
                    int sourceHeight = source.Length==0 ? 0 : Math.Max(10, Math.Min(13, bounds.Height / 6));
                    int barHeight = Math.Min(clip.Height,priceHeight+sourceHeight+(sourceHeight>0?4:2));
                    int barWidth = bounds.Width-4;
                    Rectangle bar = new Rectangle(bounds.X + (bounds.Width - barWidth) / 2, bounds.Bottom - barHeight - 1, barWidth, barHeight);
                    if (!clip.Contains(bar)) bar = Rectangle.Intersect(bar, clip);
                    Color fill = label.Winner == "trader" ? _trader : label.Winner == "flea" ? _flea : Color.FromArgb(52, 56, 62);
                    using (SolidBrush back = new SolidBrush(fill)) g.FillRectangle(back, bar);
                    using (Pen border = new Pen(Color.FromArgb(32, 34, 38), 1)) g.DrawRectangle(border, bar.X, bar.Y, bar.Width - 1, bar.Height - 1);
                    using (SolidBrush ink = new SolidBrush(Ink(fill)))
                    {
                        int lower = Math.Min(sourceHeight,Math.Max(0,(bar.Height-2)/2));
                        DrawRow(g,label.PriceText,_fonts,ink,new Rectangle(bar.X+2,bar.Y+1,bar.Width-4,priceHeight),false);
                        if(lower>0) DrawRow(g,source,_sources,ink,new Rectangle(bar.X+2,bar.Bottom-lower-3,bar.Width-5,lower),true);
                    }
                }
                finally { g.Restore(state); }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { foreach (Font font in _fonts) font.Dispose(); _fonts.Clear(); foreach (Font font in _sources) font.Dispose(); _sources.Clear(); }
            base.Dispose(disposing);
        }
    }
}
