#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Core.Routes.Worlds;
using ZSim.Core.Tests.Ride;

namespace ZSim.Core.Tests.Routes.Worlds
{
    /// <summary>
    /// W1 "Costa d'Azahar" as a road network: every track valid, shared roads identical, every
    /// fork leading somewhere, no dead end, the intended route figures, and a free ride that turns without a jump.
    /// </summary>
    [TestFixture]
    public class WorldNetworkTests
    {
        private static WorldNetwork Network
        {
            get { return W1CostaAzahar.Network; }
        }

        /// <summary>Length (km) and ascent (m) of each route as laid out.</summary>
        private static IEnumerable<TestCaseData> RouteFigures()
        {
            yield return new TestCaseData("w1_vila_criterium", 2.56, 1.0, true);
            yield return new TestCaseData("w1_serra_climb", 11.52, 418.0, false);
            yield return new TestCaseData("w1_marjal_loop", 15.77, 4.0, true);
            yield return new TestCaseData("w1_horta_loop", 18.51, 156.0, true);
            yield return new TestCaseData("w1_cap_blanc_loop", 20.19, 157.0, true);
            yield return new TestCaseData("w1_serra_loop", 26.54, 469.0, true);
            yield return new TestCaseData("w1_costa_marjal", 34.28, 159.0, true);
            yield return new TestCaseData("w1_gran_fondo", 44.86, 473.0, true);
        }

        [Test]
        public void EveryTrackValidatesWithoutAnIssue()
        {
            Assert.Multiple(() =>
            {
                Assert.That(Network.Routes, Has.Count.EqualTo(8));
                Assert.That(Network.LinkTracks, Has.Count.EqualTo(13));
                foreach (RouteTrack track in Network.Tracks)
                {
                    Assert.That(RouteValidator.Validate(track).Issues, Is.Empty, track.Id);
                    Assert.That(track.World, Is.EqualTo(W1CostaAzahar.WorldId), track.Id);
                }
            });
        }

        [TestCaseSource(nameof(RouteFigures))]
        public void RouteLengthAndAscentAreThoseOfThePlan(string id, double lengthKm, double ascentM, bool loop)
        {
            Assert.That(Network.TryGetTrack(id, out RouteTrack? route), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(route!.LengthM / 1000.0, Is.EqualTo(lengthKm).Within(0.02 * lengthKm));
                Assert.That(route.AscentM, Is.EqualTo(ascentM).Within(Math.Max(3.0, 0.02 * ascentM)));
                Assert.That(route.IsClosedLoop, Is.EqualTo(loop));
                Assert.That(route.GetSample(0).X, Is.EqualTo(400.0).Within(1e-6), "every route starts on the Passeig line");
                Assert.That(route.GetSample(0).Z, Is.EqualTo(-60.0).Within(1e-6));
            });
        }

        [Test]
        public void TheRoutesScreenListsEveryRouteWithTheFiguresOfItsTrack()
        {
            RouteLibrary library = RouteLibrary.CreateBuiltIn();
            Assert.Multiple(() =>
            {
                Assert.That(library.GetByCategory(RouteCategory.CostaAzahar).Select(d => d.Id), Is.EqualTo(Network.Routes.Select(r => r.Id)));
                foreach (RouteDescriptor descriptor in W1CostaAzahar.Descriptors)
                {
                    RouteTrack track = library.GetRoute(descriptor.Id);
                    Assert.That(descriptor.LengthM, Is.EqualTo(track.LengthM).Within(0.005 * track.LengthM), descriptor.Id);
                    Assert.That(descriptor.AscentM, Is.EqualTo(track.AscentM).Within(3.0), descriptor.Id);
                    Assert.That(descriptor.IsLoop, Is.EqualTo(track.IsClosedLoop), descriptor.Id);
                    Assert.That(descriptor.Name, Is.EqualTo(track.Name), descriptor.Id);
                    Assert.That(descriptor.Difficulty, Is.EqualTo(RouteDifficulty.Estimate(track)).Within(1), descriptor.Id);
                }
            });
        }

        [Test]
        public void TheRoadIsTheSameWhicheverTrackRidesIt()
        {
            // Every branch: the point where the rider leaves one track is the point where they join the other.
            int checkedBranches = 0;
            Assert.Multiple(() =>
            {
                foreach (RouteTrack track in Network.Tracks)
                {
                    foreach (RouteJunction junction in track.Junctions)
                    {
                        RoutePose here = track.PoseAt(junction.S);
                        foreach (RouteBranch branch in junction.Branches)
                        {
                            Assert.That(Network.TryGetTrack(branch.Route, out RouteTrack? target), Is.True, track.Id + " -> " + branch.Route);
                            Assert.That(branch.ToS, Is.InRange(0.0, target!.LastS), track.Id + " -> " + branch.Route);
                            RoutePose there = target.PoseAt(target.FirstS + branch.ToS);
                            double gap = Math.Sqrt(Sq(here.X - there.X) + Sq(here.Y - there.Y) + Sq(here.Z - there.Z));
                            // A track turning at the place cuts inside its corner; it parts there by at most the turn's reach.
                            double reach = Network.PlaceTurns.Where(t => Sq(here.X - t.X) + Sq(here.Z - t.Z) < Sq(t.TangentM)).Select(t => t.TangentM).DefaultIfEmpty(0.01).Max();
                            Assert.That(gap, Is.LessThan(reach), track.Id + " at " + junction.S + " -> " + branch.Route + " at " + branch.ToS);
                            Assert.That(branch.Label, Is.Not.Null.And.Not.Empty);
                            Assert.That(branch.Turn, Is.Not.EqualTo(RouteTurn.None));
                            checkedBranches++;
                        }
                    }
                }

                Assert.That(checkedBranches, Is.GreaterThan(60));
            });
        }

        [Test]
        public void ARouteAndTheLinkTracksAlongItShareTheirPoints()
        {
            // The Horta Loop rides the grove road; the grove road's own track has the same samples.
            Assert.That(Network.TryGetTrack("w1_horta_loop", out RouteTrack? loop), Is.True);
            Assert.That(Network.TryGetTrack(WorldNetwork.LinkTrackId("w1", "grove", true), out RouteTrack? grove), Is.True);
            // Away from its two ends (there the loop rides its turns at the places), every point of the grove road
            // is a point of the loop.
            double worst = 0.0;
            int compared = 0;
            for (int i = 0; i < grove!.SampleCount; i++)
            {
                RouteSample a = grove.GetSample(i);
                if (a.S < WorldNetworkBuilder.TurnMaxRadiusM * 2.0 || a.S > grove.LastS - (WorldNetworkBuilder.TurnMaxRadiusM * 2.0))
                {
                    continue;
                }

                double nearest = double.MaxValue;
                for (int k = 0; k < loop!.SampleCount; k++)
                {
                    RouteSample b = loop.GetSample(k);
                    nearest = Math.Min(nearest, Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z))));
                }

                worst = Math.Max(worst, nearest);
                compared++;
            }

            Assert.That(compared, Is.GreaterThan(100));
            Assert.That(worst, Is.LessThan(0.001));
        }

        [Test]
        public void EveryJunctionDefaultLeadsSomewhereAndNoLinkTrackIsADeadEnd()
        {
            Assert.Multiple(() =>
            {
                foreach (RouteTrack track in Network.Tracks)
                {
                    foreach (RouteJunction junction in track.Junctions)
                    {
                        Assert.That(
                            junction.Default == RouteJunction.ContinueId || junction.Branches.Any(b => b.Route == junction.Default),
                            Is.True,
                            track.Id + " at " + junction.S);
                    }
                }

                foreach (RouteTrack link in Network.LinkTracks)
                {
                    Assert.That(link.Junctions, Is.Not.Empty, link.Id);
                    RouteJunction end = link.Junctions[link.Junctions.Count - 1];
                    Assert.That(end.S, Is.EqualTo(link.LastS), link.Id + ": the way on is chosen at the very end");
                    if (!link.IsClosedLoop)
                    {
                        Assert.That(end.Default, Is.Not.EqualTo(RouteJunction.ContinueId), link.Id + ": its default leads off the road's end");
                    }
                }

                foreach (RouteTrack route in Network.Routes)
                {
                    Assert.That(route.Junctions.All(j => j.Default == RouteJunction.ContinueId), Is.True, route.Id + " follows itself by default");
                    Assert.That(route.Junctions.All(j => j.ContinueTurn != RouteTurn.None && !string.IsNullOrEmpty(j.ContinueLabel)), Is.True, route.Id + " names its own way at every fork");
                }
            });
        }

        [Test]
        public void EveryRoadCanBeReachedFromTheTownCircuit()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { W1CostaAzahar.CircuitRouteId };
            var queue = new Queue<string>(seen);
            while (queue.Count > 0)
            {
                Network.TryGetTrack(queue.Dequeue(), out RouteTrack? track);
                foreach (RouteBranch branch in track!.Junctions.SelectMany(j => j.Branches))
                {
                    if (seen.Add(branch.Route))
                    {
                        queue.Enqueue(branch.Route);
                    }
                }
            }

            Assert.That(Network.LinkTracks.Select(t => t.Id), Is.SubsetOf(seen));
        }

        [Test]
        public void SegmentsAreTheTwoKomsTheThreeSprintsAndTheLap()
        {
            var ids = new HashSet<string>(Network.Routes.SelectMany(r => r.Segments).Select(s => WorldNetworkBuilder.WorldSegmentId(s.Id)));
            Network.TryGetTrack("w1_serra_climb", out RouteTrack? climb);
            Network.TryGetTrack(W1CostaAzahar.CircuitRouteId, out RouteTrack? circuit);
            Network.TryGetTrack("w1_gran_fondo", out RouteTrack? fondo);
            RouteSegment kom = climb!.Segments.Single(s => s.Id == "kom_serra");
            RouteSegment sprint = circuit!.Segments.Single(s => s.Id == "sprint_passeig");

            Assert.Multiple(() =>
            {
                Assert.That(ids, Is.EquivalentTo(new[] { "lap", "kom_serra", "kom_cap_blanc", "sprint_passeig", "sprint_platja", "sprint_marjal" }));
                Assert.That(kom.EndS, Is.EqualTo(climb.LastS).Within(0.01), "the KOM ends on the summit");
                Assert.That(climb.ElevationAt(kom.EndS) - climb.ElevationAt(kom.StartS), Is.EqualTo(360.0).Within(1.0));
                Assert.That(climb.AverageGradeBetween(kom.StartS, kom.EndS), Is.EqualTo(6.0).Within(0.1));
                Assert.That(sprint.EndS, Is.EqualTo(circuit.LastS).Within(0.01), "the sprint ends on the line");
                Assert.That(sprint.LengthM, Is.EqualTo(250.0).Within(1.0));
                Assert.That(fondo!.Segments.Count(s => WorldNetworkBuilder.WorldSegmentId(s.Id) == "sprint_passeig"), Is.EqualTo(3), "once a lap of the town");
            });
        }

        [Test]
        public void SprintsAreOnStraightsAndRoadsStayWithinRideableGrades()
        {
            Assert.Multiple(() =>
            {
                foreach (RouteTrack track in Network.LinkTracks.Concat(Network.Routes))
                {
                    foreach (RouteSegment sprint in track.Segments.Where(s => s.Type == SegmentType.Sprint))
                    {
                        double turn = Math.Abs(Wrap(track.HeadingAt(sprint.EndS) - track.HeadingAt(sprint.StartS)));
                        Assert.That(turn * 180.0 / Math.PI, Is.LessThan(10.0), track.Id + " " + sprint.Id);
                    }

                    double steepest = Enumerable.Range(0, track.SampleCount).Max(i => Math.Abs(track.GetSample(i).GradePercent));
                    Assert.That(steepest, Is.LessThan(10.0), track.Id);
                }
            });
        }

        [Test]
        public void BuildingTheMapTwiceGivesTheSameTracks()
        {
            WorldNetwork again = WorldNetworkBuilder.Build(W1CostaAzahar.CreateMap());
            Assert.Multiple(() =>
            {
                Assert.That(again.Tracks.Select(t => t.Id), Is.EqualTo(Network.Tracks.Select(t => t.Id)));
                foreach (RouteTrack track in Network.Tracks)
                {
                    again.TryGetTrack(track.Id, out RouteTrack? other);
                    Assert.That(RouteJson.ToJson(other!), Is.EqualTo(RouteJson.ToJson(track)), track.Id);
                }
            });
        }

        [Test]
        public void ABrokenMapIsRefusedWithTheLinkNamed()
        {
            WorldMap map = W1CostaAzahar.CreateMap();
            var gap = new WorldMap(
                "w9",
                "Broken",
                1,
                map.Places,
                map.Links,
                map.Segments,
                new[] { new WorldRoute("w9_gap", "Gap", new[] { new WorldStep("town_pm"), new WorldStep("grove") }) });
            var overlap = new WorldMap(
                "w9",
                "Broken",
                1,
                map.Places,
                new[] { new WorldLink("tight", "Tight", "passeig", "vila_sud", new[] { new WorldCorner(400, -240, 400) }, Array.Empty<WorldHeight>(), WorldBiome.Town, 6.0) },
                Array.Empty<WorldSegment>(),
                Array.Empty<WorldRoute>());

            Assert.Multiple(() =>
            {
                Assert.That(Assert.Throws<RouteFormatException>(() => WorldNetworkBuilder.Build(gap))!.Message, Does.Contain("grove"));
                Assert.That(Assert.Throws<RouteFormatException>(() => WorldNetworkBuilder.Build(overlap))!.Message, Does.Contain("tight"));
            });
        }

        [Test]
        public void AFreeRideTurnsFromALinkOntoTheTownCircuitWithoutAJump()
        {
            // The marsh road back to town ends at the circuit: the rider joins Vila Criterium where the marsh road meets it.
            Network.TryGetTrack(WorldNetwork.LinkTrackId("w1", "marsh", false), out RouteTrack? marsh);
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, marsh!);
            setup.Routes = new RouteCatalog(Network.Tracks);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(260.0));
            double worstStep = 0.0;
            double lastX = double.NaN;
            double lastZ = double.NaN;
            for (int i = 0; i < 600 * 50 && ride.Engine.CurrentRoute.Id != W1CostaAzahar.CircuitRouteId; i++)
            {
                ride.Step();
                (double x, double z) = RiderAt(ride);
                if (!double.IsNaN(lastX))
                {
                    worstStep = Math.Max(worstStep, Math.Sqrt(Sq(x - lastX) + Sq(z - lastZ)));
                }

                lastX = x;
                lastZ = z;
            }

            RouteJunction end = marsh!.Junctions[marsh.Junctions.Count - 1];
            double expected = end.Branches.Single().ToS;
            ride.Step();
            (double afterX, double afterZ) = RiderAt(ride);
            worstStep = Math.Max(worstStep, Math.Sqrt(Sq(afterX - lastX) + Sq(afterZ - lastZ)));
            ride.Run(30.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "the end of the marsh road is not the end of the ride");
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo(W1CostaAzahar.CircuitRouteId));
                Assert.That(ride.Engine.Player.PositionS, Is.GreaterThan(expected).And.LessThan(expected + 400.0));
                Assert.That(worstStep, Is.LessThan(1.0), "the rider moves less than a metre a tick, also across the turn");
            });
        }

        /// <summary>Where the player is, sideways offset included (a switch keeps the rider where they are, offset and all).</summary>
        private static (double X, double Z) RiderAt(HeadlessRide ride)
        {
            RoutePose centre = ride.Engine.CurrentRoute.PoseAt(ride.Engine.Player.PositionS);
            double lane = ride.Engine.Player.LaneM;
            return (centre.X + (centre.ForwardZ * lane), centre.Z - (centre.ForwardX * lane));
        }

        private static double Sq(double v)
        {
            return v * v;
        }

        private static double Wrap(double angle)
        {
            while (angle > Math.PI)
            {
                angle -= 2.0 * Math.PI;
            }

            while (angle < -Math.PI)
            {
                angle += 2.0 * Math.PI;
            }

            return angle;
        }
    }
}
