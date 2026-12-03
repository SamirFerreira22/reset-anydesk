using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ResetAnyDesk
{
    internal static class ResetTheme
    {
        static readonly bool HighContrast = SystemInformation.HighContrast;
        internal static readonly Color Surface = HighContrast ? SystemColors.Window : Color.FromArgb(239, 241, 245);
        internal static readonly Color Ink = HighContrast ? SystemColors.WindowText : Color.FromArgb(28, 28, 32);
        internal static readonly Color SecondaryInk = HighContrast ? SystemColors.WindowText : Color.FromArgb(82, 82, 92);
        internal static readonly Color SecondarySurface = HighContrast ? SystemColors.Window : Color.FromArgb(229, 231, 237);
        internal static readonly Color Badge = HighContrast ? SystemColors.Window : Color.FromArgb(255, 239, 240);
        internal static readonly Color Accent = HighContrast ? SystemColors.Highlight : Color.FromArgb(0, 100, 211);

        internal static GraphicsPath Rounded(RectangleF bounds, float radius)
        {
            float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class ResetSurface : Panel
    {
        readonly float radius;
        readonly int logicalHeight;

        internal ResetSurface(Color color, float radius, int logicalHeight)
        {
            BackColor = color;
            this.radius = radius;
            this.logicalHeight = logicalHeight;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            e.Graphics.Clear(Parent == null ? ResetTheme.Surface : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (GraphicsPath path = ResetTheme.Rounded(bounds, radius * Height / logicalHeight))
            using (var brush = new SolidBrush(BackColor))
                e.Graphics.FillPath(brush, path);
        }
    }

    internal sealed class ResetButton : Button
    {
        readonly bool primary;

        internal ResetButton(bool primary)
        {
            this.primary = primary;
            ForeColor = primary ? Color.White : ResetTheme.Ink;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            MouseEnter += delegate { Invalidate(); };
            MouseLeave += delegate { Invalidate(); };
            MouseDown += delegate { Invalidate(); };
            MouseUp += delegate { Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var background = new SolidBrush(Parent == null ? ResetTheme.Surface : Parent.BackColor))
                e.Graphics.FillRectangle(background, ClientRectangle);
            if (Width < 5 || Height < 5) return;
            bool hovered = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
            bool pressed = hovered && Capture && (MouseButtons & MouseButtons.Left) != 0;
            Color color = primary
                ? (pressed ? Color.FromArgb(0, 70, 155) : hovered ? Color.FromArgb(0, 87, 190) : ResetTheme.Accent)
                : (pressed ? Color.FromArgb(210, 213, 223) : hovered ? Color.FromArgb(219, 222, 230) : ResetTheme.SecondarySurface);
            Color ink = ForeColor;
            if (SystemInformation.HighContrast)
            {
                color = primary ? SystemColors.Highlight : SystemColors.Control;
                ink = primary ? SystemColors.HighlightText : SystemColors.ControlText;
            }
            if (!Enabled) ink = SystemColors.GrayText;
            Rectangle bounds = Rectangle.Inflate(ClientRectangle, -2, -2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath shape = ResetTheme.Rounded(bounds, bounds.Height * 0.3f))
            using (var brush = new SolidBrush(color))
            {
                e.Graphics.FillPath(brush, shape);
                if (Focused && ShowFocusCues)
                {
                    using (var pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : primary ? ResetTheme.Ink : ResetTheme.Accent, 2))
                        e.Graphics.DrawPath(pen, shape);
                }
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, bounds, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class ResetProgress : Control
    {
        readonly Timer timer = new Timer { Interval = 20 };
        readonly Stopwatch clock = new Stopwatch();

        internal ResetProgress()
        {
            AccessibleName = "Limpeza em andamento";
            AccessibleRole = AccessibleRole.ProgressBar;
            DoubleBuffered = true;
            timer.Tick += delegate { Invalidate(); };
        }

        internal void Start()
        {
            clock.Restart();
            timer.Start();
        }

        internal void Stop()
        {
            timer.Stop();
            clock.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3) return;
            float length = Width * 0.32f;
            float offset = (float)((1 - Math.Cos(clock.Elapsed.TotalSeconds * 2 * Math.PI / 1.8)) / 2) * (Width - length);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath track = ResetTheme.Rounded(ClientRectangle, Height / 2f))
            using (GraphicsPath segment = ResetTheme.Rounded(new RectangleF(offset, 0, length, Height), Height / 2f))
            using (var background = new SolidBrush(ResetTheme.SecondarySurface))
            using (var accent = new SolidBrush(ResetTheme.Accent))
            {
                e.Graphics.FillPath(background, track);
                e.Graphics.FillPath(accent, segment);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
