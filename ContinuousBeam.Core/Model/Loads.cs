namespace ContinuousBeam.Core.Model
{
    public sealed class PointLoad
    {
        // Positive values act downward.
        public PointLoad(double positionMm, double loadKn)
        {
            PositionMm = positionMm;
            LoadKn = loadKn;
        }

        public double PositionMm { get; }
        public double LoadKn { get; }
    }

    public sealed class LinearDistributedLoad
    {
        // Positive values act downward. Uniform loads use equal start/end values.
        public LinearDistributedLoad(double startMm, double endMm, double startKnPerMm, double endKnPerMm)
        {
            StartMm = startMm;
            EndMm = endMm;
            StartKnPerMm = startKnPerMm;
            EndKnPerMm = endKnPerMm;
        }

        public double StartMm { get; }
        public double EndMm { get; }
        public double StartKnPerMm { get; }
        public double EndKnPerMm { get; }
    }
}
