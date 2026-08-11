using System;
using System.Globalization;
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
        // Dev-machine path, per the user's request to read presets and blocks from this file.
        // Before packaging a release this reference drawing should ship inside the .bundle and
        // be resolved relative to the installed plug-in instead of a fixed local path.
        private const string ReferenceDrawingPath = @"C:\00 Work\04 Lisp\Continous Beam\Beam-Support-Loads.dxf";

        // Every support/load symbol in the reference drawing's own example layout is inserted at
        // this scale (confirmed on RPB_10, Fixed Support and SF_D2 instances there - group codes
        // 41/42/43 all read 50.0): the block geometry is authored small and drawn at 1:50. The
        // Dummy block is not a drafting symbol - its instances in that same drawing carry no
        // scale override at all (i.e. 1:1) - so it is left unscaled.
        private const double SymbolInsertionScale = 50.0;

        private static Database? referenceDatabase;

        public static void InsertBeam(Database database, Point3d position, string name,
            double areaCm2, double modulusNmm2, double inertiaCm4, double sectionModulusCm3, double lengthMm)
        {
            if (lengthMm <= 0.0) throw new InvalidOperationException("Beam length must be greater than zero.");

            ObjectId blockDefId = EnsureBlockDefinition(database, "Dummy");
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                BlockReference reference = InsertReference(database, transaction, blockDefId, position, 1.0);
                var section = new BeamSectionPreset(name, areaCm2, modulusNmm2, inertiaCm4, sectionModulusCm3);
                SetAttribute(reference, transaction, "DUMMY_DEF", section.ToDummyDefinition());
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

        public static void InsertLoad(Database database, Point3d position, LoadKind kind, double value, double lengthMm)
        {
            switch (kind)
            {
                case LoadKind.DistributedLoad:
                    InsertSpanLoad(database, position, "DistributedLoad", "Q", value, lengthMm);
                    return;
                case LoadKind.TriangularLoad:
                    InsertSpanLoad(database, position, "TriangularLoad", "QMAX", value, lengthMm);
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
            string blockName, string valueTag, double value, double lengthMm)
        {
            if (lengthMm == 0.0) throw new InvalidOperationException("Load length must not be zero.");
            ObjectId blockDefId = EnsureBlockDefinition(database, blockName);
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                BlockReference reference = InsertReference(database, transaction, blockDefId, position, SymbolInsertionScale);
                SetAttribute(reference, transaction, valueTag, FormatNumber(value));
                SetDynamicProperty(reference, "Length", lengthMm);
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

        // Boxes as whatever primitive type the dynamic property already holds (int vs double):
        // assigning the wrong boxed type to DynamicBlockReferenceProperty.Value throws.
        private static void SetDynamicProperty(BlockReference reference, string propertyName, double value)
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
                return;
            }
            throw new InvalidOperationException("Block has no dynamic property '" + propertyName + "'.");
        }

        private static string FormatNumber(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
