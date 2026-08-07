using Bricscad.ApplicationServices;
using Bricscad.EditorInput;
using Bricscad.Runtime;
using Teigha.Runtime;

[assembly: CommandClass(typeof(ContinuousBeam.BricsCAD.Commands))]
[assembly: ExtensionApplication(typeof(ContinuousBeam.BricsCAD.Commands))]

namespace ContinuousBeam.BricsCAD
{
    public sealed class Commands : IExtensionApplication
    {
        public void Initialize()
        {
            // Kept silent: a CAD plug-in should not interrupt drawing startup.
        }

        public void Terminate()
        {
        }

        [CommandMethod("CBEAMABOUT")]
        public static void About()
        {
            Document document = Application.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            editor.WriteMessage("\nContinuous Beam Calculator: development build loaded.");
            editor.WriteMessage("\nNext command under development: CBEAMCALC.");
        }
    }
}
