using System;
using ContinuousBeam.Core.Analysis;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.Verification
{
    internal static class Program
    {
        private const double Ei = 2.0e12;

        private static int Main()
        {
            try
            {
                SimplySupportedCentrePointLoad();
                SimplySupportedUniformLoad();
                SimplySupportedUniformLoadDiagram();
                SimplySupportedUniformLoadDeflection();
                FixedCantileverPointLoad();
                FixedCantileverUniformLoad();
                Console.WriteLine("All continuous-beam verification cases passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        private static void SimplySupportedCentrePointLoad()
        {
            var beam = NewBeam(6000.0);
            beam.Supports.Add(new Support(0.0, true, false));
            beam.Supports.Add(new Support(6000.0, true, false));
            beam.PointLoads.Add(new PointLoad(3000.0, 10.0));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            AssertNear(5.0, ReactionAt(result, 0.0), "centre point load: left reaction");
            AssertNear(5.0, ReactionAt(result, 6000.0), "centre point load: right reaction");
        }

        private static void SimplySupportedUniformLoad()
        {
            var beam = NewBeam(6000.0);
            beam.Supports.Add(new Support(0.0, true, false));
            beam.Supports.Add(new Support(6000.0, true, false));
            beam.DistributedLoads.Add(new LinearDistributedLoad(0.0, 6000.0, 0.01, 0.01));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            AssertNear(30.0, ReactionAt(result, 0.0), "uniform load: left reaction");
            AssertNear(30.0, ReactionAt(result, 6000.0), "uniform load: right reaction");
        }

        private static void FixedCantileverPointLoad()
        {
            var beam = NewBeam(6000.0);
            beam.Supports.Add(new Support(0.0, true, true));
            beam.PointLoads.Add(new PointLoad(6000.0, 10.0));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            AssertNear(10.0, ReactionAt(result, 0.0), "cantilever: vertical reaction");
            AssertNear(60.0, ReactionMomentAt(result, 0.0) / 1000.0, "cantilever: fixed-end moment");

            // Guards against DiagramCalculator silently dropping the fixed support's reaction
            // couple: the drawn moment diagram must actually hog (negative, sagging-positive
            // convention), not read like a simply-supported span. M(x) = -P*(L-x).
            BeamDiagrams diagrams = new DiagramCalculator().Calculate(beam, result);
            AssertNear(-30.0, MomentDiagramAt(diagrams, 3000.0), "cantilever: mid-span moment diagram");

            // Guards against the diagram's largest ordinate landing short of the true fixed-end
            // moment: a cut taken exactly at the support with no "after" sample reads 0 there
            // (the reaction couple is concentrated, so it needs the same before/after split as a
            // point load does in the shear diagram), leaving the drawn peak several elements
            // away from the support and already decayed from the true value.
            AssertNear(60.0, MaxAbsMoment(diagrams), "cantilever: moment diagram peaks at the fixed end");
        }

        // Guards the fixed-support classification bug: a fixed support misread as a pin (no
        // rotational restraint) turns a cantilever into a mechanism, and the solver returns a
        // blown-up, near-singular "solution" instead of erroring. This pins down the correct,
        // finite result for a UDL cantilever so that regression shows up as a failed assertion,
        // not an astronomical number nobody notices.
        private static void FixedCantileverUniformLoad()
        {
            var beam = NewBeam(1800.0);
            beam.Supports.Add(new Support(0.0, true, true));
            beam.DistributedLoads.Add(new LinearDistributedLoad(0.0, 1800.0, 0.01, 0.01));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            BeamDiagrams diagrams = new DiagramCalculator().Calculate(beam, result);

            AssertNear(18.0, ReactionAt(result, 0.0), "UDL cantilever: vertical reaction");
            AssertNear(16.2, ReactionMomentAt(result, 0.0) / 1000.0, "UDL cantilever: fixed-end moment");
            // M(x) = -w(L-x)^2 / 2
            AssertNear(-4.05, MomentDiagramAt(diagrams, 900.0), "UDL cantilever: mid-span moment diagram");
            AssertNear(16.2, MaxAbsMoment(diagrams), "UDL cantilever: moment diagram peaks at the fixed end");

            double tipDeflection = 0.0;
            foreach (DiagramPoint point in diagrams.DeflectionMm) tipDeflection = Math.Min(tipDeflection, point.Value);
            // wL^4 / 8EI
            double exact = -0.01 * Math.Pow(1800.0, 4.0) / (8.0 * Ei);
            AssertNear(exact, tipDeflection, "UDL cantilever: tip deflection", 1e-4);
        }

        private static void SimplySupportedUniformLoadDeflection()
        {
            var beam = NewBeam(6000.0);
            beam.Supports.Add(new Support(0.0, true, false));
            beam.Supports.Add(new Support(6000.0, true, false));
            beam.DistributedLoads.Add(new LinearDistributedLoad(0.0, 6000.0, 0.01, 0.01));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            BeamDiagrams diagrams = new DiagramCalculator().Calculate(beam, result);

            double sag = 0.0;
            foreach (DiagramPoint point in diagrams.DeflectionMm) sag = Math.Min(sag, point.Value);

            // 5wL^4 / 384EI. The drawn curve, not just the nodal values, must reach this.
            double exact = -5.0 * 0.01 * Math.Pow(6000.0, 4.0) / (384.0 * Ei);
            AssertNear(exact, sag, "uniform load: mid-span deflection", 1e-4);
        }

        /// <summary>Reactions are looked up by position: the solver meshes each span, so node indices shift.</summary>
        private static double ReactionAt(BeamAnalysisResult result, double positionMm)
            => result.VerticalReactionsKn[NodeIndex(result, positionMm)];

        private static double ReactionMomentAt(BeamAnalysisResult result, double positionMm)
            => result.ReactionMomentsKnMm[NodeIndex(result, positionMm)];

        private static int NodeIndex(BeamAnalysisResult result, double positionMm)
        {
            for (int index = 0; index < result.NodePositionsMm.Count; index++)
                if (Math.Abs(result.NodePositionsMm[index] - positionMm) < 1e-6) return index;
            throw new InvalidOperationException($"No analysis node at {positionMm} mm.");
        }

        private static double MomentDiagramAt(BeamDiagrams diagrams, double positionMm)
        {
            foreach (DiagramPoint point in diagrams.MomentKnM)
                if (Math.Abs(point.PositionMm - positionMm) < 1e-3) return point.Value;
            throw new InvalidOperationException($"No moment diagram sample at {positionMm} mm.");
        }

        private static double MaxAbsMoment(BeamDiagrams diagrams)
        {
            double max = 0.0;
            foreach (DiagramPoint point in diagrams.MomentKnM) max = Math.Max(max, Math.Abs(point.Value));
            return max;
        }

        private static void SimplySupportedUniformLoadDiagram()
        {
            var beam = NewBeam(6000.0);
            beam.Supports.Add(new Support(0.0, true, false));
            beam.Supports.Add(new Support(6000.0, true, false));
            beam.DistributedLoads.Add(new LinearDistributedLoad(0.0, 6000.0, 0.01, 0.01));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            BeamDiagrams diagrams = new DiagramCalculator().Calculate(beam, result);
            double maximumMoment = double.NegativeInfinity;
            foreach (DiagramPoint point in diagrams.MomentKnM) maximumMoment = Math.Max(maximumMoment, point.Value);
            AssertNear(45.0, maximumMoment, "uniform load diagram: maximum moment");
        }

        private static BeamModel NewBeam(double lengthMm) => new BeamModel { LengthMm = lengthMm, EiKnMm2 = Ei };

        private static void AssertNear(double expected, double actual, string description, double tolerance = 1e-6)
        {
            if (Math.Abs(expected - actual) > tolerance)
                throw new InvalidOperationException($"{description}: expected {expected}, got {actual}.");
        }
    }
}
