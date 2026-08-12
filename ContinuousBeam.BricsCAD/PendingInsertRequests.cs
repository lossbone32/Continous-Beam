namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// CBPANEL is a modeless window, so its button clicks run outside any BricsCAD command
    /// context and cannot call Editor.GetPoint directly. Each button instead fills in the
    /// matching request below, then hands off to a real [CommandMethod] via
    /// Document.SendStringToExecute, which runs it in a proper command context. Only one
    /// insertion is ever in flight at a time (the user picks a point before clicking again),
    /// so a shared static is enough - no queue needed.
    /// </summary>
    internal static class PendingBeamInsert
    {
        public static string Name = "Custom";
        public static double AreaCm2;
        public static double ModulusNmm2;
        public static double InertiaCm4;
        public static double SectionModulusCm3;
        public static double LengthMm;
    }

    internal static class PendingSupportInsert
    {
        public static string BlockName = "RPB_10";
    }

    internal enum LoadKind
    {
        DistributedLoad,
        TriangularLoad,
        PointLoad
    }

    internal static class PendingLoadInsert
    {
        public static LoadKind Kind;
        public static double Value;    // kN/m for DistributedLoad/TriangularLoad, kN for PointLoad
        public static double LengthMm; // ignored for PointLoad
        public static bool Increasing; // TriangularLoad only: true = QMAX at the far end, false (default) = QMAX at the insertion point
    }
}
