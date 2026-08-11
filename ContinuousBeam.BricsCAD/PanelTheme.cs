using System.Drawing;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// Shared dark palette for CBPANEL. Accent is the exact moss green CadDiagramRenderer fills a
    /// positive (sagging) ordinate with, so the panel and the diagrams it triggers read as one
    /// palette instead of two unrelated colour schemes.
    /// </summary>
    internal static class PanelTheme
    {
        public static readonly Color WindowBackground = Color.FromArgb(24, 24, 27);
        public static readonly Color CardBackground = Color.FromArgb(36, 36, 40);
        public static readonly Color CardBorder = Color.FromArgb(58, 58, 64);
        public static readonly Color PrimaryText = Color.FromArgb(235, 235, 240);
        public static readonly Color SecondaryText = Color.FromArgb(150, 150, 158);

        public static readonly Color FieldBackground = Color.FromArgb(28, 28, 32);
        public static readonly Color FieldBorder = Color.FromArgb(74, 74, 82);

        // Same RGB as CadDiagramRenderer.BelowColour (0x32,0x53,0x34) - the fill for a positive
        // ordinate in the drawn shear/moment/deflection bands.
        public static readonly Color Accent = Color.FromArgb(0x32, 0x53, 0x34);
        public static readonly Color AccentHover = Color.FromArgb(0x40, 0x69, 0x43);
        public static readonly Color AccentPressed = Color.FromArgb(0x27, 0x40, 0x29);

        public static readonly Color NeutralFill = Color.FromArgb(52, 52, 58);
        public static readonly Color NeutralHover = Color.FromArgb(64, 64, 70);
        public static readonly Color NeutralPressed = Color.FromArgb(44, 44, 50);
    }
}
