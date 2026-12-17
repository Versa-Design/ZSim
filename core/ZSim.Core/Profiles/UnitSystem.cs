#nullable enable
namespace ZSim.Core.Profiles
{
    /// <summary>How a rider reads distances, speeds, heights and weights.</summary>
    public enum UnitSystem
    {
        /// <summary>km, km/h, m, kg.</summary>
        Metric = 0,

        /// <summary>mi, mph, ft, lb.</summary>
        Imperial = 1,
    }

    /// <summary>
    /// Conversions for the screens: the ride works in SI units and only the numbers shown change. Exact factors
    /// (international mile, foot and pound).
    /// </summary>
    public static class Units
    {
        public const double MetresPerMile = 1609.344;
        public const double MetresPerFoot = 0.3048;
        public const double KilogramsPerPound = 0.45359237;

        /// <summary>A long distance: km or mi.</summary>
        public static double Distance(double metres, UnitSystem units)
        {
            return units == UnitSystem.Imperial ? metres / MetresPerMile : metres / 1000.0;
        }

        public static string DistanceUnit(UnitSystem units)
        {
            return units == UnitSystem.Imperial ? "mi" : "km";
        }

        /// <summary>A speed: km/h or mph.</summary>
        public static double Speed(double metresPerSecond, UnitSystem units)
        {
            return units == UnitSystem.Imperial ? metresPerSecond * 3600.0 / MetresPerMile : metresPerSecond * 3.6;
        }

        public static string SpeedUnit(UnitSystem units)
        {
            return units == UnitSystem.Imperial ? "mph" : "km/h";
        }

        /// <summary>An elevation or climb: m or ft.</summary>
        public static double Height(double metres, UnitSystem units)
        {
            return units == UnitSystem.Imperial ? metres / MetresPerFoot : metres;
        }

        public static string HeightUnit(UnitSystem units)
        {
            return units == UnitSystem.Imperial ? "ft" : "m";
        }

        /// <summary>A body weight: kg or lb.</summary>
        public static double Weight(double kilograms, UnitSystem units)
        {
            return units == UnitSystem.Imperial ? kilograms / KilogramsPerPound : kilograms;
        }

        /// <summary>A weight typed in the rider's units, back to kilograms.</summary>
        public static double WeightToKilograms(double value, UnitSystem units)
        {
            return units == UnitSystem.Imperial ? value * KilogramsPerPound : value;
        }

        public static string WeightUnit(UnitSystem units)
        {
            return units == UnitSystem.Imperial ? "lb" : "kg";
        }
    }
}
