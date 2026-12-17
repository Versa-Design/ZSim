#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Fit;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Ghost / PB rides: a previous recording replayed as a translucent rider.</summary>
    [TestFixture]
    public class RideGhostTests
    {
        [Test]
        public void TheGhostReplaysThePositionsOfThePreviousRecording()
        {
            RouteTrack road = HeadlessRide.FlatRoute(8000.0);
            var first = new HeadlessRide(RideTestSupport.Setup(RideMode.Route, road), new SteadyPowerProfile(240.0));
            first.Run(190.0);
            RideResult recorded = first.Engine.BuildResult();
            double[] recordedDistance = FitDecoder.Decode(recorded.FitBytes)
                .Of(FitProfile.MesgNum.Record)
                .Select(r => FitScaling.DecodeDistance((uint)r.GetInteger(FitProfile.RecordField.Distance)!.Value))
                .ToArray();
            GhostTrace ghost = GhostTrace.FromRecording(recorded.Recording!);

            RideSetup setup = RideTestSupport.Setup(RideMode.Ghost, road);
            setup.Ghost = ghost;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(170.0));
            foreach (int second in new[] { 30, 60, 90, 120, 150 })
            {
                RideTestSupport.RunUntil(ride, r => r.Engine.MovingTimeS >= second - 1e-9, 200.0);
                GhostSample now = ride.Engine.GhostState!.Value;
                Assert.That(now.DistanceM, Is.EqualTo(recordedDistance[second]).Within(0.05), "at " + second + " s of riding");
            }

            Assert.Multiple(() =>
            {
                Assert.That(ghost.RiderId, Is.EqualTo("ghost:pb"));
                Assert.That(GhostTrace.IsGhostRiderId(ghost.RiderId), Is.True);
                Assert.That(ghost.Count, Is.EqualTo(recorded.Recording!.Summary.TimerTimeS));
                Assert.That(ride.Engine.Session.TryGetRider(ghost.RiderId, out SessionRider? rider), Is.True, "published through the session host");
                Assert.That(rider!.Origin, Is.EqualTo(RiderOrigin.Npc));
                Assert.That(rider.LastSnapshot.DistanceM, Is.GreaterThan(ride.Engine.Player.PositionS + 50.0), "the 240 W ghost is ahead of the 170 W rider");
                Assert.That(rider.LastSnapshot.DistanceM, Is.EqualTo(ride.Engine.GhostState!.Value.DistanceM).Within(2.0));
                Assert.That(ride.Engine.Npcs, Is.Empty, "the ghost is not a rider of the world: no draft, no neighbour");
            });

            ride.Run(60.0);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.GhostState!.Value.Finished, Is.True, "the recording is over");
                Assert.That(ride.Engine.GhostState!.Value.DistanceM, Is.EqualTo(recordedDistance[recordedDistance.Length - 1]).Within(1e-9));
                Assert.That((ride.Engine.Session.Riders.Single(r => r.RiderId == ghost.RiderId).LastSnapshot.Flags & RiderSnapshotFlags.Finished) != 0, Is.True);
            });
        }

        [Test]
        public void AGhostTraceInterpolatesBetweenItsPoints()
        {
            var trace = new GhostTrace("t", "Trace", new[] { 0.0, 1.0, 2.0 }, new[] { 0.0, 10.0, 30.0 }, new[] { 10.0, 10.0, 20.0 });

            Assert.Multiple(() =>
            {
                Assert.That(trace.Sample(-1.0).DistanceM, Is.EqualTo(0.0));
                Assert.That(trace.Sample(0.5).DistanceM, Is.EqualTo(5.0));
                Assert.That(trace.Sample(1.5).DistanceM, Is.EqualTo(20.0));
                Assert.That(trace.Sample(1.5).SpeedMps, Is.EqualTo(15.0));
                Assert.That(trace.Sample(2.0).Finished, Is.False);
                Assert.That(trace.Sample(2.5).Finished, Is.True);
                Assert.That(trace.Sample(2.5).DistanceM, Is.EqualTo(30.0));
                Assert.That(trace.DurationS, Is.EqualTo(2.0));
                Assert.That(trace.TotalDistanceM, Is.EqualTo(30.0));
                Assert.That(() => new GhostTrace("t", "x", new[] { 0.0, 0.0 }, new[] { 0.0, 1.0 }), Throws.ArgumentException);
                Assert.That(() => new GhostTrace("t", "x", new[] { 0.0, 1.0 }, new[] { 2.0, 1.0 }), Throws.ArgumentException);
            });
        }
    }
}
