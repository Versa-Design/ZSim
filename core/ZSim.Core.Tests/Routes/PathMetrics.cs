#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Measurements on the shape of a route used by the generator tests.</summary>
    internal static class PathMetrics
    {
        /// <summary>Compass heading in degrees of every step (sample i to i + 1).</summary>
        public static double[] StepHeadingsDeg(RouteTrack route)
        {
            var headings = new double[route.SampleCount - 1];
            for (int i = 0; i < headings.Length; i++)
            {
                RouteSample a = route.GetSample(i);
                RouteSample b = route.GetSample(i + 1);
                headings[i] = Math.Atan2(b.X - a.X, b.Z - a.Z) * 180.0 / Math.PI;
            }

            return headings;
        }

        /// <summary>The signed difference of two headings in degrees, in (-180, 180].</summary>
        public static double Difference(double toDeg, double fromDeg)
        {
            double d = toDeg - fromDeg;
            while (d > 180.0)
            {
                d -= 360.0;
            }

            while (d <= -180.0)
            {
                d += 360.0;
            }

            return d;
        }

        /// <summary>
        /// Counts the hairpins: turns of at least <paramref name="minTurnDeg"/> degrees completed within
        /// <paramref name="windowM"/> metres of road. Returns the route distance where each begins.
        /// </summary>
        public static List<double> Hairpins(RouteTrack route, double minTurnDeg = 150.0, double windowM = 150.0)
        {
            double[] headings = StepHeadingsDeg(route);
            var found = new List<double>();
            int start = 0;
            while (start < headings.Length - 1)
            {
                int end = start;
                while (end < headings.Length - 1 && route.GetSample(end).S - route.GetSample(start).S < windowM)
                {
                    end++;
                }

                if (Math.Abs(Difference(headings[end], headings[start])) >= minTurnDeg)
                {
                    found.Add(route.GetSample(start).S);
                    start = end;
                }
                else
                {
                    start++;
                }
            }

            return found;
        }

        /// <summary>
        /// The smallest distance in metres between two samples that are more than <paramref name="minSeparationM"/> apart along the road:
        /// how close the road comes to itself.
        /// </summary>
        public static double MinimumClearance(RouteTrack route, double minSeparationM)
        {
            double best = double.MaxValue;
            for (int i = 0; i < route.SampleCount; i++)
            {
                RouteSample a = route.GetSample(i);
                for (int j = i + 1; j < route.SampleCount; j++)
                {
                    RouteSample b = route.GetSample(j);
                    if (b.S - a.S <= minSeparationM)
                    {
                        continue;
                    }

                    double dx = a.X - b.X;
                    double dz = a.Z - b.Z;
                    best = Math.Min(best, Math.Sqrt((dx * dx) + (dz * dz)));
                }
            }

            return best;
        }
    }
}
