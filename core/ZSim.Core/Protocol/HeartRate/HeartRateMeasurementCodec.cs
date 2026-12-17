#nullable enable
using System;

namespace ZSim.Core.Protocol.HeartRate
{
    /// <summary>
    /// Decoder for Heart Rate Measurement (0x2A37, Heart Rate Service v1.0 section 3.1): a flags octet, the heart
    /// rate as UINT8 or UINT16 (flags bit 0), Energy Expended UINT16 in kJ (bit 3), then RR intervals as UINT16 in
    /// 1/1024 s (bit 4) up to the end of the frame. All multi-octet fields are little-endian.
    /// </summary>
    public static class HeartRateMeasurementCodec
    {
        public const ushort CharacteristicUuid = HeartRateUuids.HeartRateMeasurement;

        /// <summary>Decodes a frame or throws <see cref="ProtocolFormatException"/> when it is shorter than its flags require.</summary>
        public static HeartRateMeasurement Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out HeartRateMeasurement measurement))
            {
                throw new ProtocolFormatException("Heart Rate Measurement: a frame of " + data.Length + " octets is shorter than its flags require.");
            }

            return measurement;
        }

        /// <summary>
        /// Decodes a frame; false when it is empty or too short for the heart rate or energy fields its flags announce.
        /// RR intervals run to the end of the frame: an odd trailing octet is ignored, and intervals beyond
        /// <see cref="HeartRateMeasurement.MaxRrIntervals"/> are dropped (<see cref="HeartRateMeasurement.RrIntervalsTruncated"/>).
        /// Never throws and never allocates.
        /// </summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out HeartRateMeasurement measurement)
        {
            measurement = default;
            int offset = 0;
            if (!WireFormat.TryReadUInt8(data, ref offset, out byte rawFlags))
            {
                return false;
            }

            var flags = (HeartRateMeasurementFlags)rawFlags;
            int heartRate;
            if ((flags & HeartRateMeasurementFlags.HeartRateValueUInt16) != 0)
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort wide))
                {
                    return false;
                }

                heartRate = wide;
            }
            else
            {
                if (!WireFormat.TryReadUInt8(data, ref offset, out byte narrow))
                {
                    return false;
                }

                heartRate = narrow;
            }

            int? energy = null;
            if ((flags & HeartRateMeasurementFlags.EnergyExpendedPresent) != 0)
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort kilojoules))
                {
                    return false;
                }

                energy = kilojoules;
            }

            int count = 0;
            bool truncated = false;
            ulong rr0 = 0;
            ulong rr1 = 0;
            ulong rr2 = 0;
            if ((flags & HeartRateMeasurementFlags.RrIntervalPresent) != 0)
            {
                while (WireFormat.TryReadUInt16Le(data, ref offset, out ushort interval))
                {
                    if (count == HeartRateMeasurement.MaxRrIntervals)
                    {
                        truncated = true;
                        continue;
                    }

                    HeartRateMeasurement.Pack(ref rr0, ref rr1, ref rr2, count, interval);
                    count++;
                }
            }

            measurement = new HeartRateMeasurement(flags, heartRate, energy, count, truncated, rr0, rr1, rr2);
            return true;
        }
    }
}
