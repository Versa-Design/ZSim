#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Fit;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Trainer;
using ZSim.Core.Workouts;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Workouts, ERG and SIM blocks, tests and Watt Lock.</summary>
    [TestFixture]
    public class RideWorkoutTests
    {
        /// <summary>ERG 60 s at 50 %, ERG 60 s at 80 %, a free ride, then a SIM-mode block at 60 % (FTP 250 W).</summary>
        private static Workout MixedWorkout()
        {
            return new Workout(
                "mixed",
                "Mixed",
                new[]
                {
                    WorkoutBlock.SteadyState(60.0, PowerTarget.Fraction(0.5)),
                    WorkoutBlock.SteadyState(60.0, PowerTarget.Fraction(0.8)),
                    WorkoutBlock.FreeRide(60.0),
                    WorkoutBlock.SteadyState(60.0, PowerTarget.Fraction(0.6), mode: WorkoutControlMode.Sim),
                });
        }

        private static (HeadlessRide Ride, RideResult Result, double GoAt) RideWorkout(bool ergOff = false, bool onTheFixture = true)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Workout, onTheFixture ? RideTestSupport.FixtureLoop() : HeadlessRide.FlatRoute(20000.0), ftpW: 250.0);
            setup.Workout = MixedWorkout();
            setup.ErgOff = ergOff;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(180.0));
            double goAt = double.NaN;
            for (int i = 0; i < 300 * 50 && ride.Engine.State != RideState.Finished; i++)
            {
                if (ride.Step().Has(RideEvents.Started))
                {
                    goAt = ride.TimeS;
                }
            }

            return (ride, ride.Engine.BuildResult(), goAt);
        }

        [Test]
        public void ErgTargetsChangeAtIntervalBoundariesAndSimBlocksSendSimulationCommands()
        {
            (HeadlessRide ride, RideResult result, double goAt) = RideWorkout();
            List<TrainerCommandRecord> log = ride.CommandLog.ToList();
            List<TrainerCommandRecord> erg = log.Where(c => c.Command.Kind == TrainerCommandKind.TargetPower).ToList();
            List<TrainerCommandRecord> simInSimBlocks = log
                .Where(c => c.Command.Kind == TrainerCommandKind.Simulation && c.TimeMs / 1000.0 > goAt + 120.5 && c.TimeMs / 1000.0 < goAt + 239.5)
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(erg.Count, Is.EqualTo(2), "one target per ERG interval");
                Assert.That(erg[0].Command.TargetPowerW, Is.EqualTo(125));
                Assert.That(erg[0].TimeMs / 1000.0 - goAt, Is.EqualTo(0.0).Within(0.21), "at go (commands are at least 200 ms apart)");
                Assert.That(erg[1].Command.TargetPowerW, Is.EqualTo(200));
                Assert.That(erg[1].TimeMs / 1000.0 - goAt, Is.EqualTo(60.0).Within(0.021), "at the boundary");
                Assert.That(log.First(c => c.TimeMs / 1000.0 >= goAt + 119.99).Command.Kind, Is.EqualTo(TrainerCommandKind.Simulation), "the free ride is a SIM block");
                Assert.That(simInSimBlocks.Count, Is.GreaterThan(100), "SIM keep-alives at least every second");
                Assert.That(simInSimBlocks.All(c => c.Command.Simulation.GradeRaw == 0), Is.True, "the workout's flat road");
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.WorkoutComplete));
                Assert.That(result.MovingTimeS, Is.EqualTo(240.0).Within(0.021));
                Assert.That(ride.Engine.Player.GradePercent, Is.EqualTo(0.0), "the avatar rides the flat road too");
            });
        }

        [Test]
        public void TheErgBlocksAreHeldByTheBikeAndEachIntervalIsAFitLap()
        {
            (HeadlessRide _, RideResult result, double _) = RideWorkout(onTheFixture: false);
            List<SplitSummaryDto> laps = result.Summary!.Laps;
            FitFile fit = FitDecoder.Decode(result.FitBytes);
            int[] power = fit.Of(FitProfile.MesgNum.Record).Select(r => (int)(r.GetInteger(FitProfile.RecordField.Power) ?? 0)).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(laps.Select(l => l.Kind), Is.All.EqualTo(RideSplitKind.Interval));
                Assert.That(laps.Select(l => l.Name), Is.EqualTo(new[] { "SteadyState", "SteadyState", "FreeRide", "SteadyState" }));
                Assert.That(laps.Select(l => l.TimerTimeS), Is.EqualTo(new[] { 60, 60, 60, 60 }));
                Assert.That(power.Skip(10).Take(45).Average(), Is.EqualTo(125.0).Within(3.0), "ERG holds 125 W whatever the rider wants");
                Assert.That(power.Skip(70).Take(45).Average(), Is.EqualTo(200.0).Within(3.0));
                Assert.That(power.Skip(130).Take(45).Average(), Is.EqualTo(180.0).Within(3.0), "SIM: the rider's own 180 W");
                Assert.That(fit.CountOf(FitProfile.MesgNum.Lap), Is.EqualTo(4));
            });
        }

        [Test]
        public void ErgOffRidesEveryBlockInSimOnTheFlatRoad()
        {
            (HeadlessRide ride, RideResult result, double _) = RideWorkout(ergOff: true);

            Assert.Multiple(() =>
            {
                Assert.That(ride.CommandLog.Any(c => c.Command.Kind == TrainerCommandKind.TargetPower), Is.False);
                Assert.That(ride.CommandLog.All(c => c.Command.Kind != TrainerCommandKind.Simulation || c.Command.Simulation.GradeRaw == 0), Is.True);
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.WorkoutComplete));
            });
        }

        [Test]
        public void AutoPauseStopsTheWorkoutClock()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Workout, HeadlessRide.FlatRoute(5000.0), ftpW: 250.0);
            setup.Workout = MixedWorkout();
            var ride = new HeadlessRide(setup, new ScriptedProfile(t => t > 40.0 && t < 60.0 ? 0.0 : 180.0));
            ride.Run(80.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Workout!.ElapsedS, Is.EqualTo(ride.Engine.MovingTimeS).Within(1e-6));
                Assert.That(ride.Engine.ElapsedS - ride.Engine.MovingTimeS, Is.GreaterThan(10.0));
            });
        }

        [Test]
        public void TheRampTestRisesTwentyWattsAMinuteUntilFailureAndEstimatesTheFtp()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.RampTest, HeadlessRide.FlatRoute(30000.0), ftpW: 250.0);
            // The rider gives up after 5 minutes of warm-up and 6 minutes of steps (100 ... 200 W).
            var ride = new HeadlessRide(setup, new ScriptedProfile(t => t < 5.2 + 300.0 + 360.0 ? 300.0 : 0.0));
            RideResult result = ride.RunToFinish(1200.0);
            List<int> targets = ride.CommandLog.Where(c => c.Command.Kind == TrainerCommandKind.TargetPower).Select(c => c.Command.TargetPowerW).ToList();
            TestContext.Out.WriteLine("ramp test FTP " + result.FtpTest!.Value.RoundedFtpW + " W from best minute " + result.FtpTest.Value.BestAveragePowerW.ToString("0.0") + " W");

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.TestKind, Is.EqualTo(FtpTestKind.Ramp));
                Assert.That(targets.Where(t => t >= 100).Distinct().Take(6), Is.EqualTo(new[] { 100, 120, 140, 160, 180, 200 }), "+20 W per minute from 100 W");
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.TestEnded));
                Assert.That(result.MovingTimeS, Is.EqualTo(660.0 + RideEngine.RampTestFailureHoldS).Within(1.5), "ended 5 s after the rider stopped");
                Assert.That(result.FtpTest.Value.IsValid, Is.True);
                Assert.That(result.FtpTest.Value.BestAveragePowerW, Is.EqualTo(200.0).Within(3.0), "the best minute is the last full step");
                Assert.That(result.FtpTest.Value.FtpW, Is.EqualTo(150.0).Within(3.0), "FTP = 0.75 x best minute");
                Assert.That(ride.Engine.Trainer.ErgGuardEnabled, Is.False, "no spiral-of-death guard in the ramp test");
            });
        }

        [Test]
        public void TheFtpTestModeRunsTheTwentyMinuteProtocol()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FtpTest, HeadlessRide.FlatRoute(10000.0), ftpW: 250.0);
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(240.0));
            ride.Run(30.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.TestKind, Is.EqualTo(FtpTestKind.TwentyMinute));
                Assert.That(ride.Engine.Workout!.Workout.Id, Is.EqualTo("ftp-test-20min"));
                Assert.That(ride.Engine.Trainer.Mode, Is.EqualTo(TrainerMode.Erg), "the warm-up is in ERG");
                Assert.That(ride.Engine.Trainer.ErgTargetW, Is.EqualTo(100).Within(4), "40 % of 250 W, rising");
            });
        }

        [Test]
        public void WattLockHoldsTheTargetOnTheBikeWhileTheAvatarRidesTheRoute()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.WattLock, HeadlessRide.ClimbRoute(4.0, 5000.0), ftpW: 250.0);
            setup.WattLockTargetW = 210;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(120.0));
            ride.Run(120.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Trainer.Mode, Is.EqualTo(TrainerMode.WattLock));
                Assert.That(ride.CommandLog.Last(c => c.Command.Kind == TrainerCommandKind.TargetPower).Command.TargetPowerW, Is.EqualTo(210));
                Assert.That(ride.Engine.Player.PowerW, Is.EqualTo(210.0).Within(3.0), "the bike holds the target");
                Assert.That(ride.Engine.Player.GradePercent, Is.EqualTo(4.0).Within(0.05), "the avatar rides the real grade");
                Assert.That(ride.Engine.Player.SpeedKmh, Is.LessThan(25.0), "and climbs at the speed 210 W gives on 4 %");
            });
        }
    }
}
