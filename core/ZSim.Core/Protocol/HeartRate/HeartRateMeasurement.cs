#nullable enable
using System;

namespace ZSim.Core.Protocol.HeartRate
{
    /// <summary>Flags octet of Heart Rate Measurement (Heart Rate Service v1.0, section 3.1.1.1).</summary>
    [Flags]
    public enum HeartRateMeasurementFlags : byte
    {
        None = 0,

        /// <summary>Set: the heart rate value is UINT16; clear: UINT8.</summary>
        HeartRateValueUInt16 = 1 << 0,

        /// <summary>Meaningful only together with <see cref="SensorContactSupported"/>.</summary>
        SensorContactDetected = 1 << 1,
        SensorContactSupported = 1 << 2,
        EnergyExpendedPresent = 1 << 3,
        RrIntervalPresent = 1 << 4,
    }

    /// <summary>Sensor Contact Status, from bits 1 and 2 of the flags.</summary>
    public enum HeartRateSensorContact : byte
    {
        /// <summary>The sensor does not report skin contact (bit 2 clear).</summary>
        NotSupported = 0,

        /// <summary>Supported, and the sensor has no skin contact: the value is unreliable.</summary>
        NotDetected = 1,

        /// <summary>Supported, and the sensor has skin contact.</summary>
        Detected = 2,
    }

    /// <summary>
    /// One decoded Heart Rate Measurement notification. RR intervals are kept inline (up to
    /// <see cref="MaxRrIntervals"/>, packed four to a <see cref="ulong"/>) so that decoding never allocates;
    /// a 20-octet notification carries at most nine.
    /// </summary>
    public readonly struct HeartRateMeasurement
    {
        /// <summary>RR intervals kept per measurement; further ones are dropped and <see cref="RrIntervalsTruncated"/> is set.</summary>
        public const int MaxRrIntervals = 12;

        /// <summary>Wire units per second of an RR interval (resolution 1/1024 s).</summary>
        public const double RrIntervalUnitsPerSecond = 1024.0;

        private readonly ulong rr0;
        private readonly ulong rr1;
        private readonly ulong rr2;

        internal HeartRateMeasurement(
            HeartRateMeasurementFlags flags,
            int heartRateBpm,
            int? energyExpendedKJ,
            int rrIntervalCount,
            bool rrIntervalsTruncated,
            ulong rr0,
            ulong rr1,
            ulong rr2)
        {
            Flags = flags;
            HeartRateBpm = heartRateBpm;
            EnergyExpendedKJ = energyExpendedKJ;
            RrIntervalCount = rrIntervalCount;
            RrIntervalsTruncated = rrIntervalsTruncated;
            this.rr0 = rr0;
            this.rr1 = rr1;
            this.rr2 = rr2;
        }

        public HeartRateMeasurementFlags Flags { get; }

        public int HeartRateBpm { get; }

        public HeartRateSensorContact SensorContact
        {
            get
            {
                if ((Flags & HeartRateMeasurementFlags.SensorContactSupported) == 0)
                {
                    return HeartRateSensorContact.NotSupported;
                }

                return (Flags & HeartRateMeasurementFlags.SensorContactDetected) != 0
                    ? HeartRateSensorContact.Detected
                    : HeartRateSensorContact.NotDetected;
            }
        }

        /// <summary>Cumulative energy expended in kilojoules since the sensor last reset it; null when the frame does not carry it.</summary>
        public int? EnergyExpendedKJ { get; }

        /// <summary>Number of RR intervals kept (at most <see cref="MaxRrIntervals"/>), oldest first.</summary>
        public int RrIntervalCount { get; }

        /// <summary>True when the frame carried more RR intervals than <see cref="MaxRrIntervals"/>.</summary>
        public bool RrIntervalsTruncated { get; }

        /// <summary>RR interval <paramref name="index"/> in wire units of 1/1024 s.</summary>
        public int GetRrIntervalRaw(int index)
        {
            if (index < 0 || index >= RrIntervalCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "There are " + RrIntervalCount + " RR intervals.");
            }

            ulong word = (index >> 2) switch
            {
                0 => rr0,
                1 => rr1,
                _ => rr2,
            };
            return (int)((word >> ((index & 3) * 16)) & 0xFFFF);
        }

        /// <summary>RR interval <paramref name="index"/> in seconds.</summary>
        public double GetRrIntervalSeconds(int index)
        {
            return GetRrIntervalRaw(index) / RrIntervalUnitsPerSecond;
        }

        /// <summary>Copies the RR intervals, in seconds, into <paramref name="destination"/>; returns how many were written.</summary>
        public int CopyRrIntervalsSeconds(Span<double> destination)
        {
            int count = Math.Min(RrIntervalCount, destination.Length);
            for (int i = 0; i < count; i++)
            {
                destination[i] = GetRrIntervalSeconds(i);
            }

            return count;
        }

        internal static void Pack(ref ulong rr0, ref ulong rr1, ref ulong rr2, int index, ushort raw)
        {
            ulong shifted = (ulong)raw << ((index & 3) * 16);
            switch (index >> 2)
            {
                case 0:
                    rr0 |= shifted;
                    break;
                case 1:
                    rr1 |= shifted;
                    break;
                default:
                    rr2 |= shifted;
                    break;
            }
        }
    }
}
