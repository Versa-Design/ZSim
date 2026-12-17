#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>
    /// Traffic over a road network: traffic riders choose their own way at forks (seeded), and one on another road
    /// than the player's rides on out of sight before it rejoins the player's road at the edge of the traffic window.
    /// </summary>
    [TestFixture]
    public class TrafficTurnTests
    {
        private const double JunctionS = 300.0;

        /// <summary>A free ride on the route of a hero world with the most forks, with traffic.</summary>
        private static HeadlessRide WorldRide(string worldId, ulong seed, int traffic = 30)
        {
            HeroWorlds.TryGet(worldId, out HeroWorld? world);
            WorldNetwork network = world!.Network;
            RouteTrack route = network.Routes.OrderByDescending(r => r.Junctions.Count).First();
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, route, seed: seed);
            setup.Routes = new RouteCatalog(network.Tracks);
            setup.Npc.TrafficCount = traffic;
            return new HeadlessRide(setup, new SteadyPowerProfile(220.0), new HeadlessRideOptions { KeepCommandLog = false });
        }

        [TestCase("w1", 3)]
        [TestCase("w2", 2)]
        public void TrafficSpreadsOverTheNetworkAndComesBackWithinTheRejoinDistance(string worldId, int roads)
        {
            HeadlessRide ride = WorldRide(worldId, 7);
            RideEngine engine = ride.Engine;
            var offRoad = new Dictionary<string, double>();
            double longestOff = 0.0;
            int samplesOff = 0;
            var routesSeen = new HashSet<string>();
            for (int s = 0; s < 900; s++)
            {
                ride.Run(1.0);
                string playerRoute = engine.CurrentRoute.Id;
                foreach (RideNpc npc in engine.Npcs)
                {
                    routesSeen.Add(npc.RouteId);
                    if (npc.RouteId == playerRoute)
                    {
                        offRoad.Remove(npc.Id);
                        continue;
                    }

                    samplesOff++;
                    offRoad.TryGetValue(npc.Id, out double ridden);
                    ridden += npc.SpeedMps;
                    offRoad[npc.Id] = ridden;
                    longestOff = Math.Max(longestOff, ridden);
                }
            }

            TestContext.Out.WriteLine("routes seen " + routesSeen.Count + ", rider-seconds off the player's road " + samplesOff + ", longest stretch off " + longestOff.ToString("0") + " m");
            Assert.Multiple(() =>
            {
                Assert.That(routesSeen.Count, Is.GreaterThanOrEqualTo(roads), "traffic rode other roads of the network (W2 has two forks, W1 six)");
                Assert.That(samplesOff, Is.GreaterThan(0));
                Assert.That(longestOff, Is.LessThan(RideEngine.TrafficRejoinAfterM + 60.0), "nobody stays away longer than the rejoin distance");
                Assert.That(engine.Npcs, Has.Count.EqualTo(30));
            });
        }

        [TestCase("w1")]
        [TestCase("w2")]
        public void TheSameSeedTakesTheSameTurns(string worldId)
        {
            string Trace(ulong seed)
            {
                HeadlessRide ride = WorldRide(worldId, seed, 12);
                var trace = new System.Text.StringBuilder();
                for (int s = 0; s < 300; s++)
                {
                    ride.Run(2.0);
                    foreach (RideNpc npc in ride.Engine.Npcs)
                    {
                        trace.Append(npc.RouteId).Append(';');
                    }
                }

                return trace.ToString();
            }

            Assert.That(Trace(11), Is.EqualTo(Trace(11)));
        }

        [Test]
        public void AtASingleForkSomeTrafficTakesEachWay()
        {
            var junction = new RouteJunction(JunctionS, new[] { new RouteBranch("side_road", 0) }, RouteJunction.ContinueId);
            RouteTrack main = RideTestSupport.Straight("main_road", 6000.0, junctions: new[] { junction });
            RouteTrack side = RideTestSupport.Straight("side_road", 4000.0);
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, main, seed: 5);
            setup.Routes = new RouteCatalog(new[] { main, side });
            setup.Npc.TrafficCount = 40;
            setup.Npc.TrafficWindowM = 280.0;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(120.0), new HeadlessRideOptions { KeepCommandLog = false });
            var tookSide = new HashSet<string>();
            var stayed = new HashSet<string>();
            var before = new Dictionary<string, double>();
            for (int s = 0; s < 240; s++)
            {
                ride.Run(1.0);
                foreach (RideNpc npc in ride.Engine.Npcs)
                {
                    if (npc.RouteId == "side_road")
                    {
                        tookSide.Add(npc.Id);
                    }
                    else if (before.TryGetValue(npc.Id, out double at) && at < JunctionS && npc.PositionS > JunctionS + 5.0)
                    {
                        stayed.Add(npc.Id);
                    }

                    before[npc.Id] = npc.RouteId == "main_road" ? npc.PositionS : double.NaN;
                }
            }

            TestContext.Out.WriteLine("took the side road " + tookSide.Count + ", stayed on the main road " + stayed.Count);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("main_road"), "the player keeps the default");
                Assert.That(tookSide.Count, Is.GreaterThan(0), "some traffic turned");
                Assert.That(stayed.Count, Is.GreaterThan(0), "some traffic went straight on");
            });
        }
    }
}
