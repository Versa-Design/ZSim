#nullable enable
using System;
using System.Globalization;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Trainer
{
    /// <summary>
    /// One Set Indoor Bike Simulation command as the bike will receive it, already quantised to the wire
    /// resolution: grade 0.01 %, wind 0.001 m/s, Crr 0.0001, Cw 0.01 kg/m (FTMS op code 0x11). Comparing commands therefore
    /// compares exactly what the bike would see.
    /// </summary>
    public readonly struct SimulationCommand : IEquatable<SimulationCommand>
    {
        /// <summary>Wire units per percent of grade.</summary>
        public const double GradeUnitsPerPercent = 100.0;

        /// <summary>Wire units per m/s of wind.</summary>
        public const double WindUnitsPerMps = 1000.0;

        /// <summary>Wire units per unit of Crr.</summary>
        public const double CrrUnits = 10000.0;

        /// <summary>Wire units per kg/m of Cw.</summary>
        public const double CwUnitsPerKgPerM = 100.0;

        public SimulationCommand(short gradeRaw, short windRaw, byte crrRaw, byte cwRaw)
        {
            GradeRaw = gradeRaw;
            WindRaw = windRaw;
            CrrRaw = crrRaw;
            CwRaw = cwRaw;
        }

        /// <summary>Grade in 0.01 %.</summary>
        public short GradeRaw { get; }

        /// <summary>Wind in 0.001 m/s, positive for a head wind.</summary>
        public short WindRaw { get; }

        /// <summary>Rolling resistance coefficient in 0.0001 units.</summary>
        public byte CrrRaw { get; }

        /// <summary>Wind resistance coefficient byte in 0.01 kg/m, already adapted to the bike generation.</summary>
        public byte CwRaw { get; }

        public double GradePercent
        {
            get { return GradeRaw / GradeUnitsPerPercent; }
        }

        public double WindMps
        {
            get { return WindRaw / WindUnitsPerMps; }
        }

        public double Crr
        {
            get { return CrrRaw / CrrUnits; }
        }

        public double CwKgPerM
        {
            get { return CwRaw / CwUnitsPerKgPerM; }
        }

        /// <summary>
        /// Quantises physical values: grade and wind rounded to the wire resolution and clamped to the SINT16 field,
        /// Crr rounded and clamped to the UINT8 field, Cw from <see cref="CwRawFor"/>. Non-finite values count as 0.
        /// </summary>
        public static SimulationCommand Create(
            double gradePercent,
            double windMps,
            double crr,
            double cdaM2,
            double airDensityKgM3,
            BikeGeneration generation)
        {
            return new SimulationCommand(
                ToInt16(gradePercent * GradeUnitsPerPercent),
                ToInt16(windMps * WindUnitsPerMps),
                CrrRawFor(crr),
                CwRawFor(generation, airDensityKgM3, cdaM2));
        }

        /// <summary>
        /// The Cw byte that makes the bike's aero constant K equal the app's 0.5 x rho x CdA: round(100 x rho x CdA)
        /// on the Infinity (K = 0.5 x Cw x 0.01), round(50 x rho x CdA) on the ZBike 2.0, whose firmware omits the
        /// 1/2 (K = Cw x 0.01, see <see cref="BikeGeneration"/>). Clamped to 0-255; non-finite inputs give 0.
        /// </summary>
        public static byte CwRawFor(BikeGeneration generation, double airDensityKgM3, double cdaM2)
        {
            double unitsPerRhoCda;
            switch (generation)
            {
                case BikeGeneration.Infinity:
                    unitsPerRhoCda = CwUnitsPerKgPerM;
                    break;
                case BikeGeneration.ZBike20:
                    unitsPerRhoCda = CwUnitsPerKgPerM * 0.5;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(generation), generation, "Unknown bike generation.");
            }

            return ToUInt8(unitsPerRhoCda * airDensityKgM3 * cdaM2);
        }

        /// <summary>Crr in 0.0001 units, rounded and clamped to 0-255 (Crr 0.0255 at most); non-finite gives 0.</summary>
        public static byte CrrRawFor(double crr)
        {
            return ToUInt8(crr * CrrUnits);
        }

        /// <summary>The FTMS operands; encoding them reproduces the raw values exactly.</summary>
        public IndoorBikeSimulationParameters ToParameters()
        {
            return IndoorBikeSimulationParameters.FromRaw(WindRaw, GradeRaw, CrrRaw, CwRaw);
        }

        public bool Equals(SimulationCommand other)
        {
            return GradeRaw == other.GradeRaw && WindRaw == other.WindRaw && CrrRaw == other.CrrRaw && CwRaw == other.CwRaw;
        }

        public override bool Equals(object? obj)
        {
            return obj is SimulationCommand other && Equals(other);
        }

        public override int GetHashCode()
        {
            return ((ushort)GradeRaw << 16) ^ (ushort)WindRaw ^ (CrrRaw << 8) ^ (CwRaw << 24);
        }

        public static bool operator ==(SimulationCommand left, SimulationCommand right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(SimulationCommand left, SimulationCommand right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "grade {0:0.00} %, wind {1:0.000} m/s, Crr {2:0.0000} ({3}), Cw {4:0.00} kg/m ({5})",
                GradePercent,
                WindMps,
                Crr,
                CrrRaw,
                CwKgPerM,
                CwRaw);
        }

        private static short ToInt16(double scaled)
        {
            if (double.IsNaN(scaled) || double.IsInfinity(scaled))
            {
                return 0;
            }

            double rounded = Math.Round(scaled, MidpointRounding.AwayFromZero);
            if (rounded < short.MinValue)
            {
                return short.MinValue;
            }

            return rounded > short.MaxValue ? short.MaxValue : (short)rounded;
        }

        private static byte ToUInt8(double scaled)
        {
            if (double.IsNaN(scaled) || double.IsInfinity(scaled))
            {
                return 0;
            }

            double rounded = Math.Round(scaled, MidpointRounding.AwayFromZero);
            if (rounded < byte.MinValue)
            {
                return byte.MinValue;
            }

            return rounded > byte.MaxValue ? byte.MaxValue : (byte)rounded;
        }
    }
}
