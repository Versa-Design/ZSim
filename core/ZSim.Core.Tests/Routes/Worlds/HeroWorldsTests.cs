#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Routes.Worlds
{
    /// <summary>
    /// What every world laid out as a road network must be, run over each world of <see cref="HeroWorlds"/>: valid tracks
    /// of that world, the same road whichever track rides it (a branch joins its target at the place, inside the turn there), a default at every
    /// fork, no dead end, every road reachable, and the same tracks when built again. World-specific figures are in
    /// <see cref="WorldNetworkTests"/> (W1) and <see cref="W2NetworkTests"/>.
    /// </summary>
    [TestFixture]
    public class HeroWorldsTests
    {
        private static IEnumerable<TestCaseData> Worlds()
        {
            return HeroWorlds.All.Select(w => new TestCaseData(w.Id).SetArgDisplayNames(w.Id));
        }

        [Test]
        public void TheWorldsAreW1ThenW2EachWithItsShelfAndRoutes()
        {
            Assert.Multiple(() =>
            {
                Assert.That(HeroWorlds.All.Select(w => w.Id), Is.EqualTo(new[] { W1CostaAzahar.WorldId, W2AltaMontana.WorldId }));
                foreach (HeroWorld world in HeroWorlds.All)
                {
                    Assert.That(world.Descriptors.Select(d => d.Category), Is.All.EqualTo(world.Category), world.Id);
                    Assert.That(world.Descriptors.Select(d => d.Id), Is.EqualTo(world.Network.Routes.Select(r => r.Id)), world.Id);
                    Assert.That(world.Network.Map.Id, Is.EqualTo(world.Id));
                }

                Assert.That(HeroWorlds.All.Select(w => w.Category), Is.Unique);
            });
        }

        [Test]
        public void ATrackIsFoundInItsOwnWorldOnly()
        {
            W2AltaMontana.Network.TryGetTrack(WorldNetwork.LinkTrackId(W2AltaMontana.WorldId, "puertu", true), out RouteTrack? climb);
            W1CostaAzahar.Network.TryGetTrack(W1CostaAzahar.CircuitRouteId, out RouteTrack? circuit);
            Assert.Multiple(() =>
            {
                Assert.That(HeroWorlds.TryGetWorldOf(climb, out HeroWorld? w2), Is.True);
                Assert.That(w2!.Id, Is.EqualTo(W2AltaMontana.WorldId));
                Assert.That(HeroWorlds.TryGetWorldOf(circuit, out HeroWorld? w1), Is.True);
                Assert.That(w1!.Id, Is.EqualTo(W1CostaAzahar.WorldId));
                Assert.That(HeroWorlds.TryGetWorldOf(null, out _), Is.False);
                Assert.That(HeroWorlds.TryGet("w9", out _), Is.False);
                Assert.That(WorldMaps.SharesSegments(W1CostaAzahar.WorldId) && WorldMaps.SharesSegments(W2AltaMontana.WorldId), Is.True);
                Assert.That(WorldMaps.SharesSegments(null) || WorldMaps.SharesSegments("generated"), Is.False);
            });
        }

        [TestCaseSource(nameof(Worlds))]
        public void EveryTrackValidatesAndCarriesItsWorld(string worldId)
        {
            WorldNetwork network = Network(worldId);
            Assert.Multiple(() =>
            {
                foreach (RouteTrack track in network.Tracks)
                {
                    Assert.That(RouteValidator.Validate(track).Issues, Is.Empty, track.Id);
                    Assert.That(track.World, Is.EqualTo(worldId), track.Id);
                }
            });
        }

        [TestCaseSource(nameof(Worlds))]
        public void EveryBranchJoinsItsTargetAtItsPlace(string worldId)
        {
            WorldNetwork network = Network(worldId);
            int branches = 0;
            Assert.Multiple(() =>
            {
                foreach (RouteTrack track in network.Tracks)
                {
                    foreach (RouteJunction junction in track.Junctions)
                    {
                        RoutePose here = track.PoseAt(junction.S);
                        foreach (RouteBranch branch in junction.Branches)
                        {
                            Assert.That(network.TryGetTrack(branch.Route, out RouteTrack? target), Is.True, track.Id + " -> " + branch.Route);
                            RoutePose there = target!.PoseAt(target.FirstS + branch.ToS);
                            Assert.That(JoinsAtItsPlace(network, here, there, out double gap), Is.True, track.Id + " at " + junction.S + " -> " + branch.Route + ": " + gap.ToString("0.00") + " m apart");
                            Assert.That(branch.Label, Is.Not.Null.And.Not.Empty);
                            Assert.That(branch.Turn, Is.Not.EqualTo(RouteTurn.None));
                            branches++;
                        }
                    }
                }

                Assert.That(branches, Is.GreaterThan(10));
            });
        }

        /// <summary>The joins of the profile are rounded, so the grade never steps by more than a point between 7 m stretches.</summary>
        [TestCaseSource(nameof(Worlds))]
        public void NoRouteChangesGradeByMoreThanOnePointIn7Metres(string worldId)
        {
            WorldNetwork network = Network(worldId);
            Assert.Multiple(() =>
            {
                foreach (RouteTrack route in network.Routes)
                {
                    double previous = double.NaN;
                    double worst = 0.0;
                    double at = 0.0;
                    for (double s = route.FirstS; s + 7.0 <= route.LastS; s += 7.0)
                    {
                        double grade = 100.0 * (route.ElevationAt(s + 7.0) - route.ElevationAt(s)) / 7.0;
                        if (!double.IsNaN(previous) && Math.Abs(grade - previous) > worst)
                        {
                            worst = Math.Abs(grade - previous);
                            at = s;
                        }

                        previous = grade;
                    }

                    Assert.That(worst, Is.LessThanOrEqualTo(1.0), route.Id + " at " + at.ToString("0") + " m");
                }
            });
        }

        /// <summary>Where a track goes from one link into the next it rides a curve of at least 12 m radius.</summary>
        [TestCaseSource(nameof(Worlds))]
        public void EveryTurnAtAPlaceHasARadiusOfAtLeast12Metres(string worldId)
        {
            WorldNetwork network = Network(worldId);
            Assert.Multiple(() =>
            {
                Assert.That(network.PlaceTurns, Is.Not.Empty);
                foreach (WorldPlaceTurn turn in network.PlaceTurns)
                {
                    Assert.That(turn.RadiusM, Is.InRange(WorldNetworkBuilder.TurnMinRadiusM - 1e-9, WorldNetworkBuilder.TurnMaxRadiusM + 1e-9), turn.Track.Id);
                    RouteTrack curve = turn.Track;
                    double tightest = double.MaxValue;
                    for (double s = curve.FirstS + 3.0; s + 3.0 <= curve.LastS; s += 0.5)
                    {
                        double change = Math.Abs(Wrap(curve.HeadingAt(s + 3.0) - curve.HeadingAt(s - 3.0)));
                        if (change > 1e-6)
                        {
                            tightest = Math.Min(tightest, 6.0 / change);
                        }
                    }

                    Assert.That(tightest, Is.GreaterThanOrEqualTo(WorldNetworkBuilder.TurnMinRadiusM * 0.95), turn.Track.Id + " as ridden");
                }

                // The routes themselves, within 20 m of every place: no corner tighter than a place turn's 12 m.
                foreach (RouteTrack route in network.Routes)
                {
                    foreach (WorldPlace place in network.Map.Places)
                    {
                        for (double s = route.FirstS + 3.0; s + 3.0 <= route.LastS; s += 1.0)
                        {
                            RoutePose pose = route.PoseAt(s);
                            if (Sq(pose.X - place.X) + Sq(pose.Z - place.Z) > 400.0)
                            {
                                continue;
                            }

                            double change = Math.Abs(Wrap(route.HeadingAt(s + 3.0) - route.HeadingAt(s - 3.0)));
                            if (change > 1e-6 && 6.0 / change < WorldNetworkBuilder.TurnMinRadiusM * 0.95)
                            {
                                Assert.Fail(route.Id + " turns on a " + (6.0 / change).ToString("0.0") + " m radius at " + place.Id + " (" + s.ToString("0") + " m)");
                                break;
                            }
                        }
                    }
                }
            });
        }

        [TestCaseSource(nameof(Worlds))]
        public void EveryForkHasADefaultAndNoRoadIsADeadEnd(string worldId)
        {
            WorldNetwork network = Network(worldId);
            Assert.Multiple(() =>
            {
                foreach (RouteTrack track in network.Tracks)
                {
                    foreach (RouteJunction junction in track.Junctions)
                    {
                        Assert.That(junction.Default == RouteJunction.ContinueId || junction.Branches.Any(b => b.Route == junction.Default), Is.True, track.Id + " at " + junction.S);
                    }
                }

                foreach (RouteTrack link in network.LinkTracks)
                {
                    Assert.That(link.Junctions, Is.Not.Empty, link.Id);
                    RouteJunction end = link.Junctions[link.Junctions.Count - 1];
                    Assert.That(end.S, Is.EqualTo(link.LastS), link.Id + ": the way on is chosen at the very end");
                    if (!link.IsClosedLoop)
                    {
                        Assert.That(end.Default, Is.Not.EqualTo(RouteJunction.ContinueId), link.Id + ": its default leads off the road's end");
                    }
                }
            });
        }

        [TestCaseSource(nameof(Worlds))]
        public void EveryRoadCanBeReachedFromTheFirstRoute(string worldId)
        {
            WorldNetwork network = Network(worldId);
            var seen = new HashSet<string>(StringComparer.Ordinal) { network.Routes[0].Id };
            var queue = new Queue<string>(seen);
            while (queue.Count > 0)
            {
                network.TryGetTrack(queue.Dequeue(), out RouteTrack? track);
                foreach (RouteBranch branch in track!.Junctions.SelectMany(j => j.Branches))
                {
                    if (seen.Add(branch.Route))
                    {
                        queue.Enqueue(branch.Route);
                    }
                }
            }

            Assert.That(network.LinkTracks.Select(t => t.Id), Is.SubsetOf(seen));
        }

        [TestCaseSource(nameof(Worlds))]
        public void BuildingTheMapTwiceGivesTheSameTracks(string worldId)
        {
            WorldNetwork network = Network(worldId);
            WorldNetwork again = WorldNetworkBuilder.Build(network.Map);
            Assert.Multiple(() =>
            {
                Assert.That(again.Tracks.Select(t => t.Id), Is.EqualTo(network.Tracks.Select(t => t.Id)));
                foreach (RouteTrack track in network.Tracks)
                {
                    again.TryGetTrack(track.Id, out RouteTrack? other);
                    Assert.That(RouteJson.ToJson(other!), Is.EqualTo(RouteJson.ToJson(track)), track.Id);
                }
            });
        }

        private static WorldNetwork Network(string worldId)
        {
            Assert.That(HeroWorlds.TryGet(worldId, out HeroWorld? world), Is.True);
            return world!.Network;
        }

        /// <summary>
        /// Where a branch's start lies from the junction on the track that leaves it: the same point, or inside
        /// the turn the track takes at that place, no farther from the place's corner than the turn reaches.
        /// </summary>
        private static bool JoinsAtItsPlace(WorldNetwork network, RoutePose here, RoutePose there, out double gap)
        {
            gap = Math.Sqrt(Sq(here.X - there.X) + Sq(here.Y - there.Y) + Sq(here.Z - there.Z));
            if (gap < 0.01)
            {
                return true;
            }

            foreach (WorldPlaceTurn turn in network.PlaceTurns)
            {
                double fromCorner = Math.Sqrt(Sq(here.X - turn.X) + Sq(here.Z - turn.Z));
                double branchFromCorner = Math.Sqrt(Sq(there.X - turn.X) + Sq(there.Z - turn.Z));
                if (fromCorner < turn.TangentM && branchFromCorner < turn.TangentM && gap < turn.TangentM)
                {
                    return true;
                }
            }

            return false;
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

        private static double Sq(double v)
        {
            return v * v;
        }
    }
}
