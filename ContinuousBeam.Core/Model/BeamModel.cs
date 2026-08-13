using System;
using System.Collections.Generic;

namespace ContinuousBeam.Core.Model
{
    /// <summary>
    /// Analysis units are millimetres and kilonewtons:
    /// EI = kN.mm², force = kN, load = kN/mm, moment = kN.mm.
    /// </summary>
    public sealed class BeamModel
    {
        public double LengthMm { get; set; }
        public double EiKnMm2 { get; set; }

        /// <summary>
        /// Shear modulus G (N/mm²), when the Dummy block carries a PG= value. Not yet consumed by
        /// BeamSolver - Euler-Bernoulli only for now - captured ahead of a future Timoshenko
        /// (shear-deformation) upgrade.
        /// </summary>
        public double? ShearModulusGNmm2 { get; set; }

        public IList<Support> Supports { get; } = new List<Support>();
        public IList<PointLoad> PointLoads { get; } = new List<PointLoad>();
        public IList<LinearDistributedLoad> DistributedLoads { get; } = new List<LinearDistributedLoad>();

        public void Validate()
        {
            if (LengthMm <= 0.0) throw new InvalidOperationException("Beam length must be greater than zero.");
            if (EiKnMm2 <= 0.0) throw new InvalidOperationException("EI must be greater than zero.");
            if (Supports.Count == 0) throw new InvalidOperationException("At least one support is required.");
        }
    }

    public sealed class Support
    {
        public Support(double positionMm, bool restrainVertical, bool restrainRotation)
        {
            PositionMm = positionMm;
            RestrainVertical = restrainVertical;
            RestrainRotation = restrainRotation;
        }

        public double PositionMm { get; }
        public bool RestrainVertical { get; }
        public bool RestrainRotation { get; }
    }
}
