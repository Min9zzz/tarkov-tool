using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TarkovQuestOpsHelper
{
    internal class WikiPriceOverlayForm : Form
    {
        public event EventHandler RawEscPressed;
        private const int WM_INPUT = 0x00FF;
        private const uint RID_INPUT = 0x10000003;
        private const uint RIDEV_INPUTSINK = 0x00000100;
        private const int OverlayWidth = 136;
        private const int PadX = 8;
        private readonly Font _nameFont;
        private readonly Font _labelFont;
        private readonly Font[] _priceFonts;
        private Font _selectedPriceFont;
        private ItemPriceQuote _quote = new ItemPriceQuote { Loading = true };
        private int _nameHeight = 18;
        private int _rowHeight = 18;
        private int _errorHeight = 0;
        private const int SWP_NOACTIVATE = 0x0010;
        private const int SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public WikiPriceOverlayForm()
        {
            Text = "Tarkov Wiki 物品价格";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(17, 21, 23);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _nameFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold, GraphicsUnit.Point);
            _labelFont = new Font("Microsoft YaHei UI", 7.5f, FontStyle.Regular, GraphicsUnit.Point);
            _priceFonts = new Font[]
            {
                new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Point),
                new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point),
                new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point),
                new Font("Segoe UI", 7.5f, FontStyle.Bold, GraphicsUnit.Point)
            };
            _selectedPriceFont = _priceFonts[0];
            Width = OverlayWidth;
            Height = 48;
            ApplyBounds();
        }

        public void SetQuote(ItemPriceQuote quote)
        {
            if (IsDisposed) return;
            _quote = quote ?? new ItemPriceQuote { Loading = true };
            ApplyBounds();
            Invalidate();
        }

        private void ApplyBounds()
        {
            string name = DisplayName();
            int innerWidth = OverlayWidth - PadX * 2;
            Size measured = TextRenderer.MeasureText(name, _nameFont, new Size(innerWidth, 400), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            _nameHeight = Math.Max(_nameFont.Height + 2, measured.Height);
            _rowHeight = Math.Max(_labelFont.Height, _priceFonts[0].Height) + 2;
            ChoosePriceFont(innerWidth);
            _errorHeight = 0;
            if (!string.IsNullOrEmpty(_quote.Error))
            {
                Size errorSize = TextRenderer.MeasureText(_quote.Error, _labelFont, new Size(innerWidth, 300),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                _errorHeight = Math.Max(_labelFont.Height, errorSize.Height);
            }
            int height = 6 + _nameHeight + 3 + (_errorHeight > 0 ? _errorHeight : _rowHeight) + 6;

            int x, y;
            if (_quote.AnchorX != int.MinValue && _quote.AnchorY != int.MinValue)
            {
                Point anchor = new Point(_quote.AnchorX, _quote.AnchorY);
                Rectangle work = Screen.FromPoint(anchor).WorkingArea;
                int gap = 14;
                x = anchor.X + gap;
                y = anchor.Y + gap;
                if (x + OverlayWidth > work.Right) x = anchor.X - OverlayWidth - gap;
                if (y + height > work.Bottom) y = anchor.Y - height - gap;
                x = Math.Max(work.Left, Math.Min(x, Math.Max(work.Left, work.Right - OverlayWidth)));
                y = Math.Max(work.Top, Math.Min(y, Math.Max(work.Top, work.Bottom - height)));
            }
            else
            {
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                x = work.Left + Math.Max(8, (work.Width - OverlayWidth) / 2);
                y = work.Top + 48;
            }
            Bounds = new Rectangle(x, y, OverlayWidth, height);
        }

        private string DisplayName()
        {
            if (!string.IsNullOrEmpty(_quote.ItemName)) return _quote.ItemName;
            return "未识别到物品名称";
        }

        private string PriceText()
        {
            if (_quote.Loading || !string.IsNullOrEmpty(_quote.Error)) return "";
            if (_quote.Winner == "trader") return FormatPrice(_quote.TraderPrice);
            if (_quote.Winner == "flea") return FormatPrice(_quote.FleaPrice);
            return "";
        }

        private string SourceLabel(bool includeFallback)
        {
            if (_quote.Loading) return includeFallback ? "查询中…" : "";
            if (!string.IsNullOrEmpty(_quote.Error) || _quote.Winner == "none") return includeFallback ? "暂无价格" : "";
            if (_quote.Winner == "trader") return string.IsNullOrEmpty(_quote.TraderName) ? "商人" : _quote.TraderName;
            return "跳蚤市场";
        }

        private void ChoosePriceFont(int innerWidth)
        {
            _selectedPriceFont = _priceFonts[0];
            string price = PriceText();
            if (price.Length == 0) return;
            string label = SourceLabel(false);
            int labelWidth = Math.Min(innerWidth / 2, TextRenderer.MeasureText(label, _labelFont, new Size(innerWidth, 80), TextFormatFlags.NoPadding).Width + 4);
            int priceWidth = innerWidth - labelWidth - 2;
            foreach (Font font in _priceFonts)
            {
                Size measured = TextRenderer.MeasureText(price, font, new Size(innerWidth, 80), TextFormatFlags.NoPadding);
                if (measured.Width <= priceWidth) { _selectedPriceFont = font; return; }
            }
            _selectedPriceFont = _priceFonts[_priceFonts.Length - 1];
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // Tool window, no activation, and click-through. Do not set WS_EX_LAYERED here:
                // without SetLayeredWindowAttributes the owned form can become fully transparent.
                cp.ExStyle |= 0x00000080 | 0x08000000 | 0x00000020;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { SetWindowPos(Handle, HWND_TOPMOST, Left, Top, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW); } catch { }
        }

        public bool RegisterEscRawInput()
        {
            if (Handle == IntPtr.Zero) return false;
            RAWINPUTDEVICE[] devices = new RAWINPUTDEVICE[1];
            devices[0].usUsagePage = 0x01;
            devices[0].usUsage = 0x06;
            devices[0].dwFlags = RIDEV_INPUTSINK;
            devices[0].hwndTarget = Handle;
            return RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_INPUT)
            {
                try
                {
                    uint size = 0;
                    uint headerSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
                    uint first = GetRawInputData(m.LParam, RID_INPUT, IntPtr.Zero, ref size, headerSize);
                    if (first != uint.MaxValue && size >= (uint)Marshal.SizeOf(typeof(RAWINPUT)) && size <= 256)
                    {
                        IntPtr buffer = Marshal.AllocHGlobal((int)size);
                        try
                        {
                            if (GetRawInputData(m.LParam, RID_INPUT, buffer, ref size, headerSize) != uint.MaxValue)
                            {
                                RAWINPUT input = (RAWINPUT)Marshal.PtrToStructure(buffer, typeof(RAWINPUT));
                                if (input.header.dwType == 1 && input.keyboard.VKey == 0x1B
                                    && (input.keyboard.Message == 0x0100 || input.keyboard.Message == 0x0104))
                                {
                                    EventHandler handler = RawEscPressed;
                                    if (handler != null) handler(this, EventArgs.Empty);
                                }
                            }
                        }
                        finally { Marshal.FreeHGlobal(buffer); }
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWKEYBOARD
        {
            public ushort MakeCode;
            public ushort Flags;
            public ushort Reserved;
            public ushort VKey;
            public uint Message;
            public uint ExtraInformation;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUT
        {
            public RAWINPUTHEADER header;
            public RAWKEYBOARD keyboard;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.Clear(Color.FromArgb(15, 19, 21));
            using (Pen outline = new Pen(Color.FromArgb(93, 76, 46), 1)) g.DrawRectangle(outline, 0, 0, Width - 1, Height - 1);
            using (SolidBrush accent = new SolidBrush(Color.FromArgb(223, 164, 62))) g.FillRectangle(accent, 0, 0, 2, Height);

            int innerWidth = Width - PadX * 2;
            int y = 6;
            TextRenderer.DrawText(g, DisplayName(), _nameFont,
                new Rectangle(PadX, y, innerWidth, _nameHeight), Color.FromArgb(241, 235, 222),
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            y += _nameHeight + 3;

            if (!string.IsNullOrEmpty(_quote.Error))
            {
                TextRenderer.DrawText(g, _quote.Error, _labelFont,
                    new Rectangle(PadX, y, innerWidth, _errorHeight), Color.FromArgb(218, 166, 144),
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                return;
            }

            string label = SourceLabel(false);
            string price = PriceText();
            if (price.Length == 0)
            {
                TextRenderer.DrawText(g, SourceLabel(true), _labelFont,
                    new Rectangle(PadX, y, innerWidth, _rowHeight), Color.FromArgb(190, 190, 174),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                return;
            }
            int labelWidth = Math.Min(innerWidth / 2, TextRenderer.MeasureText(label, _labelFont, new Size(innerWidth, 80), TextFormatFlags.NoPadding).Width + 4);
            TextRenderer.DrawText(g, label, _labelFont,
                new Rectangle(PadX, y, labelWidth, _rowHeight), Color.FromArgb(190, 190, 174),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, price, _selectedPriceFont,
                new Rectangle(PadX + labelWidth + 2, y, innerWidth - labelWidth - 2, _rowHeight),
                _quote.Winner == "trader" ? Color.FromArgb(174, 208, 140) : Color.FromArgb(234, 188, 94),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        private static string FormatPrice(double price)
        {
            return ((long)Math.Round(price)).ToString("N0", CultureInfo.InvariantCulture) + " ₽";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _nameFont.Dispose(); } catch { }
                try { _labelFont.Dispose(); } catch { }
                if (_priceFonts != null) foreach (Font font in _priceFonts) { try { font.Dispose(); } catch { } }
            }
            base.Dispose(disposing);
        }
    }
}
