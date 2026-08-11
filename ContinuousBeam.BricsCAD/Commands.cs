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
        private static CbPanelForm? panel;

        public void Initialize()
        {
            // Kept silent: a CAD plug-in should not interrupt drawing startup.
        }

        public void Terminate()
        {
            BeamBlockInserter.ReleaseReferenceDatabase();
        }

        [CommandMethod("CBPANEL")]
        public static void ShowPanel()
        {
            if (panel == null || panel.IsDisposed)
            {
                panel = new CbPanelForm();
                panel.Show();
            }
            else
            {
                panel.Activate();
            }
        }

        [CommandMethod("CBINSERTBEAM")]
        public static void InsertBeam()
        {
            Document document = Application.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            PromptPointResult pick = editor.GetPoint("\nInsertion point for beam Dummy block: ");
            if (pick.Status != PromptStatus.OK) return;

            try
            {
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    BeamBlockInserter.InsertBeam(document.Database, transaction, pick.Value, PendingBeamInsert.Name,
                        PendingBeamInsert.AreaCm2, PendingBeamInsert.ModulusNmm2, PendingBeamInsert.InertiaCm4,
                        PendingBeamInsert.SectionModulusCm3, PendingBeamInsert.LengthMm);
                    transaction.Commit();
                }
                editor.WriteMessage("\nBeam block inserted.");
            }
            catch (System.Exception exception)
            {
                editor.WriteMessage("\nCBINSERTBEAM error: " + exception.Message);
            }
        }

        [CommandMethod("CBINSERTSUPPORT")]
        public static void InsertSupport()
        {
            Document document = Application.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            PromptPointResult pick = editor.GetPoint("\nInsertion point for support block: ");
            if (pick.Status != PromptStatus.OK) return;

            try
            {
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    BeamBlockInserter.InsertSupport(document.Database, transaction, pick.Value, PendingSupportInsert.BlockName);
                    transaction.Commit();
                }
                editor.WriteMessage("\nSupport block inserted.");
            }
            catch (System.Exception exception)
            {
                editor.WriteMessage("\nCBINSERTSUPPORT error: " + exception.Message);
            }
        }

        [CommandMethod("CBINSERTLOAD")]
        public static void InsertLoad()
        {
            Document document = Application.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            PromptPointResult pick = editor.GetPoint("\nInsertion point for load block: ");
            if (pick.Status != PromptStatus.OK) return;

            try
            {
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    BeamBlockInserter.InsertLoad(document.Database, transaction, pick.Value,
                        PendingLoadInsert.Kind, PendingLoadInsert.Value, PendingLoadInsert.LengthMm);
                    transaction.Commit();
                }
                editor.WriteMessage("\nLoad block inserted.");
            }
            catch (System.Exception exception)
            {
                editor.WriteMessage("\nCBINSERTLOAD error: " + exception.Message);
            }
        }

        [CommandMethod("CBEAMABOUT")]
        public static void About()
        {
            Document document = Application.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            editor.WriteMessage("\nContinuous Beam Calculator v0.3: reactions, shear and moment diagrams loaded.");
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
                var reader = new BeamBlockReader();
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    model = reader.Read(selection.Value.GetObjectIds(), transaction);
                    transaction.Commit();
                }

                BeamAnalysisResult result = new BeamSolver().Solve(model);
                BeamDiagrams diagrams = new DiagramCalculator().Calculate(model, result);
                var renderer = new CadDiagramRenderer();
                renderer.Draw(document.Database, reader.BeamOrigin, reader.BeamHandle, model, result, diagrams);
                editor.WriteMessage("\n--- Continuous Beam Results (linear elastic) ---");
                editor.WriteMessage($"\nRead: {model.Supports.Count} supports, {model.PointLoads.Count} point loads, {model.DistributedLoads.Count} distributed loads.");
                editor.WriteMessage($"\nTotal applied vertical load = {TotalAppliedLoad(model):0.###} kN (down).");
                for (int node = 0; node < result.NodePositionsMm.Count; node++)
                {
                    if (System.Math.Abs(result.VerticalReactionsKn[node]) > 1e-7)
                        editor.WriteMessage($"\nR @ {result.NodePositionsMm[node]:0.###} mm = {result.VerticalReactionsKn[node]:0.###} kN (up)");
                    if (System.Math.Abs(result.ReactionMomentsKnMm[node]) > 1e-4)
                        editor.WriteMessage($"\nM @ {result.NodePositionsMm[node]:0.###} mm = {result.ReactionMomentsKnMm[node] / 1000.0:0.###} kN.m");
                }
                editor.WriteMessage($"\nSum of vertical reactions = {result.TotalVerticalReactionKn:0.###} kN.");
                editor.WriteMessage($"\nMaximum deflection = {MaximumDownwardDeflection(diagrams):0.###} mm (down).");
                if (renderer.ReplacedPreviousResult)
                    editor.WriteMessage("\nReplaced the previous result block for this beam; other beams in the drawing were left untouched.");
                editor.WriteMessage("\nReactions, deflection, shear and moment were drawn as their own blocks at the beam origin.");
            }
            catch (System.Exception exception)
            {
                editor.WriteMessage("\nCBEAMCALC error: " + exception.Message);
                return;
            }

            // Isolated from the drawing above: a popup failure (e.g. an unavailable STA
            // apartment or display session) must never be reported as a CBEAMCALC failure when
            // the beam itself was drawn successfully.
            try
            {
                ToastPopup.ShowFor("Results are drawn!");
            }
            catch (System.Exception exception)
            {
                editor.WriteMessage("\nResult popup did not show (" + exception.GetType().Name + ": " + exception.Message + ").");
            }
        }

        // Displacement is solved positive-upward, so the largest sag is the most negative ordinate.
        private static double MaximumDownwardDeflection(BeamDiagrams diagrams)
        {
            double minimum = 0.0;
            foreach (DiagramPoint point in diagrams.DeflectionMm)
                if (point.Value < minimum) minimum = point.Value;
            return -minimum;
        }

        private static double TotalAppliedLoad(BeamModel model)
        {
            double total = 0.0;
            foreach (var pointLoad in model.PointLoads) total += pointLoad.LoadKn;
            foreach (var distributedLoad in model.DistributedLoads)
                total += (distributedLoad.StartKnPerMm + distributedLoad.EndKnPerMm) *
                         (distributedLoad.EndMm - distributedLoad.StartMm) / 2.0;
            return total;
        }
    }
}
