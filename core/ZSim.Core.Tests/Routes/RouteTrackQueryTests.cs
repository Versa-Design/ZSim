#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Position, heading, grade, surface, index and lane queries on small routes with known geometry.</summary>
    [TestFixture]
    public class RouteTrackQueryTests
    {
        private const double Tolerance = 1e-9;

        // ---- position ------------------------------------------------------------------------------------------------

        [Test]
        public void PoseInterpolatesPositionLinearlyBetweenSamples()
        {
            // Three samples along a climbing diagonal; each step is sqrt(3^2 + 1^2 + 4^2) metres of road.
            RouteTrack route = TestRoutes.FromPolyline(new[] { (0.0, 0.0, 0.0), (3.0, 1.0, 4.0), (6.0, 2.0, 8.0) });
            double step = Math.Sqrt(26.0);

            RoutePose quarter = route.PoseAt(0.25 * step);
            RoutePose threeQuarters = route.PoseAt(1.75 * step);
            RoutePose atSample = route.PoseAt(step);

            Assert.Multiple(() =>
            {
                Assert.That(quarter.X, Is.EqualTo(0.75).Within(Tolerance));
                Assert.That(quarter.Y, Is.EqualTo(0.25).Within(Tolerance));
                Assert.That(quarter.Z, Is.EqualTo(1.0).Within(Tolerance));
                Assert.That(threeQuarters.X, Is.EqualTo(5.25).Within(Tolerance));
                Assert.That(threeQuarters.Y, Is.EqualTo(1.75).Within(Tolerance));
                Assert.That(threeQuarters.Z, Is.EqualTo(7.0).Within(Tolerance));
                Assert.That(atSample.X, Is.EqualTo(3.0).Within(Tolerance));
                Assert.That(atSample.Y, Is.EqualTo(1.0).Within(Tolerance));
                Assert.That(atSample.Z, Is.EqualTo(4.0).Within(Tolerance));
                Assert.That(atSample.S, Is.EqualTo(step).Within(Tolerance));
            });
        }

        [Test]
        public void DistancesBeyondTheEndsAreClampedToTheEnds()
        {
            RouteTrack route = TestRoutes.FlatNorth(100.0);

            RoutePose before = route.PoseAt(-50.0);
            RoutePose after = route.PoseAt(1e9);

            Assert.Multiple(() =>
            {
                Assert.That(before.S, Is.EqualTo(0.0));
                Assert.That(before.Z, Is.EqualTo(0.0));
                Assert.That(after.S, Is.EqualTo(100.0));
                Assert.That(after.Z, Is.EqualTo(100.0).Within(Tolerance));
            });
        }

        [Test]
        public void ANotANumberDistanceIsTreatedAsTheStart()
        {
            RouteTrack route = TestRoutes.FlatNorth(100.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.PoseAt(double.NaN).Z, Is.EqualTo(0.0));
                Assert.That(route.GradeAt(double.NaN), Is.EqualTo(0.0));
                Assert.That(route.HeadingAt(double.NaN), Is.EqualTo(0.0));
                Assert.That(route.IndexAtDistance(double.NaN), Is.EqualTo(0));
            });
        }

        [Test]
        public void ElevationFollowsTheSamples()
        {
            RouteTrack route = TestRoutes.FromPolyline(new[] { (0.0, 10.0, 0.0), (0.0, 10.0, 5.0), (0.0, 15.0, 10.0) });
            double firstStep = 5.0;
            double secondStep = Math.Sqrt(50.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.ElevationAt(0.0), Is.EqualTo(10.0).Within(Tolerance));
                Assert.That(route.ElevationAt(firstStep), Is.EqualTo(10.0).Within(Tolerance));
                Assert.That(route.ElevationAt(firstStep + (0.5 * secondStep)), Is.EqualTo(12.5).Within(Tolerance));
                Assert.That(route.ElevationAt(firstStep + secondStep), Is.EqualTo(15.0).Within(Tolerance));
            });
        }

        // ---- heading -------------------------------------------------------------------------------------------------

        [TestCase(0.0, 0.0)]
        [TestCase(90.0, Math.PI / 2.0)]
        [TestCase(180.0, Math.PI)]
        [TestCase(270.0, 3.0 * Math.PI / 2.0)]
        [TestCase(315.0, 7.0 * Math.PI / 4.0)]
        public void HeadingIsMeasuredClockwiseFromNorth(double compassDeg, double expectedRad)
        {
            RouteTrack route = TestRoutes.StraightHeading(compassDeg);

            RoutePose pose = route.PoseAt(12.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.HeadingAt(12.0), Is.EqualTo(expectedRad).Within(1e-9));
                Assert.That(pose.HeadingRad, Is.EqualTo(expectedRad).Within(1e-9));
                Assert.That(pose.HeadingDeg, Is.EqualTo(compassDeg).Within(1e-7));
                Assert.That(pose.ForwardX, Is.EqualTo(Math.Sin(expectedRad)).Within(1e-9));
                Assert.That(pose.ForwardZ, Is.EqualTo(Math.Cos(expectedRad)).Within(1e-9));
            });
        }

        [Test]
        public void HeadingOnACircleIsTheTangentAtEveryVertexAndBetweenThem()
        {
            RouteTrack route = TestRoutes.QuarterCircle();

            Assert.Multiple(() =>
            {
                // At an interior vertex k the chord through its neighbours is parallel to the tangent: heading = 0.05 k exactly.
                for (int k = 1; k < route.SampleCount - 1; k++)
                {
                    Assert.That(route.HeadingAt(route.DistanceAtIndex(k)), Is.EqualTo(0.05 * k).Within(1e-9), "vertex " + k);
                }

                // Halfway between two vertices the blended tangent points half way between their headings.
                for (int k = 1; k < route.SampleCount - 2; k++)
                {
                    double middle = 0.5 * (route.DistanceAtIndex(k) + route.DistanceAtIndex(k + 1));
                    Assert.That(route.HeadingAt(middle), Is.EqualTo(0.05 * (k + 0.5)).Within(1e-9), "between " + k + " and " + (k + 1));
                }
            });
        }

        [Test]
        public void HeadingTurnsContinuouslyThroughACorner()
        {
            // North for 20 m, then east for 20 m: a hard 90 degree corner at the vertex.
            var points = new List<(double X, double Y, double Z)>();
            for (int i = 0; i <= 4; i++)
            {
                points.Add((0.0, 0.0, 5.0 * i));
            }

            for (int i = 1; i <= 4; i++)
            {
                points.Add((5.0 * i, 0.0, 20.0));
            }

            RouteTrack route = TestRoutes.FromPolyline(points);

            double previous = route.HeadingAt(0.0);
            double biggestJump = 0.0;
            for (double s = 0.5; s <= 40.0; s += 0.5)
            {
                double heading = route.HeadingAt(s);
                Assert.That(heading, Is.GreaterThanOrEqualTo(previous - 1e-12), "heading must not turn back at s = " + s);
                biggestJump = Math.Max(biggestJump, heading - previous);
                previous = heading;
            }

            Assert.Multiple(() =>
            {
                Assert.That(route.HeadingAt(5.0), Is.EqualTo(0.0).Within(1e-9), "straight before the corner");
                Assert.That(route.HeadingAt(35.0), Is.EqualTo(Math.PI / 2.0).Within(1e-9), "straight after the corner");
                Assert.That(biggestJump, Is.LessThan(0.4), "the 90 degree turn is spread over the neighbouring segments, not taken in one step");
            });
        }

        // ---- grade ---------------------------------------------------------------------------------------------------

        [Test]
        public void GradeIsLinearBetweenSamplesAndHeldAtTheEnds()
        {
            RouteTrack route = GradeProfileRoute();

            Assert.Multiple(() =>
            {
                Assert.That(route.GradeAt(0.0), Is.EqualTo(0.0).Within(Tolerance));
                Assert.That(route.GradeAt(2.5), Is.EqualTo(2.0).Within(Tolerance));
                Assert.That(route.GradeAt(5.0), Is.EqualTo(4.0).Within(Tolerance));
                Assert.That(route.GradeAt(7.5), Is.EqualTo(4.0).Within(Tolerance));
                Assert.That(route.GradeAt(12.5), Is.EqualTo(1.0).Within(Tolerance));
                Assert.That(route.GradeAt(15.0), Is.EqualTo(-2.0).Within(Tolerance));
                Assert.That(route.GradeAt(-10.0), Is.EqualTo(0.0).Within(Tolerance));
                Assert.That(route.GradeAt(100.0), Is.EqualTo(-2.0).Within(Tolerance));
            });
        }

        [Test]
        public void SmoothedGradeAveragesTheGradeOverTheWindow()
        {
            RouteTrack route = GradeProfileRoute();

            // Window [2.5, 12.5]: 2.5 m rising 2 to 4 (area 7.5) + 5 m at 4 (20) + 2.5 m falling 4 to 1 (6.25) = 33.75 over 10 m.
            Assert.Multiple(() =>
            {
                Assert.That(route.SmoothedGradeAt(7.5, 10.0), Is.EqualTo(3.375).Within(Tolerance));
                Assert.That(route.AverageGradeBetween(2.5, 12.5), Is.EqualTo(3.375).Within(Tolerance));
                Assert.That(route.AverageGradeBetween(12.5, 2.5), Is.EqualTo(3.375).Within(Tolerance), "the order of the ends does not matter");
                Assert.That(route.SmoothedGradeAt(7.5, 0.0), Is.EqualTo(route.GradeAt(7.5)).Within(Tolerance), "no window, no smoothing");

                // Window [2.5, 7.5]: 2.5 m rising 2 to 4 (area 7.5) + 2.5 m at 4 (10) = 17.5 over 5 m.
                Assert.That(route.SmoothedGradeAt(5.0, 5.0), Is.EqualTo(3.5).Within(Tolerance));
            });
        }

        [Test]
        public void SmoothedGradeShrinksTheWindowAtTheEndsOfTheRoute()
        {
            RouteTrack route = GradeProfileRoute();

            // Centred on the last sample with a 10 m window only [10, 15] is available: 4 down to -2, average 1.
            Assert.Multiple(() =>
            {
                Assert.That(route.SmoothedGradeAt(15.0, 10.0), Is.EqualTo(1.0).Within(Tolerance));
                Assert.That(route.SmoothedGradeAt(500.0, 10.0), Is.EqualTo(-2.0).Within(Tolerance), "far beyond the end it is the end grade");
            });
        }

        [Test]
        public void AverageGradeMatchesNumericalIntegration()
        {
            RouteTrack route = GradeProfileRoute();

            for (double from = -3.0; from < 16.0; from += 2.3)
            {
                for (double to = from + 0.4; to < 18.0; to += 3.1)
                {
                    double a = Math.Max(0.0, from);
                    double b = Math.Min(15.0, to);
                    if (b <= a)
                    {
                        continue;
                    }

                    double sum = 0.0;
                    const int slices = 20000;
                    for (int i = 0; i < slices; i++)
                    {
                        sum += route.GradeAt(a + ((i + 0.5) * (b - a) / slices));
                    }

                    Assert.That(route.AverageGradeBetween(from, to), Is.EqualTo(sum / slices).Within(1e-6), "from " + from + " to " + to);
                }
            }
        }

        // ---- surface, width, bank, lanes -----------------------------------------------------------------------------

        [Test]
        public void SurfaceHoldsFromEachSampleUntilTheNext()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                20.0,
                configure: (i, s) => new RouteSample(s.S, s.X, s.Y, s.Z, s.GradePercent, i >= 2 ? RouteSurface.Cobbles : RouteSurface.Asphalt, s.WidthM, s.BankDeg, s.LaneCount));

            Assert.Multiple(() =>
            {
                Assert.That(route.SurfaceAt(-5.0), Is.EqualTo(RouteSurface.Asphalt));
                Assert.That(route.SurfaceAt(0.0), Is.EqualTo(RouteSurface.Asphalt));
                Assert.That(route.SurfaceAt(9.99), Is.EqualTo(RouteSurface.Asphalt));
                Assert.That(route.SurfaceAt(10.0), Is.EqualTo(RouteSurface.Cobbles));
                Assert.That(route.SurfaceAt(17.0), Is.EqualTo(RouteSurface.Cobbles));
                Assert.That(route.SurfaceAt(500.0), Is.EqualTo(RouteSurface.Cobbles));
                Assert.That(route.PoseAt(12.0).Surface, Is.EqualTo(RouteSurface.Cobbles));
                Assert.That(route.PoseAt(500.0).Surface, Is.EqualTo(RouteSurface.Cobbles));
            });
        }

        [Test]
        public void WidthAndBankAreInterpolated()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                10.0,
                configure: (i, s) => new RouteSample(s.S, s.X, s.Y, s.Z, s.GradePercent, s.Surface, 6.0 - (2.0 * i), 4.0 * i, s.LaneCount));

            Assert.Multiple(() =>
            {
                Assert.That(route.WidthAt(2.5), Is.EqualTo(5.0).Within(Tolerance));
                Assert.That(route.BankAt(7.5), Is.EqualTo(6.0).Within(Tolerance));
                Assert.That(route.PoseAt(2.5).WidthM, Is.EqualTo(5.0).Within(Tolerance));
                Assert.That(route.PoseAt(7.5).BankDeg, Is.EqualTo(6.0).Within(Tolerance));
            });
        }

        [Test]
        public void ASidewaysOffsetMovesTheRiderToTheRightOfTheDirectionOfTravel()
        {
            RouteTrack north = TestRoutes.StraightHeading(0.0);
            RouteTrack east = TestRoutes.StraightHeading(90.0);
            RouteTrack south = TestRoutes.StraightHeading(180.0);

            RoutePose onNorth = north.PoseAt(12.0, 1.5);
            RoutePose onEast = east.PoseAt(12.0, 1.5);
            RoutePose onSouth = south.PoseAt(12.0, -1.5);

            Assert.Multiple(() =>
            {
                Assert.That(onNorth.X, Is.EqualTo(1.5).Within(1e-9), "right of north is east");
                Assert.That(onNorth.Z, Is.EqualTo(12.0).Within(1e-9));
                Assert.That(onEast.Z, Is.EqualTo(-1.5).Within(1e-9), "right of east is south");
                Assert.That(onEast.X, Is.EqualTo(12.0).Within(1e-9));
                Assert.That(onSouth.X, Is.EqualTo(1.5).Within(1e-9), "left of south is east");
                Assert.That(onNorth.LateralOffsetM, Is.EqualTo(1.5));
            });
        }

        [Test]
        public void TheSidewaysOffsetStaysInsideTheRoad()
        {
            RouteTrack wide = TestRoutes.StraightHeading(0.0);
            RouteTrack narrow = TestRoutes.StraightHeading(0.0, (i, s) => new RouteSample(s.S, s.X, s.Y, s.Z, s.GradePercent, s.Surface, 4.0, s.BankDeg, s.LaneCount));

            Assert.Multiple(() =>
            {
                Assert.That(wide.PoseAt(10.0, 10.0).X, Is.EqualTo(RouteTrack.MaxLateralOffsetM).Within(1e-9), "a 6 m road allows +-2.5 m");
                Assert.That(wide.PoseAt(10.0, -10.0).LateralOffsetM, Is.EqualTo(-RouteTrack.MaxLateralOffsetM));
                Assert.That(narrow.PoseAt(10.0, 10.0).X, Is.EqualTo(2.0).Within(1e-9), "a 4 m road allows +-2 m");
                Assert.That(wide.LateralLimitAt(10.0), Is.EqualTo(2.5));
                Assert.That(narrow.LateralLimitAt(10.0), Is.EqualTo(2.0));
                Assert.That(wide.PoseAt(10.0, double.NaN).X, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void BankingLowersTheRightEdge()
        {
            RouteTrack route = TestRoutes.StraightHeading(0.0, (i, s) => new RouteSample(s.S, s.X, 10.0, s.Z, s.GradePercent, s.Surface, s.WidthM, 5.0, s.LaneCount));

            double expectedDrop = 2.0 * Math.Tan(5.0 * Math.PI / 180.0);
            Assert.Multiple(() =>
            {
                Assert.That(route.PoseAt(10.0, 2.0).Y, Is.EqualTo(10.0 - expectedDrop).Within(1e-9), "right side lower");
                Assert.That(route.PoseAt(10.0, -2.0).Y, Is.EqualTo(10.0 + expectedDrop).Within(1e-9), "left side higher");
                Assert.That(route.PoseAt(10.0, 0.0).Y, Is.EqualTo(10.0).Within(1e-9));
            });
        }

        [Test]
        public void LaneToWorldMatchesThePoseAtTheSameOffset()
        {
            RouteTrack route = TestRoutes.QuarterCircle();

            route.LaneToWorld(80.0, 1.25, out double x, out double y, out double z);
            RoutePose pose = route.PoseAt(80.0, 1.25);

            Assert.Multiple(() =>
            {
                Assert.That(x, Is.EqualTo(pose.X));
                Assert.That(y, Is.EqualTo(pose.Y));
                Assert.That(z, Is.EqualTo(pose.Z));
                Assert.That(Math.Sqrt(((x - 100.0) * (x - 100.0)) + (z * z)), Is.EqualTo(98.75).Within(0.05), "1.25 m to the right on a clockwise bend is 1.25 m closer to the centre");
            });
        }

        [TestCase(1, 0, 0.0)]
        [TestCase(2, 0, -1.25)]
        [TestCase(2, 1, 1.25)]
        [TestCase(3, 0, -5.0 / 3.0)]
        [TestCase(3, 1, 0.0)]
        [TestCase(3, 2, 5.0 / 3.0)]
        [TestCase(2, 7, 1.25)]
        [TestCase(2, -3, -1.25)]
        public void LanesShareTheUsableBandEqually(int laneCount, int lane, double expectedCentre)
        {
            RouteTrack route = TestRoutes.FlatNorth(20.0, configure: (i, s) => new RouteSample(s.S, s.X, s.Y, s.Z, s.GradePercent, s.Surface, 6.0, s.BankDeg, laneCount));

            Assert.That(route.LaneCentreOffsetM(10.0, lane), Is.EqualTo(expectedCentre).Within(1e-9));
        }

        // ---- sample index <-> distance -------------------------------------------------------------------------------

        [Test]
        public void IndexAtDistanceFindsTheLastSampleAtOrBefore()
        {
            RouteTrack route = TestRoutes.FlatNorth(50.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.IndexAtDistance(-1.0), Is.EqualTo(0));
                Assert.That(route.IndexAtDistance(0.0), Is.EqualTo(0));
                Assert.That(route.IndexAtDistance(4.999), Is.EqualTo(0));
                Assert.That(route.IndexAtDistance(5.0), Is.EqualTo(1));
                Assert.That(route.IndexAtDistance(27.0), Is.EqualTo(5));
                Assert.That(route.IndexAtDistance(50.0), Is.EqualTo(10));
                Assert.That(route.IndexAtDistance(1e6), Is.EqualTo(10));
            });
        }

        [Test]
        public void IndexAndDistanceAreInverseAtEverySample()
        {
            RouteTrack route = TestRoutes.QuarterCircle();

            for (int i = 0; i < route.SampleCount; i++)
            {
                double s = route.DistanceAtIndex(i);
                Assert.That(route.IndexAtDistance(s), Is.EqualTo(i), "sample " + i);
                Assert.That(route.NearestIndexAtDistance(s), Is.EqualTo(i), "nearest to sample " + i);
            }
        }

        [Test]
        public void NearestIndexRoundsToTheCloserSample()
        {
            RouteTrack route = TestRoutes.FlatNorth(50.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.NearestIndexAtDistance(7.4), Is.EqualTo(1));
                Assert.That(route.NearestIndexAtDistance(7.6), Is.EqualTo(2));
                Assert.That(route.NearestIndexAtDistance(-3.0), Is.EqualTo(0));
                Assert.That(route.NearestIndexAtDistance(99.0), Is.EqualTo(10));
            });
        }

        [Test]
        public void IndexQueriesRejectIndicesOutsideTheRoute()
        {
            RouteTrack route = TestRoutes.FlatNorth(50.0);

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => route.DistanceAtIndex(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => route.DistanceAtIndex(11));
                Assert.Throws<ArgumentOutOfRangeException>(() => route.GetSample(11));
                Assert.That(route.GetSample(2).S, Is.EqualTo(10.0));
            });
        }

        // ---- construction --------------------------------------------------------------------------------------------

        [Test]
        public void LengthAndAscentAreDerivedFromTheSamplesUnlessDeclared()
        {
            RouteTrack derived = TestRoutes.FromPolyline(new[] { (0.0, 0.0, 0.0), (0.0, 3.0, 4.0), (0.0, 0.0, 8.0), (0.0, 4.0, 11.0) });
            var samples = new[]
            {
                new RouteSample(0.0, 0.0, 0.0, 0.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2),
                new RouteSample(5.0, 0.0, 1.0, 5.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2),
            };
            var declared = new RouteTrack("a", "A", "w", 1, RouteDirection.Forward, samples, 123.0, 45.0);

            Assert.Multiple(() =>
            {
                Assert.That(derived.LengthM, Is.EqualTo(3.0 * 5.0).Within(Tolerance));
                Assert.That(derived.AscentM, Is.EqualTo(3.0 + 4.0).Within(Tolerance), "3 up, 3 down, 4 up");
                Assert.That(declared.LengthM, Is.EqualTo(123.0));
                Assert.That(declared.AscentM, Is.EqualTo(45.0));
            });
        }

        [Test]
        public void ARouteNeedsAtLeastTwoSamples()
        {
            var one = new[] { new RouteSample(0.0, 0.0, 0.0, 0.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2) };

            Assert.Throws<ArgumentException>(() => new RouteTrack("a", "A", "w", 1, RouteDirection.Forward, one));
            Assert.Throws<ArgumentException>(() => new RouteTrack("a", "A", "w", 1, RouteDirection.Forward, Array.Empty<RouteSample>()));
            Assert.Throws<ArgumentNullException>(() => new RouteTrack("a", "A", "w", 1, RouteDirection.Forward, null!));
        }

        [Test]
        public void TheRouteKeepsItsOwnCopyOfTheSamples()
        {
            var samples = new[]
            {
                new RouteSample(0.0, 0.0, 0.0, 0.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2),
                new RouteSample(5.0, 0.0, 0.0, 5.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2),
            };
            var route = new RouteTrack("a", "A", "w", 1, RouteDirection.Forward, samples);

            samples[1] = new RouteSample(99.0, 99.0, 99.0, 99.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2);

            Assert.That(route.GetSample(1).S, Is.EqualTo(5.0));
        }

        [Test]
        public void CoincidentSamplesDoNotBreakTheHeading()
        {
            // Two samples at the same place (an authoring slip) and a road that doubles back on itself must not give NaN headings.
            RouteTrack repeated = TestRoutes.FromPolyline(new[] { (0.0, 0.0, 0.0), (0.0, 0.0, 5.0), (0.0, 0.0, 5.0), (0.0, 0.0, 10.0) });
            RouteTrack outAndBack = TestRoutes.FromPolyline(new[] { (0.0, 0.0, 0.0), (0.0, 0.0, 5.0), (0.0, 0.0, 0.0), (0.0, 0.0, -5.0) });

            Assert.Multiple(() =>
            {
                for (double s = 0.0; s <= 10.0; s += 0.5)
                {
                    Assert.That(repeated.HeadingAt(s), Is.EqualTo(0.0).Within(1e-9), "repeated sample, s = " + s);
                    Assert.That(double.IsNaN(outAndBack.HeadingAt(s)), Is.False, "out and back, s = " + s);
                }
            });
        }

        [Test]
        public void TheHeadingIsContinuousAcrossTheFinishLineOfALoopThatClosesExactly()
        {
            // A 40-sided polygon of radius 30 m starting at its northern vertex, clockwise, closed exactly.
            var points = new List<(double X, double Y, double Z)>();
            for (int i = 0; i < 40; i++)
            {
                double angle = 2.0 * Math.PI * i / 40.0;
                points.Add((30.0 * Math.Sin(angle), 0.0, 30.0 * Math.Cos(angle)));
            }

            points.Add(points[0]);
            RouteTrack loop = TestRoutes.FromPolyline(points);

            Assert.Multiple(() =>
            {
                Assert.That(loop.HeadingAt(0.0), Is.EqualTo(Math.PI / 2.0).Within(1e-9), "at the northern vertex a clockwise circle heads east");
                Assert.That(loop.HeadingAt(loop.LastS), Is.EqualTo(Math.PI / 2.0).Within(1e-9));
                Assert.That(loop.PoseAt(0.0).HeadingRad, Is.EqualTo(loop.PoseAt(loop.LastS).HeadingRad).Within(1e-12));

                // Just either side of the line the heading differs by about half a side's turn, not by a whole one.
                double before = loop.HeadingAt(loop.LastS - 0.01);
                double after = loop.HeadingAt(0.01);
                Assert.That(Math.Abs(Math.IEEERemainder(after - before, 2.0 * Math.PI)), Is.LessThan(0.002));
            });
        }

        [Test]
        public void ALoopThatDoesNotQuiteCloseKeepsOneSidedEnds()
        {
            // The same polygon but the last point is 3 m short of the first: a closed loop within tolerance, though not a seamless one.
            var points = new List<(double X, double Y, double Z)>();
            for (int i = 0; i < 40; i++)
            {
                double angle = 2.0 * Math.PI * i / 40.0;
                points.Add((30.0 * Math.Sin(angle), 0.0, 30.0 * Math.Cos(angle)));
            }

            points.Add((3.0, 0.0, 30.0));
            RouteTrack loop = TestRoutes.FromPolyline(points);

            Assert.Multiple(() =>
            {
                Assert.That(loop.IsClosedLoop, Is.True);
                double firstSide = Math.Atan2(points[1].X - points[0].X, points[1].Z - points[0].Z);
                Assert.That(loop.HeadingAt(0.0), Is.EqualTo(firstSide).Within(1e-9), "the first heading is that of the first side");
            });
        }

        [Test]
        public void ClosedLoopsAreRecognised()
        {
            var loop = new List<(double X, double Y, double Z)>();
            for (int i = 0; i < 40; i++)
            {
                double angle = 2.0 * Math.PI * i / 40.0;
                loop.Add((30.0 * Math.Sin(angle), 0.0, 30.0 * Math.Cos(angle)));
            }

            loop.Add(loop[0]);

            Assert.Multiple(() =>
            {
                Assert.That(TestRoutes.FromPolyline(loop).IsClosedLoop, Is.True);
                Assert.That(TestRoutes.FlatNorth(500.0).IsClosedLoop, Is.False);
                Assert.That(TestRoutes.QuarterCircle().IsClosedLoop, Is.False);
            });
        }

        // ---- fixtures ------------------------------------------------------------------------------------------------

        /// <summary>A 15 m road with grades 0, 4, 4, -2 % at 0, 5, 10 and 15 m.</summary>
        private static RouteTrack GradeProfileRoute()
        {
            double[] grades = { 0.0, 4.0, 4.0, -2.0 };
            return TestRoutes.FlatNorth(
                15.0,
                configure: (i, s) => new RouteSample(s.S, s.X, s.Y, s.Z, grades[i], s.Surface, s.WidthM, s.BankDeg, s.LaneCount));
        }
    }
}
