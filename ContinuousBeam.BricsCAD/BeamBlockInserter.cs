using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using Teigha.DatabaseServices;
using Teigha.Geometry;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// Inserts Dummy (beam), support and load blocks from CBPANEL. Block definitions are pulled
    /// on first use from the reference drawing that already carries them (Beam-Support-Loads.dxf)
    /// and cached in the current drawing, exactly like using BricsCAD's own INSERT command
    /// against that file. BeamBlockReader.Read never has to change: every block this writes uses
    /// the same block names, attribute tags ("DUMMY_DEF", "Q", "QMAX", "VALUE") and dynamic
    /// property names ("Abstand", "Length") it already parses.
    /// </summary>
    internal static class BeamBlockInserter
    {
        // Resolved next to this assembly's own DLL rather than a fixed path: a hardcoded
        // dev-machine path shipped in v0.4.0-beta and threw eCantOpenFile on every machine that
        // wasn't this one. The .csproj copies Beam-Support-Loads.dxf into every build's output
        // folder as Content, and install.ps1 copies it into the install directory alongside the
        // DLL, so this is always co-located with whatever DLL is actually loaded.
        private static string ReferenceDrawingPath =>
            Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".", "Beam-Support-Loads.dxf");

        // Every support/load symbol in the reference drawing's own example layout is inserted at
        // this scale (confirmed on RPB_10, Fixed Support and SF_D2 instances there - group codes
        // 41/42/43 all read 50.0): the block geometry is authored small and drawn at 1:50. The
        // Dummy block is not a drafting symbol - its instances in that same drawing carry no
        // scale override at all (i.e. 1:1) - so it is left unscaled.
        private const double SymbolInsertionScale = 50.0;

        // DistributedLoad and TriangularLoad each carry a "Height" dynamic property that draws
        // the load's graphic (hatch/arrow) taller as the load gets bigger, on top of "Length".
        // Confirmed against an already-placed DistributedLoad instance: Q = 50 kN/m reads back as
        // Height = 500 mm, i.e. 10 mm of drawn height per 1 kN/m (or kN, for TriangularLoad's
        // QMAX) of intensity.
        private const double LoadHeightMmPerKnPerM = 10.0;

        private static Database? referenceDatabase;

        public static void InsertBeam(Database database, Point3d position, string name,
            double areaCm2, double modulusNmm2, double inertiaCm4, double sectionModulusCm3, double lengthMm,
            double? eiNmm2 = null, double? shearModulusGNmm2 = null)
        {
            if (lengthMm <= 0.0) throw new InvalidOperationException("Beam length must be greater than zero.");

            ObjectId blockDefId = EnsureBlockDefinition(database, "Dummy");
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                BlockReference reference = InsertReference(database, transaction, blockDefId, position, 1.0);
                BeamSectionPreset section = eiNmm2.HasValue
                    ? BeamSectionPreset.FromEi(name, areaCm2, eiNmm2.Value, sectionModulusCm3)
                    : new BeamSectionPreset(name, areaCm2, modulusNmm2, inertiaCm4, sectionModulusCm3);
                string definition = section.ToDummyDefinition();
                if (shearModulusGNmm2.HasValue)
                    definition += "\\PG=" + FormatNumber(shearModulusGNmm2.Value) + " N/mm2";
                SetAttribute(reference, transaction, "DUMMY_DEF", definition);
                SetDynamicProperty(reference, "Abstand", lengthMm);
                transaction.Commit();
            }
        }

        public static void InsertSupport(Database database, Point3d position, string blockName)
        {
            ObjectId blockDefId = EnsureBlockDefinition(database, blockName);
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                InsertReference(database, transaction, blockDefId, position, SymbolInsertionScale);
                transaction.Commit();
            }
        }

        public static void InsertLoad(Database database, Point3d position, LoadKind kind, double value, double lengthMm, bool increasing = false)
        {
            switch (kind)
            {
                case LoadKind.DistributedLoad:
                    InsertSpanLoad(database, position, "DistributedLoad", "Q", value, lengthMm, increasing: false);
                    return;
                case LoadKind.TriangularLoad:
                    InsertSpanLoad(database, position, "TriangularLoad", "QMAX", value, lengthMm, increasing);
                    return;
                case LoadKind.PointLoad:
                    ObjectId blockDefId = EnsureBlockDefinition(database, "SF_D2");
                    using (Transaction transaction = database.TransactionManager.StartTransaction())
                    {
                        BlockReference reference = InsertReference(database, transaction, blockDefId, position, SymbolInsertionScale);
                        SetAttribute(reference, transaction, "VALUE", FormatNumber(value));
                        transaction.Commit();
                    }
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static void InsertSpanLoad(Database database, Point3d position,
            string blockName, string valueTag, double value, double lengthMm, bool increasing)
        {
            if (lengthMm == 0.0) throw new InvalidOperationException("Load length must not be zero.");
            ObjectId blockDefId = EnsureBlockDefinition(database, blockName);
            // TriangularLoad's Flip parameter mirrors the block's footprint to the other side of
            // its insertion point rather than just relabeling which end is tall (see
            // BeamBlockReader), so an "increasing" insert is placed lengthMm to the right of the
            // picked point: the flipped block then mirrors back onto the picked point, keeping it
            // the left/start edge for both orientations - matching how a "decreasing" load already
            // behaves and how DistributedLoad always behaves.
            Point3d insertionPoint = increasing
                ? new Point3d(position.X + lengthMm, position.Y, position.Z)
                : position;
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                BlockReference reference = InsertReference(database, transaction, blockDefId, insertionPoint, SymbolInsertionScale);
                SetAttribute(reference, transaction, valueTag, FormatNumber(value));
                SetDynamicProperty(reference, "Length", lengthMm);
                // Best-effort: confirmed present on DistributedLoad; skipped rather than failing
                // the whole insert if TriangularLoad's equivalent parameter turns out to be named
                // differently.
                TrySetDynamicProperty(reference, "Height", Math.Abs(value) * LoadHeightMmPerKnPerM);
                // Best-effort: only TriangularLoad has a "Flip state" parameter, matching what
                // BeamBlockReader reads back to decide which end of the triangle carries QMAX.
                // DistributedLoad has no such property since a uniform load has no orientation.
                // The parameter's DXF-defined state labels ("decreasing"/"increasing") are display
                // text only - the runtime Value is the state index (0 or 1) boxed as Int16.
                TrySetDynamicFlipState(reference, "Flip state", increasing);
                transaction.Commit();
            }
        }

        /// <summary>Block table record for <paramref name="blockName"/>, importing it from the reference drawing on first use.</summary>
        private static ObjectId EnsureBlockDefinition(Database database, string blockName)
        {
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);
                if (blockTable.Has(blockName))
                {
                    ObjectId existing = blockTable[blockName];
                    transaction.Commit();
                    return existing;
                }
                transaction.Commit();
            }

            return ImportBlockDefinition(database, blockName);
        }

        /// <summary>
        /// Deep-clones one block definition - and everything it depends on: nested anonymous
        /// dynamic-block evaluator blocks, layers, text styles - from the reference drawing into
        /// <paramref name="destination"/>. Uses WblockCloneObjects rather than Database.Insert:
        /// Insert reliably threw eSelfReference for these blocks even with no transaction open on
        /// the destination, while the lower-level clone underneath it (which Insert itself calls)
        /// does not.
        /// </summary>
        private static ObjectId ImportBlockDefinition(Database destination, string blockName)
        {
            Database source = ReferenceDatabase();
            ObjectId sourceBlockId;
            using (Transaction sourceTransaction = source.TransactionManager.StartTransaction())
            {
                var sourceBlockTable = (BlockTable)sourceTransaction.GetObject(source.BlockTableId, OpenMode.ForRead);
                if (!sourceBlockTable.Has(blockName))
                    throw new InvalidOperationException("Reference drawing has no block named '" + blockName + "'.");
                sourceBlockId = sourceBlockTable[blockName];
                sourceTransaction.Commit();
            }

            var ids = new ObjectIdCollection { sourceBlockId };
            var mapping = new IdMapping();
            // Ignore, not Replace: a layer/text-style already in the destination (e.g. layer "0")
            // must stay as the destination drawing has it, not be overwritten by the reference
            // drawing's copy.
            source.WblockCloneObjects(ids, destination.BlockTableId, mapping, DuplicateRecordCloning.Ignore, false);
            return mapping[sourceBlockId].Value;
        }

        private static Database ReferenceDatabase()
        {
            if (referenceDatabase == null)
            {
                var db = new Database(false, true);
                db.DxfIn(ReferenceDrawingPath, null!);
                referenceDatabase = db;
            }
            return referenceDatabase;
        }

        /// <summary>Releases the cached reference drawing. Call once, from IExtensionApplication.Terminate.</summary>
        public static void ReleaseReferenceDatabase()
        {
            referenceDatabase?.Dispose();
            referenceDatabase = null;
        }

        // Mirrors CadDiagramRenderer.InsertBlockReference: interactive INSERT synthesizes an
        // AttributeReference per AttributeDefinition automatically; programmatic insertion does not.
        private static BlockReference InsertReference(Database database, Transaction transaction, ObjectId blockDefId, Point3d position, double scale)
        {
            var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);
            var modelSpace = (BlockTableRecord)transaction.GetObject(blockTable[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var reference = new BlockReference(position, blockDefId) { ScaleFactors = new Scale3d(scale) };
            modelSpace.AppendEntity(reference);
            transaction.AddNewlyCreatedDBObject(reference, true);

            var blockDef = (BlockTableRecord)transaction.GetObject(blockDefId, OpenMode.ForRead);
            foreach (ObjectId entityId in blockDef)
            {
                if (transaction.GetObject(entityId, OpenMode.ForRead) is not AttributeDefinition attributeDefinition) continue;
                if (attributeDefinition.Constant) continue;
                var attributeReference = new AttributeReference();
                attributeReference.SetAttributeFromBlock(attributeDefinition, reference.BlockTransform);
                reference.AttributeCollection.AppendAttribute(attributeReference);
                transaction.AddNewlyCreatedDBObject(attributeReference, true);
            }
            return reference;
        }

        private static void SetAttribute(BlockReference reference, Transaction transaction, string tag, string value)
        {
            foreach (ObjectId attributeId in reference.AttributeCollection)
            {
                var attribute = (AttributeReference)transaction.GetObject(attributeId, OpenMode.ForWrite);
                if (!attribute.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)) continue;
                attribute.TextString = value;
                return;
            }
            throw new InvalidOperationException("Block has no attribute '" + tag + "'.");
        }

        private static void SetDynamicProperty(BlockReference reference, string propertyName, double value)
        {
            if (!TrySetDynamicProperty(reference, propertyName, value))
                throw new InvalidOperationException("Block has no dynamic property '" + propertyName + "'.");
        }

        // Boxes as whatever primitive type the dynamic property already holds (int vs double):
        // assigning the wrong boxed type to DynamicBlockReferenceProperty.Value throws.
        private static bool TrySetDynamicProperty(BlockReference reference, string propertyName, double value)
        {
            foreach (DynamicBlockReferenceProperty property in reference.DynamicBlockReferencePropertyCollection)
            {
                if (!property.PropertyName.Equals(propertyName, StringComparison.OrdinalIgnoreCase)) continue;
                property.Value = property.Value switch
                {
                    int => (int)Math.Round(value),
                    float => (float)value,
                    _ => value
                };
                return true;
            }
            return false;
        }

        // Flip parameters expose their state as a numeric index, not the DXF state-label strings
        // ("decreasing"/"increasing") shown in the properties palette - assigning a string here
        // throws "Unable to cast object of type 'System.String' to type 'System.Int16'".
        private static bool TrySetDynamicFlipState(BlockReference reference, string propertyName, bool secondState)
        {
            foreach (DynamicBlockReferenceProperty property in reference.DynamicBlockReferencePropertyCollection)
            {
                if (!property.PropertyName.Equals(propertyName, StringComparison.OrdinalIgnoreCase)) continue;
                property.Value = property.Value switch
                {
                    int => secondState ? 1 : 0,
                    bool => secondState,
                    string => secondState ? "increasing" : "decreasing",
                    _ => (short)(secondState ? 1 : 0)
                };
                return true;
            }
            return false;
        }

        private static string FormatNumber(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
