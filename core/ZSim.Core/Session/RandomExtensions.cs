#nullable enable
using System;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Derived draws over an <see cref="IRandomSource"/>. Each method consumes a fixed number of 64-bit values
    /// (documented per method), so the sequence of calls, not their outcomes, decides what a later call returns.
    /// </summary>
    public static class RandomExtensions
    {
        private const double UnitScale = 1.0 / 9007199254740992.0; // 2^-53

        /// <summary>Uniform double in [0, 1) with 53 random bits; one draw.</summary>
        public static double NextDouble(this IRandomSource random)
        {
            return (random.NextUInt64() >> 11) * UnitScale;
        }

        /// <summary>Uniform double in [<paramref name="min"/>, <paramref name="max"/>); one draw.</summary>
        public static double NextRange(this IRandomSource random, double min, double max)
        {
            if (!(max >= min))
            {
                throw new ArgumentOutOfRangeException(nameof(max), max, "The maximum must not be below the minimum.");
            }

            return min + ((max - min) * random.NextDouble());
        }

        /// <summary>Uniform integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>); one draw.</summary>
        public static int NextInt(this IRandomSource random, int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), maxExclusive, "The range is empty.");
            }

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)(random.NextUInt64() % range));
        }

        /// <summary>True with probability <paramref name="probability"/>; one draw.</summary>
        public static bool NextBool(this IRandomSource random, double probability)
        {
            return random.NextDouble() < probability;
        }

        /// <summary>
        /// Standard normal deviate (Box-Muller, cosine branch only, so no hidden state between calls); two draws.
        /// </summary>
        public static double NextGaussian(this IRandomSource random)
        {
            double u1 = 1.0 - random.NextDouble(); // (0, 1]: the logarithm stays finite
            double u2 = random.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        /// <summary>Normal deviate with the given mean and standard deviation; two draws.</summary>
        public static double NextGaussian(this IRandomSource random, double mean, double standardDeviation)
        {
            return mean + (standardDeviation * random.NextGaussian());
        }
    }
}
