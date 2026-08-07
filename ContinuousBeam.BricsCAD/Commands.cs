using Bricscad.ApplicationServices;
using Bricscad.EditorInput;
using Bricscad.Runtime;
using Teigha.Runtime;
using ContinuousBeam.Core.Analysis;
using ContinuousBeam.Core.Model;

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

        [CommandMethod("CBEAMCALC")]
        public static void Calculate()
        {
            Document document = Application.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            var options = new PromptSelectionOptions
            {
                MessageForAdding = "\nSelect the Dummy beam, support, and load blocks: "
            };
            PromptSelectionResult selection = editor.GetSelection(options);
            if (selection.Status != PromptStatus.OK) return;

            try
            {
                BeamModel model;
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    model = new BeamBlockReader().Read(selection.Value.GetObjectIds(), transaction);
                    transaction.Commit();
                }

                BeamAnalysisResult result = new BeamSolver().Solve(model);
                editor.WriteMessage("\n--- Continuous Beam Results (linear elastic) ---");
                for (int node = 0; node < result.NodePositionsMm.Count; node++)
                {
                    if (System.Math.Abs(result.VerticalReactionsKn[node]) > 1e-7)
                        editor.WriteMessage($"\nR @ {result.NodePositionsMm[node]:0.###} mm = {result.VerticalReactionsKn[node]:0.###} kN (up)");
                    if (System.Math.Abs(result.ReactionMomentsKnMm[node]) > 1e-4)
                        editor.WriteMessage($"\nM @ {result.NodePositionsMm[node]:0.###} mm = {result.ReactionMomentsKnMm[node] / 1000.0:0.###} kN.m");
                }
                editor.WriteMessage($"\nSum of vertical reactions = {result.TotalVerticalReactionKn:0.###} kN.");
            }
            catch (System.Exception exception)
            {
                editor.WriteMessage("\nCBEAMCALC error: " + exception.Message);
            }
        }
    }
}
