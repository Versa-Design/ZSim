#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Seeded random routes checked against slow, obviously correct implementations of the same queries.</summary>
    [TestFixture]
    public class RouteFuzzTests
    {
        private static RouteTrack RandomRoute(Random random, int count)
        {
            var samples = new RouteSample[count];
            double s = 0.0;
            double x = random.NextDouble() * 100.0;
            double y = random.NextDouble() * 500.0;
            double z = random.NextDouble() * 100.0;
            double heading = random.NextDouble() * 2.0 * Math.PI;
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    double step = 0.5 + (random.NextDouble() * 4.5);
                    heading += (random.NextDouble() - 0.5) * 0.6;
                    double rise = (random.NextDouble() - 0.5) * 0.6;
                    x += step * Math.Sin(heading);
                    z += step * Math.Cos(heading);
                    y += rise;
                    s += Math.Sqrt((step * step) + (rise * rise));
                }

                double grade = (random.NextDouble() - 0.5) * 24.0;
                RouteSurface surface = (RouteSurface)random.Next(0, 5);
                samples[i] = new RouteSample(s, x, y, z, grade, surface, 3.0 + (random.NextDouble() * 5.0), (random.NextDouble() - 0.5) * 10.0, random.Next(1, 5));
            }

            return new RouteTrack("fuzz", "Fuzz", "w", 1, RouteDirection.Forward, samples);
        }

        [Test]
        public void TheBinarySearchAgreesWithALinearScan()
        {
            var random = new Random(1);
            for (int trial = 0; trial < 30; trial++)
            {
                RouteTrack route = RandomRoute(random, random.Next(2, 400));
                for (int q = 0; q < 300; q++)
                {
                    double s = (random.NextDouble() * (route.LastS + 20.0)) - 10.0;

                    int expected = 0;
                    for (int i = 0; i < route.SampleCount; i++)
                    {
                        if (route.GetSample(i).S <= s)
                        {
                            expected = i;
                        }
                    }

                    Assert.That(route.IndexAtDistance(s), Is.EqualTo(expected), "trial " + trial + ", s = " + s);
                }
            }
        }

        [Test]
        public void PoseAtEverySampleIsThatSample()
        {
            var random = new Random(2);
            for (int trial = 0; trial < 20; trial++)
            {
                RouteTrack route = RandomRoute(random, random.Next(2, 300));
                for (int i = 0; i < route.SampleCount; i++)
                {
                    RouteSample sample = route.GetSample(i);
                    RoutePose pose = route.PoseAt(sample.S);

                    Assert.That(pose.X, Is.EqualTo(sample.X).Within(1e-9), "x, sample " + i);
                    Assert.That(pose.Y, Is.EqualTo(sample.Y).Within(1e-9), "y, sample " + i);
                    Assert.That(pose.Z, Is.EqualTo(sample.Z).Within(1e-9), "z, sample " + i);
                    Assert.That(pose.GradePercent, Is.EqualTo(sample.GradePercent).Within(1e-9), "grade, sample " + i);
                    Assert.That(pose.Surface, Is.EqualTo(sample.Surface), "surface, sample " + i);
                    Assert.That(pose.LaneCount, Is.EqualTo(sample.LaneCount), "lanes, sample " + i);
                    Assert.That(pose.WidthM, Is.EqualTo(sample.WidthM).Within(1e-9), "width, sample " + i);
                    Assert.That(pose.S, Is.EqualTo(sample.S).Within(1e-9), "s, sample " + i);
                }
            }
        }

        [Test]
        public void TheInterpolatedPositionLiesOnTheSegmentBetweenTwoSamples()
        {
            var random = new Random(3);
            for (int trial = 0; trial < 20; trial++)
            {
                RouteTrack route = RandomRoute(random, random.Next(2, 200));
                for (int q = 0; q < 200; q++)
                {
                    double s = random.NextDouble() * route.LastS;
                    int i = Math.Min(route.IndexAtDistance(s), route.SampleCount - 2);
                    RouteSample a = route.GetSample(i);
                    RouteSample b = route.GetSample(i + 1);
                    double u = (s - a.S) / (b.S - a.S);

                    RoutePose pose = route.PoseAt(s);

                    Assert.That(pose.X, Is.EqualTo(a.X + (u * (b.X - a.X))).Within(1e-9));
                    Assert.That(pose.Y, Is.EqualTo(a.Y + (u * (b.Y - a.Y))).Within(1e-9));
                    Assert.That(pose.Z, Is.EqualTo(a.Z + (u * (b.Z - a.Z))).Within(1e-9));
                    Assert.That(pose.GradePercent, Is.InRange(Math.Min(a.GradePercent, b.GradePercent) - 1e-9, Math.Max(a.GradePercent, b.GradePercent) + 1e-9));
                    Assert.That(pose.ForwardX, Is.EqualTo(Math.Sin(pose.HeadingRad)).Within(1e-9));
                    Assert.That(pose.ForwardZ, Is.EqualTo(Math.Cos(pose.HeadingRad)).Within(1e-9));
                    Assert.That((pose.ForwardX * pose.ForwardX) + (pose.ForwardZ * pose.ForwardZ), Is.EqualTo(1.0).Within(1e-9), "unit direction");
                    Assert.That(pose.HeadingRad, Is.InRange(0.0, 2.0 * Math.PI));
                }
            }
        }

        [Test]
        public void TheAverageGradeNeverLeavesTheRangeOfTheGradesItAverages()
        {
            var random = new Random(4);
            for (int trial = 0; trial < 20; trial++)
            {
                RouteTrack route = RandomRoute(random, random.Next(3, 200));
                for (int q = 0; q < 100; q++)
                {
                    double from = random.NextDouble() * route.LastS;
                    double to = from + (random.NextDouble() * 60.0);
                    double average = route.AverageGradeBetween(from, to);

                    int low = route.IndexAtDistance(Math.Min(from, route.LastS));
                    int high = Math.Min(route.SampleCount - 1, route.IndexAtDistance(Math.Min(to, route.LastS)) + 1);
                    IEnumerable<double> grades = Enumerable.Range(low, high - low + 1).Select(i => route.GetSample(i).GradePercent);

                    Assert.That(average, Is.InRange(grades.Min() - 1e-9, grades.Max() + 1e-9), "trial " + trial);
                }
            }
        }

        [Test]
        public void SidewaysOffsetsKeepTheirDistanceFromTheCentreLine()
        {
            var random = new Random(5);
            for (int trial = 0; trial < 20; trial++)
            {
                RouteTrack route = RandomRoute(random, random.Next(2, 200));
                for (int q = 0; q < 100; q++)
                {
                    double s = random.NextDouble() * route.LastS;
                    double offset = (random.NextDouble() - 0.5) * 8.0;
                    RoutePose centre = route.PoseAt(s);
                    RoutePose side = route.PoseAt(s, offset);

                    double dx = side.X - centre.X;
                    double dz = side.Z - centre.Z;
                    double horizontal = Math.Sqrt((dx * dx) + (dz * dz));
                    double expected = Math.Min(Math.Abs(offset), route.LateralLimitAt(s));

                    Assert.That(horizontal, Is.EqualTo(expected).Within(1e-9), "trial " + trial);
                    Assert.That((dx * centre.ForwardX) + (dz * centre.ForwardZ), Is.EqualTo(0.0).Within(1e-9), "perpendicular to the direction of travel");
                    Assert.That(Math.Abs(side.LateralOffsetM), Is.LessThanOrEqualTo(RouteTrack.MaxLateralOffsetM + 1e-12));
                }
            }
        }

        [Test]
        public void ALapPositionIsAlwaysOnTheRouteAndCountsLapsMonotonically()
        {
            var random = new Random(6);
            for (int trial = 0; trial < 20; trial++)
            {
                RouteTrack plain = RandomRoute(random, random.Next(20, 300));
                double a = plain.LastS * random.NextDouble() * 0.5;
                double b = a + (plain.LastS * (0.2 + (random.NextDouble() * 0.3)));
                var route = new RouteTrack(
                    "lap",
                    "Lap",
                    "w",
                    1,
                    RouteDirection.Forward,
                    plain.Samples,
                    segments: new[] { new RouteSegment("lap", SegmentType.Lap, a, Math.Min(b, plain.LastS), "Lap") });

                int previousLap = -2;
                double previousDistance = -1.0;
                for (double d = 0.0; d < plain.LastS * 6.0; d += plain.LastS / 37.0)
                {
                    RouteLapPosition position = route.LapAt(d);

                    Assert.That(position.S, Is.InRange(0.0, route.LastS), "distance " + d);
                    Assert.That(position.LapIndex, Is.GreaterThanOrEqualTo(previousLap), "laps never go back");
                    if (position.LapIndex >= 0)
                    {
                        Assert.That(position.S, Is.InRange(a - 1e-9, Math.Min(b, plain.LastS) + 1e-9), "inside the lap once it has begun");
                        Assert.That(position.LapDistanceM, Is.InRange(-1e-9, position.LapLengthM + 1e-9));
                    }
                    else
                    {
                        Assert.That(position.S, Is.EqualTo(d).Within(1e-9), "the lead-in is ridden as it is");
                    }

                    previousLap = position.LapIndex;
                    previousDistance = d;
                }

                Assert.That(previousDistance, Is.GreaterThan(0.0));
            }
        }
    }
}
