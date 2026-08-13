using System.Collections.Generic;
using System.Globalization;

namespace ContinuousBeam.Core.Model
{
    /// <summary>
    /// A named beam/waler section: cross-sectional area, elastic modulus, second moment of area,
    /// and elastic section modulus. Matches the "PA=/PE=/PI=/PW=" attribute format that
    /// <c>BeamBlockReader.ReadEiKnMm2</c> already parses from a Dummy block's DUMMY_DEF attribute,
    /// so a preset or a custom section both write the exact same text a hand-typed one would.
    /// </summary>
    public sealed class BeamSectionPreset
    {
        public BeamSectionPreset(string name, double areaCm2, double modulusNmm2, double inertiaCm4, double sectionModulusCm3)
        {
            Name = name;
            AreaCm2 = areaCm2;
            ModulusNmm2 = modulusNmm2;
            InertiaCm4 = inertiaCm4;
            SectionModulusCm3 = sectionModulusCm3;
            EiNmm2 = null;
        }

        private BeamSectionPreset(string name, double areaCm2, double eiNmm2, double sectionModulusCm3)
        {
            Name = name;
            AreaCm2 = areaCm2;
            ModulusNmm2 = 0d;
            InertiaCm4 = 0d;
            SectionModulusCm3 = sectionModulusCm3;
            EiNmm2 = eiNmm2;
        }

        /// <summary>
        /// A section whose manufacturer catalogue publishes rigidity EI directly (e.g. LVL/engineered-timber
        /// datasheets) rather than a separate E and I. <see cref="ToDummyDefinition"/> then writes an
        /// "EI=" key instead of "PE=/PI=", which <c>BeamBlockReader.ReadEiKnMm2</c> already prefers over
        /// PE/PI when present.
        /// </summary>
        public static BeamSectionPreset FromEi(string name, double areaCm2, double eiNmm2, double sectionModulusCm3) =>
            new BeamSectionPreset(name, areaCm2, eiNmm2, sectionModulusCm3);

        public string Name { get; }
        public double AreaCm2 { get; }
        public double ModulusNmm2 { get; }
        public double InertiaCm4 { get; }
        public double SectionModulusCm3 { get; }

        /// <summary>Rigidity E·I in N·mm², when this section was built with <see cref="FromEi"/> instead of separate E and I.</summary>
        public double? EiNmm2 { get; }

        /// <summary>
        /// The DUMMY_DEF attribute text a Dummy block expects, e.g. "GT24 SINGLE\PA=96 cm2\PE=10000 N/mm2\PI=8000 cm4\PW=667 cm3",
        /// or - for an EI-direct section - "95 X 65 LVL (Truform)\PA=61.75 cm2\EI=48.2 \PW=97.77 cm3" (EI in kN.m²).
        /// </summary>
        public string ToDummyDefinition() =>
            Name + "\\PA=" + FormatNumber(AreaCm2) + " cm2" +
            (EiNmm2.HasValue
                ? "\\EI=" + FormatNumber(EiNmm2.Value / 1_000_000_000.0)
                : "\\PE=" + FormatNumber(ModulusNmm2) + " N/mm2\\PI=" + FormatNumber(InertiaCm4) + " cm4") +
            "\\PW=" + FormatNumber(SectionModulusCm3) + " cm3";

        public override string ToString() => Name;

        private static string FormatNumber(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Beam/waler section presets read from the "Dummy" block's property lookup table in
    /// Beam-Support-Loads.dxf (PERIstatics catalogue: GT24 formwork beams, PFC channels,
    /// UB/UC universal sections, LVL timber, ALPHAKIT, waler and rail sections), plus a
    /// "(Truform)" EI-direct duplicate of the "95 X 47", "95 X 65", "130 X 77" and "150 X 77"
    /// LVL sections, sourced from the Truform section properties datasheet which publishes
    /// rigidity EI directly rather than a separate E and I. These sit alongside - not in place
    /// of - the plain E&amp;I entries of the same nominal size, which are left untouched.
    /// </summary>
    public static class BeamPresetLibrary
    {
        public static IReadOnlyList<BeamSectionPreset> All { get; } = new[]
        {
            new BeamSectionPreset("100 PFC", 10.6d, 200000d, 174d, 34.7d),
            new BeamSectionPreset("100UC 14.8", 18.9d, 200000d, 318d, 65.6d),
            new BeamSectionPreset("125 PFC", 15.2d, 200000d, 397d, 63.5d),
            new BeamSectionPreset("130 X 36 LVL", 45.8d, 10700d, 660d, 101.4d),
            new BeamSectionPreset("130 X 45 LVL", 58.5d, 10700d, 820d, 126.8d),
            new BeamSectionPreset("130 X 63 LVL", 81.9d, 10700d, 1150d, 177.5d),
            BeamSectionPreset.FromEi("130 X 77 LVL (Truform)", 100.1d, 146.9e9, 216.88d),
            new BeamSectionPreset("150 PFC", 22.5d, 200000d, 834d, 111d),
            new BeamSectionPreset("150 X 36 LVL", 54d, 10700d, 1010d, 135d),
            new BeamSectionPreset("150 X 45 LVL", 67.5d, 10700d, 1270d, 168.8d),
            new BeamSectionPreset("150 X 63 LVL", 94.5d, 10700d, 1770d, 236.3d),
            new BeamSectionPreset("150 X 75 LVL", 112.5d, 10700d, 2110d, 281.3d),
            new BeamSectionPreset("150 X 77 LVL", 115.5d, 12658d, 2165.63d, 288.75d),
            BeamSectionPreset.FromEi("150 X 77 LVL (Truform)", 115.5d, 225.7e9, 288.75d),
            new BeamSectionPreset("150UB 14.0", 17.8d, 200000d, 666d, 88.8d),
            new BeamSectionPreset("150UB 18.0", 23d, 200000d, 905d, 117d),
            new BeamSectionPreset("150UC 23.4", 29.8d, 200000d, 1260d, 166d),
            new BeamSectionPreset("150UC 30", 38.6d, 200000d, 1760d, 223d),
            new BeamSectionPreset("150UC 37.2", 47.3d, 200000d, 2220d, 274d),
            new BeamSectionPreset("170 X 36 LVL", 61.2d, 10700d, 1470d, 173.4d),
            new BeamSectionPreset("170 X 45 LVL", 76.5d, 10700d, 1840d, 216.8d),
            new BeamSectionPreset("170 X 63 LVL", 107.1d, 10700d, 2580d, 303.5d),
            new BeamSectionPreset("180 PFC", 26.6d, 200000d, 1410d, 157d),
            new BeamSectionPreset("180UB 16.1", 20.4d, 200000d, 1060d, 123d),
            new BeamSectionPreset("180UB 18.1", 23d, 200000d, 1210d, 139d),
            new BeamSectionPreset("180UB 22.2", 28.2d, 200000d, 1530d, 171d),
            new BeamSectionPreset("200 PFC", 29.2d, 200000d, 1910d, 191d),
            new BeamSectionPreset("200 X 36 LVL", 72d, 10700d, 2400d, 240d),
            new BeamSectionPreset("200 X 45 LVL", 90d, 10700d, 3000d, 300d),
            new BeamSectionPreset("200 X 63 LVL", 126d, 10700d, 4200d, 420d),
            new BeamSectionPreset("200UB 18.2", 23.2d, 200000d, 1580d, 160d),
            new BeamSectionPreset("200UB 22.3", 28.7d, 200000d, 2100d, 208d),
            new BeamSectionPreset("200UB 25.4", 32.3d, 200000d, 2360d, 232d),
            new BeamSectionPreset("200UB 29.8", 38.2d, 200000d, 2910d, 281d),
            new BeamSectionPreset("200UC 46.2", 59d, 200000d, 4590d, 451d),
            new BeamSectionPreset("200UC 52.2", 66.6d, 200000d, 5280d, 512d),
            new BeamSectionPreset("200UC 59.5", 76.2d, 200000d, 6130d, 584d),
            new BeamSectionPreset("230 PFC", 32d, 200000d, 2680d, 233d),
            new BeamSectionPreset("240 X 36 LVL", 86.4d, 10700d, 4150d, 345.6d),
            new BeamSectionPreset("240 X 45 LVL", 108d, 10700d, 5180d, 432d),
            new BeamSectionPreset("240 X 63 LVL", 151.2d, 10700d, 7260d, 604.8d),
            new BeamSectionPreset("250 PFC", 45.2d, 200000d, 4510d, 361d),
            new BeamSectionPreset("250UB 25.7", 32.7d, 200000d, 3540d, 285d),
            new BeamSectionPreset("250UB 31.4", 40.1d, 200000d, 4450d, 354d),
            new BeamSectionPreset("250UB 37.3", 47.5d, 200000d, 5570d, 435d),
            new BeamSectionPreset("250UC 72.9", 93.2d, 200000d, 11400d, 897d),
            new BeamSectionPreset("250UC 89.5", 114d, 200000d, 14300d, 1100d),
            new BeamSectionPreset("300 PFC", 51.1d, 200000d, 7240d, 483d),
            new BeamSectionPreset("310UB 32", 40.8d, 200000d, 6320d, 424d),
            new BeamSectionPreset("310UB 40.4", 52.1d, 200000d, 8640d, 569d),
            new BeamSectionPreset("310UB 46.2", 59.3d, 200000d, 10000d, 654d),
            new BeamSectionPreset("310UC 118", 150d, 200000d, 22800d, 1760d),
            new BeamSectionPreset("310UC 137", 175d, 200000d, 32900d, 2050d),
            new BeamSectionPreset("310UC 158", 201d, 200000d, 33800d, 2370d),
            new BeamSectionPreset("310UC 96.8", 124d, 200000d, 22300d, 1450d),
            new BeamSectionPreset("360UB 44.7", 57.2d, 200000d, 12100d, 689d),
            new BeamSectionPreset("360UB 50.7", 64.7d, 200000d, 14200d, 798d),
            new BeamSectionPreset("360UB 56.7", 72.4d, 200000d, 16100d, 899d),
            new BeamSectionPreset("380 PFC", 70.3d, 200000d, 15200d, 798d),
            new BeamSectionPreset("410UB 53.7", 68.9d, 200000d, 18800d, 933d),
            new BeamSectionPreset("410UB 59.7", 76.4d, 200000d, 21600d, 1060d),
            new BeamSectionPreset("460UB 67.1", 85.8d, 200000d, 29600d, 1300d),
            new BeamSectionPreset("460UB 74.6", 95.2d, 200000d, 33500d, 1460d),
            new BeamSectionPreset("460UB 82.1", 105d, 200000d, 37200d, 1610d),
            new BeamSectionPreset("530UB 82", 105d, 200000d, 47700d, 1810d),
            new BeamSectionPreset("530UB 92.4", 118d, 200000d, 55400d, 2080d),
            new BeamSectionPreset("610UB 101", 130d, 200000d, 76100d, 2530d),
            new BeamSectionPreset("610UB 113", 145d, 200000d, 87500d, 2880d),
            new BeamSectionPreset("610UB 125", 160d, 200000d, 98600d, 3230d),
            new BeamSectionPreset("75 PFC", 7.54d, 200000d, 68.3d, 18.2d),
            new BeamSectionPreset("95 X 36 LVL", 34.2d, 10700d, 260d, 54.2d),
            new BeamSectionPreset("95 X 45 LVL", 42.75d, 10700d, 320d, 67.7d),
            BeamSectionPreset.FromEi("95 X 47 LVL (Truform)", 44.65d, 34.4e9, 70.7d),
            new BeamSectionPreset("95 X 63 LVL", 59.85d, 10700d, 450d, 94.8d),
            new BeamSectionPreset("95 X 65 LVL", 61.75d, 12658d, 464.41d, 97.77d),
            BeamSectionPreset.FromEi("95 X 65 LVL (Truform)", 61.75d, 48.2e9, 97.77d),
            new BeamSectionPreset("ALPHAKIT 14.375", 1d, 210000d, 405835d, 1d),
            new BeamSectionPreset("ALPHAKIT 15.250", 1d, 210000d, 434191d, 1d),
            new BeamSectionPreset("ALPHAKIT 16.250", 1d, 210000d, 448.028d, 1d),
            new BeamSectionPreset("ALPHAKIT 17.250", 1d, 210000d, 476767d, 1d),
            new BeamSectionPreset("ALPHAKIT 18.125", 1d, 210000d, 470452d, 1d),
            new BeamSectionPreset("ALPHAKIT 19.125", 1d, 210000d, 472791d, 1d),
            new BeamSectionPreset("ALPHAKIT 20.125", 1d, 210000d, 475.906d, 1d),
            new BeamSectionPreset("ALPHAKIT 21.000", 1d, 210000d, 492858d, 1d),
            new BeamSectionPreset("ALPHAKIT 22.000", 1d, 210000d, 492366d, 1d),
            new BeamSectionPreset("ALPHAKIT 23.000", 1d, 210000d, 504397d, 1d),
            new BeamSectionPreset("ALPHAKIT 23.875", 1d, 210000d, 511325d, 1d),
            new BeamSectionPreset("ALPHAKIT 24.875", 1d, 210000d, 518330d, 1d),
            new BeamSectionPreset("ALPHAKIT 25.875", 1d, 210000d, 524403d, 1d),
            new BeamSectionPreset("ALPHAKIT 26.750", 1d, 210000d, 520457d, 1d),
            new BeamSectionPreset("ALPHAKIT 27.750", 1d, 210000d, 537546d, 1d),
            new BeamSectionPreset("DOUBLE 100 PFC", 21.2d, 200000d, 348d, 69.4d),
            new BeamSectionPreset("DOUBLE 125 PFC", 30.4d, 200000d, 794d, 127d),
            new BeamSectionPreset("DOUBLE 150 PFC", 45d, 200000d, 1668d, 222d),
            new BeamSectionPreset("DOUBLE 180 PFC", 53.2d, 200000d, 2820d, 314d),
            new BeamSectionPreset("DOUBLE 200 PFC", 58.4d, 200000d, 3820d, 382d),
            new BeamSectionPreset("DOUBLE 230 PFC", 64d, 200000d, 5360d, 466d),
            new BeamSectionPreset("DOUBLE 250PFC", 90.4d, 200000d, 9020d, 722d),
            new BeamSectionPreset("DOUBLE 300 PFC", 102.2d, 200000d, 14480d, 966d),
            new BeamSectionPreset("DOUBLE 380 PFC", 140.6d, 200000d, 30400d, 1596d),
            new BeamSectionPreset("DOUBLE 75 PFC", 15.08d, 200000d, 136.6d, 36.4d),
            new BeamSectionPreset("DOUBLE RCS RAIL", 112.76d, 200000d, 18241d, 912d),
            new BeamSectionPreset("DOUBLE SRU WALER", 56.38d, 200000d, 3266.4d, 272.16d),
            new BeamSectionPreset("GT24 DOUBLE", 192d, 10000d, 16000d, 1333d),
            new BeamSectionPreset("GT24 SINGLE", 96d, 10000d, 8000d, 667d),
            new BeamSectionPreset("GT24", 96d, 11000d, 8000d, 667d),
            new BeamSectionPreset("HEB 280", 131d, 210000d, 19270d, 1380d),
            new BeamSectionPreset("LPS RAIL", 34.86d, 200000d, 1010d, 144d),
            new BeamSectionPreset("MPB Beam", 28.42d, 69560d, 2300d, 191.66d),
            new BeamSectionPreset("RCS RAIL", 56.38d, 200000d, 3576d, 354.6d),
            new BeamSectionPreset("RCS U200", 56.38d, 210000d, 3576d, 354.6d),
            new BeamSectionPreset("SLT 225, 375", 21d, 60000d, 1600d, 130d),
            new BeamSectionPreset("SRU 120 WALER", 28d, 200000d, 610d, 90.6d),
            new BeamSectionPreset("SRU 140 WALER", 44d, 200000d, 1210d, 172.8d),
            new BeamSectionPreset("SRU U120", 31.2d, 210000d, 702d, 111.8d),
            new BeamSectionPreset("SRZ U100", 27d, 210000d, 412d, 82.4d),
            new BeamSectionPreset("SRZ WALER", 27d, 200000d, 412d, 82.4d),
            new BeamSectionPreset("ULA 70/xx", 9.07d, 210000d, 11127d, 317d),
            new BeamSectionPreset("VT20", 96.4d, 11000d, 4290d, 429d),
        };
    }
}
