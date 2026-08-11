using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// A flat, fully rounded push button: solid moss-green fill for the primary action in a
    /// section, a quiet neutral fill otherwise, with a soft hover/press shade shift and no
    /// visible border.
    /// </summary>
    internal sealed class PillButton : Button
    {
        private bool hovering;
        private bool pressed;

        public bool Primary { get; set; } = true;

        public PillButton()
        {
            // Deliberately NOT Color.Transparent + SupportsTransparentBackColor: WinForms emulates
            // that by copying the parent's pixels once, which goes stale inside a nested
            // TableLayoutPanel cell and leaves ghosted/unfilled seams around the rounded corners.
            // OnPaint instead fills its own opaque backdrop every time, matching the card it
            // always sits on, so there is nothing for the OS to composite incorrectly.
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = PanelTheme.CardBackground;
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

            // Opaque backdrop first, covering every pixel including the very edge - see the
            // comment in the constructor for why this replaces a transparent BackColor.
            using (var backdrop = new SolidBrush(PanelTheme.CardBackground))
                g.FillRectangle(backdrop, ClientRectangle);

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = Primary
                ? (pressed ? PanelTheme.AccentPressed : hovering ? PanelTheme.AccentHover : PanelTheme.Accent)
                : (pressed ? PanelTheme.NeutralPressed : hovering ? PanelTheme.NeutralHover : PanelTheme.NeutralFill);
            Color text = Primary ? Color.White : PanelTheme.PrimaryText;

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
