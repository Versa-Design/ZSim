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
    /// W2 "Alta Montaña": the route figures of the approved map, the two HC climbs, the
    /// hairpins, the lake shore, the Soto sprint, the Routes shelf, and a free ride that turns at a W2 fork without a jump. The
    /// checks every network must pass (continuity, no dead end, determinism) run over both worlds in <see cref="HeroWorldsTests"/>.
    /// </summary>
    [TestFixture]
    public class W2NetworkTests
    {
        private static WorldNetwork Network
        {
            get { return W2AltaMontana.Network; }
        }

        /// <summary>Length (km) and ascent (m) of each route.</summary>
        private static IEnumerable<TestCaseData> RouteFigures()
        {
            yield return new TestCaseData("w2_river_loop", 6.21, 12.0, true);
            yield return new TestCaseData("w2_the_pass", 12.96, 960.0, false);
            yield return new TestCaseData("w2_alta_montana_loop", 28.11, 960.0, true);
            yield return new TestCaseData("w2_hard_side", 27.48, 960.0, true);
        }

        [Test]
        public void TheMapHasFourRoutesAndATrackForEveryRoadBothWays()
        {
            Assert.Multiple(() =>
            {
                Assert.That(Network.Routes.Select(r => r.Id), Is.EqualTo(W2AltaMontana.Descriptors.Select(d => d.Id)));
                Assert.That(Network.LinkTracks, Has.Count.EqualTo(10), "five roads, each both ways");
                Assert.That(Network.Links.Sum(l => l.LengthM) / 1000.0, Is.EqualTo(30.8).Within(0.6), "about 31 km of road");
            });
        }

        [TestCaseSource(nameof(RouteFigures))]
        public void RouteLengthAndAscentAreThoseOfTheMap(string id, double lengthKm, double ascentM, bool loop)
        {
            Assert.That(Network.TryGetTrack(id, out RouteTrack? route), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(route!.LengthM / 1000.0, Is.EqualTo(lengthKm).Within(0.02 * lengthKm));
                Assert.That(route.AscentM, Is.EqualTo(ascentM).Within(Math.Max(3.0, 0.02 * ascentM)));
                Assert.That(route.IsClosedLoop, Is.EqualTo(loop));
                // A loop's seam is a turn too, so a loop starts on it, inside Soto's corner.
                double fromSoto = Math.Sqrt(Sq(route.GetSample(0).X) + Sq(route.GetSample(0).Z));
                Assert.That(fromSoto, Is.LessThan(loop ? 8.0 : 1e-6), "every route starts on the line in Soto");
            });
        }

        [Test]
        public void TheClimbFromSotoIsTwelveKilometresAtEightPercent()
        {
            Network.TryGetTrack("w2_the_pass", out RouteTrack? pass);
            RouteSegment kom = pass!.Segments.Single(s => s.Id == "kom_brana");
            Assert.Multiple(() =>
            {
                Assert.That(kom.LengthM / 1000.0, Is.EqualTo(12.0).Within(0.24));
                Assert.That(pass.AverageGradeBetween(kom.StartS, kom.EndS), Is.EqualTo(8.0).Within(0.3));
                Assert.That(Steepest100M(pass, kom), Is.LessThanOrEqualTo(12.0), "no 100 m steeper than 12 %");
                Assert.That(kom.EndS, Is.EqualTo(pass.LastS).Within(0.01), "the KOM ends on the summit");
                Assert.That(pass.ElevationAt(kom.EndS), Is.EqualTo(1210.0).Within(0.5));
            });
        }

        [Test]
        public void TheHardSideIsSteeperAndShorter()
        {
            Network.TryGetTrack("w2_hard_side", out RouteTrack? hard);
            RouteSegment kom = hard!.Segments.Single(s => s.Id == "kom_molin");
            double grade = hard.AverageGradeBetween(kom.StartS, kom.EndS);
            Assert.Multiple(() =>
            {
                Assert.That(kom.LengthM / 1000.0, Is.EqualTo(9.3).Within(0.3));
                Assert.That(grade, Is.EqualTo(10.0).Within(0.3));
                Assert.That(Steepest100M(hard, kom), Is.LessThanOrEqualTo(12.5));
                Assert.That(hard.ElevationAt(kom.EndS), Is.EqualTo(1210.0).Within(0.5), "it ends on the summit");
            });
        }

        [Test]
        public void TheClimbHasElevenHairpinsAndTheDescentEightNoneTighterThanTwelveMetres()
        {
            WorldMap map = Network.Map;
            List<WorldCorner> climb = Hairpins(map, "puertu");
            List<WorldCorner> descent = Hairpins(map, "baxada");
            Assert.Multiple(() =>
            {
                Assert.That(climb, Has.Count.EqualTo(11));
                Assert.That(descent, Has.Count.EqualTo(8));
                Assert.That(climb.Concat(descent).Min(c => c.RadiusM), Is.GreaterThanOrEqualTo(12.0));
            });
        }

        /// <summary>The legs either side of each hairpin run 250 to 550 m and differ by 150 m or more on each pass.</summary>
        [TestCase("puertu")]
        [TestCase("baxada")]
        public void HairpinLegsVaryOnEachPass(string linkId)
        {
            WorldMap map = Network.Map;
            WorldLink link = map.Link(linkId);
            WorldPlace from = map.Place(link.From);
            WorldPlace to = map.Place(link.To);
            var points = new List<(double X, double Z)> { (from.X, from.Z) };
            points.AddRange(link.Corners.Select(c => (c.X, c.Z)));
            points.Add((to.X, to.Z));
            var hairpins = new HashSet<WorldCorner>(Hairpins(map, linkId));
            var legs = new List<double>();
            for (int i = 0; i < link.Corners.Count; i++)
            {
                if (!hairpins.Contains(link.Corners[i]))
                {
                    continue;
                }

                foreach (int neighbour in new[] { i, i + 2 })
                {
                    if (neighbour >= 1 && neighbour <= link.Corners.Count && hairpins.Contains(link.Corners[neighbour - 1]))
                    {
                        continue;
                    }

                    legs.Add(Math.Sqrt(Sq(points[i + 1].X - points[neighbour].X) + Sq(points[i + 1].Z - points[neighbour].Z)));
                }
            }

            TestContext.WriteLine(linkId + " legs: " + string.Join(" ", legs.Select(l => l.ToString("0"))));
            Assert.Multiple(() =>
            {
                Assert.That(legs.Min(), Is.GreaterThanOrEqualTo(250.0));
                Assert.That(legs.Max(), Is.LessThanOrEqualTo(550.0));
                Assert.That(legs.Max() - legs.Min(), Is.GreaterThanOrEqualTo(150.0), "the legs vary");
            });
        }

        /// <summary>
        /// The grade varies within each climb by 3 points or more (easier hairpin apexes, steeper ramps), and the
        /// long climb has a false flat: 50 m at 3.5 % or less, away from its foot and below the lake shore (the last 2 km).
        /// </summary>
        [TestCase("w2_the_pass", "kom_brana", true)]
        [TestCase("w2_hard_side", "kom_molin", false)]
        public void TheGradeVariesWithinEachClimb(string routeId, string komId, bool hasFalseFlat)
        {
            Network.TryGetTrack(routeId, out RouteTrack? route);
            RouteSegment kom = route!.Segments.Single(s => s.Id == komId);
            double lowest = double.MaxValue;
            double highest = double.MinValue;
            for (double s = kom.StartS + 100.0; s < kom.EndS - 100.0; s += 7.0)
            {
                double grade = route.PoseAt(s).GradePercent;
                lowest = Math.Min(lowest, grade);
                highest = Math.Max(highest, grade);
            }

            int flats = 0;
            for (double s = kom.StartS + 300.0; s + 50.0 < kom.EndS - 2000.0; s += 10.0)
            {
                if (route.AverageGradeBetween(s, s + 50.0) <= 3.5)
                {
                    flats++;
                    s += 150.0;
                }
            }

            TestContext.WriteLine(komId + ": grades " + lowest.ToString("0.0") + " to " + highest.ToString("0.0") + " %, " + flats + " false flats");
            Assert.Multiple(() =>
            {
                Assert.That(highest - lowest, Is.GreaterThanOrEqualTo(3.0), "the grade varies");
                if (hasFalseFlat)
                {
                    Assert.That(flats, Is.InRange(1, 2), "one or two false flats");
                }
            });
        }

        [Test]
        public void TheLastKilometreBeforeTheRampRunsAlongTheLakeShore()
        {
            // Km 10.35 to 11.15 of the climb: a few metres above the water, nearly flat.
            Network.TryGetTrack("w2_the_pass", out RouteTrack? pass);
            RouteSegment kom = pass!.Segments.Single(s => s.Id == "kom_brana");
            double from = kom.StartS + 10350.0;
            double to = kom.StartS + 11150.0;
            Assert.Multiple(() =>
            {
                for (double s = from; s <= to; s += 50.0)
                {
                    Assert.That(pass.ElevationAt(s) - W2AltaMontana.LakeElevationM, Is.InRange(1.0, 9.0), "at " + (s - kom.StartS).ToString("0") + " m");
                }

                Assert.That(pass.AverageGradeBetween(from, to), Is.LessThan(2.0));
            });
        }

        [Test]
        public void SegmentsAreTheTwoClimbsTheSotoSprintAndTheLap()
        {
            var ids = new HashSet<string>(Network.Routes.SelectMany(r => r.Segments).Select(s => WorldNetworkBuilder.WorldSegmentId(s.Id)));
            Network.TryGetTrack(W2AltaMontana.RiverLoopRouteId, out RouteTrack? river);
            RouteSegment sprint = river!.Segments.Single(s => s.Id == "sprint_soto");
            Assert.Multiple(() =>
            {
                Assert.That(ids, Is.EquivalentTo(new[] { "lap", "kom_brana", "kom_molin", "sprint_soto" }));
                Assert.That(sprint.EndS, Is.EqualTo(river.LastS).Within(0.01), "the sprint ends on the line");
                Assert.That(sprint.LengthM, Is.EqualTo(260.0).Within(5.0), "less the half of Soto's turn the line now stands in");
                // The line is in Soto's turn; the sprint up to that turn is straight.
                double turn = Math.Abs(Wrap(river.HeadingAt(sprint.EndS - 20.0) - river.HeadingAt(sprint.StartS)));
                Assert.That(turn * 180.0 / Math.PI, Is.LessThan(10.0), "on a straight");
                Assert.That(Network.Routes.Single(r => r.Id == "w2_alta_montana_loop").Segments.Count(s => s.Id == "sprint_soto"), Is.EqualTo(1));
                Assert.That(Network.Routes.Single(r => r.Id == "w2_hard_side").Segments.Any(s => s.Id == "sprint_soto"), Is.False, "the hard side comes home on the climb road");
            });
        }

        [Test]
        public void NoRouteTurnsMoreThanARightAngleWhereRoadsMeet()
        {
            // Where a route goes from one road onto the next it turns at most like a street corner (W1's town corners are 90 degrees);
            // a sharper turn belongs inside a road, rounded.
            Assert.Multiple(() =>
            {
                foreach (WorldRoute route in Network.Map.Routes)
                {
                    var steps = route.Steps.ToList();
                    for (int i = 0; i < steps.Count; i++)
                    {
                        WorldStep a = steps[i];
                        WorldStep b = steps[(i + 1) % steps.Count];
                        if (i == steps.Count - 1 && EndPlace(a) != StartPlace(b))
                        {
                            continue;
                        }

                        double turn = Math.Abs(Wrap(Heading(b, true) - Heading(a, false))) * 180.0 / Math.PI;
                        Assert.That(turn, Is.LessThanOrEqualTo(90.0), route.Id + ": " + a.LinkId + " onto " + b.LinkId);
                    }
                }
            });
        }

        /// <summary>The heading of a step leaving its start (<paramref name="leaving"/>) or arriving at its end, from its traced points.</summary>
        private static double Heading(WorldStep step, bool leaving)
        {
            Network.TryGetGeometry(step.LinkId, out LinkGeometry? g);
            int n = g!.Count;
            int i0;
            int i1;
            if (step.Forward)
            {
                i0 = leaving ? 0 : n - 4;
                i1 = leaving ? 3 : n - 1;
            }
            else
            {
                i0 = leaving ? n - 1 : 3;
                i1 = leaving ? n - 4 : 0;
            }
            return Math.Atan2(g.X[i1] - g.X[i0], g.Z[i1] - g.Z[i0]);
        }

        private static string StartPlace(WorldStep step)
        {
            WorldLink link = Network.Map.Link(step.LinkId);
            return step.Forward ? link.From : link.To;
        }

        private static string EndPlace(WorldStep step)
        {
            WorldLink link = Network.Map.Link(step.LinkId);
            return step.Forward ? link.To : link.From;
        }

        [Test]
        public void RoadsStayWithinRideableGrades()
        {
            Assert.Multiple(() =>
            {
                foreach (RouteTrack track in Network.Tracks)
                {
                    double steepest = Enumerable.Range(0, track.SampleCount).Max(i => Math.Abs(track.GetSample(i).GradePercent));
                    Assert.That(steepest, Is.LessThanOrEqualTo(12.5), track.Id);
                }
            });
        }

        [Test]
        public void TheRoutesScreenListsEveryRouteWithTheFiguresOfItsTrack()
        {
            RouteLibrary library = RouteLibrary.CreateBuiltIn();
            Assert.Multiple(() =>
            {
                Assert.That(library.GetByCategory(RouteCategory.AltaMontana).Select(d => d.Id), Is.EqualTo(Network.Routes.Select(r => r.Id)));
                foreach (RouteDescriptor descriptor in W2AltaMontana.Descriptors)
                {
                    RouteTrack track = library.GetRoute(descriptor.Id);
                    Assert.That(descriptor.LengthM, Is.EqualTo(track.LengthM).Within(0.005 * track.LengthM), descriptor.Id);
                    Assert.That(descriptor.AscentM, Is.EqualTo(track.AscentM).Within(3.0), descriptor.Id);
                    Assert.That(descriptor.IsLoop, Is.EqualTo(track.IsClosedLoop), descriptor.Id);
                    Assert.That(descriptor.Name, Is.EqualTo(track.Name), descriptor.Id);
                    Assert.That(descriptor.Difficulty, Is.EqualTo(RouteDifficulty.Estimate(track)).Within(1), descriptor.Id);
                    Assert.That(descriptor.WorldTheme, Is.EqualTo(RouteWorldTheme.Mountain), descriptor.Id);
                    Assert.That(track.World, Is.EqualTo(W2AltaMontana.WorldId), descriptor.Id);
                }
            });
        }

        [Test]
        public void AFreeRideTurnsAtLaPonteWithoutAJump()
        {
            // The west-bank road down from El Molín ends at La Ponte: the rider takes the default way on and keeps riding.
            Network.TryGetTrack(WorldNetwork.LinkTrackId(W2AltaMontana.WorldId, "rio_norte", false), out RouteTrack? road);
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, road!);
            setup.Routes = new RouteCatalog(Network.Tracks);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(260.0));
            double worstStep = 0.0;
            double lastX = double.NaN;
            double lastZ = double.NaN;
            for (int i = 0; i < 600 * 50 && ride.Engine.CurrentRoute.Id == road!.Id; i++)
            {
                ride.Step();
                RoutePose pose = ride.Engine.CurrentRoute.PoseAt(ride.Engine.Player.PositionS);
                if (!double.IsNaN(lastX))
                {
                    worstStep = Math.Max(worstStep, Math.Sqrt(Sq(pose.X - lastX) + Sq(pose.Z - lastZ)));
                }

                lastX = pose.X;
                lastZ = pose.Z;
            }

            RouteJunction end = road!.Junctions[road.Junctions.Count - 1];
            ride.Run(30.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "the end of the road is not the end of the ride");
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo(end.Default), "the default way on");
                Assert.That(ride.Engine.CurrentRoute.World, Is.EqualTo(W2AltaMontana.WorldId));
                Assert.That(worstStep, Is.LessThan(1.0), "the rider moves less than a metre a tick, also across the turn");
            });
        }

        /// <summary>Corners of a link that turn 120 degrees or more (the numbered hairpins).</summary>
        private static List<WorldCorner> Hairpins(WorldMap map, string linkId)
        {
            WorldLink link = map.Link(linkId);
            WorldPlace from = map.Place(link.From);
            WorldPlace to = map.Place(link.To);
            var x = new List<double> { from.X };
            var z = new List<double> { from.Z };
            x.AddRange(link.Corners.Select(c => c.X));
            z.AddRange(link.Corners.Select(c => c.Z));
            x.Add(to.X);
            z.Add(to.Z);
            var hairpins = new List<WorldCorner>();
            for (int i = 1; i < x.Count - 1; i++)
            {
                double before = Math.Atan2(x[i] - x[i - 1], z[i] - z[i - 1]);
                double after = Math.Atan2(x[i + 1] - x[i], z[i + 1] - z[i]);
                if (Math.Abs(Wrap(after - before)) * 180.0 / Math.PI >= 120.0)
                {
                    hairpins.Add(link.Corners[i - 1]);
                }
            }

            return hairpins;
        }

        private static double Steepest100M(RouteTrack track, RouteSegment segment)
        {
            double steepest = 0.0;
            for (double s = segment.StartS; s + 100.0 <= segment.EndS; s += 10.0)
            {
                steepest = Math.Max(steepest, track.AverageGradeBetween(s, s + 100.0));
            }

            return steepest;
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
