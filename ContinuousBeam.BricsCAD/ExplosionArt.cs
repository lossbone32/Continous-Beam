using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>Pixel-bomb burst: a white flash, an expanding shockwave ring, and fire-coloured debris.</summary>
    internal static class ExplosionArt
    {
        public const int Width = 380;
        public const int Height = 320;

        private static readonly Color[] Palette =
        {
            Color.FromArgb(255, 255, 221, 87),
            Color.FromArgb(255, 255, 152, 51),
            Color.FromArgb(255, 231, 76, 60),
            Color.FromArgb(255, 120, 60, 40),
            Color.FromArgb(255, 130, 130, 130),
        };

        public static void Draw(Graphics g, Color background, double t, string message)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(background);

            var center = new PointF(Width / 2f, Height * 0.44f);
            DrawFlash(g, center, t);
            DrawShockwave(g, center, t);
            ParticleField.DrawBurst(g, count: 42, t: t, center: center,
                speedMin: 95, speedMax: 310, gravity: 380, startAt: 0.02, lifeSpan: 0.8,
                sizeMin: 5f, sizeMax: 13f, colourFor: i => Palette[i % Palette.Length]);

            DrawMessage(g, message);
        }

        private static void DrawFlash(Graphics g, PointF center, double t)
        {
            if (t >= 0.18) return;
            double life = t / 0.18;
            int alpha = (int)(230 * (1.0 - life));
            float radius = (float)(27 + life * 80);
            using var brush = new SolidBrush(Color.FromArgb(Math.Max(alpha, 0), 255, 244, 214));
            g.FillEllipse(brush, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        }

        private static void DrawShockwave(Graphics g, PointF center, double t)
        {
            if (t <= 0.0 || t >= 0.5) return;
            double life = t / 0.5;
            int alpha = (int)(180 * (1.0 - life));
            float radius = (float)(13 + life * 120);
            using var pen = new Pen(Color.FromArgb(Math.Max(alpha, 0), 255, 200, 120), 7f);
            g.DrawEllipse(pen, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        }

        private static void DrawMessage(Graphics g, string message)
        {
            using var font = new Font("Segoe UI", 13f, FontStyle.Bold);
            using var brush = new SolidBrush(Color.White);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(message, font, brush, new RectangleF(0, Height - 42, Width, 34), format);
        }
    }
}
