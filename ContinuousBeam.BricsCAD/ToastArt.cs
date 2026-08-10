using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// Blocky pixel-art of a toaster popping a slice of toast with rising smoke, plus a
    /// caption. Pure GDI+, no CAD dependency, so it can be drawn into any <see cref="Graphics"/>
    /// — the live popup and an offline preview harness both call <see cref="Draw"/>.
    /// t runs from 0.0 (start) to 1.0 (end of the two-second animation).
    /// </summary>
    internal static class ToastArt
    {
        public const int Width = 200;
        public const int Height = 170;
        private const int Px = 8;

        public static void Draw(Graphics g, Color background, double t, string message)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(background);
            DrawToaster(g);
            DrawToast(g, t);
            DrawSmoke(g, t);   // drawn last: rises past the toast, so it must paint over it
            DrawMessage(g, message);
        }

        private static void DrawToaster(Graphics g)
        {
            using var body = new SolidBrush(Color.FromArgb(255, 176, 184, 196));
            using var shade = new SolidBrush(Color.FromArgb(255, 132, 140, 152));
            using var slot = new SolidBrush(Color.FromArgb(255, 40, 40, 46));
            using var indicator = new SolidBrush(Color.FromArgb(255, 214, 140, 60));

            const int left = 4, top = 12, cols = 17, rows = 8;
            Block(g, body, left, top, cols, rows);
            Block(g, shade, left + cols - 2, top, 2, rows);              // right-side shading
            Block(g, slot, left + 2, top, 5, 2);                         // left slot
            Block(g, slot, left + 10, top, 5, 2);                        // right slot
            Block(g, indicator, left + cols - 5, top + rows - 3, 2, 2);  // power light

            // Fills the toast's slot so it reads as tucked inside the housing, not overlapping it.
            Block(g, body, left + 2, top, 5, 1);
        }

        private static void DrawToast(Graphics g, double t)
        {
            double rise = Clamp01(t / 0.35);
            // Fully retracted, the toast's top sits flush with the slot (row 12) so nothing
            // pokes out below the toaster's own housing (which ends at row 20).
            int liftPixels = (int)Math.Round(6 * (1.0 - rise));

            using var crust = new SolidBrush(Color.FromArgb(255, 189, 134, 74));
            using var crumb = new SolidBrush(Color.FromArgb(255, 224, 176, 116));

            const int left = 6;
            int top = 6 + liftPixels;
            Block(g, crust, left, top, 5, 6);
            Block(g, crumb, left + 1, top + 1, 3, 4);
        }

        private static void DrawSmoke(Graphics g, double t)
        {
            // Toast finishes rising at t = 0.35; puffs start just after, drifting from just
            // above the risen toast's top (row 6) further up and fading as they go.
            DrawPuff(g, t, spawnAt: 0.38, x: 7.9);
            DrawPuff(g, t, spawnAt: 0.55, x: 8.9);
            DrawPuff(g, t, spawnAt: 0.72, x: 8.3);
        }

        private static void DrawPuff(Graphics g, double t, double spawnAt, double x)
        {
            double age = t - spawnAt;
            if (age <= 0.0 || age >= 0.5) return;

            double life = age / 0.5;
            int alpha = (int)(210 * (1.0 - life));
            double sway = Math.Sin(life * Math.PI * 2.0) * 3.0;
            double centreX = x * Px + sway;
            double centreY = (5.0 - life * 8.0) * Px;
            float radius = (float)((3 + life * 4) * Px / 8.0);

            using var brush = new SolidBrush(Color.FromArgb(Math.Max(alpha, 0), 214, 214, 218));
            g.FillEllipse(brush, (float)(centreX - radius), (float)(centreY - radius), radius * 2, radius * 2);
        }

        private static void DrawMessage(Graphics g, string message)
        {
            using var font = new Font("Segoe UI", 9f, FontStyle.Bold);
            using var brush = new SolidBrush(Color.White);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(message, font, brush, new RectangleF(0, Height - 26, Width, 22), format);
        }

        private static void Block(Graphics g, Brush brush, int col, int row, int colSpan, int rowSpan)
            => g.FillRectangle(brush, col * Px, row * Px, Px * colSpan, Px * rowSpan);

        private static double Clamp01(double value) => value < 0.0 ? 0.0 : value > 1.0 ? 1.0 : value;
    }
}
