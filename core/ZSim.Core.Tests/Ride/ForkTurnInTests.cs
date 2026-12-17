#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>
    /// A branch taken by hand at a fork rides the same rounded turn (H5) the routes ride at places, through a
    /// turn-in track, instead of a corner at the place's point. Every branch of every fork of W1 and W2 is ridden by hand.
    /// </summary>
    [TestFixture]
    public class ForkTurnInTests
    {
        /// <summary>The largest position jump in one tick beyond the distance ridden, m.</summary>
        private const double MaxJumpM = 0.1;

        /// <summary>Margin on the curvature of an H5 turn (a cubic close to an arc, headings blended between samples).</summary>
        private const double CurvatureTolerance = 1.25;

        [TestCase("w1")]
        [TestCase("w2")]
        public void EveryBranchTakenByHandTurnsLikeARouteAndDoesNotJump(string worldId)
        {
            HeroWorlds.TryGet(worldId, out HeroWorld? world);
            WorldNetwork network = world!.Network;
            var catalog = new RouteCatalog(network.Tracks);
            var failures = new List<string>();
            int ridden = 0;
            int viaTurnIn = 0;
            double worstJump = 0.0;
            double worstRatio = 0.0;
            string worstJumpAt = string.Empty;
            string worstRatioAt = string.Empty;
            var sharp = new List<string>();
            foreach (RouteTrack track in network.Tracks)
            {
                foreach (RouteJunction junction in track.Junctions)
                {
                    foreach (RouteBranch branch in junction.Branches)
                    {
                        Measure measure = RideBranch(network, catalog, track, junction, branch);
                        string at = track.Id + " at " + junction.S.ToString("0", CultureInfo.InvariantCulture) + " -> " + branch.Route;
                        ridden++;
                        viaTurnIn += measure.ViaTurnIn ? 1 : 0;
                        double ratio = measure.WorstRate / measure.AllowedRate;
                        if (measure.WorstJumpM > worstJump)
                        {
                            worstJump = measure.WorstJumpM;
                            worstJumpAt = at;
                        }

                        if (measure.Sharp)
                        {
                            sharp.Add(at);
                            // A way back sharper than 150 degrees keeps its corner, as a route's own turn there would (H5).
                            continue;
                        }

                        if (ratio > worstRatio)
                        {
                            worstRatio = ratio;
                            worstRatioAt = at;
                        }

                        if (!measure.Reached || measure.WorstJumpM > MaxJumpM || ratio > 1.0)
                        {
                            failures.Add(at + ": reached " + measure.Reached + ", jump " + measure.WorstJumpM.ToString("0.000", CultureInfo.InvariantCulture)
                                + " m, turn " + (measure.WorstRate * 180.0 / Math.PI).ToString("0.0", CultureInfo.InvariantCulture) + " deg/m (allowed "
                                + (measure.AllowedRate * 180.0 / Math.PI).ToString("0.0", CultureInfo.InvariantCulture) + ")");
                        }
                    }
                }
            }

            TestContext.Out.WriteLine(worldId + ": " + ridden + " branches ridden, " + viaTurnIn + " through a turn-in; worst jump "
                + worstJump.ToString("0.000", CultureInfo.InvariantCulture) + " m (" + worstJumpAt + "), worst turn "
                + worstRatio.ToString("0.00", CultureInfo.InvariantCulture) + " of an H5 turn's (" + worstRatioAt + "); corners kept (over 150 degrees): "
                + string.Join("; ", sharp));
            foreach (string failure in failures.Take(40))
            {
                TestContext.Out.WriteLine("  " + failure);
            }

            Assert.Multiple(() =>
            {
                Assert.That(ridden, Is.GreaterThan(10));
                Assert.That(failures, Is.Empty);
            });
        }

        [Test]
        public void TurningLeftForTheMarjalInVilaFollowsACurve()
        {
            // Vila Criterium arrives at vila_sud along the Passeig and goes straight on; the marsh road leaves to the left.
            WorldNetwork network = W1CostaAzahar.Network;
            network.TryGetTrack(W1CostaAzahar.CircuitRouteId, out RouteTrack? circuit);
            string marsh = WorldNetwork.LinkTrackId("w1", "marsh", true);
            RouteJunction fork = circuit!.Junctions.Single(j => j.Branches.Any(b => b.Route == marsh));
            RouteBranch left = fork.Branches.Single(b => b.Route == marsh);
            Measure measure = RideBranch(network, new RouteCatalog(network.Tracks), circuit, fork, left);
            TestContext.Out.WriteLine("Vila, left for the Marjal: jump " + measure.WorstJumpM.ToString("0.000", CultureInfo.InvariantCulture)
                + " m, sharpest " + (measure.WorstRate * 180.0 / Math.PI).ToString("0.0", CultureInfo.InvariantCulture) + " deg/m, largest heading step "
                + measure.WorstStepDeg.ToString("0.0", CultureInfo.InvariantCulture) + " deg in a tick, turned "
                + measure.TurnedDeg.ToString("0", CultureInfo.InvariantCulture) + " deg");
            Assert.Multiple(() =>
            {
                Assert.That(left.Turn, Is.EqualTo(RouteTurn.Left));
                Assert.That(measure.Reached, Is.True);
                Assert.That(measure.ViaTurnIn, Is.True, "rode a turn-in track");
                Assert.That(measure.TurnedDeg, Is.InRange(60.0, 130.0), "a real left turn");
                Assert.That(measure.WorstJumpM, Is.LessThan(MaxJumpM));
                Assert.That(measure.WorstRate, Is.LessThanOrEqualTo(measure.AllowedRate));
                Assert.That(measure.WorstStepDeg, Is.LessThan(2.0), "no corner: under 2 degrees a tick at about 10 m/s");
            });
        }

        [TestCase("w1")]
        [TestCase("w2")]
        public void ATurnInLeavesAndRejoinsTheRoadsOnTheSameLine(string worldId)
        {
            HeroWorlds.TryGet(worldId, out HeroWorld? world);
            WorldNetwork network = world!.Network;
            double worstGap = 0.0;
            double worstHeadingDeg = 0.0;
            double longestLead = 0.0;
            var direct = new List<string>();
            Assert.Multiple(() =>
            {
                Assert.That(network.TurnIns, Is.Not.Empty);
                foreach (RouteTrack turnIn in network.TurnIns)
                {
                    Assert.That(RouteValidator.Validate(turnIn).Issues, Is.Empty, turnIn.Id);
                    Assert.That(network.Contains(turnIn.Id) && HeroWorlds.TryGetWorldOf(turnIn, out _), Is.True, turnIn.Id);
                    RouteJunction end = turnIn.Junctions.Single();
                    RouteBranch on = end.Branches.Single();
                    Assert.That(end.IsSingleWay && end.Default == on.Route && on.TurnIn == null, Is.True, turnIn.Id);
                    network.TryGetTrack(on.Route, out RouteTrack? target);
                    Compare(turnIn, end.S, target!, target!.FirstS + on.ToS, turnIn.Id + " -> " + on.Route);
                }

                foreach (RouteTrack track in network.Tracks)
                {
                    foreach (RouteJunction junction in track.Junctions)
                    {
                        Assert.That(junction.SwitchS, Is.LessThanOrEqualTo(junction.S), track.Id);
                        longestLead = Math.Max(longestLead, junction.S - junction.SwitchS);
                        foreach (RouteBranch branch in junction.Branches)
                        {
                            if (branch.TurnIn == null)
                            {
                                Assert.That(junction.SwitchS, Is.EqualTo(junction.S), track.Id + ": settled at the fork without turn-ins");
                                direct.Add(track.Id + " at " + junction.S.ToString("0", CultureInfo.InvariantCulture) + " -> " + branch.Route);
                                continue;
                            }

                            Assert.That(network.TurnIns, Does.Contain(branch.TurnIn), track.Id);
                            Compare(track, junction.SwitchS, branch.TurnIn, branch.TurnIn.FirstS + branch.TurnInToS, track.Id + " -> " + branch.TurnIn.Id);
                        }
                    }
                }
            });

            TestContext.Out.WriteLine(worldId + ": " + network.TurnIns.Count + " turn-ins, " + network.PlaceTurns.Count + " place turns, settled up to " + longestLead.ToString("0.0", CultureInfo.InvariantCulture)
                + " m before the fork; worst gap " + worstGap.ToString("0.0000", CultureInfo.InvariantCulture) + " m, heading "
                + worstHeadingDeg.ToString("0.00", CultureInfo.InvariantCulture) + " deg; straight through (no turn-in): " + string.Join("; ", direct));

            void Compare(RouteTrack a, double sa, RouteTrack b, double sb, string what)
            {
                RoutePose pa = a.PoseAt(sa);
                RoutePose pb = b.PoseAt(sb);
                double gap = Math.Sqrt(Sq(pa.X - pb.X) + Sq(pa.Y - pb.Y) + Sq(pa.Z - pb.Z));
                double heading = Math.Abs(Wrap(Math.Atan2(pa.ForwardX, pa.ForwardZ) - Math.Atan2(pb.ForwardX, pb.ForwardZ))) * 180.0 / Math.PI;
                worstGap = Math.Max(worstGap, gap);
                worstHeadingDeg = Math.Max(worstHeadingDeg, heading);
                Assert.That(gap, Is.LessThan(0.01), what + ": apart");
                Assert.That(heading, Is.LessThan(0.5), what + ": heading");
            }
        }

        [Test]
        public void ASegmentEndingAtTheForkOrStartingAfterItIsTimedThroughTheTurnIn()
        {
            // W2: the Soto sprint ends where the river road reaches the next fork; the rider turns by hand 25 m before it.
            WorldNetwork w2 = W2AltaMontana.Network;
            w2.TryGetTrack(WorldNetwork.LinkTrackId("w2", "ribera", true), out RouteTrack? ribera);
            RouteBranch rio = ribera!.Junctions.Last().Branches.First();
            HeadlessRide sprint = RideFrom(w2, ribera, ribera.LastS - 400.0, rio.Route);
            RideTestSupport.RunUntil(sprint, r => r.Engine.CurrentRoute.Id == rio.Route, 300.0);

            // W1: Cap Blanc's KOM starts where the coast road leaves the place, inside the turn-in from the back road.
            WorldNetwork w1 = W1CostaAzahar.Network;
            w1.TryGetTrack(WorldNetwork.LinkTrackId("w1", "back", true), out RouteTrack? back);
            string coast = WorldNetwork.LinkTrackId("w1", "coast", false);
            HeadlessRide climb = RideFrom(w1, back!, back!.LastS - 100.0, coast);
            RideTestSupport.RunUntil(climb, r => r.Engine.SegmentResults.Any(s => s.SegmentId == "kom_cap_blanc"), 900.0);

            SegmentResult soto = sprint.Engine.SegmentResults.Single(s => s.SegmentId == "sprint_soto");
            SegmentResult capBlanc = climb.Engine.SegmentResults.Single(s => s.SegmentId == "kom_cap_blanc");
            Assert.Multiple(() =>
            {
                Assert.That(soto.RouteId, Is.EqualTo(rio.TurnIn!.Id), "finished on the turn-in, at the fork");
                Assert.That(soto.ElapsedS, Is.InRange(260.0 / 15.0, 260.0 / 4.0), "the 260 m sprint, timed to the fork");
                Assert.That(capBlanc.RouteId, Is.EqualTo(coast));
                Assert.That(capBlanc.ElapsedS, Is.InRange(900.0 / 15.0, 900.0 / 2.0), "the 900 m climb, timed from its foot");
            });

            static HeadlessRide RideFrom(WorldNetwork network, RouteTrack track, double s, string choice)
            {
                RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, track);
                setup.Routes = new RouteCatalog(network.Tracks);
                setup.StartDistanceM = s;
                var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0), new HeadlessRideOptions { KeepCommandLog = false });
                ride.Engine.ChooseJunction(choice);
                return ride;
            }
        }

        /// <summary>Rides from 100 m before the fork onto the branch, chosen by hand, until 30 m along the branch's road.</summary>
        private static Measure RideBranch(WorldNetwork network, RouteCatalog catalog, RouteTrack track, RouteJunction junction, RouteBranch branch)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, track);
            setup.Routes = catalog;
            setup.StartDistanceM = Math.Max(track.FirstS, junction.S - 100.0);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(260.0), new HeadlessRideOptions { KeepCommandLog = false });
            ride.Engine.ChooseJunction(branch.Route);
            var measure = new Measure { AllowedRate = CurvatureTolerance / TightestTurnNear(network, track.PoseAt(junction.S)) };
            (double x, double z, double heading) before = Where(ride);
            double distance = ride.Engine.Player.DistanceM;
            double firstHeading = before.heading;
            double onTargetFrom = double.NaN;
            for (int i = 0; i < 60 * 50; i++)
            {
                ride.Step();
                (double x, double z, double heading) now = Where(ride);
                double ridden = ride.Engine.Player.DistanceM - distance;
                distance = ride.Engine.Player.DistanceM;
                string id = ride.Engine.CurrentRoute.Id;
                measure.ViaTurnIn |= id != track.Id && id != branch.Route;
                if (ridden > 1e-6)
                {
                    double step = Math.Sqrt(Sq(now.x - before.x) + Sq(now.z - before.z));
                    measure.WorstJumpM = Math.Max(measure.WorstJumpM, step - ridden);
                    double turn = Math.Abs(Wrap(now.heading - before.heading));
                    measure.WorstStepDeg = Math.Max(measure.WorstStepDeg, turn * 180.0 / Math.PI);
                    measure.WorstRate = Math.Max(measure.WorstRate, turn / ridden);
                }

                before = now;
                if (id == branch.Route && double.IsNaN(onTargetFrom))
                {
                    onTargetFrom = distance;
                }

                if (!double.IsNaN(onTargetFrom) && distance - onTargetFrom > 30.0)
                {
                    measure.Reached = true;
                    break;
                }
            }

            measure.TurnedDeg = Math.Abs(Wrap(before.heading - firstHeading)) * 180.0 / Math.PI;
            measure.Sharp = Math.Abs(Wrap(ExitHeading(network, branch) - ArrivalHeading(track, junction))) > (150.0 * Math.PI / 180.0);
            return measure;
        }

        /// <summary>The smallest radius of the H5 turns at the place nearest to <paramref name="at"/> (at most 12 m).</summary>
        private static double TightestTurnNear(WorldNetwork network, RoutePose at)
        {
            double radius = WorldNetworkBuilder.TurnMinRadiusM;
            foreach (WorldPlaceTurn turn in network.PlaceTurns)
            {
                if (Sq(turn.X - at.X) + Sq(turn.Z - at.Z) < Sq(turn.TangentM + 1.0))
                {
                    radius = Math.Min(radius, turn.RadiusM);
                }
            }

            return radius;
        }

        private static double ArrivalHeading(RouteTrack track, RouteJunction junction)
        {
            return track.HeadingAt(Math.Max(track.FirstS, junction.S - 25.0));
        }

        private static double ExitHeading(WorldNetwork network, RouteBranch branch)
        {
            network.TryGetTrack(branch.Route, out RouteTrack? target);
            return target!.HeadingAt(Math.Min(target.LastS, target.FirstS + branch.ToS + 25.0));
        }

        /// <summary>Where the player is drawn (sideways offset not clamped) and the heading of the road there.</summary>
        private static (double X, double Z, double Heading) Where(HeadlessRide ride)
        {
            RouteTrack track = ride.Engine.CurrentRoute;
            RoutePose centre = track.PoseAt(ride.Engine.Player.PositionS);
            double lane = ride.Engine.Player.LaneM;
            return (centre.X + (centre.ForwardZ * lane), centre.Z - (centre.ForwardX * lane), Math.Atan2(centre.ForwardX, centre.ForwardZ));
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

        private sealed class Measure
        {
            public bool Reached;
            public bool ViaTurnIn;
            public bool Sharp;
            public double WorstJumpM;
            public double WorstRate;
            public double WorstStepDeg;
            public double AllowedRate;
            public double TurnedDeg;
        }
    }
}
