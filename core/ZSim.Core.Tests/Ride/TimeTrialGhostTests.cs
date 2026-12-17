#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The ghost file of a route best, the ghost's time at a distance, time-trial splits and the gap to the ghost.</summary>
    [TestFixture]
    public class TimeTrialGhostTests
    {
        private static RouteTrack Loop()
        {
            return HeadlessRide.FlatLoop(3000.0, "tt_loop", new[]
            {
                new RouteSegment("sprint_a", SegmentType.Sprint, 800.0, 1000.0, "Sprint A"),
                new RouteSegment("kom_b", SegmentType.Kom, 2000.0, 2400.0, "KOM B"),
            });
        }

        private static RideResult Ride(RideMode mode, double powerW, int laps, GhostTrace? ghost, out HeadlessRide ride)
        {
            RideSetup setup = RideTestSupport.Setup(mode, Loop(), seed: 3);
            setup.Laps = laps;
            setup.Ghost = ghost;
            ride = new HeadlessRide(setup, new SteadyPowerProfile(powerW));
            return ride.RunToFinish(3600.0);
        }

        [Test]
        public void TheGhostKnowsItsTimeAtADistance()
        {
            var trace = new GhostTrace("g", "G", new[] { 0.0, 10.0, 20.0 }, new[] { 100.0, 200.0, 250.0 });
            Assert.Multiple(() =>
            {
                Assert.That(trace.TimeAtDistance(0.0), Is.EqualTo(0.0));
                Assert.That(trace.TimeAtDistance(50.0), Is.EqualTo(5.0).Within(1e-9));
                Assert.That(trace.TimeAtDistance(125.0), Is.EqualTo(15.0).Within(1e-9));
                Assert.That(trace.TimeAtDistance(150.0), Is.EqualTo(20.0).Within(1e-9));
                Assert.That(double.IsNaN(trace.TimeAtDistance(151.0)), Is.True, "beyond the ghost's ride");
            });
        }

        [Test]
        public void AGhostFileReadsBackAndADamagedOneIsNoGhost()
        {
            Ride(RideMode.Route, 220.0, 1, null, out HeadlessRide ride);
            RideResult result = ride.Engine.BuildResult();
            GhostFile file = GhostFile.FromRecording("tt_loop", 1, result.RouteTimeS!.Value, result.Recording!);
            GhostFile? back = GhostFile.Parse(file.Write());

            Assert.Multiple(() =>
            {
                Assert.That(back, Is.Not.Null);
                Assert.That(back!.RouteId, Is.EqualTo("tt_loop"));
                Assert.That(back.Laps, Is.EqualTo(1));
                Assert.That(back.TimeS, Is.EqualTo(result.RouteTimeS!.Value).Within(0.01));
                Assert.That(back.Trace.Count, Is.EqualTo(file.Trace.Count));
                Assert.That(back.Trace.TotalDistanceM, Is.EqualTo(file.Trace.TotalDistanceM).Within(0.1));
                Assert.That(back.Trace.TimeAtDistance(1500.0), Is.EqualTo(file.Trace.TimeAtDistance(1500.0)).Within(0.05));
                Assert.That(back.Trace.Sample(60.0).CadenceRpm, Is.EqualTo(file.Trace.Sample(60.0).CadenceRpm).And.GreaterThan(0), "the ghost pedals as the best was ridden");
                Assert.That(GhostFile.Parse("{\"version\": 1, \"routeId\": \"x\", \"t\": [0, 1], \"d\": [0, 5]}")!.Trace.Sample(0.5).CadenceRpm, Is.EqualTo(0), "an older file without cadence");
                Assert.That(file.Write().Length, Is.LessThan(40 * file.Trace.Count + 200), "about 30 bytes a second");
                Assert.That(GhostFile.Parse(null), Is.Null);
                Assert.That(GhostFile.Parse("{\"version\": 1, \"routeId\": \"x\", \"t\": [0, 1], \"d\": [5]}"), Is.Null, "uneven arrays");
                Assert.That(GhostFile.Parse("{\"version\": 2, \"routeId\": \"x\", \"t\": [0], \"d\": [0]}"), Is.Null, "a newer file");
                Assert.That(GhostFile.Parse("{not json"), Is.Null);
                Assert.That(GhostFile.Parse("{\"version\": 1, \"routeId\": \"x\", \"t\": [0, 1], \"d\": [5, 3]}"), Is.Null, "a distance going back");
                Assert.That(GhostFile.FileName("w1/vila criterium", 3), Is.EqualTo("w1_vila_criterium-3.ghost.json"));
            });
        }

        [Test]
        public void ATimeTrialSplitsAtEveryLapSegmentEndAnd5Km()
        {
            RideResult result = Ride(RideMode.TimeTrial, 230.0, 2, null, out HeadlessRide ride);
            var splits = ride.Engine.Splits.ToList();
            TestContext.Out.WriteLine(string.Join("\n", splits.Select(s => s.Number + " " + s.Kind + " " + s.Label + " " + s.DistanceM.ToString("0") + " m " + s.TimeS.ToString("0.0") + " s")));

            Assert.Multiple(() =>
            {
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(splits.Count(s => s.Kind == TimeTrialSplitKind.Segment), Is.EqualTo(4), "two segments on each of two laps");
                Assert.That(splits.Count(s => s.Kind == TimeTrialSplitKind.Distance), Is.EqualTo(1), "5 km of a 6 km ride");
                Assert.That(splits.Count(s => s.Kind == TimeTrialSplitKind.Lap), Is.InRange(1, 2), "the lap lines (the finish is the last)");
                Assert.That(splits.Select(s => s.Number), Is.EqualTo(Enumerable.Range(1, splits.Count)));
                Assert.That(splits.Select(s => s.TimeS), Is.Ordered);
                Assert.That(splits.All(s => s.DeltaS == null), Is.True, "no ghost, no delta");
                Assert.That(ride.Engine.TakesSplits, Is.True);
            });
        }

        [Test]
        public void AFasterTimeTrialPullsAheadOfTheGhostOfAnEarlierRide()
        {
            RideResult first = Ride(RideMode.Route, 200.0, 1, null, out HeadlessRide earlier);
            GhostFile ghost = GhostFile.FromRecording("tt_loop", 1, first.RouteTimeS!.Value, earlier.Engine.BuildResult().Recording!);

            RideSetup setup = RideTestSupport.Setup(RideMode.TimeTrial, Loop(), seed: 3);
            setup.Ghost = GhostFile.Parse(ghost.Write())!.Trace;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(260.0));
            ride.Run(60.0);
            double? early = ride.Engine.GhostDeltaS;
            Assert.That(ride.Engine.TryGetGhostPose(out RouteTrack route, out double ghostS, out _), Is.True);
            double playerS = ride.Engine.Player.PositionS;
            ride.Run(60.0);
            double? later = ride.Engine.GhostDeltaS;
            RideResult result = ride.RunToFinish(3600.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.HasGhost, Is.True);
                Assert.That(route.Id, Is.EqualTo("tt_loop"));
                Assert.That(ghostS, Is.LessThan(playerS), "the stronger rider is ahead of the ghost");
                Assert.That(early, Is.LessThan(0.0), "ahead of the ghost: a negative gap");
                Assert.That(later, Is.LessThan(early!.Value), "and pulling away");
                Assert.That(ride.Engine.Splits.All(s => s.DeltaS < 0.0), Is.True, "every split ahead of the ghost");
                Assert.That(result.RouteTimeS, Is.LessThan(first.RouteTimeS));
            });
        }

        [Test]
        public void SplitsAreOnlyTakenInATimeTrialOrAgainstAGhost()
        {
            Ride(RideMode.Route, 230.0, 2, null, out HeadlessRide ride);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.TakesSplits, Is.False);
                Assert.That(ride.Engine.Splits, Is.Empty);
                Assert.That(ride.Engine.GhostDeltaS, Is.Null);
            });
        }
    }
}
