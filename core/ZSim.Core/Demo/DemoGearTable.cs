#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSim.Core.Demo
{
    /// <summary>One gear of the demo bike's sorted ratio table, with the chainring and sprocket numbers a bike reports for it.</summary>
    public readonly struct DemoGear
    {
        public DemoGear(double ratio, int ringIndex, int sprocketIndex)
        {
            if (!(ratio > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(ratio), ratio, "A gear ratio must be positive.");
            }

            if (ringIndex < 1 || sprocketIndex < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(ringIndex), "Ring and sprocket indices are 1-based.");
            }

            Ratio = ratio;
            RingIndex = ringIndex;
            SprocketIndex = sprocketIndex;
        }

        /// <summary>Wheel revolutions per crank revolution.</summary>
        public double Ratio { get; }

        /// <summary>Chainring, 1-based (1 is the smallest), as in Zycle Information parameter 1.</summary>
        public int RingIndex { get; }

        /// <summary>Sprocket, 1-based (1 is the largest), as in Zycle Information parameter 2.</summary>
        public int SprocketIndex { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.00} (ring {1}, sprocket {2})", Ratio, RingIndex, SprocketIndex);
        }
    }

    /// <summary>
    /// The demo bike's virtual gears: ratios sorted ascending, walked one index per shift step.
    /// <see cref="Default"/> is a made-up ladder of 20 gears on one chainring, in even steps of about 12 % from 0.65
    /// to 5.60; it is not the cassette of any real bike.
    /// </summary>
    public sealed class DemoGearTable
    {
        private static readonly double[] DefaultRatios =
        {
            0.65, 0.73, 0.82, 0.91, 1.02, 1.15, 1.28, 1.44, 1.61, 1.80,
            2.02, 2.26, 2.53, 2.84, 3.18, 3.56, 3.98, 4.46, 5.00, 5.60,
        };

        private readonly DemoGear[] _gears;

        public DemoGearTable(IEnumerable<DemoGear> gears)
        {
            if (gears is null)
            {
                throw new ArgumentNullException(nameof(gears));
            }

            _gears = new List<DemoGear>(gears).ToArray();
            if (_gears.Length == 0)
            {
                throw new ArgumentException("A gear table needs at least one gear.", nameof(gears));
            }

            for (int i = 1; i < _gears.Length; i++)
            {
                if (_gears[i].Ratio < _gears[i - 1].Ratio)
                {
                    throw new ArgumentException("Gear ratios must be sorted ascending.", nameof(gears));
                }
            }
        }

        /// <summary>The demo bike's own 1 x 20 ladder.</summary>
        public static DemoGearTable Default { get; } = SingleRing(DefaultRatios);

        public int Count
        {
            get { return _gears.Length; }
        }

        public DemoGear this[int index]
        {
            get { return _gears[index]; }
        }

        /// <summary>A one-ring table: gear i is ring 1, sprocket i + 1 (sprocket 1 is the largest cog, the lowest ratio).</summary>
        public static DemoGearTable SingleRing(IReadOnlyList<double> ascendingRatios)
        {
            if (ascendingRatios is null)
            {
                throw new ArgumentNullException(nameof(ascendingRatios));
            }

            var gears = new DemoGear[ascendingRatios.Count];
            for (int i = 0; i < gears.Length; i++)
            {
                gears[i] = new DemoGear(ascendingRatios[i], 1, i + 1);
            }

            return new DemoGearTable(gears);
        }
    }
}
