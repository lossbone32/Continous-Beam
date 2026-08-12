using System;
using System.Drawing;
using Bricscad.Windows;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// Hosts CbPanelControl inside a Bricscad.Windows.PaletteSet so CBPANEL docks to the drawing
    /// window edges - left/right, like the native Properties palette - instead of floating as an
    /// independent top-level Form. The fixed Guid lets BricsCAD remember the palette's docked
    /// side/size across sessions, the same way it does for its own palettes.
    /// </summary>
    internal static class CbPanelHost
    {
        private const string LogoPath = @"C:\00 Work\04 Lisp\Continous Beam\Logo.png";
        private static readonly Guid PaletteSetId = new Guid("6E9B6B0E-6C7B-4C1E-9C7B-1B7E6B0A2F3D");
        private static PaletteSet? paletteSet;

        public static void Show()
        {
            if (paletteSet == null)
            {
                paletteSet = new PaletteSet("Continuous Beam", PaletteSetId)
                {
                    Style = PaletteSetStyles.ShowAutoHideButton | PaletteSetStyles.ShowCloseButton | PaletteSetStyles.Snappable,
                    MinimumSize = new Size(420, 480),
                    Size = new Size(440, 900),
                    DockEnabled = DockSides.Left | DockSides.Right,
                };
                try
                {
                    using var logo = new Bitmap(LogoPath);
                    paletteSet.Icon = Icon.FromHandle(logo.GetHicon());
                }
                catch
                {
                    // Logo is cosmetic only; a missing/unreadable file must not block the panel.
                }
                paletteSet.Add("Continuous Beam", new CbPanelControl());
                paletteSet.Dock = DockSides.Right;
            }
            paletteSet.Visible = true;
        }
    }
}
