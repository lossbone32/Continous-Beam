using System;
using System.Collections.Generic;
using System.Globalization;
using Teigha.DatabaseServices;
using Teigha.Geometry;
using Teigha.Runtime;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.BricsCAD
{
    internal sealed class BeamBlockReader
    {
        private const double FixedEndToleranceMm = 1.0;

        public Point3d BeamOrigin { get; private set; } = Point3d.Origin;

        // Identifies this beam across recalculations so its drawn result can be replaced
        // without touching any other beam's result in the same drawing. A block's handle is
        // stable even if the beam is later moved or renamed.
        public Handle BeamHandle { get; private set; }

        public BeamModel Read(IEnumerable<ObjectId> selectedObjectIds, Transaction transaction)
        {
            BlockReference? dummy = null;
            string? dummyDefinition = null;
            var supports = new List<Support>();
            var pointLoads = new List<PointLoad>();
            var distributedLoads = new List<LinearDistributedLoad>();

            foreach (ObjectId selectedObjectId in selectedObjectIds)
            {
                var block = transaction.GetObject(selectedObjectId, OpenMode.ForRead) as BlockReference;
                if (block == null) continue;

                string name = EffectiveName(block, transaction).ToUpperInvariant();
                if (name.Contains("DUMMY"))
                {
                    if (dummy != null) throw new InvalidOperationException("Select exactly one Dummy beam-properties block.");
                    dummy = block;
                    dummyDefinition = Attribute(block, transaction, "DUMMY_DEF");
                }
                // Checked before the pin/layer fallback below: a fixed support ("Fixed Support",
                // "SUP_FIXED", ...) is drawn on the same PERIstatics_Bearing layer as a pin
                // support (RPB_10), so matching by layer first silently dropped its rotational
                // restraint — a cantilever with no restraint anywhere is a mechanism, and the
                // solver would return a blown-up, near-singular "solution" instead of erroring.
                else if (name.Contains("FIXED"))
                {
                    supports.Add(new Support(block.Position.X, restrainVertical: true, restrainRotation: true));
                }
                else if (name == "PIN SUPPORT" || name.StartsWith("RPB", StringComparison.Ordinal) ||
                         block.Layer.Equals("PERISTATICS_BEARING", StringComparison.OrdinalIgnoreCase))
                {
                    supports.Add(new Support(block.Position.X, restrainVertical: true, restrainRotation: false));
                }
                // "SINGLE LOAD" is this project's own test-drawing block; "SF_D..." is PERI's
                // Single Force block family (SF_D1, SF_D2, ...) used in real PERIstatics drawings.
                else if (name == "SINGLE LOAD" || name.Contains("SF_D"))
                {
                    pointLoads.Add(new PointLoad(block.Position.X, RequiredNumber(Attribute(block, transaction, "VALUE"), "Single Load VALUE")));
                }
                else if (name.Contains("DISTRIBUTEDLOAD"))
                {
                    double length = RequiredDynamicNumber(block, "Length");
                    double q = RequiredNumber(Attribute(block, transaction, "Q"), "DistributedLoad Q") / 1000.0;
                    // A mirrored dynamic block reports a negative Length; order the extents so the
                    // solver never sees a load running right to left.
                    double start = Math.Min(block.Position.X, block.Position.X + length);
                    double end = Math.Max(block.Position.X, block.Position.X + length);
                    distributedLoads.Add(new LinearDistributedLoad(start, end, q, q));
                }
                else if (name.Contains("TRIANGULARLOAD"))
                {
                    double length = RequiredDynamicNumber(block, "Length");
                    double qMaximum = RequiredNumber(Attribute(block, transaction, "QMAX"), "TriangularLoad QMAX") / 1000.0;
                    // The block's Flip parameter mirrors its geometry about a vertical line through
                    // the insertion point itself (confirmed against the block definition), so
                    // flipping does not just relabel which end is tall - it also reflects the whole
                    // footprint to the other side of block.Position. "Flip state" is read as the
                    // authoritative signal for both: when present, it decides the mirrored sign
                    // outright rather than trusting whatever "Length" currently reports, because
                    // setting the Flip property does not reliably renegate "Length" the way dragging
                    // the grip does. A block instance predating that property falls back to the
                    // Length-sign heuristic used for the mirrored DistributedLoad case above.
                    bool? flipSecondState = DynamicFlipIsSecondState(block, "Flip state");
                    bool increasing = flipSecondState ?? (length < 0.0);
                    double signedLength = flipSecondState.HasValue
                        ? (flipSecondState.Value ? -Math.Abs(length) : Math.Abs(length))
                        : length;
                    double start = Math.Min(block.Position.X, block.Position.X + signedLength);
                    double end = Math.Max(block.Position.X, block.Position.X + signedLength);
                    distributedLoads.Add(increasing
                        ? new LinearDistributedLoad(start, end, 0.0, qMaximum)
                        : new LinearDistributedLoad(start, end, qMaximum, 0.0));
                }
            }

            if (dummy == null) throw new InvalidOperationException("Select one Dummy beam-properties block.");
            if (string.IsNullOrWhiteSpace(dummyDefinition)) throw new InvalidOperationException("Dummy block has no DUMMY_DEF attribute.");
            double beamLength = RequiredDynamicNumber(dummy, "Abstand");
            if (beamLength <= 0.0) throw new InvalidOperationException("Dummy block length (Abstand) must be greater than zero.");

            double beamStart = dummy.Position.X;
            BeamOrigin = dummy.Position;
            BeamHandle = dummy.Handle;
            var model = new BeamModel
            {
                LengthMm = beamLength,
                EiKnMm2 = ReadEiKnMm2(dummyDefinition),
                ShearModulusGNmm2 = NumberAfterKey(dummyDefinition, "PG")
            };

            foreach (Support support in supports)
            {
                double relativePositionMm = support.PositionMm - beamStart;
                if (support.RestrainRotation)
                {
                    bool atLeftEnd = Math.Abs(relativePositionMm) <= FixedEndToleranceMm;
                    bool atRightEnd = Math.Abs(relativePositionMm - beamLength) <= FixedEndToleranceMm;
                    if (!atLeftEnd && !atRightEnd)
                        throw new InvalidOperationException(
                            "A fixed support must sit at the left or right end of the beam, not partway along it.");
                }
                model.Supports.Add(new Support(relativePositionMm, support.RestrainVertical, support.RestrainRotation));
            }
            foreach (PointLoad load in pointLoads)
                model.PointLoads.Add(new PointLoad(load.PositionMm - beamStart, load.LoadKn));
            foreach (LinearDistributedLoad load in distributedLoads)
                model.DistributedLoads.Add(new LinearDistributedLoad(
                    load.StartMm - beamStart, load.EndMm - beamStart, load.StartKnPerMm, load.EndKnPerMm));
            return model;
        }

        private static string EffectiveName(BlockReference block, Transaction transaction)
        {
            ObjectId definitionId = block.IsDynamicBlock ? block.DynamicBlockTableRecord : block.BlockTableRecord;
            var definition = (BlockTableRecord)transaction.GetObject(definitionId, OpenMode.ForRead);
            return definition.Name;
        }

        private static string? Attribute(BlockReference block, Transaction transaction, string tag)
        {
            foreach (ObjectId attributeId in block.AttributeCollection)
            {
                var attribute = transaction.GetObject(attributeId, OpenMode.ForRead) as AttributeReference;
                if (attribute != null && attribute.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)) return attribute.TextString;
            }
            return null;
        }

        private static double RequiredDynamicNumber(BlockReference block, string propertyName)
        {
            foreach (DynamicBlockReferenceProperty property in block.DynamicBlockReferencePropertyCollection)
            {
                if (property.PropertyName.Equals(propertyName, StringComparison.OrdinalIgnoreCase) && property.Value is IConvertible value)
                    return value.ToDouble(CultureInfo.InvariantCulture);
            }
            throw new InvalidOperationException("Block '" + block.Name + "' has no numeric dynamic property '" + propertyName + "'.");
        }

        // Flip parameters expose their state as a numeric index (typically Int16) at runtime, not
        // the DXF state-label strings ("decreasing"/"increasing") shown in the properties palette,
        // but fall back to a literal string comparison in case a given block or BricsCAD version
        // does expose one.
        private static bool? DynamicFlipIsSecondState(BlockReference block, string propertyName)
        {
            foreach (DynamicBlockReferenceProperty property in block.DynamicBlockReferencePropertyCollection)
            {
                if (!property.PropertyName.Equals(propertyName, StringComparison.OrdinalIgnoreCase)) continue;
                return property.Value switch
                {
                    string s => s.Equals("increasing", StringComparison.OrdinalIgnoreCase),
                    bool b => b,
                    IConvertible c => c.ToInt32(CultureInfo.InvariantCulture) != 0,
                    _ => null
                };
            }
            return null;
        }

        private static double ReadEiKnMm2(string definition)
        {
            double? explicitEi = NumberAfterKey(definition, "EI");
            if (explicitEi.HasValue) return explicitEi.Value * 1_000_000.0; // DUMMY_DEF EI is kN.m².

            double? modulus = NumberAfterKey(definition, "PE") ?? NumberAfterKey(definition, "E");
            double? inertia = NumberAfterKey(definition, "PI") ?? NumberAfterKey(definition, "I");
            if (!modulus.HasValue || !inertia.HasValue)
                throw new InvalidOperationException("DUMMY_DEF needs PE and PI (or E and I), or an explicit EI value.");
            return modulus.Value * inertia.Value * 10.0; // N/mm² × cm⁴ = 10 kN.mm².
        }

        private static double RequiredNumber(string? text, string label)
        {
            if (string.IsNullOrWhiteSpace(text) || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                throw new InvalidOperationException(label + " must be a number using a decimal point.");
            return value;
        }

        private static double? NumberAfterKey(string text, string key)
        {
            int index = text.IndexOf(key + "=", StringComparison.OrdinalIgnoreCase);
            if (index < 0) return null;
            index += key.Length + 1;
            // Tolerates "EI= 48.2" as well as "EI=48.2": a hand-typed or hand-edited attribute
            // (via BricsCAD's attribute editor) commonly has a space after the "=" even though
            // nothing this project writes programmatically ever does.
            while (index < text.Length && (text[index] == ' ' || text[index] == '\t')) index++;
            int end = index;
            while (end < text.Length && "+-0123456789.eE".IndexOf(text[end]) >= 0) end++;
            return double.TryParse(text.Substring(index, end - index), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : null;
        }
    }
}
