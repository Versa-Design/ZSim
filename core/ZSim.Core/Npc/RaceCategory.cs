#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// Difficulty of an instant race field relative to the player's FTP: A is a field clearly
    /// stronger than the player, C a field around the player's level, E an easy one.
    /// </summary>
    public enum RaceCategory
    {
        A = 0,
        B = 1,
        C = 2,
        D = 3,
        E = 4,
    }

    /// <summary>The FTP range of a category as multiples of the reference (player) FTP in W/kg.</summary>
    public readonly struct RaceCategoryBand
    {
        public RaceCategoryBand(double minFactor, double maxFactor)
        {
            if (!(minFactor > 0.0 && maxFactor >= minFactor))
            {
                throw new ArgumentOutOfRangeException(nameof(maxFactor), maxFactor, "The band must be positive and ordered.");
            }

            MinFactor = minFactor;
            MaxFactor = maxFactor;
        }

        public double MinFactor { get; }

        public double MaxFactor { get; }

        public double CentreFactor
        {
            get { return 0.5 * (MinFactor + MaxFactor); }
        }

        public bool Contains(double factor)
        {
            return factor >= MinFactor && factor <= MaxFactor;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.00}-{1:0.00} x reference FTP", MinFactor, MaxFactor);
        }
    }
}
