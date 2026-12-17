#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Npc;
using ZSim.Core.Ride;
using ZSim.Core.Session;
using ZSim.Core.Tests.Npc;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Riders keep right: the player, the field and the pacer group; overtakes on the left.</summary>
    [TestFixture]
    public sealed class RideLaneTests
    {
        [Test]
        public void ThePlayerAndARaceFieldOfFortyRideRightOfCentre()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(40000.0), seed: 7);
            setup.Npc.RaceFieldSize = 40;
            setup.Npc.RaceCategory = RaceCategory.C;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(230.0), new HeadlessRideOptions { KeepCommandLog = false });

            double player = 0.0;
            double field = 0.0;
            int samples = 0;
            for (int second = 0; second < 600; second++)
            {
                ride.Run(1.0);
                player += ride.Engine.Player.LaneM;
                field += ride.Engine.Npcs.Average(n => n.LaneM);
                samples++;
            }

            player /= samples;
            field /= samples;
            TestContext.Out.WriteLine("mean lane over 10 min: player " + player.ToString("0.00") + " m, field of 40 " + field.ToString("0.00") + " m");
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Npcs.Count, Is.EqualTo(40));
                Assert.That(player, Is.EqualTo(RideSetup.DefaultPlayerLaneM).Within(0.3), "the player keeps its line right of centre");
                Assert.That(field, Is.GreaterThan(0.25), "the field rides right of centre (0.42 m with seed 7)");
            });
        }

        [Test]
        public void ThePaceGroupRidesRightOfCentre()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(30000.0), seed: 11);
            setup.Npc.PacerTargetWkg = 2.5;
            setup.Npc.CompanionCount = 6;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(180.0), new HeadlessRideOptions { KeepCommandLog = false });

            double group = 0.0;
            int samples = 0;
            for (int second = 0; second < 600; second++)
            {
                ride.Run(1.0);
                group += ride.Engine.Npcs.Average(n => n.LaneM);
                samples++;
            }

            Assert.That(group / samples, Is.GreaterThan(0.4));
        }

        [Test]
        public void ARiderPassesASlowerOneOnItsLeft()
        {
            var brain = new NpcBrain(NpcBrainTests.Racer(draftSeeking: 0.0), new XorShiftRandom(5));
            var blocker = new List<NpcNeighbour> { new NpcNeighbour(4.0, 0.0, 8.0, false) };

            NpcDecision decision = brain.Tick(Context(blocker, lane: 0.8));

            Assert.That(decision.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Overtake));
            Assert.That(decision.Lane.TargetLaneM, Is.LessThan(0.8), "on the left of the rider it passes");
        }

        [Test]
        public void WithNoRoomOnTheLeftARiderPassesOnTheRight()
        {
            var brain = new NpcBrain(NpcBrainTests.Racer(draftSeeking: 0.0), new XorShiftRandom(5));
            var blocker = new List<NpcNeighbour> { new NpcNeighbour(4.0, 0.0, 8.0, false) };

            NpcDecision decision = brain.Tick(Context(blocker, lane: -2.0));

            Assert.That(decision.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Overtake));
            Assert.That(decision.Lane.TargetLaneM, Is.GreaterThan(-2.0));
        }

        private static NpcContext Context(IReadOnlyList<NpcNeighbour> neighbours, double lane)
        {
            return new NpcContext
            {
                DeltaTimeS = 0.02,
                SpeedMps = 10.0,
                DistanceM = 1000.0,
                LaneM = lane,
                LaneHalfWidthM = 2.5,
                WPrimeBalanceJ = 20000.0,
                Neighbours = neighbours,
            };
        }
    }
}
