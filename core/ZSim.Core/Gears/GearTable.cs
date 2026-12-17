#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ZSim.Core.Protocol.Btp;

namespace ZSim.Core.Gears
{
    /// <summary>
    /// The ladder of virtual gears a ZBike offers, sorted from the easiest to the hardest. Gear numbers are 1-based:
    /// gear 1 is the easiest.
    /// </summary>
    /// <remarks>
    /// <para>The ZBike Infinity says which chainrings and sprockets it has (Zycle command Get Cogs) and
    /// <see cref="TryCreate"/> builds the table from that answer: every chainring/sprocket combination, with the ratio
    /// chainring teeth / sprocket teeth. Nothing about the Infinity's drivetrain is stored in the app. The ZBike 2.0
    /// does not publish its gears, so its fixed list is kept here as <see cref="ZBike20"/>.</para>
    /// <para>The bike reports the engaged gear to the app as a (chainring, sprocket) pair in Zycle Information, and
    /// the app maps it to a position and a ratio here with <see cref="TryGetGearIndex"/> and <see cref="GetGear"/>.
    /// Selecting a gear from the app has no Zycle command; it goes through the legacy BTP ratio octet, which the
    /// bike snaps to its table as <see cref="SnapToGear"/> does (<see cref="TryGetBtpRatioByte"/> finds an octet that
    /// lands on the wanted gear).</para>
    /// </remarks>
    public sealed class GearTable
    {
        /// <summary>
        /// Tolerance of the bike's snap, in ratio units: a requested ratio selects the first gear whose ratio is
        /// at least the request minus this.
        /// </summary>
        public const double SnapTolerance = 0.01;

        /// <summary>The ratio the bike substitutes for a requested ratio that is not greater than 0 or not less than <see cref="MaxRatio"/>.</summary>
        public const float DefaultRequestedRatio = 1.0f;

        /// <summary>A requested ratio has to be below this to be taken as it is.</summary>
        public const float MaxRatio = 7.66f;

        /// <summary>Tooth counts in a Get Cogs answer: two chainring positions, then 24 sprocket positions; 0 ends a list.</summary>
        public const int CogsLength = 26;

        /// <summary>Positions before the first sprocket in a Get Cogs answer.</summary>
        public const int ChainringSlots = 2;

        /// <summary>
        /// How far inside the snap window of a gear <see cref="TryGetBtpRatioByte"/> tries to keep the request, in ratio
        /// units: far more than any rounding difference in the bike's float arithmetic, far less than a step of 0.03.
        /// </summary>
        public const double RatioOctetMargin = 0.005;

        private static readonly float[] ZBike20Ratios =
        {
            1.0f, 1.2f, 1.4f, 1.5f, 1.7f, 1.9f, 2.2f, 2.4f, 2.7f, 3.0f, 3.3f, 3.7f, 4.0f, 4.4f, 4.8f,
        };

        private static readonly GearTable ZBike20Table = FromFixedRatios(ZBike20Ratios);

        private readonly GearTableEntry[] _gears;
        private readonly ReadOnlyCollection<GearTableEntry> _gearList;

        private GearTable(GearTableEntry[] gears, int chainringCount, int sprocketCount)
        {
            _gears = gears;
            _gearList = new ReadOnlyCollection<GearTableEntry>(gears);
            ChainringCount = chainringCount;
            SprocketCount = sprocketCount;
        }

        /// <summary>
        /// The ZBike 2.0's fixed table: 15 gears, ratios 1.0, 1.2, 1.4, 1.5, 1.7, 1.9, 2.2, 2.4, 2.7, 3.0, 3.3, 3.7, 4.0,
        /// 4.4, 4.8. The bike has no chainrings or sprockets (two buttons walk the list, and the gear is only visible in
        /// the BTP notification); the table reports one virtual chainring and the gear number as the sprocket so that
        /// every table has the same shape.
        /// </summary>
        public static GearTable ZBike20
        {
            get { return ZBike20Table; }
        }

        /// <summary>Number of gears: chainrings x sprockets (15 on the ZBike 2.0).</summary>
        public int Count
        {
            get { return _gears.Length; }
        }

        /// <summary>Number of chainrings, 1 or 2.</summary>
        public int ChainringCount { get; }

        /// <summary>Number of sprockets (the table holds ChainringCount x SprocketCount gears).</summary>
        public int SprocketCount { get; }

        /// <summary>All gears from the easiest to the hardest; element 0 is gear 1.</summary>
        public IReadOnlyList<GearTableEntry> Gears
        {
            get { return _gearList; }
        }

        /// <summary>
        /// Builds the table from the tooth counts a ZBike Infinity answers to Get Cogs: chainring 1 and 2 (from the
        /// smallest; 0 when there is no second one), then the sprockets from the largest to the smallest, 0 after the
        /// last. Each gear is one chainring with one sprocket and its ratio is chainring teeth / sprocket teeth; the
        /// gears are numbered from the lowest ratio, and two gears of the same ratio keep the order smaller chainring
        /// first. False when the answer names no chainring or no sprocket.
        /// </summary>
        public static bool TryCreate(ReadOnlySpan<byte> cogs, [NotNullWhen(true)] out GearTable? table)
        {
            table = null;
            int chainrings = CountTeeth(cogs, 0, ChainringSlots);
            int sprockets = CountTeeth(cogs, ChainringSlots, CogsLength);
            if (chainrings < 1 || sprockets < 1)
            {
                return false;
            }

            var gears = new GearTableEntry[chainrings * sprockets];
            int count = 0;
            for (int i = 0; i < chainrings; i++)
            {
                for (int j = 0; j < sprockets; j++)
                {
                    float ratio = cogs[i] / (float)cogs[ChainringSlots + j];

                    // Insertion keeps the ladder sorted as it grows; an equal ratio goes after the ones already there.
                    int at = count;
                    while (at > 0 && gears[at - 1].RatioSingle > ratio)
                    {
                        gears[at] = gears[at - 1];
                        at--;
                    }

                    gears[at] = new GearTableEntry(0, i + 1, j + 1, ratio);
                    count++;
                }
            }

            for (int k = 0; k < count; k++)
            {
                gears[k] = new GearTableEntry(k + 1, gears[k].Chainring, gears[k].Sprocket, gears[k].RatioSingle);
            }

            table = new GearTable(gears, chainrings, sprockets);
            return true;
        }

        /// <summary>The gear at position <paramref name="gearIndex"/> (1 to <see cref="Count"/>).</summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="gearIndex"/> is outside 1 to <see cref="Count"/>.</exception>
        public GearTableEntry GetGear(int gearIndex)
        {
            if (gearIndex < 1 || gearIndex > _gears.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(gearIndex), gearIndex, "Gear numbers run from 1 to " + _gears.Length + ".");
            }

            return _gears[gearIndex - 1];
        }

        /// <summary>The ratio of gear <paramref name="gearIndex"/> (1 to <see cref="Count"/>).</summary>
        public double GetRatio(int gearIndex)
        {
            return GetGear(gearIndex).Ratio;
        }

        /// <summary>
        /// The position of the gear made of <paramref name="chainring"/> and <paramref name="sprocket"/> (both
        /// 1-based, as in Zycle Information); false when the table has no such pair.
        /// </summary>
        public bool TryGetGearIndex(int chainring, int sprocket, out int gearIndex)
        {
            for (int k = 0; k < _gears.Length; k++)
            {
                if (_gears[k].Chainring == chainring && _gears[k].Sprocket == sprocket)
                {
                    gearIndex = k + 1;
                    return true;
                }
            }

            gearIndex = 0;
            return false;
        }

        /// <summary>
        /// The gear the bike selects for a requested ratio: the first gear, from the easiest, whose ratio is at
        /// least the request minus 0.01; the hardest gear when the request is above them all. A request that is not
        /// greater than 0 or not less than 7.66 (or NaN) is replaced by 1.0 first. The request is rounded to single
        /// precision and compared in double precision, so a request exactly 0.01 below a gear follows the bike's
        /// float rounding rather than decimal arithmetic.
        /// </summary>
        /// <returns>The gear number, 1 to <see cref="Count"/>.</returns>
        public int SnapToGear(double requestedRatio)
        {
            float requested = (float)requestedRatio;
            if (!(requested > 0.0f && requested < MaxRatio))
            {
                requested = DefaultRequestedRatio;
            }

            for (int k = 0; k < _gears.Length; k++)
            {
                if (requested <= (double)_gears[k].RatioSingle + SnapTolerance)
                {
                    return k + 1;
                }
            }

            return _gears.Length;
        }

        /// <summary>
        /// Finds a BTP ratio octet (byte 7 of page 0x37, ratio = octet x 0.03) that the bike snaps to gear
        /// <paramref name="gearIndex"/>. Among the octets 1 to 255 whose snap lands on the gear it takes the one whose
        /// ratio is closest to the gear's own, preferring an octet that is not at the edge of the snap window: one
        /// whose request still lands on the same gear when moved by <see cref="RatioOctetMargin"/> either way. (The
        /// octet nearest to a ratio such as 1.37 is 46, i.e. 1.38, exactly 0.01 above it, where the choice between this
        /// gear and the next rests on the last bit of the bike's float arithmetic; 45 lands in the same place with room
        /// to spare.) False when no octet lands on the gear, which happens when its ratio is within about 0.03 of
        /// an easier gear's (two equal ratios, for instance, can only select the first of them), or when
        /// <paramref name="gearIndex"/> is outside 1 to <see cref="Count"/>.
        /// </summary>
        /// <remarks>
        /// The octet is valid for the bike only if the bike holds this table: read it first
        /// (<see cref="TryCreate"/>). The bike also ignores a write whose ratio equals the previous one it received
        /// from any connection, so a caller that re-selects the same gear must expect no change, and one that wants the
        /// masses applied without a gear change sends the octet of the current gear.
        /// </remarks>
        public bool TryGetBtpRatioByte(int gearIndex, out byte ratioByte)
        {
            ratioByte = 0;
            if (gearIndex < 1 || gearIndex > _gears.Length)
            {
                return false;
            }

            double target = _gears[gearIndex - 1].Ratio;
            double bestDistance = double.MaxValue;
            bool bestHasMargin = false;
            bool found = false;
            for (int candidate = 1; candidate <= byte.MaxValue; candidate++)
            {
                double ratio = BtpCommandCodec.GearRatioFromByte((byte)candidate);
                if (SnapToGear(ratio) != gearIndex)
                {
                    continue;
                }

                bool hasMargin = SnapToGear(ratio - RatioOctetMargin) == gearIndex && SnapToGear(ratio + RatioOctetMargin) == gearIndex;
                double distance = Math.Abs(ratio - target);
                if (!found || (hasMargin && !bestHasMargin) || (hasMargin == bestHasMargin && distance < bestDistance))
                {
                    found = true;
                    bestHasMargin = hasMargin;
                    bestDistance = distance;
                    ratioByte = (byte)candidate;
                }
            }

            return found;
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} gears ({1} x {2}), ratio {3:0.00} to {4:0.00}",
                Count,
                ChainringCount,
                SprocketCount,
                _gears[0].Ratio,
                _gears[_gears.Length - 1].Ratio);
        }

        private static GearTable FromFixedRatios(float[] ratios)
        {
            var gears = new GearTableEntry[ratios.Length];
            for (int k = 0; k < ratios.Length; k++)
            {
                gears[k] = new GearTableEntry(k + 1, 1, k + 1, ratios[k]);
            }

            return new GearTable(gears, 1, ratios.Length);
        }

        // Tooth counts from <paramref name="start"/> up to the first 0, the end of the list or the end of the answer.
        private static int CountTeeth(ReadOnlySpan<byte> cogs, int start, int end)
        {
            int count = 0;
            for (int k = start; k < end && k < cogs.Length && cogs[k] != 0; k++)
            {
                count++;
            }

            return count;
        }
    }
}
