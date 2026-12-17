#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Segments, junctions and laps: finding what is ahead, resolving a junction and wrapping distance round a circuit.</summary>
    [TestFixture]
    public class RouteNavigationTests
    {
        // ---- segments ------------------------------------------------------------------------------------------------

        [Test]
        public void SegmentsAreStoredSortedByStart()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                1000.0,
                segments: new[]
                {
                    new RouteSegment("b", SegmentType.Sprint, 800.0, 900.0, "B"),
                    new RouteSegment("k", SegmentType.Kom, 400.0, 700.0, "K"),
                    new RouteSegment("a", SegmentType.Sprint, 200.0, 300.0, "A"),
                });

            Assert.That(route.Segments.Select(s => s.Id), Is.EqualTo(new[] { "a", "k", "b" }));
        }

        [Test]
        public void ASegmentIsFoundWhereTheRiderIsInsideIt()
        {
            RouteTrack route = SegmentRoute();

            Assert.Multiple(() =>
            {
                Assert.That(route.TryGetSegmentAt(250.0, null, out RouteSegment? inSprint), Is.True);
                Assert.That(inSprint!.Id, Is.EqualTo("sprint_a"));
                Assert.That(route.TryGetSegmentAt(400.0, null, out RouteSegment? atStart), Is.True, "the start is inside");
                Assert.That(atStart!.Id, Is.EqualTo("kom"));
                Assert.That(route.TryGetSegmentAt(700.0, SegmentType.Kom, out RouteSegment? atEnd), Is.True, "the end is inside");
                Assert.That(atEnd!.Id, Is.EqualTo("kom"));
                Assert.That(route.TryGetSegmentAt(350.0, null, out _), Is.False, "between segments");
                Assert.That(route.TryGetSegmentAt(250.0, SegmentType.Kom, out _), Is.False, "wrong type");
            });
        }

        [Test]
        public void TheNextSegmentIsTheFirstOneStartingAfterTheRider()
        {
            RouteTrack route = SegmentRoute();

            Assert.Multiple(() =>
            {
                Assert.That(route.TryGetNextSegment(0.0, null, false, out RouteSegment? first, out double toFirst), Is.True);
                Assert.That(first!.Id, Is.EqualTo("sprint_a"));
                Assert.That(toFirst, Is.EqualTo(200.0));

                Assert.That(route.TryGetNextSegment(250.0, null, false, out RouteSegment? afterSprint, out double toKom), Is.True, "inside a segment, the next one is the following");
                Assert.That(afterSprint!.Id, Is.EqualTo("kom"));
                Assert.That(toKom, Is.EqualTo(150.0));

                Assert.That(route.TryGetNextSegment(250.0, SegmentType.Sprint, false, out RouteSegment? nextSprint, out double toSprint), Is.True);
                Assert.That(nextSprint!.Id, Is.EqualTo("sprint_b"));
                Assert.That(toSprint, Is.EqualTo(550.0));

                Assert.That(route.TryGetNextSegment(200.0, null, false, out RouteSegment? notItself, out _), Is.True);
                Assert.That(notItself!.Id, Is.EqualTo("kom"), "a segment that starts exactly here is not 'next'");

                Assert.That(route.TryGetNextSegment(850.0, null, false, out _, out double none), Is.False);
                Assert.That(none, Is.EqualTo(0.0));
                Assert.That(route.TryGetNextSegment(850.0, null, true, out _, out _), Is.False, "wrapping needs a lap");
            });
        }

        // ---- junctions -----------------------------------------------------------------------------------------------

        [Test]
        public void TheNextJunctionIsTheFirstOneAfterTheRider()
        {
            RouteTrack route = JunctionRoute();

            Assert.Multiple(() =>
            {
                Assert.That(route.TryGetNextJunction(0.0, false, out RouteJunction? first, out double toFirst), Is.True);
                Assert.That(first!.S, Is.EqualTo(500.0));
                Assert.That(toFirst, Is.EqualTo(500.0));

                Assert.That(route.TryGetNextJunction(500.0, false, out RouteJunction? second, out double toSecond), Is.True, "strictly after the rider");
                Assert.That(second!.S, Is.EqualTo(900.0));
                Assert.That(toSecond, Is.EqualTo(400.0));

                Assert.That(route.TryGetNextJunction(900.0, false, out _, out _), Is.False);
                Assert.That(RouteJunction.PromptDistanceM, Is.EqualTo(150.0), "prompt 150 m ahead");
            });
        }

        [Test]
        public void ContinueIsTheDefaultOfAJunctionThatSaysSo()
        {
            RouteJunction junction = JunctionRoute().Junctions[0];

            JunctionResolution unanswered = junction.Resolve(null);
            JunctionResolution empty = junction.Resolve(string.Empty);
            JunctionResolution unknown = junction.Resolve("nowhere");

            Assert.Multiple(() =>
            {
                Assert.That(unanswered.Continues, Is.True);
                Assert.That(unanswered.UsedDefault, Is.True);
                Assert.That(unanswered.RouteId, Is.Null);
                Assert.That(empty.Continues, Is.True);
                Assert.That(empty.UsedDefault, Is.True);
                Assert.That(unknown.Continues, Is.True, "an unknown choice never strands the rider");
                Assert.That(unknown.UsedDefault, Is.True);
            });
        }

        [Test]
        public void ARiderCanChooseABranchOrToContinue()
        {
            RouteJunction junction = JunctionRoute().Junctions[0];

            JunctionResolution branch = junction.Resolve("climb");
            JunctionResolution straight = junction.Resolve("continue");
            JunctionResolution shouted = junction.Resolve("  CONTINUE ");

            Assert.Multiple(() =>
            {
                Assert.That(branch.Continues, Is.False);
                Assert.That(branch.RouteId, Is.EqualTo("climb"));
                Assert.That(branch.Lane, Is.EqualTo(1));
                Assert.That(branch.UsedDefault, Is.False);
                Assert.That(straight.Continues, Is.True);
                Assert.That(straight.UsedDefault, Is.False, "an explicit choice is not the default");
                Assert.That(shouted.Continues, Is.True);
                Assert.That(shouted.UsedDefault, Is.False);
            });
        }

        [Test]
        public void ABranchCanBeTheDefaultOfAJunction()
        {
            RouteJunction junction = JunctionRoute().Junctions[1];

            JunctionResolution unanswered = junction.Resolve(null);
            JunctionResolution straight = junction.Resolve("continue");

            Assert.Multiple(() =>
            {
                Assert.That(unanswered.Continues, Is.False);
                Assert.That(unanswered.RouteId, Is.EqualTo("descent"));
                Assert.That(unanswered.Lane, Is.EqualTo(0));
                Assert.That(unanswered.UsedDefault, Is.True);
                Assert.That(straight.Continues, Is.True);
            });
        }

        [Test]
        public void ADefaultThatMatchesNothingFallsBackToContinuing()
        {
            var junction = new RouteJunction(100.0, new[] { new RouteBranch("a", 0) }, "typo");

            JunctionResolution resolved = junction.Resolve(null);

            Assert.Multiple(() =>
            {
                Assert.That(resolved.Continues, Is.True);
                Assert.That(resolved.UsedDefault, Is.True);
            });
        }

        // ---- laps ----------------------------------------------------------------------------------------------------

        [Test]
        public void ARouteWithoutLapsStopsAtItsEnd()
        {
            RouteTrack route = TestRoutes.FlatNorth(800.0);

            RouteLapPosition start = route.LapAt(0.0);
            RouteLapPosition middle = route.LapAt(300.0);
            RouteLapPosition beyond = route.LapAt(2000.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.TryGetLapSpan(out _, out _), Is.False);
                Assert.That(start.S, Is.EqualTo(0.0));
                Assert.That(start.LapIndex, Is.EqualTo(0));
                Assert.That(middle.S, Is.EqualTo(300.0));
                Assert.That(middle.LapDistanceM, Is.EqualTo(300.0));
                Assert.That(beyond.S, Is.EqualTo(800.0), "the position stops at the end");
                Assert.That(beyond.LapLengthM, Is.EqualTo(800.0));
                Assert.That(route.LapAt(-5.0).S, Is.EqualTo(0.0));
                Assert.That(route.LapAt(double.NaN).S, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void ALapSegmentRepeatsAfterTheLeadIn()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                800.0,
                segments: new[] { new RouteSegment("lap", SegmentType.Lap, 200.0, 600.0, "Lap") });

            RouteLapPosition leadIn = route.LapAt(100.0);
            RouteLapPosition lapStart = route.LapAt(200.0);
            RouteLapPosition lastMetre = route.LapAt(599.0);
            RouteLapPosition secondLap = route.LapAt(600.0);
            RouteLapPosition midSecond = route.LapAt(750.0);
            RouteLapPosition thirdLap = route.LapAt(1000.0);
            RouteLapPosition midThird = route.LapAt(1100.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.TryGetLapSpan(out double start, out double end), Is.True);
                Assert.That(start, Is.EqualTo(200.0));
                Assert.That(end, Is.EqualTo(600.0));
                Assert.That(route.LapSegment!.Id, Is.EqualTo("lap"));

                Assert.That(leadIn.LapIndex, Is.EqualTo(-1));
                Assert.That(leadIn.IsLeadIn, Is.True);
                Assert.That(leadIn.S, Is.EqualTo(100.0));
                Assert.That(leadIn.LapDistanceM, Is.EqualTo(0.0));
                Assert.That(leadIn.LapLengthM, Is.EqualTo(400.0));

                Assert.That(lapStart.LapIndex, Is.EqualTo(0));
                Assert.That(lapStart.S, Is.EqualTo(200.0));
                Assert.That(lapStart.LapDistanceM, Is.EqualTo(0.0));
                Assert.That(lastMetre.LapIndex, Is.EqualTo(0));
                Assert.That(lastMetre.S, Is.EqualTo(599.0));
                Assert.That(secondLap.LapIndex, Is.EqualTo(1));
                Assert.That(secondLap.S, Is.EqualTo(200.0), "exactly one lap: back at the start of the lap, not at its end");
                Assert.That(midSecond.LapIndex, Is.EqualTo(1));
                Assert.That(midSecond.S, Is.EqualTo(350.0));
                Assert.That(midSecond.LapDistanceM, Is.EqualTo(150.0));
                Assert.That(thirdLap.LapIndex, Is.EqualTo(2));
                Assert.That(thirdLap.S, Is.EqualTo(200.0));
                Assert.That(midThird.LapIndex, Is.EqualTo(2));
                Assert.That(midThird.S, Is.EqualTo(300.0));
                Assert.That(midThird.IsLeadIn, Is.False);
            });
        }

        [Test]
        public void AClosedLoopWithoutALapSegmentLapsTheWholeRoute()
        {
            var points = new List<(double X, double Y, double Z)>();
            for (int i = 0; i < 40; i++)
            {
                double angle = 2.0 * Math.PI * i / 40.0;
                points.Add((30.0 * Math.Sin(angle), 0.0, 30.0 * Math.Cos(angle)));
            }

            points.Add(points[0]);
            RouteTrack loop = TestRoutes.FromPolyline(points);
            double length = loop.LastS;

            RouteLapPosition firstLap = loop.LapAt(0.4 * length);
            RouteLapPosition secondLap = loop.LapAt((1.0 * length) + (0.25 * length));
            RouteLapPosition fourthLap = loop.LapAt((3.0 * length) + 17.0);

            Assert.Multiple(() =>
            {
                Assert.That(loop.IsClosedLoop, Is.True);
                Assert.That(loop.LapSegment, Is.Null);
                Assert.That(firstLap.LapIndex, Is.EqualTo(0));
                Assert.That(firstLap.S, Is.EqualTo(0.4 * length).Within(1e-9));
                Assert.That(secondLap.LapIndex, Is.EqualTo(1));
                Assert.That(secondLap.S, Is.EqualTo(0.25 * length).Within(1e-9));
                Assert.That(fourthLap.LapIndex, Is.EqualTo(3));
                Assert.That(fourthLap.S, Is.EqualTo(17.0).Within(1e-9));
                Assert.That(fourthLap.LapLengthM, Is.EqualTo(length).Within(1e-9));
            });
        }

        [Test]
        public void LapPositionNeverLeavesTheRoute()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                800.0,
                segments: new[] { new RouteSegment("lap", SegmentType.Lap, 200.0, 600.0, "Lap") });

            for (double distance = 0.0; distance < 5000.0; distance += 37.3)
            {
                RouteLapPosition position = route.LapAt(distance);
                Assert.That(position.S, Is.InRange(0.0, 600.0), "distance " + distance);
                Assert.That(route.PoseAt(position.S).S, Is.EqualTo(position.S), "distance " + distance);
            }
        }

        [Test]
        public void ThePassOfTheNextSegmentWrapsIntoTheNextLap()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                800.0,
                segments: new[]
                {
                    new RouteSegment("early", SegmentType.Sprint, 50.0, 100.0, "Lead-in sprint"),
                    new RouteSegment("lap", SegmentType.Lap, 200.0, 600.0, "Lap"),
                    new RouteSegment("sprint", SegmentType.Sprint, 300.0, 350.0, "Lap sprint"),
                });

            Assert.Multiple(() =>
            {
                Assert.That(route.TryGetNextSegment(500.0, SegmentType.Sprint, false, out _, out _), Is.False, "no wrap, nothing left");

                Assert.That(route.TryGetNextSegment(500.0, SegmentType.Sprint, true, out RouteSegment? wrapped, out double distance), Is.True);
                Assert.That(wrapped!.Id, Is.EqualTo("sprint"), "the lead-in sprint is not part of the lap");
                Assert.That(distance, Is.EqualTo((600.0 - 500.0) + (300.0 - 200.0)).Within(1e-9));

                Assert.That(route.TryGetNextSegment(500.0, null, true, out RouteSegment? any, out _), Is.True);
                Assert.That(any!.Id, Is.EqualTo("sprint"), "the lap segment itself is not offered when wrapping");

                Assert.That(route.TryGetNextSegment(310.0, SegmentType.Sprint, true, out RouteSegment? sameSprint, out double fullLap), Is.True);
                Assert.That(sameSprint!.Id, Is.EqualTo("sprint"));
                Assert.That(fullLap, Is.EqualTo(400.0 - 10.0).Within(1e-9), "just past the sprint it is almost a full lap away");

                Assert.That(route.TryGetNextSegment(700.0, SegmentType.Sprint, true, out _, out _), Is.False, "after the lap span there is no next lap");
            });
        }

        [Test]
        public void ThePassOfTheNextJunctionWrapsIntoTheNextLap()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                800.0,
                segments: new[] { new RouteSegment("lap", SegmentType.Lap, 200.0, 600.0, "Lap") },
                junctions: new[] { new RouteJunction(300.0, new[] { new RouteBranch("x", 0) }) });

            Assert.Multiple(() =>
            {
                Assert.That(route.TryGetNextJunction(500.0, false, out _, out _), Is.False);
                Assert.That(route.TryGetNextJunction(500.0, true, out RouteJunction? junction, out double distance), Is.True);
                Assert.That(junction!.S, Is.EqualTo(300.0));
                Assert.That(distance, Is.EqualTo(200.0).Within(1e-9));
                Assert.That(route.TryGetNextJunction(100.0, true, out _, out double ahead), Is.True);
                Assert.That(ahead, Is.EqualTo(200.0), "ahead of the lap the junction is simply ahead");
            });
        }

        // ---- spawns, cameras, defaults -------------------------------------------------------------------------------

        [Test]
        public void SpawnsAndCamerasAreSortedAndDefaultsAreFilledIn()
        {
            RouteTrack route = TestRoutes.FlatNorth(
                1000.0,
                spawns: new[] { 700.0, 0.0, 300.0 },
                cameras: new[]
                {
                    new RouteCamera(600.0, "landmark", 1.0, 2.0, 3.0),
                    new RouteCamera(100.0, "landmark", 4.0, 5.0, 6.0),
                });

            Assert.Multiple(() =>
            {
                Assert.That(route.Spawns, Is.EqualTo(new[] { 0.0, 300.0, 700.0 }));
                Assert.That(route.Cameras.Select(c => c.S), Is.EqualTo(new[] { 100.0, 600.0 }));
                Assert.That(route.Defaults, Is.SameAs(RouteDefaults.Standard));
                Assert.That(RouteDefaults.Standard.TimeOfDayText, Is.EqualTo("12:00"));
                Assert.That(RouteDefaults.Standard.Weather, Is.EqualTo("clear"));
            });
        }

        [TestCase("17:30", true, 1050)]
        [TestCase("00:00", true, 0)]
        [TestCase("23:59", true, 1439)]
        [TestCase(" 07:05 ", true, 425)]
        [TestCase("24:00", false, 0)]
        [TestCase("12:60", false, 0)]
        [TestCase("12", false, 0)]
        [TestCase("-1:30", false, 0)]
        [TestCase("ab:cd", false, 0)]
        [TestCase("", false, 0)]
        public void TimeOfDayIsHoursAndMinutes(string text, bool valid, int expectedMinutes)
        {
            bool ok = RouteDefaults.TryParseTimeOfDay(text, out int minutes);

            Assert.That(ok, Is.EqualTo(valid));
            if (valid)
            {
                Assert.That(minutes, Is.EqualTo(expectedMinutes));
                Assert.That(new RouteDefaults(minutes, "clear").TimeOfDayText, Is.EqualTo(text.Trim()));
            }
        }

        // ---- fixtures ------------------------------------------------------------------------------------------------

        private static RouteTrack SegmentRoute()
        {
            return TestRoutes.FlatNorth(
                1000.0,
                segments: new[]
                {
                    new RouteSegment("sprint_a", SegmentType.Sprint, 200.0, 300.0, "Sprint A"),
                    new RouteSegment("kom", SegmentType.Kom, 400.0, 700.0, "KOM"),
                    new RouteSegment("sprint_b", SegmentType.Sprint, 800.0, 900.0, "Sprint B"),
                });
        }

        private static RouteTrack JunctionRoute()
        {
            return TestRoutes.FlatNorth(
                1000.0,
                junctions: new[]
                {
                    new RouteJunction(900.0, new[] { new RouteBranch("descent", 0) }, "descent"),
                    new RouteJunction(500.0, new[] { new RouteBranch("climb", 1) }, "continue"),
                });
        }
    }
}
