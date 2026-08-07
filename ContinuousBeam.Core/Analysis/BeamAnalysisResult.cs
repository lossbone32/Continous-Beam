using System;
using System.Collections.Generic;

namespace ContinuousBeam.Core.Analysis
{
    public sealed class BeamAnalysisResult
    {
        internal BeamAnalysisResult(
            IReadOnlyList<double> nodePositionsMm,
            double[] displacementMm,
            double[] rotationsRad,
            double[] verticalReactionsKn,
            double[] reactionMomentsKnMm)
        {
            NodePositionsMm = nodePositionsMm;
            DisplacementMm = displacementMm;
            RotationsRad = rotationsRad;
            VerticalReactionsKn = verticalReactionsKn;
            ReactionMomentsKnMm = reactionMomentsKnMm;
        }

        public IReadOnlyList<double> NodePositionsMm { get; }
        public IReadOnlyList<double> DisplacementMm { get; }
        public IReadOnlyList<double> RotationsRad { get; }

        // Upward vertical reactions are positive. Counter-clockwise reaction moments are positive.
        public IReadOnlyList<double> VerticalReactionsKn { get; }
        public IReadOnlyList<double> ReactionMomentsKnMm { get; }

        public double TotalVerticalReactionKn
        {
            get
            {
                double total = 0.0;
                foreach (double reaction in VerticalReactionsKn) total += reaction;
                return total;
            }
        }
    }
}
