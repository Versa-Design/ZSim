#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Fit;
using ZSim.Core.Physics;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;
using ZSim.Core.Routes.Import;
using ZSim.Core.Tests.Routes;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>A headless ride reproduces the reference speeds and writes a valid FIT.</summary>
    [TestFixture]
    public class HeadlessRideTests
    {
        [Test]
        public void AFlatRideAt200WattsReproducesTheAppendixBSpeedAndWritesAFitFile()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, HeadlessRide.FlatRoute(20000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));

            ride.Run(240.0);
            double speedKmh = RideTestSupport.AverageSpeedKmh(ride, 60.0);
            RideResult result = ride.RunToFinish(0.0);
            TestContext.Out.WriteLine("Flat, 200 W, 83 kg, hoods: " + speedKmh.ToString("0.000") + " km/h (reference 33.9)");

            FitFile fit = FitDecoder.Decode(result.FitBytes);
            FitMessage[] records = fit.Of(FitProfile.MesgNum.Record).ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(speedKmh, Is.EqualTo(33.9).Within(33.9 * 0.02), "Reference: 200 W on the flat, 83 kg, road hoods");
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.UserStop));
                Assert.That(result.Recording, Is.Not.Null);
                Assert.That(FitDecoder.CheckIntegrity(result.FitBytes), Is.True);
                Assert.That(records, Has.Length.EqualTo(ride.Engine.RecordedSampleCount));
                Assert.That(records.Length, Is.EqualTo((int)System.Math.Ceiling(result.MovingTimeS - 1e-6)), "one record per second of riding");
                Assert.That(result.MovingTimeS, Is.EqualTo(300.0 - 5.0).Within(0.5), "5 s of start (2 s pedalling, 3 s countdown)");
                Assert.That(records.Skip(30).All(r => r.GetInteger(FitProfile.RecordField.Power) == 200), Is.True, "steady 200 W in every record");
                Assert.That(result.Summary!.AveragePowerW, Is.EqualTo(200.0).Within(2.0));
                Assert.That(result.Summary.DistanceM, Is.EqualTo(ride.Engine.Player.DistanceM).Within(15.0));
            });
        }

        [Test]
        public void TheFlatSpeedAgreesWithTheForceModelSteadyState()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(20000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(240.0);
            double speedKmh = RideTestSupport.AverageSpeedKmh(ride, 30.0);

            RidePhysicsConfig config = setup.Physics;
            double expected = RideForceModel.SteadyStateSpeed(config, 200.0, 83.0, 0.0, config.CrrAsphalt, config.CdaRoadHoodsM2, 0.0, ride.Engine.Player.AltitudeM) * 3.6;
            Assert.That(speedKmh, Is.EqualTo(expected).Within(0.3));
        }

        [Test]
        public void AFivePercentClimbAt250WattsStabilisesNear18KmPerHour()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, HeadlessRide.ClimbRoute(5.0, 3000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));

            ride.Run(150.0);
            double speedKmh = RideTestSupport.AverageSpeedKmh(ride, 60.0);
            TestContext.Out.WriteLine("5 % climb, 250 W, 83 kg: " + speedKmh.ToString("0.000") + " km/h (reference 18.0)");

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Player.GradePercent, Is.EqualTo(5.0).Within(0.05));
                Assert.That(speedKmh, Is.EqualTo(18.0).Within(18.0 * 0.02), "Reference: 250 W on 5 %, 83 kg");
            });
        }

        [Test]
        public void TheTrainerFeelsTheRouteGradeAndTheBikeAgreesWithTheAvatar()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, HeadlessRide.ClimbRoute(5.0, 3000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            ride.Run(150.0);

            TrainerCommandRecord last = ride.CommandLog.Last(c => c.Command.Kind == TrainerCommandKind.Simulation);
            SimulationCommand sim = last.Command.Simulation;
            Assert.Multiple(() =>
            {
                Assert.That(sim.GradePercent, Is.EqualTo(5.0).Within(0.06), "grade sent = route grade x 100 % difficulty");
                Assert.That(sim.CrrRaw, Is.EqualTo(40), "asphalt, 0.0040");
                Assert.That(sim.CwRaw, Is.EqualTo(39), "Infinity: Cw = 100 x rho x CdA (0.320 m2)");
                Assert.That(ride.Bike.Model.Mode, Is.EqualTo(ZycleBikeMode.Simulation));
                Assert.That(ride.Bike.Model.SpeedMps, Is.EqualTo(ride.Engine.Player.SpeedMps).Within(0.05 * ride.Engine.Player.SpeedMps), "bike-side speed agrees on a solo climb");
            });
        }

        [Test]
        public void ALibraryClimbIsRiddenToTheSummitWithItsKomTimed()
        {
            RouteTrack climb = ClimbLibrary.BuildRoute(ClimbLibrary.Get("placeholder-steep-finish"));
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, climb);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0));
            RideResult result = ride.RunToFinish(3600.0);

            Assert.Multiple(() =>
            {
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(result.Segments.Single().Type, Is.EqualTo(SegmentType.Kom));
                Assert.That(result.Segments.Single().ElapsedS, Is.EqualTo(result.RouteTimeS!.Value).Within(0.05));
                Assert.That(result.Summary!.AscentM, Is.EqualTo(climb.AscentM).Within(0.05 * climb.AscentM));
                Assert.That(result.Summary.AveragePowerW, Is.EqualTo(300.0).Within(2.0));
            });
        }

        [Test]
        public void AnImportedGpxLoopIsRiddenLapByLap()
        {
            RouteTrack loop = GpxImporter.ImportFile(TestRoutes.TestDataPath("routes", "synthetic-hill-loop.gpx")).Route;
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, loop);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(280.0));
            RideResult result = ride.RunToFinish(3600.0);

            Assert.Multiple(() =>
            {
                Assert.That(loop.IsClosedLoop, Is.True);
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(result.DistanceM, Is.EqualTo(loop.LastS - loop.FirstS).Within(5.0));
                Assert.That(result.Laps, Has.Count.EqualTo(1));
            });
        }

        [Test]
        public void TheRideRunsOnTheCoastLoopFixtureWithHeartRateAndGearInTheRecords()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, RideTestSupport.FixtureLoop());
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(230.0));

            RideResult result = ride.RunToFinish(600.0);

            FitFile fit = FitDecoder.Decode(result.FitBytes);
            FitMessage[] records = fit.Of(FitProfile.MesgNum.Record).ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd), "one lap of the loop");
                Assert.That(result.DistanceM, Is.EqualTo(setup.Route!.LengthM).Within(10.0));
                Assert.That(result.Laps, Has.Count.EqualTo(1));
                Assert.That(result.Segments.Select(s => s.SegmentId), Is.EquivalentTo(new[] { "kom_hill", "sprint_marina" }));
                Assert.That(records.Skip(60).All(r => r.GetInteger(FitProfile.RecordField.HeartRate) > 60), Is.True, "heart rate from the virtual rider");
                Assert.That(records.Count(r => r.GetDeveloperField("gear_index") != null), Is.EqualTo(records.Length), "gear index in every record");
                Assert.That(result.Summary!.AscentM, Is.EqualTo(40.0).Within(5.0));
                Assert.That(ride.Engine.Player.PositionS, Is.EqualTo(0.0).Within(15.0), "back at the start of the loop");
            });
        }
    }
}
