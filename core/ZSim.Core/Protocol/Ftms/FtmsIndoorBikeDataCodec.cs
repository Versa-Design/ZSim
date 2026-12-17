#nullable enable
using System;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// Decoder for the FTMS Indoor Bike Data characteristic (0x2AD2), FTMS v1.0 section 4.9.
    /// Fields are decoded from the flags word, so generic FTMS trainers decode as well; the ZBike always
    /// sends flags 0x0874 in a 15-octet frame.
    /// </summary>
    public static class FtmsIndoorBikeDataCodec
    {
        public const ushort CharacteristicUuid = FtmsUuids.IndoorBikeData;

        /// <summary>Wire units per km/h (resolution 0.01 km/h).</summary>
        public const double SpeedUnitsPerKmh = 100.0;

        /// <summary>Wire units per rpm (resolution 0.5 rpm).</summary>
        public const double CadenceUnitsPerRpm = 2.0;

        /// <summary>Wire units per MET (resolution 0.1).</summary>
        public const double MetabolicEquivalentUnits = 10.0;

        /// <summary>Decodes a frame or throws <see cref="ProtocolFormatException"/> when it is shorter than its flags require.</summary>
        public static IndoorBikeData Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out IndoorBikeData result))
            {
                throw new ProtocolFormatException("Indoor Bike Data: a frame of " + data.Length + " octets is shorter than its flags require.");
            }

            return result;
        }

        /// <summary>Decodes a frame; false when it is shorter than its flags require. Trailing octets are ignored.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out IndoorBikeData result)
        {
            result = default;
            int offset = 0;
            if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort rawFlags))
            {
                return false;
            }

            var flags = (IndoorBikeDataFlags)rawFlags;
            double? instantaneousSpeed = null;
            double? averageSpeed = null;
            double? instantaneousCadence = null;
            double? averageCadence = null;
            double? metabolicEquivalent = null;
            int? totalDistance = null;
            int? resistanceLevel = null;
            int? instantaneousPower = null;
            int? averagePower = null;
            int? totalEnergy = null;
            int? energyPerHour = null;
            int? energyPerMinute = null;
            int? heartRate = null;
            int? elapsedTime = null;
            int? remainingTime = null;

            // Bit 0 clear means the Instantaneous Speed field is present.
            if ((flags & IndoorBikeDataFlags.MoreData) == 0)
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort speed))
                {
                    return false;
                }

                instantaneousSpeed = speed / SpeedUnitsPerKmh;
            }

            if (Has(flags, IndoorBikeDataFlags.AverageSpeedPresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort speed))
                {
                    return false;
                }

                averageSpeed = speed / SpeedUnitsPerKmh;
            }

            if (Has(flags, IndoorBikeDataFlags.InstantaneousCadencePresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort cadence))
                {
                    return false;
                }

                instantaneousCadence = cadence / CadenceUnitsPerRpm;
            }

            if (Has(flags, IndoorBikeDataFlags.AverageCadencePresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort cadence))
                {
                    return false;
                }

                averageCadence = cadence / CadenceUnitsPerRpm;
            }

            if (Has(flags, IndoorBikeDataFlags.TotalDistancePresent))
            {
                if (!WireFormat.TryReadUInt24Le(data, ref offset, out int distance))
                {
                    return false;
                }

                totalDistance = distance;
            }

            if (Has(flags, IndoorBikeDataFlags.ResistanceLevelPresent))
            {
                if (!WireFormat.TryReadInt16Le(data, ref offset, out short level))
                {
                    return false;
                }

                resistanceLevel = level;
            }

            if (Has(flags, IndoorBikeDataFlags.InstantaneousPowerPresent))
            {
                if (!WireFormat.TryReadInt16Le(data, ref offset, out short power))
                {
                    return false;
                }

                instantaneousPower = power;
            }

            if (Has(flags, IndoorBikeDataFlags.AveragePowerPresent))
            {
                if (!WireFormat.TryReadInt16Le(data, ref offset, out short power))
                {
                    return false;
                }

                averagePower = power;
            }

            if (Has(flags, IndoorBikeDataFlags.ExpendedEnergyPresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort total)
                    || !WireFormat.TryReadUInt16Le(data, ref offset, out ushort perHour)
                    || !WireFormat.TryReadUInt8(data, ref offset, out byte perMinute))
                {
                    return false;
                }

                totalEnergy = total;
                energyPerHour = perHour;
                energyPerMinute = perMinute;
            }

            if (Has(flags, IndoorBikeDataFlags.HeartRatePresent))
            {
                if (!WireFormat.TryReadUInt8(data, ref offset, out byte bpm))
                {
                    return false;
                }

                heartRate = bpm;
            }

            if (Has(flags, IndoorBikeDataFlags.MetabolicEquivalentPresent))
            {
                if (!WireFormat.TryReadUInt8(data, ref offset, out byte met))
                {
                    return false;
                }

                metabolicEquivalent = met / MetabolicEquivalentUnits;
            }

            if (Has(flags, IndoorBikeDataFlags.ElapsedTimePresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort seconds))
                {
                    return false;
                }

                elapsedTime = seconds;
            }

            if (Has(flags, IndoorBikeDataFlags.RemainingTimePresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort seconds))
                {
                    return false;
                }

                remainingTime = seconds;
            }

            result = new IndoorBikeData(
                flags,
                instantaneousSpeed,
                averageSpeed,
                instantaneousCadence,
                averageCadence,
                totalDistance,
                resistanceLevel,
                instantaneousPower,
                averagePower,
                totalEnergy,
                energyPerHour,
                energyPerMinute,
                heartRate,
                metabolicEquivalent,
                elapsedTime,
                remainingTime);
            return true;
        }

        private static bool Has(IndoorBikeDataFlags flags, IndoorBikeDataFlags flag)
        {
            return (flags & flag) != 0;
        }
    }
}
