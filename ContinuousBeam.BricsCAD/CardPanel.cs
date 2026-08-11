using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>A white, rounded-corner card with a hairline border, used for each CBPANEL section.</summary>
    internal sealed class CardPanel : Panel
    {
        private static readonly Color BorderColour = Color.FromArgb(226, 226, 230);
        private const int CornerRadius = 14;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.White;
            Padding = new Padding(18, 14, 18, 16);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using GraphicsPath path = RoundedRect(bounds, CornerRadius);
            using var fill = new SolidBrush(Color.White);
            using var pen = new Pen(BorderColour);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
