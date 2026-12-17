#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Session;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>What the engine sends the trainer and what it publishes to the session.</summary>
    [TestFixture]
    public class RideTrainerAndSessionTests
    {
        /// <summary>Flat for 500 m, then 6 % (samples every 5 m; the grade ramps between the samples at 495 and 500 m).</summary>
        private static RouteTrack FlatThenClimb()
        {
            var samples = new RouteSample[301];
            double y = 0.0;
            double s = 0.0;
            for (int i = 0; i < samples.Length; i++)
            {
                double grade = i * 5.0 >= 500.0 ? 6.0 : 0.0;
                if (i > 0)
                {
                    double rise = i * 5.0 > 500.0 ? 0.3 : 0.0;
                    y += rise;
                    s += System.Math.Sqrt(25.0 + (rise * rise));
                }

                samples[i] = new RouteSample(s, 0.0, y, i * 5.0, grade, RouteSurface.Asphalt, 6.0, 0.0, 2);
            }

            return new RouteTrack("step", "Step", "test", 1, RouteDirection.Forward, samples, null, null, null, null, new[] { 0.0 });
        }

        /// <summary>Clock time at which the first SIM command with a grade of 1 % or more went out, and when the avatar's own grade first rose.</summary>
        private static (double CommandS, double AvatarS) GradeTimes(double lookaheadS)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, FlatThenClimb());
            setup.LookaheadS = lookaheadS;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            double avatar = double.NaN;
            RideTestSupport.RunUntil(
                ride,
                r =>
                {
                    if (double.IsNaN(avatar) && r.Engine.Player.GradePercent > 0.0)
                    {
                        avatar = r.TimeS;
                    }

                    return r.Engine.Player.PositionS > 520.0;
                },
                200.0);
            double command = ride.CommandLog.First(c => c.Command.Kind == TrainerCommandKind.Simulation && c.Command.Simulation.GradePercent >= 1.0).TimeMs / 1000.0;
            return (command, avatar);
        }

        [Test]
        public void TheTrainerFeelsTheGradeAheadByTheLookahead()
        {
            (double withLookahead, double avatar) = GradeTimes(1.0);
            (double withoutLookahead, double avatarToo) = GradeTimes(0.0);

            Assert.Multiple(() =>
            {
                Assert.That(avatarToo, Is.EqualTo(avatar), "the avatar rides the same road either way");
                Assert.That(withLookahead, Is.LessThan(avatar), "the grade 1 s ahead reaches the bike before the avatar gets there");
                Assert.That(withoutLookahead, Is.GreaterThanOrEqualTo(avatar), "without lookahead, only once the avatar is on it");
            });
        }

        [TestCase(BikeGeneration.Infinity, 100.0, 5.0, 100.0)]
        [TestCase(BikeGeneration.Infinity, 50.0, 2.5, 100.0)]
        [TestCase(BikeGeneration.ZBike20, 100.0, 5.0, 50.0)]
        public void DifficultyScalesTheGradeSentAndTheGenerationSetsTheCwByte(BikeGeneration generation, double difficulty, double gradeSent, double cwUnitsPerRhoCda)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.ClimbRoute(5.0, 3000.0));
            setup.DifficultyPercent = difficulty;
            setup.Bike.Generation = generation;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            ride.Run(60.0);
            SimulationCommand last = ride.CommandLog.Last(c => c.Command.Kind == TrainerCommandKind.Simulation).Command.Simulation;

            Assert.Multiple(() =>
            {
                Assert.That(last.GradePercent, Is.EqualTo(gradeSent).Within(0.06));
                Assert.That(last.CwRaw, Is.EqualTo((int)System.Math.Round(cwUnitsPerRhoCda * ride.Engine.PlayerDynamics.AirDensityKgM3 * 0.320)), "Cw = 100 (Infinity) or 50 (ZBike 2.0) x rho(h) x CdA");
                Assert.That(ride.Engine.Player.GradePercent, Is.EqualTo(5.0).Within(0.05), "the avatar always rides the real grade");
            });
        }

        [Test]
        public void TheDraftReachesTheBikeAsATailWind()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(20000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(160.0));
            int draftedTicks = 0;
            for (int i = 0; i < 180 * 50; i++)
            {
                ride.Step();
                if (ride.Engine.Player.DraftSaving > 0.1)
                {
                    draftedTicks++;
                }
            }

            short minWind = ride.CommandLog.Where(c => c.Command.Kind == TrainerCommandKind.Simulation).Min(c => c.Command.Simulation.WindRaw);
            Assert.Multiple(() =>
            {
                Assert.That(draftedTicks, Is.GreaterThan(50 * 60), "a minute or more on the pacer's wheel");
                Assert.That(minWind, Is.LessThan(-1000), "more than 1 m/s of tail wind: the draft is felt on the bike");
            });
        }

        [Test]
        public void TheSessionHostPublishesThePlayerAndTheNpcsAtTenHertz()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(5000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(230.0));
            int published = 0;
            for (int i = 0; i < 30 * 50; i++)
            {
                if (ride.Step().Has(RideEvents.SnapshotsPublished))
                {
                    published++;
                }
            }

            RiderSnapshot playerSnapshot = ride.Engine.Session.LastTickSnapshots[0];
            Assert.Multiple(() =>
            {
                Assert.That(published, Is.EqualTo(301), "10 Hz: the grid points 0, 100 ms ... 30 s");
                Assert.That(ride.Engine.Session.TickCount, Is.EqualTo(301));
                Assert.That(ride.Engine.Session.LastTickSnapshots, Has.Count.EqualTo(21));
                Assert.That(ride.Engine.Session.Riders, Has.Count.EqualTo(21));
                Assert.That(playerSnapshot.RiderId, Is.EqualTo("player"));
                Assert.That((playerSnapshot.Flags & RiderSnapshotFlags.Player) != 0, Is.True);
                Assert.That(playerSnapshot.DistanceM, Is.EqualTo((float)ride.Engine.Player.PositionS).Within(1.0));
                Assert.That(playerSnapshot.PowerW, Is.EqualTo(230));
                Assert.That(playerSnapshot.CadenceRpm, Is.GreaterThan(40));
                Assert.That(playerSnapshot.RouteId, Is.EqualTo("synthetic_flat"));
                Assert.That(ride.Engine.Session.SampleInterpolatedStates(), Has.Count.EqualTo(21), "presentation can sample every rider");
            });
        }

        [Test]
        public void TheDemoBikeRideIsFlaggedDemo()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            setup.Bike.IsDemo = true;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(2.0);

            Assert.That((ride.Engine.Session.LastTickSnapshots[0].Flags & RiderSnapshotFlags.Demo) != 0, Is.True);
        }
    }
}
