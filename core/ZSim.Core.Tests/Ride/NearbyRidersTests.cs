#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Npc;
using ZSim.Core.Ride;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The riders-nearby panel.</summary>
    [TestFixture]
    public class NearbyRidersTests
    {
        [Test]
        public void TheRowsAreTheNearestRidersByGapAheadFirstWithThePlayerAmongThem()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(30000.0), seed: 4);
            setup.Npc.TrafficCount = 20;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(220.0));
            ride.Run(90.0);
            var rows = new NearbyRider[7];

            int count = ride.Engine.FillNearbyRiders(rows);

            double playerAt = ride.Engine.Player.RouteDistanceM;
            double speed = Math.Max(RideEngine.NearbyMinSpeedMps, ride.Engine.Player.SpeedMps);
            var nearest = ride.Engine.Npcs.Where(n => !n.HasFinished)
                .OrderBy(n => Math.Abs(n.RouteDistanceM - playerAt)).Take(6).Select(n => n.Id).ToList();
            NearbyRider[] filled = rows.Take(count).ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(count, Is.EqualTo(7));
                Assert.That(filled.Count(r => r.IsPlayer), Is.EqualTo(1), "the player is always a row");
                Assert.That(filled.Where(r => !r.IsPlayer).Select(r => r.Id), Is.EquivalentTo(nearest), "the six nearest NPCs");
                Assert.That(filled.Select(r => r.GapM), Is.Ordered.Descending, "ahead first");
                Assert.That(filled.Single(r => r.IsPlayer).GapM, Is.EqualTo(0.0));
                foreach (NearbyRider row in filled.Where(r => !r.IsPlayer))
                {
                    RideNpc npc = ride.Engine.Npcs.Single(n => n.Id == row.Id);
                    Assert.That(row.GapM, Is.EqualTo(npc.RouteDistanceM - playerAt).Within(1e-9));
                    Assert.That(row.GapS, Is.EqualTo(row.GapM / speed).Within(1e-9));
                    Assert.That(row.Country, Is.EqualTo(npc.Personality.Country));
                    Assert.That(row.Name, Is.EqualTo(npc.Personality.Name));
                    Assert.That(row.Wkg, Is.EqualTo(npc.Power3sW / npc.Personality.WeightKg).Within(1e-9));
                    Assert.That(row.IsPacer, Is.False);
                }
            });
        }

        [Test]
        public void FewerRidersThanRowsFillFewerRows()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(30000.0));
            setup.Npc.CompanionCount = 2;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(20.0);
            var rows = new NearbyRider[10];

            Assert.That(ride.Engine.FillNearbyRiders(rows), Is.EqualTo(4), "the pacer, two companions and the player");
            Assert.That(ride.Engine.FillNearbyRiders(new NearbyRider[1]), Is.EqualTo(1), "one row: the player alone");
            Assert.That(ride.Engine.FillNearbyRiders(Array.Empty<NearbyRider>()), Is.EqualTo(0));
        }

        [Test]
        public void ThePacerIsMarkedAndItsThreeSecondPowerIsItsPace()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(30000.0));
            setup.Npc.PacerTargetWkg = 2.5;
            setup.Npc.CompanionCount = 6;
            setup.Npc.RubberBand = false; // the band would push the pacer after the player
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(120.0);
            var rows = new NearbyRider[10];
            int count = ride.Engine.FillNearbyRiders(rows);
            NearbyRider[] filled = rows.Take(count).ToArray();
            NearbyRider pacer = filled.Single(r => r.IsPacer);
            NearbyRider me = filled.Single(r => r.IsPlayer);

            Assert.Multiple(() =>
            {
                Assert.That(pacer.Id, Is.EqualTo("pacer_carmen"));
                Assert.That(pacer.Wkg, Is.EqualTo(2.5).Within(0.25), "the pacer holds 2.5 W/kg");
                Assert.That(me.Wkg, Is.EqualTo(200.0 / setup.Rider.RiderMassKg).Within(0.15), "the player's 3 s power over its mass");
                Assert.That(filled.Any(r => r.IsDrafting), Is.True, "somebody in the group sits on a wheel");
            });
        }

        [Test]
        public void FillingTheRowsAllocatesNothing()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(20000.0), seed: 6);
            setup.Npc.RaceFieldSize = 60;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(230.0), new HeadlessRideOptions { KeepCommandLog = false });
            ride.Run(30.0);
            var rows = new NearbyRider[10];
            ride.Engine.FillNearbyRiders(rows);

            long before = GC.GetAllocatedBytesForCurrentThread();
            int total = 0;
            for (int i = 0; i < 100; i++)
            {
                total += ride.Engine.FillNearbyRiders(rows);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Multiple(() =>
            {
                Assert.That(allocated, Is.EqualTo(0));
                Assert.That(total, Is.EqualTo(1000));
            });
        }

        [Test]
        public void ThePowerWindowIsTheMeanOfTheLastSamples()
        {
            var window = new PowerWindow(4);
            Assert.That(window.MeanW, Is.EqualTo(0.0));
            window.Add(100.0);
            window.Add(200.0);
            Assert.That(window.MeanW, Is.EqualTo(150.0));
            window.Add(300.0);
            window.Add(400.0);
            window.Add(500.0);
            Assert.Multiple(() =>
            {
                Assert.That(window.Count, Is.EqualTo(4));
                Assert.That(window.MeanW, Is.EqualTo(350.0).Within(1e-9), "200, 300, 400, 500");
                Assert.That(() => new PowerWindow(0), Throws.InstanceOf<ArgumentOutOfRangeException>());
            });
        }
    }
}
