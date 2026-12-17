#nullable enable
using System;

namespace ZSim.Core.Routes.Library
{
    /// <summary>
    /// The 1-to-5 difficulty of a route the library knows nothing else about (an imported file), from a climb index in the spirit
    /// of the Fiets index: <c>ascent^2 / (10 length) + max(0, (highest point - 1000) / 1000) + length / 40 km</c>, with ascent,
    /// length and elevation in metres. 1 below 2 points, 2 from 2, 3 from 4, 4 from 7, 5 from 11: a flat 15 km city loop scores
    /// about 0.4 (1), Alpe d'Huez about 10 (4), Mortirolo or Zoncolan about 15 (5). The built-in routes carry authored
    /// difficulties, which the tests keep within one step of this estimate.
    /// </summary>
    public static class RouteDifficulty
    {
        /// <summary>The climb index described above.</summary>
        public static double Score(double lengthM, double ascentM, double highestElevationM)
        {
            if (!(lengthM > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(lengthM), lengthM, "The length must be positive.");
            }

            double ascent = Math.Max(0.0, ascentM);
            return ((ascent * ascent) / (10.0 * lengthM)) + Math.Max(0.0, (highestElevationM - 1000.0) / 1000.0) + (lengthM / 40000.0);
        }

        /// <summary>The difficulty, 1 to 5, of a route of this length, climbing and highest point.</summary>
        public static int Estimate(double lengthM, double ascentM, double highestElevationM)
        {
            double score = Score(lengthM, ascentM, highestElevationM);
            if (score >= 11.0)
            {
                return 5;
            }

            if (score >= 7.0)
            {
                return 4;
            }

            if (score >= 4.0)
            {
                return 3;
            }

            return score >= 2.0 ? 2 : 1;
        }

        /// <summary>The difficulty of a route from its length, ascent and highest sample.</summary>
        public static int Estimate(RouteTrack route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            double highest = double.NegativeInfinity;
            foreach (RouteSample sample in route.Samples)
            {
                highest = Math.Max(highest, sample.Y);
            }

            return Estimate(route.LengthM, route.AscentM, highest);
        }
    }
}
