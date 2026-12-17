#nullable enable
using System;

namespace ZSim.Core.Fit
{
    /// <summary>
    /// Conversions between physical units and the scaled integers the FIT Profile stores. Encoders round to the nearest
    /// integer (halves away from zero) and clamp to the representable range, one below the "invalid" value; a value that
    /// is not a number becomes the invalid value so that readers treat the field as absent.
    /// </summary>
    public static class FitScaling
    {
        /// <summary>record.speed, lap/session avg_speed and max_speed: uint16, 1000 per m/s.</summary>
        public const double SpeedScale = 1000.0;

        /// <summary>record.distance, lap/session total_distance: uint32, 100 per m.</summary>
        public const double DistanceScale = 100.0;

        /// <summary>record.altitude: uint16 holding (metres + 500) * 5.</summary>
        public const double AltitudeScale = 5.0;

        public const double AltitudeOffset = 500.0;

        /// <summary>record.grade: sint16, 100 per percent.</summary>
        public const double GradeScale = 100.0;

        /// <summary>lap/session/activity times: uint32, 1000 per second.</summary>
        public const double TimeScale = 1000.0;

        /// <summary>session.training_stress_score: uint16, 10 per point.</summary>
        public const double TrainingStressScale = 10.0;

        /// <summary>session.intensity_factor: uint16, 1000 per unit.</summary>
        public const double IntensityFactorScale = 1000.0;

        public const byte InvalidUInt8 = 0xFF;
        public const ushort InvalidUInt16 = 0xFFFF;
        public const uint InvalidUInt32 = 0xFFFFFFFF;
        public const short InvalidSInt16 = 0x7FFF;

        public static ushort EncodeSpeed(double metresPerSecond)
        {
            return ToUInt16(metresPerSecond * SpeedScale);
        }

        public static double DecodeSpeed(ushort raw)
        {
            return raw / SpeedScale;
        }

        public static uint EncodeDistance(double metres)
        {
            return ToUInt32(metres * DistanceScale);
        }

        public static double DecodeDistance(uint raw)
        {
            return raw / DistanceScale;
        }

        public static ushort EncodeAltitude(double metres)
        {
            return ToUInt16((metres + AltitudeOffset) * AltitudeScale);
        }

        public static double DecodeAltitude(ushort raw)
        {
            return (raw / AltitudeScale) - AltitudeOffset;
        }

        public static short EncodeGrade(double percent)
        {
            return ToSInt16(percent * GradeScale);
        }

        public static double DecodeGrade(short raw)
        {
            return raw / GradeScale;
        }

        public static uint EncodeTime(double seconds)
        {
            return ToUInt32(seconds * TimeScale);
        }

        public static double DecodeTime(uint raw)
        {
            return raw / TimeScale;
        }

        /// <summary>Rounds to a whole number and clamps to 0..254 (255 is the invalid value of uint8).</summary>
        public static byte ToUInt8(double value)
        {
            return ClampToUnsigned(value, 254) is ulong v ? (byte)v : InvalidUInt8;
        }

        /// <summary>Rounds to a whole number and clamps to 0..65534 (65535 is the invalid value of uint16).</summary>
        public static ushort ToUInt16(double value)
        {
            return ClampToUnsigned(value, 65534) is ulong v ? (ushort)v : InvalidUInt16;
        }

        /// <summary>Rounds to a whole number and clamps to 0..4294967294 (the maximum is the invalid value of uint32).</summary>
        public static uint ToUInt32(double value)
        {
            return ClampToUnsigned(value, 4294967294) is ulong v ? (uint)v : InvalidUInt32;
        }

        /// <summary>Rounds to a whole number and clamps to -32768..32766 (32767 is the invalid value of sint16).</summary>
        public static short ToSInt16(double value)
        {
            if (double.IsNaN(value))
            {
                return InvalidSInt16;
            }

            double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
            if (rounded < short.MinValue)
            {
                return short.MinValue;
            }

            if (rounded > short.MaxValue - 1)
            {
                return short.MaxValue - 1;
            }

            return (short)rounded;
        }

        private static ulong? ClampToUnsigned(double value, ulong max)
        {
            if (double.IsNaN(value))
            {
                return null;
            }

            double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
            if (rounded <= 0)
            {
                return 0;
            }

            if (rounded >= max)
            {
                return max;
            }

            return (ulong)rounded;
        }
    }
}
