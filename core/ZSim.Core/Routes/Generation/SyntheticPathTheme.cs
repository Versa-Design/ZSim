#nullable enable

namespace ZSim.Core.Routes.Generation
{
    /// <summary>How <see cref="SyntheticPathGenerator"/> lays the road out.</summary>
    public enum SyntheticPathLayout
    {
        /// <summary>The version-1 open road: long bends on flat stretches, switchbacks on steep ones, never a loop.</summary>
        OpenRoad = 0,

        /// <summary>A closed circuit around city blocks: straight streets joined by right-angle corners, like junctions.</summary>
        CityBlocks = 1,

        /// <summary>A closed circuit of long straights joined by long gentle curves, like a coast road out and an inland road back.</summary>
        Shoreline = 2,
    }

    /// <summary>
    /// The character of a generated road (the route library's City, Mountain and Coast themes). The open-road values are the
    /// constants of version 1 of the generator, so a theme built with the defaults produces exactly the version-1 road; the
    /// loop values only matter for <see cref="SyntheticPathLayout.CityBlocks"/> and <see cref="SyntheticPathLayout.Shoreline"/>.
    /// <see cref="Mountain"/>, <see cref="City"/> and <see cref="Coast"/> return the presets; each call returns a new instance
    /// that can be adjusted.
    /// </summary>
    public sealed class SyntheticPathTheme
    {
        /// <summary>The version-1 road, used when <see cref="SyntheticPathOptions.Theme"/> is null.</summary>
        internal static readonly SyntheticPathTheme VersionOne = new SyntheticPathTheme();

        public SyntheticPathLayout Layout { get; set; } = SyntheticPathLayout.OpenRoad;

        /// <summary>True for the layouts that close on themselves.</summary>
        public bool IsLoop
        {
            get { return Layout != SyntheticPathLayout.OpenRoad; }
        }

        // ---- open road ---------------------------------------------------------------------------------------------------

        /// <summary>Open road: shortest straight between two bends on a gentle stretch, in metres.</summary>
        public double StraightMinM { get; set; } = 120.0;

        /// <summary>Open road: longest straight between two bends on a gentle stretch, in metres.</summary>
        public double StraightMaxM { get; set; } = 450.0;

        /// <summary>Open road: smallest heading change of a bend on a gentle stretch, in degrees.</summary>
        public double BendMinDeg { get; set; } = 8.0;

        /// <summary>Open road: largest heading change of a bend on a gentle stretch, in degrees (the road never drifts more than 50 degrees from its main direction).</summary>
        public double BendMaxDeg { get; set; } = 40.0;

        /// <summary>Open road: tightest apex radius of a long bend, in metres.</summary>
        public double BendRadiusMinM { get; set; } = 150.0;

        /// <summary>Open road: widest apex radius of a long bend, in metres.</summary>
        public double BendRadiusMaxM { get; set; } = 500.0;

        /// <summary>Open road: straight between switchbacks where the road is just steep enough for them, in metres (times a random 0.6 to 1.4).</summary>
        public double SwitchbackStraightM { get; set; } = 600.0;

        /// <summary>Open road: straight between switchbacks on the steepest stretches (5 % above the hairpin grade), in metres.</summary>
        public double SwitchbackStraightSteepM { get; set; } = 220.0;

        /// <summary>Open road: apex radius of a hairpin where the road is just steep enough for one, in metres (times a random 0.9 to 1.25).</summary>
        public double HairpinRadiusM { get; set; } = 14.0;

        /// <summary>Open road: apex radius of a hairpin on the steepest stretches, in metres.</summary>
        public double HairpinRadiusSteepM { get; set; } = 9.0;

        // ---- loops -------------------------------------------------------------------------------------------------------

        /// <summary>Loops: tightest apex radius of a corner, in metres.</summary>
        public double CornerRadiusMinM { get; set; } = 12.0;

        /// <summary>Loops: widest apex radius of a corner, in metres.</summary>
        public double CornerRadiusMaxM { get; set; } = 20.0;

        /// <summary>Loops: parts of the outline that are not neighbours stay at least this far apart, in metres, so two stretches of road never overlap.</summary>
        public double MinClearanceM { get; set; } = 40.0;

        /// <summary>City blocks: shortest block along the circuit's long axis, in metres (before the outline is scaled to the lap length).</summary>
        public double BlockLengthMinM { get; set; } = 220.0;

        /// <summary>City blocks: longest block along the long axis, in metres.</summary>
        public double BlockLengthMaxM { get; set; } = 520.0;

        /// <summary>City blocks: smallest distance of a street from the circuit's long axis, in metres; the two sides of the circuit are at least twice this apart.</summary>
        public double BlockDepthMinM { get; set; } = 150.0;

        /// <summary>City blocks: largest distance of a street from the circuit's long axis, in metres.</summary>
        public double BlockDepthMaxM { get; set; } = 800.0;

        /// <summary>City blocks: chance, 0 to 1, that the street steps sideways at a block boundary (two right-angle corners).</summary>
        public double JogProbability { get; set; } = 0.7;

        /// <summary>City blocks: smallest sideways step, in metres; when the draw cannot give one the street goes straight on.</summary>
        public double JogMinM { get; set; } = 80.0;

        /// <summary>Shoreline: typical straight between two curves, in metres; it sets how many curves the loop has.</summary>
        public double ShoreEdgeM { get; set; } = 1500.0;

        /// <summary>Shoreline: least elongation of the loop, 0 (round) to 0.6.</summary>
        public double ElongationMin { get; set; } = 0.2;

        /// <summary>Shoreline: greatest elongation of the loop, 0 to 0.6.</summary>
        public double ElongationMax { get; set; } = 0.4;

        /// <summary>
        /// Mountain roads: an open road whose valley stretches bend more often and more tightly than the version-1 road and whose
        /// switchbacks come a little closer together. Where hairpins start is still <see cref="SyntheticPathOptions.HairpinGradePercent"/>.
        /// </summary>
        public static SyntheticPathTheme Mountain()
        {
            return new SyntheticPathTheme
            {
                Layout = SyntheticPathLayout.OpenRoad,
                StraightMinM = 90.0,
                StraightMaxM = 380.0,
                BendMinDeg = 10.0,
                BendMaxDeg = 45.0,
                BendRadiusMinM = 90.0,
                BendRadiusMaxM = 400.0,
                SwitchbackStraightM = 520.0,
                SwitchbackStraightSteepM = 200.0,
                HairpinRadiusM = 13.0,
                HairpinRadiusSteepM = 8.5,
            };
        }

        /// <summary>City circuits: blocks of 220 to 520 m, streets that step sideways at most block boundaries, corners of 10 to 22 m radius.</summary>
        public static SyntheticPathTheme City()
        {
            return new SyntheticPathTheme
            {
                Layout = SyntheticPathLayout.CityBlocks,
                CornerRadiusMinM = 10.0,
                CornerRadiusMaxM = 22.0,
                MinClearanceM = 40.0,
                BlockLengthMinM = 220.0,
                BlockLengthMaxM = 520.0,
                BlockDepthMinM = 150.0,
                BlockDepthMaxM = 800.0,
                JogProbability = 0.7,
                JogMinM = 80.0,
            };
        }

        /// <summary>Coastal loops: an elongated loop of straights of about 1.5 km joined by curves of 250 to 700 m radius.</summary>
        public static SyntheticPathTheme Coast()
        {
            return new SyntheticPathTheme
            {
                Layout = SyntheticPathLayout.Shoreline,
                CornerRadiusMinM = 250.0,
                CornerRadiusMaxM = 700.0,
                MinClearanceM = 150.0,
                ShoreEdgeM = 1500.0,
                ElongationMin = 0.2,
                ElongationMax = 0.4,
            };
        }

        internal SyntheticPathTheme Clone()
        {
            return (SyntheticPathTheme)MemberwiseClone();
        }
    }
}
