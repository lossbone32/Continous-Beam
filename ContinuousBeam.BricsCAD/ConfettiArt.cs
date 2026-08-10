using System.Drawing;
using System.Drawing.Drawing2D;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>Pixel confetti bursting from a point and falling under gravity, plus a caption.</summary>
    internal static class ConfettiArt
    {
        public const int Width = 380;
        public const int Height = 320;

        private static readonly Color[] Palette =
        {
            Color.FromArgb(255, 231, 76, 60),
            Color.FromArgb(255, 241, 196, 15),
            Color.FromArgb(255, 46, 204, 113),
            Color.FromArgb(255, 52, 152, 219),
            Color.FromArgb(255, 155, 89, 182),
            Color.FromArgb(255, 255, 255, 255),
        };

        public static void Draw(Graphics g, Color background, double t, string message)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(background);

            var center = new PointF(Width / 2f, Height * 0.4f);
            ParticleField.DrawBurst(g, count: 46, t: t, center: center,
                speedMin: 80, speedMax: 300, gravity: 350, startAt: 0.0, lifeSpan: 0.92,
                sizeMin: 5f, sizeMax: 12f, colourFor: i => Palette[i % Palette.Length]);

            DrawMessage(g, message);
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
