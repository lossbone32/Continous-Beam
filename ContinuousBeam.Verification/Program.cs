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
                FixedCantileverPointLoad();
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
            AssertNear(5.0, result.VerticalReactionsKn[0], "centre point load: left reaction");
            AssertNear(5.0, result.VerticalReactionsKn[2], "centre point load: right reaction");
        }

        private static void SimplySupportedUniformLoad()
        {
            var beam = NewBeam(6000.0);
            beam.Supports.Add(new Support(0.0, true, false));
            beam.Supports.Add(new Support(6000.0, true, false));
            beam.DistributedLoads.Add(new LinearDistributedLoad(0.0, 6000.0, 0.01, 0.01));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            AssertNear(30.0, result.VerticalReactionsKn[0], "uniform load: left reaction");
            AssertNear(30.0, result.VerticalReactionsKn[1], "uniform load: right reaction");
        }

        private static void FixedCantileverPointLoad()
        {
            var beam = NewBeam(6000.0);
            beam.Supports.Add(new Support(0.0, true, true));
            beam.PointLoads.Add(new PointLoad(6000.0, 10.0));
            BeamAnalysisResult result = new BeamSolver().Solve(beam);
            AssertNear(10.0, result.VerticalReactionsKn[0], "cantilever: vertical reaction");
            AssertNear(60.0, result.ReactionMomentsKnMm[0] / 1000.0, "cantilever: fixed-end moment");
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

        private static void AssertNear(double expected, double actual, string description)
        {
            if (Math.Abs(expected - actual) > 1e-6)
                throw new InvalidOperationException($"{description}: expected {expected}, got {actual}.");
        }
    }
}
