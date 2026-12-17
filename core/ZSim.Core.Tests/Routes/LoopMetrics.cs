#nullable enable
using System;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Shape measurements for the themed and looped routes (the open-road ones are in <see cref="PathMetrics"/>).</summary>
    internal static class LoopMetrics
    {
        /// <summary>
        /// How close the road comes to itself: the smallest distance between two samples more than <paramref name="minSeparationM"/>
        /// apart along the road, the distance along a closed loop being measured the short way round.
        /// </summary>
        public static double LoopClearance(RouteTrack route, double minSeparationM)
        {
            double lap = route.LastS;
            bool loop = route.IsClosedLoop;
            double best = double.MaxValue;
            for (int i = 0; i < route.SampleCount; i++)
            {
                RouteSample a = route.GetSample(i);
                for (int j = i + 1; j < route.SampleCount; j++)
                {
                    RouteSample b = route.GetSample(j);
                    double along = b.S - a.S;
                    if (loop)
                    {
                        along = Math.Min(along, lap - along);
                    }

                    if (along <= minSeparationM)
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

        /// <summary>The largest net heading change, in degrees, over any stretch of road no longer than <paramref name="windowM"/>.</summary>
        public static double MaxTurnWithin(RouteTrack route, double windowM)
        {
            double[] headings = PathMetrics.StepHeadingsDeg(route);
            var turned = new double[headings.Length];
            for (int j = 1; j < headings.Length; j++)
            {
                turned[j] = turned[j - 1] + PathMetrics.Difference(headings[j], headings[j - 1]);
            }

            double best = 0.0;
            int end = 0;
            for (int start = 0; start < headings.Length; start++)
            {
                if (end < start)
                {
                    end = start;
                }

                while (end + 1 < headings.Length && route.GetSample(end + 1).S - route.GetSample(start).S <= windowM)
                {
                    end++;
                }

                best = Math.Max(best, Math.Abs(turned[end] - turned[start]));
            }

            return best;
        }

        /// <summary>The heading change from the last step of a loop to its first, in degrees: 0 for a seamless finish line.</summary>
        public static double SeamTurnDeg(RouteTrack route)
        {
            double[] headings = PathMetrics.StepHeadingsDeg(route);
            return PathMetrics.Difference(headings[0], headings[headings.Length - 1]);
        }
    }
}
