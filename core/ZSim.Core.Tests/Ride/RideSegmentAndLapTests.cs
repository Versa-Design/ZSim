#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Fit;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Segment timing with personal bests, and laps of a circuit.</summary>
    [TestFixture]
    public class RideSegmentAndLapTests
    {
        private static RideResult RideTheKom(PersonalBestStore bests, double powerW, bool demo = false)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, RideTestSupport.FixtureLoop());
            setup.PersonalBests = bests;
            setup.Bike.IsDemo = demo;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(powerW));
            RideTestSupport.RunUntil(ride, r => r.Engine.Player.PositionS > 1010.0, 400.0);
            return ride.Engine.BuildResult();
        }

        [Test]
        public void SegmentsAreTimedFromStartToEndAndRecordedAsLaps()
        {
            var bests = new PersonalBestStore();
            RideResult result = RideTheKom(bests, 250.0);

            SegmentResult kom = result.Segments.Single(s => s.SegmentId == "kom_hill");
            SegmentResult sprint = result.Segments.Single(s => s.SegmentId == "sprint_marina");
            SplitSummaryDto komLap = result.Summary!.Laps.Single(l => l.Id == "kom_hill");
            Assert.Multiple(() =>
            {
                Assert.That(result.Segments.Select(s => s.SegmentId), Is.EqualTo(new[] { "sprint_marina", "kom_hill" }), "the sprint inside the KOM ends first");
                Assert.That(kom.Type, Is.EqualTo(SegmentType.Kom));
                Assert.That(kom.ElapsedS, Is.GreaterThan(750.0 / 15.0).And.LessThan(750.0 / 5.0), "750 m of rolling climb");
                Assert.That(sprint.ElapsedS, Is.LessThan(kom.ElapsedS));
                Assert.That(sprint.StartTimeS, Is.GreaterThan(kom.StartTimeS));
                Assert.That(kom.AveragePowerW, Is.EqualTo(250.0).Within(1.0));
                Assert.That(kom.IsPersonalBest, Is.True, "a first time is a best");
                Assert.That(kom.PreviousBestS, Is.Null);
                Assert.That(bests.TryGetSegmentBest("fixture_coast_loop", "kom_hill", out double stored) && stored == kom.ElapsedS, Is.True);
                Assert.That(komLap.Kind, Is.EqualTo(RideSplitKind.Segment), "the recorder cut a lap at the segment (the outer one of nested segments)");
                Assert.That(komLap.TimerTimeS, Is.EqualTo(kom.ElapsedS).Within(1.5));
            });
        }

        [Test]
        public void ASlowerRideKeepsThePersonalBestAndAFasterOneReplacesIt()
        {
            var bests = new PersonalBestStore();
            double first = RideTheKom(bests, 250.0).Segments.Single(s => s.SegmentId == "kom_hill").ElapsedS;

            SegmentResult slower = RideTheKom(bests, 200.0).Segments.Single(s => s.SegmentId == "kom_hill");
            Assert.Multiple(() =>
            {
                Assert.That(slower.ElapsedS, Is.GreaterThan(first));
                Assert.That(slower.IsPersonalBest, Is.False);
                Assert.That(slower.PreviousBestS, Is.EqualTo(first));
                Assert.That(bests.TryGetSegmentBest("fixture_coast_loop", "kom_hill", out double kept) && kept == first, Is.True);
            });

            SegmentResult faster = RideTheKom(bests, 320.0).Segments.Single(s => s.SegmentId == "kom_hill");
            Assert.Multiple(() =>
            {
                Assert.That(faster.ElapsedS, Is.LessThan(first));
                Assert.That(faster.IsPersonalBest, Is.True);
                Assert.That(faster.PreviousBestS, Is.EqualTo(first));
                Assert.That(bests.TryGetSegmentBest("fixture_coast_loop", "kom_hill", out double updated) && updated == faster.ElapsedS, Is.True);
            });
        }

        [Test]
        public void DemoRidesAreTimedButNeverTouchThePersonalBests()
        {
            var bests = new PersonalBestStore();
            RideResult result = RideTheKom(bests, 250.0, demo: true);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsDemo, Is.True);
                Assert.That(result.Segments, Has.Count.EqualTo(2));
                Assert.That(result.Segments.All(s => !s.IsPersonalBest && !s.CountsForPersonalBest), Is.True);
                Assert.That(bests.Count, Is.EqualTo(0));
            });
        }

        [Test]
        public void ASegmentStartingAtTheSpawnIsEnteredAtGo()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, HeadlessRide.ClimbRoute(6.0, 600.0, "short_climb", "Short climb"));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0));
            RideResult result = ride.RunToFinish(300.0);

            SegmentResult climb = result.Segments.Single();
            Assert.Multiple(() =>
            {
                Assert.That(climb.StartTimeS, Is.EqualTo(0.0));
                Assert.That(climb.ElapsedS, Is.EqualTo(result.RouteTimeS!.Value).Within(0.05), "the KOM covers the whole climb");
                Assert.That(result.RoutePersonalBest, Is.True);
            });
        }

        [Test]
        public void LapsWrapTheLoopAndTheRouteFinishesAfterItsLaps()
        {
            RouteTrack loop = HeadlessRide.FlatLoop(600.0);
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, loop);
            setup.Laps = 3;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            bool wrapped = false;
            double previous = 0.0;
            for (int i = 0; i < 300 * 50 && ride.Engine.State != RideState.Finished; i++)
            {
                ride.Step();
                double s = ride.Engine.Player.PositionS;
                if (s < previous - 100.0)
                {
                    wrapped = true;
                }

                previous = s;
            }

            RideResult result = ride.Engine.BuildResult();
            FitFile fit = FitDecoder.Decode(result.FitBytes);
            Assert.Multiple(() =>
            {
                Assert.That(wrapped, Is.True, "the position wraps back to the lap line");
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(result.Laps, Has.Count.EqualTo(3));
                Assert.That(result.Laps.Select(l => l.LapNumber), Is.EqualTo(new[] { 1, 2, 3 }));
                Assert.That(result.Laps.All(l => l.IsFullLap), Is.True);
                Assert.That(result.Laps.All(l => System.Math.Abs(l.DistanceM - loop.LastS) < 1e-6), Is.True);
                Assert.That(result.Laps[1].ElapsedS, Is.EqualTo(loop.LastS / (36.9 / 3.6)).Within(2.0), "about 36.9 km/h at 250 W");
                Assert.That(result.Laps[2].StartTimeS, Is.EqualTo(result.Laps[1].StartTimeS + result.Laps[1].ElapsedS).Within(1e-9));
                Assert.That(result.RouteTimeS, Is.EqualTo(result.Laps.Sum(l => l.ElapsedS)).Within(1e-6));
                Assert.That(ride.Engine.LapsCompleted, Is.EqualTo(3));
                Assert.That(fit.CountOf(FitProfile.MesgNum.Lap), Is.EqualTo(3), "a FIT lap per lap of the loop");
                Assert.That(result.DistanceM, Is.EqualTo(3.0 * loop.LastS).Within(1.0));
            });
        }

        [Test]
        public void AStartInTheMiddleOfTheLoopMakesAPartialFirstLap()
        {
            RouteTrack loop = HeadlessRide.FlatLoop(500.0);
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, loop);
            setup.StartDistanceM = 200.0;
            setup.Laps = 2;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            RideResult result = ride.RunToFinish(300.0);

            Assert.Multiple(() =>
            {
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(result.DistanceM, Is.EqualTo(2.0 * loop.LastS).Within(1.0), "two laps from the start line");
                Assert.That(result.Laps, Has.Count.EqualTo(2), "the lap line was crossed twice");
                Assert.That(result.Laps[0].IsFullLap, Is.False);
                Assert.That(result.Laps[0].DistanceM, Is.EqualTo(loop.LastS - 200.0).Within(1e-6));
                Assert.That(ride.Engine.Player.PositionS, Is.EqualTo(200.0).Within(1.0), "finished where it started");
            });
        }

        [Test]
        public void TheActiveSegmentIsTheInnermostOneWithItsTimeDistanceLeftAndBest()
        {
            var bests = new PersonalBestStore();
            bests.SetSegmentBest("fixture_coast_loop", "sprint_marina", 30.0);
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, RideTestSupport.FixtureLoop());
            setup.PersonalBests = bests;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));

            RideTestSupport.RunUntil(ride, r => r.Engine.Player.PositionS > 100.0, 120.0);
            Assert.That(ride.Engine.TryGetActiveSegment(out _), Is.False, "before the KOM (the lap segment is not timed)");

            RideTestSupport.RunUntil(ride, r => r.Engine.Player.PositionS > 400.0, 200.0);
            Assert.That(ride.Engine.TryGetActiveSegment(out ActiveSegment kom), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(kom.Segment.Id, Is.EqualTo("kom_hill"));
                Assert.That(kom.RemainingM, Is.EqualTo(1000.0 - ride.Engine.Player.PositionS).Within(0.01));
                Assert.That(kom.ElapsedS, Is.GreaterThan(5.0));
                Assert.That(kom.BestS, Is.Null, "no KOM best yet");
            });

            RideTestSupport.RunUntil(ride, r => r.Engine.Player.PositionS > 700.0, 200.0);
            Assert.That(ride.Engine.TryGetActiveSegment(out ActiveSegment sprint), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(sprint.Segment.Id, Is.EqualTo("sprint_marina"), "the sprint inside the KOM shows while it runs");
                Assert.That(sprint.BestS, Is.EqualTo(30.0));
                Assert.That(sprint.ElapsedS, Is.LessThan(kom.ElapsedS + (ride.Engine.ElapsedS - kom.ElapsedS)));
            });

            RideTestSupport.RunUntil(ride, r => r.Engine.Player.PositionS > 850.0, 200.0);
            Assert.That(ride.Engine.TryGetActiveSegment(out ActiveSegment back) && back.Segment.Id == "kom_hill", Is.True, "back to the KOM after the sprint");
        }

        [Test]
        public void ARouteFinishShowsItsTimeAndWhetherItIsABest()
        {
            var bests = new PersonalBestStore();
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, RideTestSupport.FixtureLoop());
            setup.PersonalBests = bests;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0));
            Assert.That(ride.Engine.RouteTimeS, Is.Null);
            RideTestSupport.RunUntil(ride, r => r.Engine.State == RideState.Finished, 900.0);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.RouteTimeS, Is.GreaterThan(60.0));
                Assert.That(ride.Engine.RouteIsPersonalBest, Is.True, "the first finish is a best");
                Assert.That(ride.Engine.PreviousRouteBestS, Is.Null);
            });
        }
    }
}
