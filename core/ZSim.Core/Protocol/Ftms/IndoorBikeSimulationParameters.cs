#nullable enable
using System;
using System.Buffers.Binary;
using System.Globalization;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// The operands of Set Indoor Bike Simulation Parameters (control point op code 0x11) and of the
    /// Fitness Machine Status frame 0x12 that echoes them: wind speed, grade, rolling resistance and
    /// wind resistance coefficient (FTMS v1.0 section 4.16.2.18).
    /// </summary>
    /// <remarks>
    /// Wire format, six octets: wind SINT16 (0.001 m/s), grade SINT16 (0.01 %), Crr UINT8 (0.0001),
    /// Cw UINT8 (0.01 kg/m); the 16-bit fields are little-endian.
    /// How the bikes use them: the Infinity converts wind to km/h, keeps the grade in %, Crr as is, and
    /// derives its aero constant K = 0.5 x Cw x 0.01; the ZBike 2.0 uses
    /// K = Cw x 0.01, twice the drag for the same Cw. That difference belongs to
    /// the device layer (the bike's capabilities), not to this codec.
    /// </remarks>
    public readonly struct IndoorBikeSimulationParameters
    {
        /// <summary>Length of the encoded operands in octets.</summary>
        public const int WireLength = 6;

        /// <summary>Wire units per m/s of wind speed (resolution 0.001 m/s).</summary>
        public const double WindSpeedUnitsPerMps = 1000.0;

        /// <summary>Wire units per percent of grade (resolution 0.01 %).</summary>
        public const double GradeUnitsPerPercent = 100.0;

        /// <summary>Wire units per unit of Crr (resolution 0.0001).</summary>
        public const double CrrUnits = 10000.0;

        /// <summary>Wire units per kg/m of Cw (resolution 0.01 kg/m).</summary>
        public const double CwUnitsPerKgPerM = 100.0;

        public IndoorBikeSimulationParameters(double windSpeedMps, double gradePercent, double crr, double cwKgPerM)
        {
            WindSpeedMps = windSpeedMps;
            GradePercent = gradePercent;
            Crr = crr;
            CwKgPerM = cwKgPerM;
        }

        /// <summary>Wind speed in m/s; positive is a head wind.</summary>
        public double WindSpeedMps { get; }

        /// <summary>Road grade in percent; negative is a descent.</summary>
        public double GradePercent { get; }

        /// <summary>Coefficient of rolling resistance (unitless).</summary>
        public double Crr { get; }

        /// <summary>Wind resistance coefficient in kg/m (air density x frontal area x drag coefficient).</summary>
        public double CwKgPerM { get; }

        /// <summary>Builds the parameters from the raw wire values.</summary>
        public static IndoorBikeSimulationParameters FromRaw(short windSpeed, short grade, byte crr, byte cw)
        {
            return new IndoorBikeSimulationParameters(
                windSpeed / WindSpeedUnitsPerMps,
                grade / GradeUnitsPerPercent,
                crr / CrrUnits,
                cw / CwUnitsPerKgPerM);
        }

        /// <summary>Reads the six operand octets; false when <paramref name="source"/> holds fewer than six.</summary>
        public static bool TryReadFrom(ReadOnlySpan<byte> source, out IndoorBikeSimulationParameters parameters)
        {
            if (source.Length < WireLength)
            {
                parameters = default;
                return false;
            }

            parameters = FromRaw(
                BinaryPrimitives.ReadInt16LittleEndian(source),
                BinaryPrimitives.ReadInt16LittleEndian(source.Slice(2)),
                source[4],
                source[5]);
            return true;
        }

        /// <summary>
        /// Writes the six operand octets. Values are rounded to the wire resolution; a value that does not
        /// fit its field throws <see cref="ArgumentOutOfRangeException"/> (nothing is clamped silently).
        /// </summary>
        public void WriteTo(Span<byte> destination)
        {
            if (destination.Length < WireLength)
            {
                throw new ArgumentException("The destination must hold at least " + WireLength + " octets.", nameof(destination));
            }

            short wind = ToInt16(WindSpeedMps, WindSpeedUnitsPerMps, nameof(WindSpeedMps));
            short grade = ToInt16(GradePercent, GradeUnitsPerPercent, nameof(GradePercent));
            byte crr = ToUInt8(Crr, CrrUnits, nameof(Crr));
            byte cw = ToUInt8(CwKgPerM, CwUnitsPerKgPerM, nameof(CwKgPerM));

            BinaryPrimitives.WriteInt16LittleEndian(destination, wind);
            BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(2), grade);
            destination[4] = crr;
            destination[5] = cw;
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "wind {0:0.000} m/s, grade {1:0.00} %, Crr {2:0.0000}, Cw {3:0.00} kg/m",
                WindSpeedMps,
                GradePercent,
                Crr,
                CwKgPerM);
        }

        private static short ToInt16(double value, double unitsPerValue, string name)
        {
            double scaled = Math.Round(value * unitsPerValue, MidpointRounding.AwayFromZero);
            if (double.IsNaN(scaled) || scaled < short.MinValue || scaled > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(name, value, name + " does not fit a signed 16-bit field at resolution 1/" + unitsPerValue.ToString(CultureInfo.InvariantCulture) + ".");
            }

            return (short)scaled;
        }

        private static byte ToUInt8(double value, double unitsPerValue, string name)
        {
            double scaled = Math.Round(value * unitsPerValue, MidpointRounding.AwayFromZero);
            if (double.IsNaN(scaled) || scaled < byte.MinValue || scaled > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(name, value, name + " does not fit an unsigned 8-bit field at resolution 1/" + unitsPerValue.ToString(CultureInfo.InvariantCulture) + ".");
            }

            return (byte)scaled;
        }
    }
}
