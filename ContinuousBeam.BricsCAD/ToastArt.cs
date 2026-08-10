using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// Isometric pixel-art of a toaster popping a slice of toast with rising smoke, plus a
    /// caption. Pure GDI+, no CAD dependency, so it can be drawn into any <see cref="Graphics"/>
    /// — the live popup and an offline preview harness both call <see cref="Draw"/>.
    /// t runs from 0.0 (start) to 1.0 (end of the animation).
    /// </summary>
    internal static class ToastArt
    {
        public const int Width = 380;
        public const int Height = 320;

        private const double TileW = 22.0, TileH = 11.0, ZUnit = 22.0;
        private static readonly PointF Origin = new PointF(Width / 2f, Height * 0.66f);

        // Toast rises from tucked-in-the-slot to fully popped between t = 0 and t = 0.35.
        private const double ToastRiseEnd = 0.35;
        private const double ToastRestZ0 = 1.4;
        private const double ToastRiseHeight = 1.6;
        private const double ToastBoxHeight = 1.6;

        public static void Draw(Graphics g, Color background, double t, string message)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(background);
            DrawToaster(g);
            DrawToast(g, t);
            DrawSmoke(g, t);
            DrawMessage(g, message);
        }

        private static PointF Iso(double x, double y, double z)
        {
            double sx = (x - y) * TileW;
            double sy = (x + y) * TileH - z * ZUnit;
            return new PointF((float)(Origin.X + sx), (float)(Origin.Y + sy));
        }

        /// <summary>Fills the top, right and left visible faces of an axis-aligned iso box.</summary>
        private static void FillBox(Graphics g, double x0, double x1, double y0, double y1, double z0, double z1,
                                    Color top, Color right, Color left)
        {
            PointF t00 = Iso(x0, y0, z1), t10 = Iso(x1, y0, z1), t11 = Iso(x1, y1, z1), t01 = Iso(x0, y1, z1);
            using (var brush = new SolidBrush(top)) g.FillPolygon(brush, new[] { t00, t10, t11, t01 });

            PointF r3 = Iso(x1, y0, z0), r2 = Iso(x1, y1, z0);
            using (var brush = new SolidBrush(right)) g.FillPolygon(brush, new[] { t10, t11, r2, r3 });

            PointF l3 = Iso(x0, y1, z0);
            using (var brush = new SolidBrush(left)) g.FillPolygon(brush, new[] { t01, t11, r2, l3 });
        }

        private static void FillQuad(Graphics g, Color colour, PointF a, PointF b, PointF c, PointF d)
        {
            using var brush = new SolidBrush(colour);
            g.FillPolygon(brush, new[] { a, b, c, d });
        }

        private static void DrawToaster(Graphics g)
        {
            FillBox(g, 0, 6, 0, 3, 0, 3,
                top: Color.FromArgb(255, 196, 204, 214),
                right: Color.FromArgb(255, 150, 158, 170),
                left: Color.FromArgb(255, 112, 120, 132));

            Color slot = Color.FromArgb(255, 40, 40, 46);
            FillQuad(g, slot, Iso(1.0, 0.6, 3), Iso(2.4, 0.6, 3), Iso(2.4, 2.4, 3), Iso(1.0, 2.4, 3));
            FillQuad(g, slot, Iso(3.6, 0.6, 3), Iso(5.0, 0.6, 3), Iso(5.0, 2.4, 3), Iso(3.6, 2.4, 3));

            Color indicator = Color.FromArgb(255, 214, 140, 60);
            FillQuad(g, indicator, Iso(5.65, 0.3, 1.7), Iso(5.65, 0.9, 1.7), Iso(5.65, 0.9, 1.3), Iso(5.65, 0.3, 1.3));
        }

        private static void DrawToast(Graphics g, double t)
        {
            double rise = Clamp01(t / ToastRiseEnd);
            double z0 = ToastRestZ0 + rise * ToastRiseHeight;
            double z1 = z0 + ToastBoxHeight;

            FillBox(g, 1.2, 2.2, 0.9, 2.1, z0, z1,
                top: Color.FromArgb(255, 189, 134, 74),
                right: Color.FromArgb(255, 150, 104, 56),
                left: Color.FromArgb(255, 120, 82, 44));

            Color crumb = Color.FromArgb(255, 224, 176, 116);
            FillQuad(g, crumb, Iso(1.4, 1.1, z1), Iso(2.0, 1.1, z1), Iso(2.0, 1.9, z1), Iso(1.4, 1.9, z1));
        }

        private static void DrawSmoke(Graphics g, double t)
        {
            PointF anchor = Iso(1.7, 1.5, ToastRestZ0 + ToastRiseHeight + ToastBoxHeight);
            DrawPuff(g, t, anchor, spawnAt: 0.38, xOffset: -6);
            DrawPuff(g, t, anchor, spawnAt: 0.55, xOffset: 5);
            DrawPuff(g, t, anchor, spawnAt: 0.72, xOffset: -2);
        }

        private static void DrawPuff(Graphics g, double t, PointF anchor, double spawnAt, double xOffset)
        {
            double age = t - spawnAt;
            if (age <= 0.0 || age >= 0.5) return;

            double life = age / 0.5;
            int alpha = (int)(210 * (1.0 - life));
            double sway = Math.Sin(life * Math.PI * 2.0) * 5.5;
            float centreX = (float)(anchor.X + xOffset * 1.35 + sway);
            float centreY = (float)(anchor.Y - life * 80.0);
            float radius = (float)(8 + life * 11);

            using var brush = new SolidBrush(Color.FromArgb(Math.Max(alpha, 0), 214, 214, 218));
            g.FillEllipse(brush, centreX - radius, centreY - radius, radius * 2, radius * 2);
        }

        private static void DrawMessage(Graphics g, string message)
        {
            using var font = new Font("Segoe UI", 13f, FontStyle.Bold);
            using var brush = new SolidBrush(Color.White);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(message, font, brush, new RectangleF(0, Height - 42, Width, 34), format);
        }

        private static double Clamp01(double value) => value < 0.0 ? 0.0 : value > 1.0 ? 1.0 : value;
    }
}
