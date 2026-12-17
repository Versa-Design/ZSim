#nullable enable
using System.Globalization;

namespace ZSim.Core.Gears
{
    /// <summary>
    /// One gear of a <see cref="GearTable"/>: its position in the ratio ladder, the chainring and sprocket that make
    /// it, and the ratio (wheel revolutions per crank revolution). Positions are 1-based like the firmware's:
    /// gear 1 is the easiest, chainring 1 the smallest, sprocket 1 the largest.
    /// </summary>
    public readonly struct GearTableEntry
    {
        private readonly float _ratio;

        internal GearTableEntry(int index, int chainring, int sprocket, float ratio)
        {
            Index = index;
            Chainring = chainring;
            Sprocket = sprocket;
            _ratio = ratio;
        }

        /// <summary>Position in the table, 1 (easiest) to <see cref="GearTable.Count"/>.</summary>
        public int Index { get; }

        /// <summary>Chainring number as in Zycle Information, 1 for the smallest.</summary>
        public int Chainring { get; }

        /// <summary>Sprocket number as in Zycle Information, 1 for the largest.</summary>
        public int Sprocket { get; }

        /// <summary>
        /// The ratio the bike uses, exactly: the firmware keeps it as a single-precision float, so
        /// 0.61 reads as 0.6100000143... Compare with a tolerance, or format to two decimals.
        /// </summary>
        public double Ratio
        {
            get { return _ratio; }
        }

        internal float RatioSingle
        {
            get { return _ratio; }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "gear {0}: chainring {1}, sprocket {2}, ratio {3:0.00}", Index, Chainring, Sprocket, _ratio);
        }
    }
}
