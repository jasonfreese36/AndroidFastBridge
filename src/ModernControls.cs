using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AndroidFastBridge
{
    public static class UiTheme
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        private static float _scaleFactor = -1f;

        public static float ScaleFactor
        {
            get
            {
                if (_scaleFactor > 0f) return _scaleFactor;
                try
                {
                    uint dpi = GetDpiForSystem();
                    if (dpi >= 96 && dpi <= 480)
                    {
                        _scaleFactor = dpi / 96.0f;
                        return _scaleFactor;
                    }
                }
                catch { }
                try
                {
                    using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                    {
                        _scaleFactor = Math.Max(1.0f, g.DpiX / 96.0f);
                        return _scaleFactor;
                    }
                }
                catch
                {
                    _scaleFactor = 1.0f;
                    return _scaleFactor;
                }
            }
        }

        public static int S(int px)
        {
            return (int)Math.Round(px * ScaleFactor);
        }

        public static float SF(float px)
        {
            return px * ScaleFactor;
        }

        public static Size Sz(int w, int h)
        {
            return new Size(S(w), S(h));
        }

        public static Padding Pad(int l, int t, int r, int b)
        {
            return new Padding(S(l), S(t), S(r), S(b));
        }

        public static readonly Color BgWindow = Color.FromArgb(243, 245, 248);
        public static readonly Color BgCard = Color.White;
        public static readonly Color BorderLight = Color.FromArgb(225, 229, 235);
        public static readonly Color TextPrimary = Color.FromArgb(28, 32, 38);
        public static readonly Color TextSecondary = Color.FromArgb(96, 104, 116);
        public static readonly Color AccentBlue = Color.FromArgb(0, 103, 192);
        public static readonly Color AccentBlueHover = Color.FromArgb(0, 88, 168);
        public static readonly Color AccentGreen = Color.FromArgb(16, 124, 16);
        public static readonly Color AccentGreenBg = Color.FromArgb(223, 246, 221);
        public static readonly Color AccentAmber = Color.FromArgb(157, 93, 0);
        public static readonly Color AccentAmberBg = Color.FromArgb(255, 244, 206);
        public static readonly Color AccentRed = Color.FromArgb(196, 43, 28);
        public static readonly Color AccentRedBg = Color.FromArgb(253, 231, 233);

        public static readonly Font MainFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
        public static readonly Font BoldFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        public static readonly Font SpeedFont = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
        public static readonly Font TitleFont = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold);
        public static readonly Font SmallFont = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Regular);

        public static void StylePrimaryButton(Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = AccentBlue;
            btn.ForeColor = Color.White;
            btn.Font = BoldFont;
            btn.Cursor = Cursors.Hand;
        }

        public static void StyleSecondaryButton(Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(204, 210, 220);
            btn.FlatAppearance.BorderSize = 1;
            btn.BackColor = Color.White;
            btn.ForeColor = TextPrimary;
            btn.Font = MainFont;
            btn.Cursor = Cursors.Hand;
        }

        public static void StyleDangerButton(Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(230, 180, 175);
            btn.FlatAppearance.BorderSize = 1;
            btn.BackColor = Color.FromArgb(254, 246, 246);
            btn.ForeColor = AccentRed;
            btn.Font = MainFont;
            btn.Cursor = Cursors.Hand;
        }
    }

    public class DoubleBufferedListView : ListView
    {
        public DoubleBufferedListView()
        {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            this.UpdateStyles();
            this.FullRowSelect = true;
            this.GridLines = false;
            this.BorderStyle = BorderStyle.FixedSingle;
            this.View = View.Details;
            this.HideSelection = false;
        }
    }

    public class ModernProgressBar : Control
    {
        private int _maximum = 1000;
        private int _value = 0;
        private Color _barColor = UiTheme.AccentBlue;
        private string _overlayText = string.Empty;

        public ModernProgressBar()
        {
            this.SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Height = UiTheme.S(22);
            this.Font = UiTheme.SmallFont;
        }

        public int Maximum
        {
            get { return _maximum; }
            set { _maximum = Math.Max(1, value); if (_value > _maximum) _value = _maximum; Invalidate(); }
        }

        public int Value
        {
            get { return _value; }
            set { _value = Math.Max(0, Math.Min(_maximum, value)); Invalidate(); }
        }

        public Color BarColor
        {
            get { return _barColor; }
            set { _barColor = value; Invalidate(); }
        }

        public string OverlayText
        {
            get { return _overlayText; }
            set { _overlayText = value ?? string.Empty; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));

            using (SolidBrush bg = new SolidBrush(Color.FromArgb(232, 236, 242)))
            {
                g.FillRectangle(bg, rect);
            }

            if (_value > 0 && _maximum > 0)
            {
                int fillW = (int)Math.Round((double)_value / _maximum * rect.Width);
                if (fillW > 0)
                {
                    Rectangle fillRect = new Rectangle(0, 0, fillW, Height);
                    using (SolidBrush fb = new SolidBrush(_barColor))
                    {
                        g.FillRectangle(fb, fillRect);
                    }
                }
            }

            using (Pen border = new Pen(Color.FromArgb(208, 214, 224)))
            {
                g.DrawRectangle(border, rect);
            }

            string text = _overlayText;
            if (string.IsNullOrEmpty(text))
            {
                double pct = _maximum > 0 ? (_value * 100.0 / _maximum) : 0;
                text = string.Format("{0:F1}%", pct);
            }

            TextRenderer.DrawText(
                g,
                text,
                this.Font,
                ClientRectangle,
                Color.FromArgb(30, 34, 40),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    public class SpeedSparklineControl : Control
    {
        private readonly List<double> _samples = new List<double>();
        private const int MaxSamples = 60;

        public SpeedSparklineControl()
        {
            this.SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.BackColor = Color.FromArgb(248, 250, 252);
        }

        public void AddSample(double bytesPerSec)
        {
            _samples.Add(Math.Max(0, bytesPerSec));
            while (_samples.Count > MaxSamples)
            {
                _samples.RemoveAt(0);
            }
            Invalidate();
        }

        public void ClearSamples()
        {
            _samples.Clear();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));

            using (SolidBrush bg = new SolidBrush(Color.FromArgb(248, 250, 253)))
            {
                g.FillRectangle(bg, rect);
            }

            using (Pen gridPen = new Pen(Color.FromArgb(232, 236, 242)))
            {
                int midY = Height / 2;
                g.DrawLine(gridPen, 0, midY, Width, midY);
            }

            int padX = UiTheme.S(4);
            int padY = UiTheme.S(3);

            if (_samples.Count >= 2)
            {
                double maxVal = 1024.0 * 1024.0;
                for (int i = 0; i < _samples.Count; i++)
                {
                    if (_samples[i] > maxVal) maxVal = _samples[i];
                }
                maxVal *= 1.15;

                int n = _samples.Count;
                PointF[] pts = new PointF[n];
                float dx = (float)(Width - padX) / (MaxSamples - 1);
                float startX = Width - padX / 2f - (n - 1) * dx;
                float usableH = Math.Max(6, Height - padY * 2);

                for (int i = 0; i < n; i++)
                {
                    float x = startX + i * dx;
                    float ratio = (float)(_samples[i] / maxVal);
                    float y = (Height - padY) - ratio * usableH;
                    pts[i] = new PointF(x, y);
                }

                PointF[] poly = new PointF[n + 2];
                poly[0] = new PointF(pts[0].X, Height - padY);
                for (int i = 0; i < n; i++) poly[i + 1] = pts[i];
                poly[n + 1] = new PointF(pts[n - 1].X, Height - padY);

                using (SolidBrush fill = new SolidBrush(Color.FromArgb(42, 0, 103, 192)))
                {
                    g.FillPolygon(fill, poly);
                }
                using (Pen linePen = new Pen(UiTheme.AccentBlue, 1.8f))
                {
                    g.DrawLines(linePen, pts);
                }

                double peak = maxVal / 1.15;
                string label = "峰值 " + PathUtils.FormatSpeed(peak);
                TextRenderer.DrawText(
                    g,
                    label,
                    UiTheme.SmallFont,
                    new Rectangle(padX, UiTheme.S(2), Math.Max(20, Width - padX * 2), UiTheme.S(20)),
                    UiTheme.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.Top);
            }
            else
            {
                TextRenderer.DrawText(
                    g,
                    "实时速率曲线",
                    UiTheme.SmallFont,
                    ClientRectangle,
                    Color.FromArgb(150, 158, 170),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            using (Pen border = new Pen(UiTheme.BorderLight))
            {
                g.DrawRectangle(border, rect);
            }
        }
    }
}
