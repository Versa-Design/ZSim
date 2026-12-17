#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Workouts
{
    public enum PowerUnit
    {
        /// <summary>The value is a fraction of the rider's FTP (0.75 is 75 %), as in .zwo workout files.</summary>
        FractionOfFtp = 0,

        /// <summary>The value is an absolute power in watts, independent of FTP (used by the ramp test, which starts at 100 W).</summary>
        Watts = 1,
    }

    /// <summary>A power target: a fraction of FTP, or absolute watts.</summary>
    public readonly struct PowerTarget : IEquatable<PowerTarget>
    {
        public PowerTarget(double value, PowerUnit unit)
        {
            Value = value;
            Unit = unit;
        }

        /// <summary>The fraction of FTP or the watts, depending on <see cref="Unit"/>.</summary>
        public double Value { get; }

        public PowerUnit Unit { get; }

        public bool IsAbsolute
        {
            get { return Unit == PowerUnit.Watts; }
        }

        /// <summary>A target as a fraction of FTP: 0.75 is 75 % of FTP.</summary>
        public static PowerTarget Fraction(double fractionOfFtp)
        {
            return new PowerTarget(fractionOfFtp, PowerUnit.FractionOfFtp);
        }

        /// <summary>A target as a percentage of FTP: 75 is 75 % of FTP.</summary>
        public static PowerTarget Percent(double percentOfFtp)
        {
            return new PowerTarget(percentOfFtp / 100.0, PowerUnit.FractionOfFtp);
        }

        /// <summary>A target in watts.</summary>
        public static PowerTarget Absolute(double watts)
        {
            return new PowerTarget(watts, PowerUnit.Watts);
        }

        /// <summary>The target in watts for a rider whose FTP is <paramref name="ftpW"/> (absolute targets ignore it).</summary>
        public double ToWatts(double ftpW)
        {
            return IsAbsolute ? Value : Value * ftpW;
        }

        /// <summary>The target as a fraction of FTP (absolute targets are divided by <paramref name="ftpW"/>, which must be positive).</summary>
        public double ToFraction(double ftpW)
        {
            if (!IsAbsolute)
            {
                return Value;
            }

            if (!(ftpW > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(ftpW), "An absolute power needs a positive FTP to become a fraction of it.");
            }

            return Value / ftpW;
        }

        public bool Equals(PowerTarget other)
        {
            return Value.Equals(other.Value) && Unit == other.Unit;
        }

        public override bool Equals(object? obj)
        {
            return obj is PowerTarget other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (Value.GetHashCode() * 397) ^ (int)Unit;
        }

        public static bool operator ==(PowerTarget left, PowerTarget right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(PowerTarget left, PowerTarget right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            return IsAbsolute
                ? Value.ToString("0.##", CultureInfo.InvariantCulture) + " W"
                : (Value * 100.0).ToString("0.##", CultureInfo.InvariantCulture) + " % FTP";
        }
    }
}
