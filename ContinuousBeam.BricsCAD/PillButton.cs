using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// A flat, fully rounded push button in the macOS System Settings style: solid accent-blue
    /// fill for the primary action in a section, a quiet grey fill otherwise, with a soft
    /// hover/press shade shift and no visible border.
    /// </summary>
    internal sealed class PillButton : Button
    {
        private static readonly Color AccentBlue = Color.FromArgb(0, 113, 227);
        private static readonly Color AccentBlueHover = Color.FromArgb(24, 130, 234);
        private static readonly Color AccentBluePressed = Color.FromArgb(0, 94, 189);
        private static readonly Color NeutralFill = Color.FromArgb(242, 242, 247);
        private static readonly Color NeutralHover = Color.FromArgb(230, 230, 235);
        private static readonly Color NeutralPressed = Color.FromArgb(214, 214, 220);
        private static readonly Color NeutralText = Color.FromArgb(28, 28, 30);

        private bool hovering;
        private bool pressed;

        public bool Primary { get; set; } = true;

        public PillButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Regular);
            Cursor = Cursors.Hand;
            Height = 34;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovering = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent) { pressed = true; Invalidate(); base.OnMouseDown(mevent); }
        protected override void OnMouseUp(MouseEventArgs mevent) { pressed = false; Invalidate(); base.OnMouseUp(mevent); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);

            Color fill = Primary
                ? (pressed ? AccentBluePressed : hovering ? AccentBlueHover : AccentBlue)
                : (pressed ? NeutralPressed : hovering ? NeutralHover : NeutralFill);
            Color text = Primary ? Color.White : NeutralText;

            using GraphicsPath path = RoundedPath(bounds, Height);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);

            TextRenderer.DrawText(g, Text, Font, bounds, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private static GraphicsPath RoundedPath(Rectangle bounds, int diameter)
        {
            int d = Math.Min(diameter, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            var arc = new Rectangle(bounds.Location, new Size(d, d));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - d;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - d;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
