#nullable enable
using System;
using System.Globalization;
using ZSim.Core.Gears;
using ZSim.Core.Protocol.Btp;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>Which channel reported a gear.</summary>
    public enum GearEventSource
    {
        /// <summary>
        /// BTP command notification page 0x37, sent the moment the rider shifts (and repeated every tick): byte 7 is the
        /// ratio / 0.03, truncated. The only gear readout of a ZBike 2.0.
        /// </summary>
        Instant = 1,

        /// <summary>Zycle Information in simulation mode: chainring and sprocket indices, 1-based (Infinity).</summary>
        Periodic = 2,
    }

    /// <summary>
    /// A gear reported by the bike: the raw report (the chainring and sprocket indices of Zycle Information, or the ratio
    /// octet of the BTP notification) and, once the bike's gear table is known, the gear it stands for. Periodic reports are
    /// looked up in the table by their indices; instant reports are resolved with the
    /// firmware's own rule for a requested ratio (the first gear whose ratio is at least the reported ratio minus 0.01,
    /// <see cref="GearTable.SnapToGear"/>), which lands on the engaged gear despite the truncation of the octet whenever
    /// neighbouring gears are more than 0.04 apart. Raised when a channel's report changes.
    /// </summary>
    public readonly struct GearEvent
    {
        /// <summary>Ratio per unit of the BTP ratio byte.</summary>
        public const double RatioResolution = 0.03;

        private GearEvent(GearEventSource source, TimeSpan arrivalTime, int? chainringIndex, int? sprocketIndex, byte? ratioByte, int? tableIndex, double? tableRatio)
        {
            Source = source;
            ArrivalTime = arrivalTime;
            ChainringIndex = chainringIndex;
            SprocketIndex = sprocketIndex;
            RatioByte = ratioByte;
            TableIndex = tableIndex;
            TableRatio = tableRatio;
        }

        public GearEventSource Source { get; }

        public TimeSpan ArrivalTime { get; }

        /// <summary>Periodic: engaged chainring, 1-based (1 is the smallest). Null for instant events.</summary>
        public int? ChainringIndex { get; }

        /// <summary>Periodic: engaged sprocket, 1-based (1 is the largest). Null for instant events.</summary>
        public int? SprocketIndex { get; }

        /// <summary>Instant: the raw ratio octet. Null for periodic events.</summary>
        public byte? RatioByte { get; }

        /// <summary>Instant: <see cref="RatioByte"/> × 0.03 (wheel turns per crank turn, truncated by the firmware). Null for periodic events.</summary>
        public double? Ratio
        {
            get { return RatioByte.HasValue ? RatioByte.Value * RatioResolution : (double?)null; }
        }

        /// <summary>
        /// Both sources: the gear's position in the bike's table, 1 (easiest) to <see cref="GearTable.Count"/>. Null when the
        /// table was not known, or when a periodic report names a chainring/sprocket pair the table does not have.
        /// </summary>
        public int? TableIndex { get; }

        /// <summary>Both sources: the table ratio of <see cref="TableIndex"/>, exactly as the bike uses it; null with it.</summary>
        public double? TableRatio { get; }

        /// <summary>A periodic report, not resolved against a table.</summary>
        public static GearEvent FromIndices(int chainringIndex, int sprocketIndex, TimeSpan arrivalTime)
        {
            return FromIndices(chainringIndex, sprocketIndex, arrivalTime, null);
        }

        /// <summary>A periodic report resolved against <paramref name="table"/> by its chainring and sprocket.</summary>
        public static GearEvent FromIndices(int chainringIndex, int sprocketIndex, TimeSpan arrivalTime, GearTable? table)
        {
            int? index = null;
            double? ratio = null;
            if (table != null && table.TryGetGearIndex(chainringIndex, sprocketIndex, out int found))
            {
                index = found;
                ratio = table.GetRatio(found);
            }

            return new GearEvent(GearEventSource.Periodic, arrivalTime, chainringIndex, sprocketIndex, null, index, ratio);
        }

        /// <summary>An instant report, not resolved against a table.</summary>
        public static GearEvent FromRatioByte(byte ratioByte, TimeSpan arrivalTime)
        {
            return FromRatioByte(ratioByte, arrivalTime, null);
        }

        /// <summary>An instant report resolved against <paramref name="table"/> with the firmware's snap rule.</summary>
        public static GearEvent FromRatioByte(byte ratioByte, TimeSpan arrivalTime, GearTable? table)
        {
            int? index = null;
            double? ratio = null;
            if (table != null)
            {
                int snapped = table.SnapToGear(BtpCommandCodec.GearRatioFromByte(ratioByte));
                index = snapped;
                ratio = table.GetRatio(snapped);
            }

            return new GearEvent(GearEventSource.Instant, arrivalTime, null, null, ratioByte, index, ratio);
        }

        public override string ToString()
        {
            string raw = Source == GearEventSource.Instant
                ? string.Format(CultureInfo.InvariantCulture, "instant ratio {0:0.00}", Ratio)
                : string.Format(CultureInfo.InvariantCulture, "periodic ring {0} sprocket {1}", ChainringIndex, SprocketIndex);
            return TableIndex.HasValue
                ? raw + string.Format(CultureInfo.InvariantCulture, " (gear {0}, ratio {1:0.00})", TableIndex, TableRatio)
                : raw;
        }
    }
}
