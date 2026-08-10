using System;
using System.Drawing;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// Deterministic radial particle burst shared by <see cref="ConfettiArt"/> and
    /// <see cref="ExplosionArt"/>: each particle's angle, speed and size are pure functions of
    /// its index, not a stored random sequence, so repainting the same t twice (e.g. from an
    /// OS-triggered repaint) always draws the same frame.
    /// </summary>
    internal static class ParticleField
    {
        public static void DrawBurst(Graphics g, int count, double t, PointF center,
                                     double speedMin, double speedMax, double gravity,
                                     double startAt, double lifeSpan, float sizeMin, float sizeMax,
                                     Func<int, Color> colourFor)
        {
            for (int i = 0; i < count; i++)
            {
                // A small per-particle launch delay, independent of angle order: without it,
                // every particle shares the same age and therefore lands at a radius that is a
                // smooth function of its index, which traces a coherent spiral/ring instead of
                // scattering — the delay (plus a hashed, not sequential, speed draw below) is
                // what breaks that up into a chaotic-looking burst.
                double launchDelay = Hash01(i + 7919) * 0.12;
                double age = t - startAt - launchDelay;
                if (age <= 0.0) continue;
                double life = Math.Min(age / lifeSpan, 1.0);

                // Golden-angle spacing gives an even, non-repeating angular spread; speed and
                // size are drawn from a bit-mixing hash rather than a smooth function of i, so
                // neighbouring angles don't end up travelling near-identical distances.
                double angle = (i * 137.50776405) % 360.0 * Math.PI / 180.0;
                double speed = speedMin + (speedMax - speedMin) * Hash01(i);
                double vx = Math.Cos(angle) * speed;
                double vy = Math.Sin(angle) * speed;

                double x = center.X + vx * age;
                double y = center.Y + vy * age + 0.5 * gravity * age * age;

                int alpha = (int)(255 * (1.0 - life));
                if (alpha <= 0) continue;

                float size = sizeMin + (sizeMax - sizeMin) * (float)Hash01(i + 104729);
                Color colour = colourFor(i);
                using var brush = new SolidBrush(Color.FromArgb(alpha, colour));
                g.FillRectangle(brush, (float)(x - size / 2.0), (float)(y - size / 2.0), size, size);
            }
        }

        /// <summary>Deterministic 0..1 pseudo-random value from an index, via bit-mixing (not a
        /// smooth function of i, so consecutive indices don't produce visually correlated output).</summary>
        private static double Hash01(int i)
        {
            unchecked
            {
                uint x = (uint)i * 2654435761u;
                x ^= x >> 15;
                x *= 0x85ebca6bu;
                x ^= x >> 13;
                return (x & 0xFFFFFF) / (double)0x1000000;
            }
        }
    }
}
