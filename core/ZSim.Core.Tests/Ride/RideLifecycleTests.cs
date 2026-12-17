#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Session;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The ride state machine.</summary>
    [TestFixture]
    public class RideLifecycleTests
    {
        [Test]
        public void TheCountdownStartsAfterTwoSecondsOfCadenceAndNobodyMovesBeforeGo()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new HeadlessRide(setup, new ScriptedProfile(t => t < 5.0 ? 0.0 : 200.0));
            RideEngine engine = ride.Engine;
            double countdownAt = double.NaN;
            double goAt = double.NaN;
            bool movedEarly = false;
            for (int i = 0; i < 15 * 50; i++)
            {
                RideStepResult step = ride.Step();
                if (step.Has(RideEvents.CountdownStarted))
                {
                    countdownAt = ride.TimeS;
                }

                if (step.Has(RideEvents.Started))
                {
                    goAt = ride.TimeS;
                }

                if (engine.State != RideState.Riding && engine.Player.DistanceM > 0.0)
                {
                    movedEarly = true;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(countdownAt, Is.EqualTo(7.0).Within(0.3), "pedalling from 5 s (plus the 200 ms notification period), 2 s of cadence");
                Assert.That(goAt - countdownAt, Is.EqualTo(3.0 + RideEngine.StepS).Within(1e-6), "3-2-1, then the go tick (it ends 20 ms after the countdown)");
                Assert.That(movedEarly, Is.False, "the avatar waits for go");
                Assert.That(engine.State, Is.EqualTo(RideState.Riding));
                Assert.That(engine.ElapsedS, Is.EqualTo(15.0 - goAt + RideEngine.StepS).Within(1e-6), "ride time 0 is the start of the go tick");
                Assert.That(engine.Player.SpeedMps, Is.GreaterThan(4.0), "a standing start: v = sqrt(2 eta P t / m) after 4.8 s");
            });
        }

        [Test]
        public void NothingStartsWithoutTelemetryButTheTrainerIsDrivenFromTheFirstTick()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.ClimbRoute(4.0, 2000.0));
            var telemetry = new PlayerTelemetryBuffer();
            var clock = new ManualClock();
            var engine = new RideEngine(setup, clock, telemetry);
            for (int i = 0; i < 500; i++)
            {
                clock.Advance(RideEngine.StepMs);
                engine.Step(default);
            }

            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.WaitingForRider));
                Assert.That(engine.Player.NoPowerData, Is.True);
                Assert.That(engine.TryDequeueTrainerCommand(out TrainerCommand first), Is.True);
                Assert.That(first.Kind, Is.EqualTo(TrainerCommandKind.Simulation));
                Assert.That(first.Simulation.GradePercent, Is.EqualTo(4.0).Within(0.1), "the start of the climb is felt in the start pen");
            });
        }

        [Test]
        public void AutoPauseAfterFiveSecondsWithoutPowerAndResumeOnTheNextPedalStroke()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new HeadlessRide(setup, new ScriptedProfile(t => t >= 60.0 && t < 75.0 ? 0.0 : 200.0));
            RideEngine engine = ride.Engine;
            double pausedAt = double.NaN;
            double resumedAt = double.NaN;
            int samplesWhilePaused = 0;
            for (int i = 0; i < 100 * 50; i++)
            {
                int samplesBefore = engine.RecordedSampleCount;
                RideState stateBefore = engine.State;
                RideStepResult step = ride.Step();
                if (step.Has(RideEvents.AutoPaused))
                {
                    pausedAt = ride.TimeS;
                }

                if (step.Has(RideEvents.Resumed))
                {
                    resumedAt = ride.TimeS;
                }

                if (stateBefore == RideState.AutoPaused && engine.State == RideState.AutoPaused && engine.RecordedSampleCount > samplesBefore)
                {
                    samplesWhilePaused++;
                }
            }

            RideResult result = engine.BuildResult();
            Assert.Multiple(() =>
            {
                Assert.That(pausedAt, Is.EqualTo(65.2).Within(0.3), "power stops at 60 s (+ one notification), auto-pause 5 s later");
                Assert.That(resumedAt, Is.EqualTo(75.2).Within(0.3), "the next pedal stroke resumes");
                Assert.That(samplesWhilePaused, Is.EqualTo(0), "the recorder stops while paused");
                Assert.That(result.ElapsedS - result.MovingTimeS, Is.EqualTo(10.0).Within(0.3), "the pause is elapsed time, not moving time");
                Assert.That(result.Summary!.ElapsedTimeS - result.Summary.TimerTimeS, Is.EqualTo(10).Within(1), "the FIT file has the gap");
            });
        }

        [Test]
        public void TheAvatarCoastsDuringTheFiveSecondsBeforeTheAutoPause()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new HeadlessRide(setup, new ScriptedProfile(t => t < 60.0 ? 250.0 : 0.0));
            RideTestSupport.RunUntil(ride, r => r.TimeS >= 60.3, 70.0);
            double speedAtStop = ride.Engine.Player.SpeedMps;
            RideTestSupport.RunUntil(ride, r => r.Engine.State == RideState.AutoPaused, 10.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Player.SpeedMps, Is.LessThan(speedAtStop).And.GreaterThan(0.5 * speedAtStop), "coasting decelerates naturally");
                Assert.That(ride.Engine.Player.Pose, Is.EqualTo(RiderPose.Coasting));
            });
        }

        [Test]
        public void ThePauseButtonAnswersBeforeTheRiderPedalsAndTheRideStillStartsAfterwards()
        {
            // PAUSE once did nothing until the ride had started.
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new HeadlessRide(setup, new ScriptedProfile(t => t < 3.0 ? 0.0 : 200.0));
            RideEngine engine = ride.Engine;
            ride.Run(1.0);
            Assert.That(engine.State, Is.EqualTo(RideState.WaitingForRider));
            Assert.That(engine.Pause(), Is.True);
            Assert.That(engine.State, Is.EqualTo(RideState.Paused));
            Assert.That(engine.Pause(), Is.False, "already paused");
            ride.Run(10.0);
            Assert.That(engine.State, Is.EqualTo(RideState.Paused), "pedalling does not leave the pause menu");
            Assert.That(engine.Resume(), Is.True);
            Assert.That(engine.State, Is.EqualTo(RideState.WaitingForRider), "back to waiting, not straight to riding");
            ride.Run(1.0);
            Assert.That(engine.State, Is.EqualTo(RideState.WaitingForRider), "the 2 s pedal hold starts over");
            ride.Run(5.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.Riding));
                Assert.That(engine.Player.DistanceM, Is.GreaterThan(0.0));
            });
        }

        [Test]
        public void APauseDuringTheCountdownStartsTheCountdownOverOnResume()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            RideEngine engine = ride.Engine;
            while (engine.State != RideState.Countdown && ride.TimeS < 10.0)
            {
                ride.Step();
            }

            Assert.That(engine.State, Is.EqualTo(RideState.Countdown));
            ride.Run(1.0);
            Assert.That(engine.Pause(), Is.True);
            ride.Run(10.0);
            Assert.That(engine.Player.DistanceM, Is.EqualTo(0.0), "nobody moves in the pause menu");
            Assert.That(engine.Resume(), Is.True);
            Assert.That(engine.State, Is.EqualTo(RideState.Countdown));
            ride.Run(2.5);
            Assert.That(engine.State, Is.EqualTo(RideState.Countdown), "a full 3 s countdown again, not the rest of the old one");
            ride.Run(1.0);
            Assert.That(engine.State, Is.EqualTo(RideState.Riding));
        }

        [Test]
        public void ThePauseMenuFreezesTheWorldAndStopEndsTheRide()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            setup.Npc.TrafficCount = 10;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(220.0));
            ride.Run(30.0);
            RideEngine engine = ride.Engine;

            Assert.That(engine.Pause(), Is.True);
            double distance = engine.Player.DistanceM;
            double npc = engine.Npcs[0].RouteDistanceM;
            double moving = engine.MovingTimeS;
            ride.Run(10.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.Paused));
                Assert.That(engine.Player.DistanceM, Is.EqualTo(distance));
                Assert.That(engine.Npcs[0].RouteDistanceM, Is.EqualTo(npc));
                Assert.That(engine.MovingTimeS, Is.EqualTo(moving));
                Assert.That(engine.Session.LastTickSnapshots.All(s => (s.Flags & RiderSnapshotFlags.Paused) != 0), Is.True);
            });

            Assert.That(engine.Resume(), Is.True);
            ride.Run(5.0);
            Assert.That(engine.Player.DistanceM, Is.GreaterThan(distance));

            Assert.That(engine.Stop(), Is.True);
            RideStepResult step = ride.Step();
            RideResult result = engine.BuildResult();
            Assert.Multiple(() =>
            {
                Assert.That(step.Has(RideEvents.Finished), Is.True);
                Assert.That(engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.UserStop));
                Assert.That(engine.Stop(), Is.False);
                Assert.That(ride.CommandLog.Last().Command.Kind, Is.EqualTo(TrainerCommandKind.Simulation));
                Assert.That(ride.CommandLog.Last().Command.Simulation.GradeRaw, Is.EqualTo(0), "the bike is left neutral");
                Assert.That(engine.BuildResult(), Is.SameAs(result));
            });
        }

        [Test]
        public void StoppingBeforeGoGivesAResultWithoutARecording()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(2000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(0.0));
            ride.Run(3.0);
            RideResult result = ride.Engine.BuildResult();

            Assert.Multiple(() =>
            {
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.UserStop));
                Assert.That(result.Recording, Is.Null);
                Assert.That(result.FitBytes, Is.Empty);
                Assert.That(result.ElapsedS, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void ThePointToPointRoadEndsTheRideAtItsEnd()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(1500.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            RideResult result = ride.RunToFinish(400.0);

            Assert.Multiple(() =>
            {
                Assert.That(result.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(result.DistanceM, Is.EqualTo(setup.Route!.LastS).Within(1.0));
                Assert.That(ride.Engine.Player.PositionS, Is.EqualTo(setup.Route.LastS).Within(1e-9));
                Assert.That(result.RouteTimeS, Is.Null, "free rides keep no route time");
            });
        }

        [Test]
        public void BrakingSlowsTheAvatarAndShowsTheBrakingPose()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(60.0);
            double before = ride.Engine.Player.SpeedMps;
            ride.Controls = new RideControlInputs { Braking = true };
            ride.Run(1.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Player.SpeedMps, Is.LessThan(before - 2.5), "about 3.9 m/s2 asked, clamped to 3 m/s2");
                Assert.That(ride.Engine.Player.Pose, Is.EqualTo(RiderPose.Braking));
            });
        }

        [Test]
        public void TuckRidesInTheDropsWithTheLowerCda()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(10000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(180.0);
            double hoods = RideTestSupport.AverageSpeedKmh(ride, 10.0);
            ride.Controls = new RideControlInputs { Tuck = true };
            ride.Run(120.0);
            double drops = RideTestSupport.AverageSpeedKmh(ride, 10.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.PlayerDynamics.RiderCdaM2, Is.EqualTo(0.290).Within(1e-9));
                Assert.That(ride.Engine.Player.Pose, Is.EqualTo(RiderPose.Drops));
                Assert.That(drops, Is.GreaterThan(hoods + 0.8));
            });
        }
    }
}
