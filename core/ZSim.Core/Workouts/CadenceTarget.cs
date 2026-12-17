#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Workouts
{
    /// <summary>A cadence target in rpm: one value (<see cref="Exact"/>) or a range (<see cref="Range"/>).</summary>
    public readonly struct CadenceTarget : IEquatable<CadenceTarget>
    {
        /// <summary>Highest cadence a target may ask for.</summary>
        public const int MaxRpm = 250;

        private CadenceTarget(int lowRpm, int highRpm)
        {
            LowRpm = lowRpm;
            HighRpm = highRpm;
        }

        public int LowRpm { get; }

        public int HighRpm { get; }

        public bool IsRange
        {
            get { return HighRpm != LowRpm; }
        }

        public double MidRpm
        {
            get { return 0.5 * (LowRpm + HighRpm); }
        }

        public static CadenceTarget Exact(int rpm)
        {
            return Range(rpm, rpm);
        }

        public static CadenceTarget Range(int lowRpm, int highRpm)
        {
            if (lowRpm < 1 || highRpm > MaxRpm || lowRpm > highRpm)
            {
                throw new ArgumentOutOfRangeException(nameof(lowRpm), "A cadence target needs 1 <= low <= high <= " + MaxRpm + " rpm, not " + lowRpm + " to " + highRpm + ".");
            }

            return new CadenceTarget(lowRpm, highRpm);
        }

        /// <summary>True when <paramref name="rpm"/> is inside the target (a single value only accepts itself, within half an rpm).</summary>
        public bool Contains(double rpm)
        {
            return rpm >= LowRpm - 0.5 && rpm <= HighRpm + 0.5;
        }

        public bool Equals(CadenceTarget other)
        {
            return LowRpm == other.LowRpm && HighRpm == other.HighRpm;
        }

        public override bool Equals(object? obj)
        {
            return obj is CadenceTarget other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (LowRpm * 397) ^ HighRpm;
        }

        public static bool operator ==(CadenceTarget left, CadenceTarget right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(CadenceTarget left, CadenceTarget right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            return IsRange
                ? LowRpm.ToString(CultureInfo.InvariantCulture) + "-" + HighRpm.ToString(CultureInfo.InvariantCulture) + " rpm"
                : LowRpm.ToString(CultureInfo.InvariantCulture) + " rpm";
        }
    }
}
