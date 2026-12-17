#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>
    /// A route's turn at a place cuts inside the corner the other roads start from. Taking another road there
    /// moves the rider onto it where they are, without a jump, and the lane steering brings them in.
    /// </summary>
    [TestFixture]
    public class PlaceTurnSwitchTests
    {
        [TestCase("w1", "w1_serra_climb")]
        [TestCase("w2", "w2_river_loop")]
        public void TakingAnotherRoadInsideAPlacesTurnDoesNotJump(string worldId, string routeId)
        {
            HeroWorlds.TryGet(worldId, out HeroWorld? world);
            WorldNetwork network = world!.Network;
            network.TryGetTrack(routeId, out RouteTrack? route);
            // The first junction where a branch starts away from the route's own point (inside a turn).
            RouteJunction? junction = null;
            RouteBranch? branch = null;
            foreach (RouteJunction candidate in route!.Junctions)
            {
                RoutePose here = route.PoseAt(candidate.S);
                foreach (RouteBranch way in candidate.Branches)
                {
                    network.TryGetTrack(way.Route, out RouteTrack? target);
                    RoutePose there = target!.PoseAt(target.FirstS + way.ToS);
                    if (Math.Sqrt(((here.X - there.X) * (here.X - there.X)) + ((here.Z - there.Z) * (here.Z - there.Z))) > 1.0)
                    {
                        junction = candidate;
                        branch = way;
                        break;
                    }
                }

                if (junction != null)
                {
                    break;
                }
            }

            Assert.That(junction, Is.Not.Null, "a junction inside a turn");
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, route);
            setup.Routes = new RouteCatalog(network.Tracks);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(260.0));
            RideTestSupport.RunUntil(ride, r => r.Engine.Player.PositionS > junction!.S - 60.0, 900.0);
            ride.Engine.ChooseJunction(branch!.Route);
            double worstStep = 0.0;
            double worstOutside = 0.0;
            (double X, double Z) before = Where(ride);
            bool switched = false;
            for (int i = 0; i < 1500; i++)
            {
                ride.Step();
                (double X, double Z) now = Where(ride);
                double step = Math.Sqrt(((now.X - before.X) * (now.X - before.X)) + ((now.Z - before.Z) * (now.Z - before.Z)));
                worstStep = Math.Max(worstStep, step);
                switched |= ride.Engine.CurrentRoute.Id == branch.Route;
                if (switched)
                {
                    worstOutside = Math.Max(worstOutside, Math.Abs(ride.Engine.Player.LaneM));
                }

                before = now;
            }

            Assert.Multiple(() =>
            {
                Assert.That(switched, Is.True, "took " + branch.Route);
                // Sideways the rider stays where they were; the branch starts at most 5 m ahead of them (the place's corner),
                // which is the one step left.
                Assert.That(worstStep, Is.LessThan(5.5), "at most the distance to the branch's start");
                Assert.That(Math.Abs(ride.Engine.Player.LaneM), Is.LessThanOrEqualTo(RouteTrack.MaxLateralOffsetM), "back inside the road");
            });
        }

        /// <summary>Where the player is, with the sideways offset not clamped (as the game draws the rider).</summary>
        private static (double X, double Z) Where(HeadlessRide ride)
        {
            RouteTrack track = ride.Engine.CurrentRoute;
            RoutePose centre = track.PoseAt(ride.Engine.Player.PositionS);
            double lane = ride.Engine.Player.LaneM;
            return (centre.X + (centre.ForwardZ * lane), centre.Z - (centre.ForwardX * lane));
        }
    }
}
