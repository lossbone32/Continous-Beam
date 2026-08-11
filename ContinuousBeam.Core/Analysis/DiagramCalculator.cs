using System;
using System.Collections.Generic;
using System.Linq;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.Core.Analysis
{
    public sealed class DiagramPoint
    {
        public DiagramPoint(double positionMm, double value)
        {
            PositionMm = positionMm;
            Value = value;
        }

        public double PositionMm { get; }
        public double Value { get; }
    }

    public sealed class BeamDiagrams
    {
        internal BeamDiagrams(IReadOnlyList<DiagramPoint> deflectionMm, IReadOnlyList<DiagramPoint> shearKn, IReadOnlyList<DiagramPoint> momentKnM)
        {
            DeflectionMm = deflectionMm;
            ShearKn = shearKn;
            MomentKnM = momentKnM;
        }

        public IReadOnlyList<DiagramPoint> DeflectionMm { get; }
        public IReadOnlyList<DiagramPoint> ShearKn { get; }
        public IReadOnlyList<DiagramPoint> MomentKnM { get; }
    }

    /// <summary>Builds diagram ordinates from the solved reactions and entered vertical loads.</summary>
    public sealed class DiagramCalculator
    {
        private const double Tolerance = 1e-6;
        private const double ValueTolerance = 1e-12;

        // The solver now meshes each span, so its nodes already give a fine sample spacing;
        // a few interior samples per element are enough to round off the curves.
        public BeamDiagrams Calculate(BeamModel model, BeamAnalysisResult result, int samplesPerInterval = 6)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (samplesPerInterval < 2) throw new ArgumentOutOfRangeException(nameof(samplesPerInterval));

            List<double> events = BuildEventPositions(model, result);
            var deflection = new List<DiagramPoint>();
            var shear = new List<DiagramPoint>();
            var moment = new List<DiagramPoint>();

            for (int eventIndex = 0; eventIndex < events.Count; eventIndex++)
            {
                double x = events[eventIndex];
                double shearBefore = ShearAt(model, result, x, includeConcentratedAtX: false);
                double shearAfter = ShearAt(model, result, x, includeConcentratedAtX: true);
                AddIfDifferent(shear, x, shearBefore);
                AddIfDifferent(shear, x, shearAfter);
                AddIfDifferent(deflection, x, DeflectionAt(result, x));
                AddIfDifferent(moment, x, MomentAt(model, result, x, includeConcentratedAtX: false) / 1000.0);
                AddIfDifferent(moment, x, MomentAt(model, result, x, includeConcentratedAtX: true) / 1000.0);

                if (eventIndex == events.Count - 1) continue;
                double next = events[eventIndex + 1];
                for (int sample = 1; sample < samplesPerInterval; sample++)
                {
                    double interiorX = x + (next - x) * sample / samplesPerInterval;
                    AddIfDifferent(shear, interiorX, ShearAt(model, result, interiorX, includeConcentratedAtX: true));
                    AddIfDifferent(deflection, interiorX, DeflectionAt(result, interiorX));
                    AddIfDifferent(moment, interiorX, MomentAt(model, result, interiorX, includeConcentratedAtX: true) / 1000.0);
                }
            }

            return new BeamDiagrams(deflection, shear, moment);
        }

        private static List<double> BuildEventPositions(BeamModel model, BeamAnalysisResult result)
        {
            var positions = new List<double> { 0.0, model.LengthMm };
            positions.AddRange(result.NodePositionsMm);
            positions.AddRange(model.PointLoads.Select(load => load.PositionMm));
            positions.AddRange(model.DistributedLoads.SelectMany(load => new[] { load.StartMm, load.EndMm }));
            return positions.OrderBy(position => position).Aggregate(new List<double>(), (unique, position) =>
            {
                if (unique.Count == 0 || Math.Abs(unique[unique.Count - 1] - position) > Tolerance) unique.Add(position);
                return unique;
            });
        }

        private static double ShearAt(BeamModel model, BeamAnalysisResult result, double x, bool includeConcentratedAtX)
        {
            double shear = 0.0;
            for (int node = 0; node < result.NodePositionsMm.Count; node++)
            {
                if (IsLeftOfOrAt(result.NodePositionsMm[node], x, includeConcentratedAtX))
                    shear += result.VerticalReactionsKn[node];
            }
            foreach (PointLoad pointLoad in model.PointLoads)
            {
                if (IsLeftOfOrAt(pointLoad.PositionMm, x, includeConcentratedAtX)) shear -= pointLoad.LoadKn;
            }
            foreach (LinearDistributedLoad distributedLoad in model.DistributedLoads)
                shear -= DistributedResultantTo(distributedLoad, x);
            return shear;
        }

        // includeConcentratedAtX mirrors ShearAt's own before/after split: a fixed support's
        // reaction couple is a concentrated moment, so the diagram jumps by its full value right
        // at the support, the same way shear jumps at a point load. Without this split, a cut
        // exactly at the support (lever == 0) picked up neither side's true value - it excluded
        // the couple entirely and read 0, so the diagram's largest sampled ordinate ended up
        // several elements away from the support, already decayed from the true peak.
        private static double MomentAt(BeamModel model, BeamAnalysisResult result, double x, bool includeConcentratedAtX)
        {
            double moment = 0.0;
            for (int node = 0; node < result.NodePositionsMm.Count; node++)
            {
                double lever = x - result.NodePositionsMm[node];
                if (lever > Tolerance)
                {
                    moment += result.VerticalReactionsKn[node] * lever;
                    // ReactionMomentsKnMm is counter-clockwise-positive; the sagging-positive
                    // moment-of-forces-to-the-left convention used above is clockwise-positive,
                    // so the couple's own sign is subtracted here.
                    moment -= result.ReactionMomentsKnMm[node];
                }
                else if (includeConcentratedAtX && Math.Abs(lever) <= Tolerance)
                {
                    // The reaction force itself contributes zero moment at its own location
                    // (lever = 0); only the couple is concentrated there.
                    moment -= result.ReactionMomentsKnMm[node];
                }
            }
            foreach (PointLoad pointLoad in model.PointLoads)
            {
                double lever = x - pointLoad.PositionMm;
                if (lever > Tolerance) moment -= pointLoad.LoadKn * lever;
            }
            foreach (LinearDistributedLoad distributedLoad in model.DistributedLoads)
                moment -= DistributedMomentTo(distributedLoad, x);
            return moment;
        }

        private static double DeflectionAt(BeamAnalysisResult result, double x)
        {
            IReadOnlyList<double> nodes = result.NodePositionsMm;
            if (x <= nodes[0] + Tolerance) return result.DisplacementMm[0];
            int element = 0;
            while (element < nodes.Count - 2 && x > nodes[element + 1] + Tolerance) element++;

            double start = nodes[element];
            double length = nodes[element + 1] - start;
            double r = (x - start) / length;
            double r2 = r * r;
            double r3 = r2 * r;
            double n1 = 1.0 - 3.0 * r2 + 2.0 * r3;
            double n2 = length * (r - 2.0 * r2 + r3);
            double n3 = 3.0 * r2 - 2.0 * r3;
            double n4 = length * (-r2 + r3);
            return n1 * result.DisplacementMm[element] + n2 * result.RotationsRad[element] +
                   n3 * result.DisplacementMm[element + 1] + n4 * result.RotationsRad[element + 1];
        }

        private static bool IsLeftOfOrAt(double itemPosition, double x, bool includeAt)
        {
            return itemPosition < x - Tolerance || (includeAt && Math.Abs(itemPosition - x) <= Tolerance);
        }

        private static double DistributedResultantTo(LinearDistributedLoad load, double x)
        {
            if (x <= load.StartMm + Tolerance) return 0.0;
            double length = Math.Min(x, load.EndMm) - load.StartMm;
            if (length <= 0.0) return 0.0;
            double slope = (load.EndKnPerMm - load.StartKnPerMm) / (load.EndMm - load.StartMm);
            return load.StartKnPerMm * length + slope * length * length / 2.0;
        }

        private static double DistributedMomentTo(LinearDistributedLoad load, double x)
        {
            if (x <= load.StartMm + Tolerance) return 0.0;
            double length = Math.Min(x, load.EndMm) - load.StartMm;
            if (length <= 0.0) return 0.0;
            double distanceToStart = x - load.StartMm;
            double slope = (load.EndKnPerMm - load.StartKnPerMm) / (load.EndMm - load.StartMm);
            return load.StartKnPerMm * (distanceToStart * length - length * length / 2.0) +
                   slope * (distanceToStart * length * length / 2.0 - length * length * length / 3.0);
        }

        /// <summary>
        /// Appends an ordinate unless it repeats the previous one. Event positions are visited by
        /// both the before/after shear pair and the interval sampler, and duplicate vertices
        /// produce zero-length segments that break the filled diagram boundaries.
        /// </summary>
        private static void AddIfDifferent(List<DiagramPoint> points, double x, double value)
        {
            if (points.Count > 0)
            {
                DiagramPoint last = points[points.Count - 1];
                if (Math.Abs(last.PositionMm - x) <= Tolerance && Math.Abs(last.Value - value) <= ValueTolerance) return;
            }
            points.Add(new DiagramPoint(x, value));
        }
    }
}
