#nullable enable
using System;

namespace ZSim.Core.Protocol.CyclingPower
{
    /// <summary>
    /// Decoder for the Cycling Power Measurement characteristic (0x2A63), Cycling Power Service v1.1 section 3.2,
    /// plus the cadence helper that the ZBike's lack of a cadence field calls for. Fields are decoded from the flags
    /// word, so a generic power meter decodes as well; the ZBike always sends flags 0x0030 in a 14-octet frame.
    /// Little-endian.
    /// </summary>
    public static class CyclingPowerMeasurementCodec
    {
        public const ushort CharacteristicUuid = CyclingPowerUuids.Measurement;

        /// <summary>Wire units per percent of pedal power balance (resolution 0.5 %).</summary>
        public const double PedalPowerBalanceUnitsPerPercent = 2.0;

        /// <summary>Wire units per N.m of torque (resolution 1/32 N.m).</summary>
        public const double TorqueUnitsPerNm = 32.0;

        /// <summary>Wire units per second of the Last Wheel Event Time (1/2048 s).</summary>
        public const double WheelEventTimeUnitsPerSecond = 2048.0;

        /// <summary>Wire units per second of the Last Crank Event Time (1/1024 s).</summary>
        public const double CrankEventTimeUnitsPerSecond = 1024.0;

        /// <summary>
        /// Flywheel revolutions the ZBike Infinity reports per crank revolution. Its
        /// "wheel" revolutions are flywheel revolutions: cumulative crank revolutions x 9.0.
        /// </summary>
        public const double InfinityFlywheelRevolutionsPerCrankRevolution = 9.0;

        /// <summary>
        /// Flywheel revolutions the ZBike 2.0 reports per crank revolution, crank x 7.5.
        /// </summary>
        public const double ZBike20FlywheelRevolutionsPerCrankRevolution = 7.5;

        /// <summary>Decodes a frame or throws <see cref="ProtocolFormatException"/> when it is shorter than its flags require.</summary>
        public static CyclingPowerMeasurement Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out CyclingPowerMeasurement result))
            {
                throw new ProtocolFormatException("Cycling Power Measurement: a frame of " + data.Length + " octets is shorter than its flags require.");
            }

            return result;
        }

        /// <summary>Decodes a frame; false when it is shorter than its flags require. Trailing octets are ignored.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out CyclingPowerMeasurement result)
        {
            result = default;
            int offset = 0;
            if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort rawFlags)
                || !WireFormat.TryReadInt16Le(data, ref offset, out short power))
            {
                return false;
            }

            var flags = (CyclingPowerMeasurementFlags)rawFlags;
            double? pedalPowerBalance = null;
            double? accumulatedTorque = null;
            uint? wheelRevolutions = null;
            ushort? wheelEventTime = null;
            ushort? crankRevolutions = null;
            ushort? crankEventTime = null;
            int? maximumForce = null;
            int? minimumForce = null;
            double? maximumTorque = null;
            double? minimumTorque = null;
            int? topDeadSpot = null;
            int? bottomDeadSpot = null;
            int? accumulatedEnergy = null;

            if (Has(flags, CyclingPowerMeasurementFlags.PedalPowerBalancePresent))
            {
                if (!WireFormat.TryReadUInt8(data, ref offset, out byte balance))
                {
                    return false;
                }

                pedalPowerBalance = balance / PedalPowerBalanceUnitsPerPercent;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.AccumulatedTorquePresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort torque))
                {
                    return false;
                }

                accumulatedTorque = torque / TorqueUnitsPerNm;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.WheelRevolutionDataPresent))
            {
                if (!WireFormat.TryReadUInt32Le(data, ref offset, out uint revolutions)
                    || !WireFormat.TryReadUInt16Le(data, ref offset, out ushort eventTime))
                {
                    return false;
                }

                wheelRevolutions = revolutions;
                wheelEventTime = eventTime;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.CrankRevolutionDataPresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort revolutions)
                    || !WireFormat.TryReadUInt16Le(data, ref offset, out ushort eventTime))
                {
                    return false;
                }

                crankRevolutions = revolutions;
                crankEventTime = eventTime;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.ExtremeForceMagnitudesPresent))
            {
                if (!WireFormat.TryReadInt16Le(data, ref offset, out short maximum)
                    || !WireFormat.TryReadInt16Le(data, ref offset, out short minimum))
                {
                    return false;
                }

                maximumForce = maximum;
                minimumForce = minimum;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.ExtremeTorqueMagnitudesPresent))
            {
                if (!WireFormat.TryReadInt16Le(data, ref offset, out short maximum)
                    || !WireFormat.TryReadInt16Le(data, ref offset, out short minimum))
                {
                    return false;
                }

                maximumTorque = maximum / TorqueUnitsPerNm;
                minimumTorque = minimum / TorqueUnitsPerNm;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.ExtremeAnglesPresent))
            {
                // Two 12-bit angles in three octets. Skipped, not interpreted: no device ZSim talks to sends them, no vector
                // or firmware pins the packing, and Zycle's own TFT client reads it differently from the GATT convention.
                if (!WireFormat.TryReadUInt24Le(data, ref offset, out _))
                {
                    return false;
                }
            }

            if (Has(flags, CyclingPowerMeasurementFlags.TopDeadSpotAnglePresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort angle))
                {
                    return false;
                }

                topDeadSpot = angle;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.BottomDeadSpotAnglePresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort angle))
                {
                    return false;
                }

                bottomDeadSpot = angle;
            }

            if (Has(flags, CyclingPowerMeasurementFlags.AccumulatedEnergyPresent))
            {
                if (!WireFormat.TryReadUInt16Le(data, ref offset, out ushort energy))
                {
                    return false;
                }

                accumulatedEnergy = energy;
            }

            result = new CyclingPowerMeasurement(
                flags,
                power,
                pedalPowerBalance,
                accumulatedTorque,
                wheelRevolutions,
                wheelEventTime,
                crankRevolutions,
                crankEventTime,
                maximumForce,
                minimumForce,
                maximumTorque,
                minimumTorque,
                topDeadSpot,
                bottomDeadSpot,
                accumulatedEnergy);
            return true;
        }

        /// <summary>
        /// Cadence in rpm from two successive frames that both carry crank revolution data; null when either lacks it
        /// or when the crank event time did not change. See the four-argument overload for the arithmetic.
        /// </summary>
        public static double? CadenceFromCrankRevolutions(in CyclingPowerMeasurement previous, in CyclingPowerMeasurement current)
        {
            if (!previous.HasCrankRevolutionData || !current.HasCrankRevolutionData)
            {
                return null;
            }

            return CadenceFromCrankRevolutions(
                previous.CumulativeCrankRevolutions.GetValueOrDefault(),
                previous.LastCrankEventTime.GetValueOrDefault(),
                current.CumulativeCrankRevolutions.GetValueOrDefault(),
                current.LastCrankEventTime.GetValueOrDefault());
        }

        /// <summary>
        /// Cadence in rpm from the crank revolution data of two successive frames: the revolutions counted between
        /// them divided by the time between their last crank events (units of 1/1024 s). Both differences use
        /// unsigned 16-bit wrap-around, so a counter or a timestamp that rolled over between the frames is handled.
        /// Returns null when the crank event time did not change, which is what the sensor sends when no crank event
        /// happened since the previous frame (the rider stopped, or the frame is a repeat): such a pair carries no
        /// cadence information and the caller keeps its previous value or lets it time out.
        /// </summary>
        /// <remarks>
        /// Two frames more than 64 s apart cannot be told from a shorter gap (the timestamp wraps every 64 s), and a
        /// counter that was reset (the bike rebooted) looks like a wrap: callers apply their own plausibility limit,
        /// as for any derived cadence. FTMS Indoor Bike Data carries the cadence directly and is preferred.
        /// </remarks>
        public static double? CadenceFromCrankRevolutions(ushort previousRevolutions, ushort previousEventTime, ushort currentRevolutions, ushort currentEventTime)
        {
            ushort revolutions = unchecked((ushort)(currentRevolutions - previousRevolutions));
            ushort eventTime = unchecked((ushort)(currentEventTime - previousEventTime));
            if (eventTime == 0)
            {
                return null;
            }

            return revolutions * 60.0 * CrankEventTimeUnitsPerSecond / eventTime;
        }

        private static bool Has(CyclingPowerMeasurementFlags flags, CyclingPowerMeasurementFlags flag)
        {
            return (flags & flag) != 0;
        }
    }
}
