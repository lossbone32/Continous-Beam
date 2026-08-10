using System;
using System.Collections.Generic;
using System.Globalization;
using Teigha.Colors;
using Teigha.DatabaseServices;
using Teigha.Geometry;
using ContinuousBeam.Core.Analysis;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// Draws reactions above, and deflection, shear and moment as three stacked bands below,
    /// the beam. Every band uses the same convention: a positive ordinate is plotted below its
    /// datum and filled green, a negative ordinate is plotted above and filled orange. Every
    /// filled lobe gets a full closed outline, not just along its curved top, so it always
    /// shows a boundary regardless of hatch rendering or FILLMODE. The extreme ordinate of
    /// each band is ticked, labelled in white, and the two ticks are joined by a vertical
    /// bracket so the band's range reads at a glance.
    ///
    /// Each element — one reaction's arrow and labels, one band's axis/fills/ticks — is its own
    /// block, so they can be moved, copied or exploded independently. Every element belonging to
    /// one beam shares a name prefix built from the source Dummy block's stable handle
    /// ("CB-&lt;handle&gt;-REACTION-0", "CB-&lt;handle&gt;-BAND-SHEAR", ...); a second CBEAMCALC on the
    /// same beam clears every block under that prefix before redrawing, so recalculating one
    /// beam never disturbs another beam's elements in the same drawing, and a changed support
    /// count (more or fewer reactions than last time) can't leave orphaned blocks behind. Each
    /// beam's reaction arrows get their own accent colour chosen deterministically from its
    /// handle, so multiple beams stay visually distinguishable at the arrows even though every
    /// label is plain white and the sign convention never changes.
    /// </summary>
    internal sealed class CadDiagramRenderer
    {
        private const string AxisLayer = "CB-DIAGRAM-AXIS";
        private const string DeflectionLayer = "CB-DEFLECTION";
        private const string ShearLayer = "CB-SHEAR";
        private const string MomentLayer = "CB-MOMENT";
        private const string TextLayer = "CB-RESULT-TEXT";
        private const string ReactionsLayer = "CB-REACTIONS";

        private const short AxisColour = 8;       // grey datum lines
        private const short TextColour = 7;       // white - every label, uniformly
        private const short AboveColour = 30;     // orange - ordinate plotted above the datum
        private const short BelowColour = 3;      // green  - ordinate plotted below the datum
        private const short CurveColour = 7;      // white  - outline of the deflected shape

        // Deliberately excludes orange, green, white, grey and black so a beam's accent colour
        // is never confused with the fixed sign colours, the labels, or the neutral axis lines.
        private static readonly short[] AccentPalette = { 1, 2, 4, 5, 6, 140, 213 };

        private const double Epsilon = 1e-7;

        /// <summary>True if the last <see cref="Draw"/> cleared earlier elements for the same beam.</summary>
        public bool ReplacedPreviousResult { get; private set; }

        public void Draw(Database database, Point3d beamOrigin, Handle beamHandle, BeamModel model,
                         BeamAnalysisResult result, BeamDiagrams diagrams)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (diagrams == null) throw new ArgumentNullException(nameof(diagrams));

            // Every dimension is a fraction of the span, so the sheet looks the same for a
            // 4 m and a 40 m beam.
            double length = model.LengthMm;
            double halfHeight = length * 0.06;    // largest excursion either side of a datum
            double pitch = halfHeight * 3.0;      // datum-to-datum spacing
            double textHeight = halfHeight * 0.30;
            double reactionArrowLength = Math.Max(length * 0.035, textHeight * 3.5);
            double reactionZoneDepth = reactionArrowLength + textHeight * 2.6;
            double firstDatumY = -Math.Max(length * 0.18, reactionZoneDepth + halfHeight * 1.3);

            short accent = PickAccentColour(beamHandle);

            // Deflection is solved positive-upward; the -1 factor reports it positive-downward
            // so a sagging span reads as a positive number, like the other two bands.
            Band[] bands =
            {
                new Band("DEFLECTION", "Deformations", "mm", diagrams.DeflectionMm, DeflectionLayer, -1.0, CurveColour),
                new Band("SHEAR", "Shear Forces", "kN", diagrams.ShearKn, ShearLayer, 1.0, null),
                new Band("MOMENT", "Moments", "kNm", diagrams.MomentKnM, MomentLayer, 1.0, null)
            };

            string prefix = "CB-" + beamHandle + "-";

            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                EnsureLayer(database, transaction, AxisLayer, AxisColour);
                EnsureLayer(database, transaction, DeflectionLayer, CurveColour);
                EnsureLayer(database, transaction, ShearLayer, AboveColour);
                EnsureLayer(database, transaction, MomentLayer, BelowColour);
                EnsureLayer(database, transaction, TextLayer, TextColour);
                EnsureLayer(database, transaction, ReactionsLayer, TextColour);

                // Clear every element belonging to this beam first: a second CBEAMCALC on the
                // same beam must not overlay the first run, and clearing by prefix (rather than
                // replacing named blocks one-for-one) means a support count that changed since
                // the last run can't leave an orphaned reaction block behind. Other beams' blocks
                // live under a different prefix and are never touched.
                ReplacedPreviousResult = ClearElementsWithPrefix(database, transaction, prefix);

                int reactionIndex = 0;
                for (int node = 0; node < result.NodePositionsMm.Count; node++)
                {
                    if (Math.Abs(result.VerticalReactionsKn[node]) <= 1e-7) continue;
                    string name = prefix + "REACTION-" + reactionIndex;
                    BlockTableRecord reactionBlock = CreateBlock(database, transaction, name);
                    DrawOneReaction(reactionBlock, transaction, result, node, reactionArrowLength, textHeight, accent);
                    // Base point at the arrow tip (the support's actual location), not at the
                    // beam origin: rescaling this block reference then grows the arrow and its
                    // labels outward from the tip instead of dragging the tip off the support.
                    double supportX = result.NodePositionsMm[node];
                    InsertBlockReference(database, transaction, reactionBlock,
                        new Point3d(beamOrigin.X + supportX, beamOrigin.Y, beamOrigin.Z));
                    reactionIndex++;
                }

                for (int index = 0; index < bands.Length; index++)
                {
                    double datumY = firstDatumY - index * pitch;
                    string name = prefix + "BAND-" + bands[index].Key;
                    BlockTableRecord bandBlock = CreateBlock(database, transaction, name);
                    DrawBand(bandBlock, transaction, bands[index], length, halfHeight, textHeight);
                    // Base point on the band's own datum line (left end), not at beam-soffit
                    // level: rescaling then grows the diagram from its own axis instead of
                    // sliding it away from the beam.
                    InsertBlockReference(database, transaction, bandBlock,
                        new Point3d(beamOrigin.X, beamOrigin.Y + datumY, beamOrigin.Z));
                }

                transaction.Commit();
            }
        }

        private sealed class Band
        {
            public Band(string key, string title, string unit, IReadOnlyList<DiagramPoint> points, string layer,
                        double factor, short? outlineColour)
            {
                Key = key;
                Title = title;
                Unit = unit;
                Layer = layer;
                OutlineColour = outlineColour;

                var scaled = new List<DiagramPoint>();
                if (points != null)
                {
                    foreach (DiagramPoint point in points)
                        scaled.Add(new DiagramPoint(point.PositionMm, point.Value * factor));
                }
                Points = scaled;
            }

            public string Key { get; }
            public string Title { get; }
            public string Unit { get; }
            public string Layer { get; }
            public short? OutlineColour { get; }
            public IReadOnlyList<DiagramPoint> Points { get; }
        }

        /// <summary>
        /// Draws one support's upward reaction arrow, tip touching the beam soffit (local
        /// y = 0), labelled with the reaction and, if the support is fixed against rotation,
        /// the reaction moment beneath it.
        /// </summary>
        private static void DrawOneReaction(BlockTableRecord block, Transaction transaction, BeamAnalysisResult result,
                                            int node, double arrowLength, double textHeight, short accent)
        {
            double headLength = arrowLength * 0.28;
            double headWidth = headLength * 0.65;

            double reaction = result.VerticalReactionsKn[node];
            double x = result.NodePositionsMm[node];
            double tailY = -arrowLength;
            DrawUpArrow(block, transaction, x, tailY, 0.0, headLength, headWidth, ReactionsLayer, accent);
            DrawText(block, transaction, new Point3d(x, tailY - textHeight * 0.5, 0.0),
                     FormatValue(reaction) + " kN", textHeight,
                     TextHorizontalMode.TextCenter, TextVerticalMode.TextTop, ReactionsLayer, TextColour);

            double moment = result.ReactionMomentsKnMm[node];
            if (Math.Abs(moment) > 1e-4)
            {
                DrawText(block, transaction, new Point3d(x, tailY - textHeight * 1.9, 0.0),
                         "M=" + FormatValue(moment / 1000.0) + " kNm", textHeight,
                         TextHorizontalMode.TextCenter, TextVerticalMode.TextTop, ReactionsLayer, TextColour);
            }
        }

        private static void DrawUpArrow(BlockTableRecord block, Transaction transaction, double x, double tailY,
                                        double tipY, double headLength, double headWidth, string layer, short colour)
        {
            DrawLine(block, transaction, new Point3d(x, tailY, 0.0), new Point3d(x, tipY, 0.0), layer, colour);
            double baseY = tipY - Math.Sign(tipY - tailY) * headLength;
            var head = new List<Point2d>
            {
                new Point2d(x, tipY),
                new Point2d(x - headWidth * 0.5, baseY),
                new Point2d(x + headWidth * 0.5, baseY)
            };
            FillPolygon(block, transaction, head, layer, colour);
        }

        private static void DrawBand(BlockTableRecord block, Transaction transaction, Band band, double datumY,
                                     double length, double halfHeight, double textHeight)
        {
            DrawLine(block, transaction, new Point3d(0.0, datumY, 0.0),
                     new Point3d(length, datumY, 0.0), AxisLayer, null);

            DrawText(block, transaction, new Point3d(length * 0.02, datumY + halfHeight, 0.0),
                     band.Title, textHeight, TextHorizontalMode.TextLeft, TextVerticalMode.TextBase, TextLayer, TextColour);

            IReadOnlyList<DiagramPoint> points = band.Points;
            if (points.Count < 2) return;

            double minimum = points[0].Value;
            double maximum = points[0].Value;
            foreach (DiagramPoint point in points)
            {
                if (point.Value < minimum) minimum = point.Value;
                if (point.Value > maximum) maximum = point.Value;
            }

            double peak = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
            if (peak < Epsilon) return;   // a flat band gets its datum and title only
            double scale = halfHeight / peak;

            foreach (List<DiagramPoint> run in SplitAtZeroCrossings(points))
            {
                var curve = new List<Point2d>(run.Count);
                double runPeak = 0.0;
                double runExtreme = 0.0;
                foreach (DiagramPoint point in run)
                {
                    curve.Add(new Point2d(point.PositionMm, Project(point.Value, datumY, scale)));
                    if (Math.Abs(point.Value) > runPeak)
                    {
                        runPeak = Math.Abs(point.Value);
                        runExtreme = point.Value;
                    }
                }
                if (runPeak < peak * 1e-9) continue;   // run lies on the datum; nothing to fill

                short colour = runExtreme < 0.0 ? AboveColour : BelowColour;
                FillToDatum(block, transaction, curve, datumY, band.Layer, colour, band.OutlineColour ?? colour);
            }

            double tickLength = length * 0.014;
            bool hasMinimumLabel = Math.Abs(minimum) > Epsilon;
            bool hasMaximumLabel = Math.Abs(maximum) > Epsilon;
            if (hasMinimumLabel)
                DrawValueLabel(block, transaction, Project(minimum, datumY, scale), tickLength, textHeight, minimum, band.Unit);
            if (hasMaximumLabel)
                DrawValueLabel(block, transaction, Project(maximum, datumY, scale), tickLength, textHeight, maximum, band.Unit);
            if (hasMinimumLabel && hasMaximumLabel)
            {
                // Joins the two extreme ticks into one dimension-style bracket, so the band's
                // full range reads at a glance instead of two disconnected numbers.
                DrawLine(block, transaction, new Point3d(-tickLength, Project(minimum, datumY, scale), 0.0),
                         new Point3d(-tickLength, Project(maximum, datumY, scale), 0.0), TextLayer, TextColour);
            }
        }

        /// <summary>Positive ordinates plot below the datum, matching the Beam 4 diagram convention.</summary>
        private static double Project(double value, double datumY, double scale) => datumY - value * scale;

        /// <summary>
        /// Breaks the ordinate list into runs of one sign, inserting an interpolated
        /// zero point wherever the diagram crosses its datum, so each run can be filled
        /// with a single colour.
        /// </summary>
        private static List<List<DiagramPoint>> SplitAtZeroCrossings(IReadOnlyList<DiagramPoint> points)
        {
            var runs = new List<List<DiagramPoint>>();
            var current = new List<DiagramPoint> { points[0] };

            for (int index = 1; index < points.Count; index++)
            {
                DiagramPoint previous = points[index - 1];
                DiagramPoint next = points[index];
                if (previous.Value * next.Value < 0.0)
                {
                    double ratio = previous.Value / (previous.Value - next.Value);
                    var crossing = new DiagramPoint(
                        previous.PositionMm + ratio * (next.PositionMm - previous.PositionMm), 0.0);
                    current.Add(crossing);
                    runs.Add(current);
                    current = new List<DiagramPoint> { crossing };
                }
                current.Add(next);
            }

            runs.Add(current);
            return runs;
        }

        private static void FillToDatum(BlockTableRecord block, Transaction transaction, IReadOnlyList<Point2d> curve,
                                        double datumY, string layer, short fillColour, short outlineColour)
        {
            var loop = new List<Point2d>(curve);
            AppendIfDistinct(loop, new Point2d(curve[curve.Count - 1].X, datumY));
            AppendIfDistinct(loop, new Point2d(curve[0].X, datumY));
            AppendIfDistinct(loop, loop[0]);
            if (loop.Count < 4) return;   // degenerate sliver, nothing to shade
            FillPolygon(block, transaction, loop, layer, fillColour);
            // A solid hatch alone can render with no visible edge; trace the full closed loop
            // so every lobe always has a clean boundary, not just along its curved top.
            DrawClosedOutline(block, transaction, loop, layer, outlineColour);
        }

        private static void FillPolygon(BlockTableRecord block, Transaction transaction,
                                        IReadOnlyList<Point2d> loop, string layer, short colour)
        {
            if (loop.Count < 3) return;

            var vertices = new Point2dCollection();
            var bulges = new DoubleCollection();
            foreach (Point2d vertex in loop)
            {
                vertices.Add(vertex);
                bulges.Add(0.0);
            }

            var hatch = new Hatch();
            hatch.SetDatabaseDefaults();
            hatch.Layer = layer;
            hatch.Color = Color.FromColorIndex(ColorMethod.ByAci, colour);
            // The hatch must live in the database before its loop can be evaluated.
            block.AppendEntity(hatch);
            transaction.AddNewlyCreatedDBObject(hatch, true);
            hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
            hatch.Associative = false;
            hatch.AppendLoop(HatchLoopTypes.Default, vertices, bulges);
            hatch.EvaluateHatch(true);
        }

        private static void DrawClosedOutline(BlockTableRecord block, Transaction transaction,
                                              IReadOnlyList<Point2d> loop, string layer, short colour)
        {
            // Drawn over the shading so every lobe reads as a distinct shape even when
            // FILLMODE is off or the hatch itself renders without a boundary.
            var polyline = new Polyline();
            polyline.SetDatabaseDefaults();
            polyline.Layer = layer;
            polyline.Color = Color.FromColorIndex(ColorMethod.ByAci, colour);
            for (int index = 0; index < loop.Count; index++)
                polyline.AddVertexAt(index, loop[index], 0.0, 0.0, 0.0);
            polyline.Closed = true;
            block.AppendEntity(polyline);
            transaction.AddNewlyCreatedDBObject(polyline, true);
        }

        private static void DrawValueLabel(BlockTableRecord block, Transaction transaction, double y,
                                           double tickLength, double textHeight, double value, string unit)
        {
            DrawLine(block, transaction, new Point3d(-tickLength, y, 0.0), new Point3d(0.0, y, 0.0), TextLayer, TextColour);
            DrawText(block, transaction, new Point3d(-tickLength * 1.5, y, 0.0), FormatValue(value) + " " + unit,
                     textHeight, TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid, TextLayer, TextColour);
        }

        private static void DrawLine(BlockTableRecord block, Transaction transaction,
                                     Point3d start, Point3d end, string layer, short? colour)
        {
            var line = new Line(start, end);
            line.SetDatabaseDefaults();
            line.Layer = layer;
            if (colour.HasValue) line.Color = Color.FromColorIndex(ColorMethod.ByAci, colour.Value);
            block.AppendEntity(line);
            transaction.AddNewlyCreatedDBObject(line, true);
        }

        private static void DrawText(BlockTableRecord block, Transaction transaction, Point3d position, string text,
                                     double height, TextHorizontalMode horizontal, TextVerticalMode vertical,
                                     string layer, short? colour)
        {
            var label = new DBText();
            label.SetDatabaseDefaults();
            label.Layer = layer;
            label.Height = height;
            label.TextString = text;
            label.Position = position;
            if (colour.HasValue) label.Color = Color.FromColorIndex(ColorMethod.ByAci, colour.Value);
            if (horizontal != TextHorizontalMode.TextLeft || vertical != TextVerticalMode.TextBase)
            {
                label.HorizontalMode = horizontal;
                label.VerticalMode = vertical;
                // AlignmentPoint governs placement once a justification is set.
                label.AlignmentPoint = position;
            }
            block.AppendEntity(label);
            transaction.AddNewlyCreatedDBObject(label, true);
        }

        private static void AppendIfDistinct(List<Point2d> loop, Point2d candidate)
        {
            Point2d last = loop[loop.Count - 1];
            if (Math.Abs(last.X - candidate.X) <= Epsilon && Math.Abs(last.Y - candidate.Y) <= Epsilon) return;
            loop.Add(candidate);
        }

        private static string FormatValue(double value)
        {
            double magnitude = Math.Abs(value);
            string format = magnitude >= 100.0 ? "0.#"
                : magnitude >= 10.0 ? "0.##"
                : magnitude >= 1.0 ? "0.###"
                : "0.####";
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Picks one of a fixed set of distinct hues for this beam, seeded from its handle so
        /// the same beam gets the same colour on every recalculation, while different beams in
        /// the same drawing get different colours.
        /// </summary>
        private static short PickAccentColour(Handle beamHandle)
        {
            int hash = beamHandle.GetHashCode();
            int index = (hash % AccentPalette.Length + AccentPalette.Length) % AccentPalette.Length;
            return AccentPalette[index];
        }

        private static void EnsureLayer(Database database, Transaction transaction, string name, short colourIndex)
        {
            var layers = (LayerTable)transaction.GetObject(database.LayerTableId, OpenMode.ForRead);
            Color colour = Color.FromColorIndex(ColorMethod.ByAci, colourIndex);

            if (layers.Has(name))
            {
                // Re-assert the appearance: a layer left over from an earlier version of the
                // plug-in would otherwise keep its old colour, or stay frozen and invisible.
                var existing = (LayerTableRecord)transaction.GetObject(layers[name], OpenMode.ForWrite);
                existing.Color = colour;
                if (existing.IsFrozen) existing.IsFrozen = false;
                if (existing.IsOff) existing.IsOff = false;
                if (existing.IsLocked) existing.IsLocked = false;
                return;
            }

            layers.UpgradeOpen();
            var layer = new LayerTableRecord { Name = name, Color = colour };
            layers.Add(layer);
            transaction.AddNewlyCreatedDBObject(layer, true);
        }

        /// <summary>
        /// Erases every block (and its insertion) whose name starts with the given prefix.
        /// Called once per <see cref="Draw"/> before any of this run's elements are created, so
        /// a beam whose support count changed since the last run can't leave a stale reaction
        /// block behind — nothing from this beam survives a recalculation, run count included.
        /// </summary>
        private static bool ClearElementsWithPrefix(Database database, Transaction transaction, string prefix)
        {
            var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);
            var doomed = new List<ObjectId>();
            foreach (ObjectId id in blockTable)
            {
                var candidate = (BlockTableRecord)transaction.GetObject(id, OpenMode.ForRead);
                if (candidate.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) doomed.Add(id);
            }

            foreach (ObjectId id in doomed)
            {
                var oldBlock = (BlockTableRecord)transaction.GetObject(id, OpenMode.ForWrite);
                foreach (ObjectId referenceId in oldBlock.GetBlockReferenceIds(true, false))
                {
                    var oldReference = (Entity)transaction.GetObject(referenceId, OpenMode.ForWrite);
                    oldReference.Erase();
                }
                oldBlock.Erase();
            }
            return doomed.Count > 0;
        }

        private static BlockTableRecord CreateBlock(Database database, Transaction transaction, string name)
        {
            var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = name };
            blockTable.Add(block);
            transaction.AddNewlyCreatedDBObject(block, true);
            return block;
        }

        private static void InsertBlockReference(Database database, Transaction transaction, BlockTableRecord block, Point3d position)
        {
            var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);
            var modelSpace = (BlockTableRecord)transaction.GetObject(blockTable[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var reference = new BlockReference(position, block.ObjectId);
            modelSpace.AppendEntity(reference);
            transaction.AddNewlyCreatedDBObject(reference, true);
        }
    }
}
