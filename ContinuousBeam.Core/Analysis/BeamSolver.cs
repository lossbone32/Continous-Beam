using System;
using System.Collections.Generic;
using System.Linq;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.Core.Analysis
{
    /// <summary>
    /// Linear, Euler-Bernoulli beam finite-element solver.
    /// Displacement is positive upward; input loads are positive downward.
    /// </summary>
    public sealed class BeamSolver
    {
        private const double PositionToleranceMm = 1e-6;
        private const double PivotTolerance = 1e-12;

        // Nodal displacements are exact for any mesh, but the cubic interpolation used to
        // draw the deflected shape between nodes omits the span-load particular solution.
        // Subdividing each interval keeps that interpolation error negligible: one element
        // per span under-predicts mid-span sag by about 20%.
        private const int ElementsPerInterval = 8;
        private const int MaximumElements = 240;

        public BeamAnalysisResult Solve(BeamModel beam)
        {
            if (beam == null) throw new ArgumentNullException(nameof(beam));
            beam.Validate();

            List<double> nodes = BuildNodes(beam);
            int degreesOfFreedom = nodes.Count * 2;
            double[,] stiffness = new double[degreesOfFreedom, degreesOfFreedom];
            double[] load = new double[degreesOfFreedom];

            for (int element = 0; element < nodes.Count - 1; element++)
            {
                double start = nodes[element];
                double end = nodes[element + 1];
                double length = end - start;
                double[,] localStiffness = LocalStiffness(beam.EiKnMm2, length);
                AddElementMatrix(stiffness, localStiffness, element);
                AddDistributedLoads(load, beam.DistributedLoads, start, end, element);
            }

            foreach (PointLoad pointLoad in beam.PointLoads)
            {
                int node = FindNode(nodes, pointLoad.PositionMm);
                load[node * 2] -= pointLoad.LoadKn;
            }

            bool[] restrained = new bool[degreesOfFreedom];
            foreach (Support support in beam.Supports)
            {
                int node = FindNode(nodes, support.PositionMm);
                restrained[node * 2] |= support.RestrainVertical;
                restrained[node * 2 + 1] |= support.RestrainRotation;
            }

            double[] displacement = SolveWithRestraints(stiffness, load, restrained);
            double[] reaction = Multiply(stiffness, displacement);
            for (int i = 0; i < reaction.Length; i++) reaction[i] -= load[i];

            double[] verticalDisplacement = new double[nodes.Count];
            double[] rotations = new double[nodes.Count];
            double[] verticalReaction = new double[nodes.Count];
            double[] reactionMoment = new double[nodes.Count];
            for (int node = 0; node < nodes.Count; node++)
            {
                verticalDisplacement[node] = displacement[node * 2];
                rotations[node] = displacement[node * 2 + 1];
                verticalReaction[node] = restrained[node * 2] ? reaction[node * 2] : 0.0;
                reactionMoment[node] = restrained[node * 2 + 1] ? reaction[node * 2 + 1] : 0.0;
            }

            return new BeamAnalysisResult(nodes, verticalDisplacement, rotations, verticalReaction, reactionMoment);
        }

        private static List<double> BuildNodes(BeamModel beam)
        {
            List<double> positions = new List<double> { 0.0, beam.LengthMm };
            positions.AddRange(beam.Supports.Select(s => s.PositionMm));
            positions.AddRange(beam.PointLoads.Select(p => p.PositionMm));
            positions.AddRange(beam.DistributedLoads.SelectMany(l => new[] { l.StartMm, l.EndMm }));

            foreach (double position in positions)
            {
                if (position < -PositionToleranceMm || position > beam.LengthMm + PositionToleranceMm)
                    throw new InvalidOperationException("A support or load lies outside the beam length.");
            }

            List<double> events = positions
                .OrderBy(position => position)
                .Aggregate(new List<double>(), (unique, position) =>
                {
                    double snapped = Math.Abs(position) <= PositionToleranceMm ? 0.0
                        : Math.Abs(position - beam.LengthMm) <= PositionToleranceMm ? beam.LengthMm
                        : position;
                    if (unique.Count == 0 || Math.Abs(unique[unique.Count - 1] - snapped) > PositionToleranceMm)
                        unique.Add(snapped);
                    return unique;
                });

            return Subdivide(events);
        }

        /// <summary>
        /// Inserts evenly spaced interior nodes between consecutive events. Event positions are
        /// preserved exactly, so supports and point loads still map onto a node.
        /// </summary>
        private static List<double> Subdivide(List<double> events)
        {
            int intervals = events.Count - 1;
            if (intervals < 1) return events;

            int perInterval = Math.Max(1, Math.Min(ElementsPerInterval, MaximumElements / intervals));
            if (perInterval == 1) return events;

            var nodes = new List<double>(intervals * perInterval + 1) { events[0] };
            for (int interval = 0; interval < intervals; interval++)
            {
                double start = events[interval];
                double step = (events[interval + 1] - start) / perInterval;
                for (int division = 1; division < perInterval; division++) nodes.Add(start + step * division);
                nodes.Add(events[interval + 1]);
            }
            return nodes;
        }

        private static int FindNode(IReadOnlyList<double> nodes, double positionMm)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (Math.Abs(nodes[i] - positionMm) <= PositionToleranceMm) return i;
            throw new InvalidOperationException("Could not map a support or load to an analysis node.");
        }

        private static double[,] LocalStiffness(double ei, double length)
        {
            if (length <= PositionToleranceMm) throw new InvalidOperationException("Beam has coincident analysis points.");
            double scale = ei / (length * length * length);
            double l2 = length * length;
            return new[,]
            {
                { 12 * scale,  6 * length * scale, -12 * scale,  6 * length * scale },
                {  6 * length * scale, 4 * l2 * scale,  -6 * length * scale, 2 * l2 * scale },
                { -12 * scale, -6 * length * scale,  12 * scale, -6 * length * scale },
                {  6 * length * scale, 2 * l2 * scale,  -6 * length * scale, 4 * l2 * scale }
            };
        }

        private static void AddElementMatrix(double[,] global, double[,] local, int element)
        {
            int[] map = { element * 2, element * 2 + 1, element * 2 + 2, element * 2 + 3 };
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    global[map[row], map[column]] += local[row, column];
        }

        private static void AddDistributedLoads(
            double[] globalLoad,
            IEnumerable<LinearDistributedLoad> loads,
            double elementStart,
            double elementEnd,
            int element)
        {
            double length = elementEnd - elementStart;
            foreach (LinearDistributedLoad distributedLoad in loads)
            {
                if (distributedLoad.EndMm <= distributedLoad.StartMm)
                    throw new InvalidOperationException("A distributed load must have a positive length.");

                // Nodes are placed at every load boundary, so a load either covers the whole element or not at all.
                if (distributedLoad.StartMm > elementStart + PositionToleranceMm ||
                    distributedLoad.EndMm < elementEnd - PositionToleranceMm)
                    continue;

                double qStart = Interpolate(distributedLoad, elementStart);
                double qEnd = Interpolate(distributedLoad, elementEnd);
                // Equivalent nodal loads for linearly varying q. Negative because q is entered downward.
                globalLoad[element * 2] -= length * (7.0 * qStart + 3.0 * qEnd) / 20.0;
                globalLoad[element * 2 + 1] -= length * length * (3.0 * qStart + 2.0 * qEnd) / 60.0;
                globalLoad[element * 2 + 2] -= length * (3.0 * qStart + 7.0 * qEnd) / 20.0;
                globalLoad[element * 2 + 3] += length * length * (2.0 * qStart + 3.0 * qEnd) / 60.0;
            }
        }

        private static double Interpolate(LinearDistributedLoad load, double position)
        {
            double ratio = (position - load.StartMm) / (load.EndMm - load.StartMm);
            return load.StartKnPerMm + ratio * (load.EndKnPerMm - load.StartKnPerMm);
        }

        private static double[] SolveWithRestraints(double[,] stiffness, double[] load, bool[] restrained)
        {
            List<int> free = Enumerable.Range(0, load.Length).Where(index => !restrained[index]).ToList();
            if (free.Count == 0) return new double[load.Length];

            double[,] reduced = new double[free.Count, free.Count];
            double[] reducedLoad = new double[free.Count];
            for (int row = 0; row < free.Count; row++)
            {
                reducedLoad[row] = load[free[row]];
                for (int column = 0; column < free.Count; column++)
                    reduced[row, column] = stiffness[free[row], free[column]];
            }

            double[] reducedDisplacement = SolveLinearSystem(reduced, reducedLoad);
            double[] displacement = new double[load.Length];
            for (int index = 0; index < free.Count; index++) displacement[free[index]] = reducedDisplacement[index];
            return displacement;
        }

        private static double[] SolveLinearSystem(double[,] matrix, double[] vector)
        {
            int size = vector.Length;
            double[,] augmented = new double[size, size + 1];
            for (int row = 0; row < size; row++)
            {
                for (int column = 0; column < size; column++) augmented[row, column] = matrix[row, column];
                augmented[row, size] = vector[row];
            }

            for (int pivot = 0; pivot < size; pivot++)
            {
                int pivotRow = pivot;
                for (int row = pivot + 1; row < size; row++)
                    if (Math.Abs(augmented[row, pivot]) > Math.Abs(augmented[pivotRow, pivot])) pivotRow = row;
                if (Math.Abs(augmented[pivotRow, pivot]) < PivotTolerance)
                    throw new InvalidOperationException("Beam is unstable: check support restraints.");

                SwapRows(augmented, pivot, pivotRow);
                double divisor = augmented[pivot, pivot];
                for (int column = pivot; column <= size; column++) augmented[pivot, column] /= divisor;
                for (int row = 0; row < size; row++)
                {
                    if (row == pivot) continue;
                    double factor = augmented[row, pivot];
                    for (int column = pivot; column <= size; column++) augmented[row, column] -= factor * augmented[pivot, column];
                }
            }

            double[] solution = new double[size];
            for (int row = 0; row < size; row++) solution[row] = augmented[row, size];
            return solution;
        }

        private static void SwapRows(double[,] matrix, int first, int second)
        {
            if (first == second) return;
            int columns = matrix.GetLength(1);
            for (int column = 0; column < columns; column++)
            {
                double value = matrix[first, column];
                matrix[first, column] = matrix[second, column];
                matrix[second, column] = value;
            }
        }

        private static double[] Multiply(double[,] matrix, double[] vector)
        {
            double[] result = new double[vector.Length];
            for (int row = 0; row < vector.Length; row++)
                for (int column = 0; column < vector.Length; column++)
                    result[row] += matrix[row, column] * vector[column];
            return result;
        }
    }
}
