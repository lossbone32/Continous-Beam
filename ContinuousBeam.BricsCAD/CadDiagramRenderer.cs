using System;
using System.Collections.Generic;
using Teigha.Colors;
using Teigha.DatabaseServices;
using Teigha.Geometry;
using ContinuousBeam.Core.Analysis;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.BricsCAD
{
    internal sealed class CadDiagramRenderer
    {
        private const string AxisLayer = "CB-DIAGRAM-AXIS";
        private const string ShearLayer = "CB-SHEAR";
        private const string MomentLayer = "CB-MOMENT";
        private const string TextLayer = "CB-RESULT-TEXT";

        public void Draw(Database database, Point3d beamOrigin, BeamModel model, BeamDiagrams diagrams)
        {
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                EnsureLayer(database, transaction, AxisLayer, 8);
                EnsureLayer(database, transaction, ShearLayer, 1);
                EnsureLayer(database, transaction, MomentLayer, 5);
                EnsureLayer(database, transaction, TextLayer, 2);

                var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);
                var modelSpace = (BlockTableRecord)transaction.GetObject(blockTable[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                double height = Math.Max(model.LengthMm * 0.025, 60.0);
                double diagramHeight = Math.Max(model.LengthMm * 0.12, 300.0);
                double shearBaseY = beamOrigin.Y - Math.Max(model.LengthMm * 0.25, 800.0);
                double momentBaseY = beamOrigin.Y - Math.Max(model.LengthMm * 0.55, 1800.0);

                DrawAxis(modelSpace, transaction, beamOrigin.X, model.LengthMm, shearBaseY, AxisLayer);
                DrawAxis(modelSpace, transaction, beamOrigin.X, model.LengthMm, momentBaseY, AxisLayer);
                DrawText(modelSpace, transaction, new Point3d(beamOrigin.X, shearBaseY + height * 0.5, 0.0), "Shear Force (kN)", height, TextLayer);
                DrawText(modelSpace, transaction, new Point3d(beamOrigin.X, momentBaseY + height * 0.5, 0.0), "Bending Moment (kN.m)", height, TextLayer);

                DrawDiagram(modelSpace, transaction, diagrams.ShearKn, beamOrigin.X, shearBaseY, diagramHeight, ShearLayer);
                DrawDiagram(modelSpace, transaction, diagrams.MomentKnM, beamOrigin.X, momentBaseY, diagramHeight, MomentLayer);
                transaction.Commit();
            }
        }

        private static void EnsureLayer(Database database, Transaction transaction, string name, short colorIndex)
        {
            var layers = (LayerTable)transaction.GetObject(database.LayerTableId, OpenMode.ForRead);
            if (layers.Has(name)) return;
            layers.UpgradeOpen();
            var layer = new LayerTableRecord { Name = name, Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex) };
            layers.Add(layer);
            transaction.AddNewlyCreatedDBObject(layer, true);
        }

        private static void DrawAxis(BlockTableRecord modelSpace, Transaction transaction, double originX, double length, double y, string layer)
        {
            var axis = new Line(new Point3d(originX, y, 0.0), new Point3d(originX + length, y, 0.0));
            axis.SetDatabaseDefaults();
            axis.Layer = layer;
            modelSpace.AppendEntity(axis);
            transaction.AddNewlyCreatedDBObject(axis, true);
        }

        private static void DrawDiagram(
            BlockTableRecord modelSpace,
            Transaction transaction,
            IReadOnlyList<DiagramPoint> points,
            double originX,
            double baselineY,
            double targetHeight,
            string layer)
        {
            double maximum = 0.0;
            foreach (DiagramPoint point in points) maximum = Math.Max(maximum, Math.Abs(point.Value));
            if (maximum < 1e-9) maximum = 1.0;
            double scale = targetHeight / maximum;

            var polyline = new Polyline();
            polyline.SetDatabaseDefaults();
            polyline.Layer = layer;
            for (int index = 0; index < points.Count; index++)
            {
                DiagramPoint point = points[index];
                // Positive values are intentionally drawn below the datum, matching the Beam 4 diagram convention.
                polyline.AddVertexAt(index, new Point2d(originX + point.PositionMm, baselineY - point.Value * scale), 0.0, 0.0, 0.0);
            }
            modelSpace.AppendEntity(polyline);
            transaction.AddNewlyCreatedDBObject(polyline, true);
        }

        private static void DrawText(BlockTableRecord modelSpace, Transaction transaction, Point3d position, string text, double height, string layer)
        {
            var label = new DBText { Position = position, Height = height, TextString = text };
            label.SetDatabaseDefaults();
            label.Layer = layer;
            modelSpace.AppendEntity(label);
            transaction.AddNewlyCreatedDBObject(label, true);
        }
    }
}
