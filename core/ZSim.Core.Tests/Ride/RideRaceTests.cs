#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Npc;
using ZSim.Core.Ride;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Instant races and the NPC world around the player.</summary>
    [TestFixture]
    public class RideRaceTests
    {
        private static RideResult Race(ulong seed, out HeadlessRide ride, double powerW = 230.0, int field = 20)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(3000.0), ftpW: 250.0, seed: seed);
            setup.Npc.RaceFieldSize = field;
            setup.Npc.RaceCategory = RaceCategory.C;
            ride = new HeadlessRide(setup, new SteadyPowerProfile(powerW));
            return ride.RunToFinish(900.0);
        }

        [Test]
        public void ARaceAgainst20NpcsFinishesWithAStandingsList()
        {
            RideResult result = Race(7, out HeadlessRide ride);
            IReadOnlyList<RaceStanding> standings = result.RaceStandings;
            List<RaceStanding> finishers = standings.Where(s => s.HasFinished).ToList();
            TestContext.Out.WriteLine(string.Join("\n", standings.Select(s => s.ToString())));

            Assert.Multiple(() =>
            {
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(ride.Engine.Npcs, Has.Count.EqualTo(20));
                Assert.That(standings, Has.Count.EqualTo(21));
                Assert.That(standings.Select(s => s.Position), Is.EqualTo(Enumerable.Range(1, 21)));
                Assert.That(standings.Count(s => s.IsPlayer), Is.EqualTo(1));
                Assert.That(standings.Single(s => s.IsPlayer).HasFinished, Is.True);
                Assert.That(finishers.Select(s => s.FinishTimeS), Is.Ordered, "finishers by time");
                Assert.That(standings.SkipWhile(s => s.HasFinished).All(s => !s.HasFinished), Is.True, "then the riders still racing");
                Assert.That(standings.Where(s => !s.HasFinished).Select(s => s.RaceDistanceM), Is.Ordered.Descending);
                Assert.That(finishers[0].GapS, Is.EqualTo(0.0));
                Assert.That(finishers.All(s => s.RaceDistanceM >= 3000.0 - 20.0), Is.True);
                Assert.That(result.RouteTimeS, Is.EqualTo(standings.Single(s => s.IsPlayer).FinishTimeS).Within(1e-9));
                Assert.That(finishers[0].FinishTimeS, Is.GreaterThan(3000.0 / 16.0).And.LessThan(3000.0 / 8.0), "a plausible winning time over 3 km");
            });
        }

        [Test]
        public void TheSameSeedGivesTheSameRaceAndAnotherSeedAnotherOne()
        {
            RideResult first = Race(7, out _);
            RideResult again = Race(7, out _);
            RideResult other = Race(8, out _);

            Assert.Multiple(() =>
            {
                Assert.That(again.RaceStandings.Select(s => s.RiderId), Is.EqualTo(first.RaceStandings.Select(s => s.RiderId)));
                Assert.That(again.RaceStandings.Select(s => s.FinishTimeS), Is.EqualTo(first.RaceStandings.Select(s => s.FinishTimeS)));
                Assert.That(again.FitBytes, Is.EqualTo(first.FitBytes), "the ride file is byte-identical");
                Assert.That(other.RaceStandings.Select(s => s.FinishTimeS), Is.Not.EqualTo(first.RaceStandings.Select(s => s.FinishTimeS)));
            });
        }

        [Test]
        public void TheStartPenHoldsEveryoneUntilGoAndTheFieldDrafts()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(5000.0), seed: 3);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(230.0));
            RideEngine engine = ride.Engine;
            double[] pen = engine.Npcs.Select(n => n.RouteDistanceM).ToArray();
            RideTestSupport.RunUntil(ride, r => r.Engine.State == RideState.Countdown, 10.0);
            ride.Run(2.9);
            double[] stillInPen = engine.Npcs.Select(n => n.RouteDistanceM).ToArray();
            ride.Run(90.0);

            Assert.Multiple(() =>
            {
                Assert.That(stillInPen, Is.EqualTo(pen), "nobody moves in the countdown");
                Assert.That(pen.Max(), Is.LessThanOrEqualTo(engine.Player.RouteDistanceM), "the player is on the line, the field behind or beside");
                Assert.That(engine.Npcs.Count(n => n.DraftSaving > 0.0), Is.GreaterThan(5), "the bunch drafts");
                Assert.That(engine.Npcs.All(n => n.SpeedMps > 5.0), Is.True, "everyone is racing");
                Assert.That(engine.Session.LastTickSnapshots.Count(s => (s.Flags & RiderSnapshotFlags.Npc) != 0), Is.EqualTo(20));
                Assert.That(engine.Session.LastTickSnapshots.Count(s => (s.Flags & RiderSnapshotFlags.Player) != 0), Is.EqualTo(1));
            });
        }

        [Test]
        public void ARaceOfTruthHasNoDraft()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(5000.0), seed: 3);
            setup.Npc.DraftEnabled = false;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(230.0));
            bool anyDraft = false;
            for (int i = 0; i < 60 * 50; i++)
            {
                ride.Step();
                anyDraft |= ride.Engine.Player.DraftSaving > 0.0 || ride.Engine.Npcs.Any(n => n.DraftSaving > 0.0);
            }

            Assert.That(anyDraft, Is.False);
        }

        [Test]
        public void ATimeTrialIsSoloWithoutDraft()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.TimeTrial, HeadlessRide.FlatRoute(2000.0));
            setup.Npc.TrafficCount = 20;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            RideResult result = ride.RunToFinish(400.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Npcs, Is.Empty, "no traffic in a time trial");
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(result.RouteTimeS, Is.GreaterThan(0.0));
                Assert.That(result.RoutePersonalBest, Is.True);
            });
        }

        [Test]
        public void FreeRideTrafficStreamsAroundThePlayer()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(20000.0));
            setup.Npc.TrafficCount = 20;
            setup.Npc.TrafficWindowM = 300.0;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0));
            double maxGap = 0.0;
            for (int i = 0; i < 300 * 50; i++)
            {
                ride.Step();
                if (ride.Engine.State == RideState.Riding)
                {
                    double player = ride.Engine.Player.RouteDistanceM;
                    maxGap = System.Math.Max(maxGap, ride.Engine.Npcs.Max(n => System.Math.Abs(n.RouteDistanceM - player)));
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Npcs, Has.Count.EqualTo(20));
                Assert.That(ride.Engine.Npcs.All(n => n.IsTraffic && n.Personality.Role == NpcRole.Traffic), Is.True);
                Assert.That(maxGap, Is.LessThan(300.0 + 5.0), "riders leave one side of the window and come back on the other");
                Assert.That(ride.Engine.Player.DistanceM, Is.GreaterThan(2000.0));
            });
        }
    }
}
