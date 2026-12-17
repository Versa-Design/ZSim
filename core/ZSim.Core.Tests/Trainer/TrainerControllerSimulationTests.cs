#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Physics;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Trainer
{
    /// <summary>SIM mode of the trainer controller: what is sent and when (send policy).</summary>
    [TestFixture]
    public class TrainerControllerSimulationTests
    {
        [Test]
        public void TheFirstTickSendsTheRoadAtOnce()
        {
            TrainerController controller = TrainerRun.Controller();
            TrainerCommand command = controller.Update(0.0, TrainerRun.Road(2.0));

            Assert.That(command.Kind, Is.EqualTo(TrainerCommandKind.Simulation));
            Assert.That(command.Simulation, Is.EqualTo(new SimulationCommand(200, 0, 40, 39)));
            Assert.That(controller.LastCommand, Is.EqualTo(command));
            Assert.That(controller.LastCommandTimeS, Is.EqualTo(0.0));
        }

        [Test]
        public void AConstantRoadIsResentEverySecondAsAKeepAlive()
        {
            List<SentCommand> sent = TrainerRun.Run(TrainerRun.Controller(), 0, TrainerRun.Ticks(10.0), t => TrainerRun.Road(3.0));

            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(Enumerable.Range(0, 11).Select(k => (double)k)).Within(1e-9));
            Assert.That(sent.Select(s => s.Command).Distinct().Count(), Is.EqualTo(1));
        }

        [Test]
        public void AFivePercentRampOverTenSecondsSendsOneToFiveWritesPerSecond()
        {
            // 0 -> 5 % over 100 m at 10 m/s, then 5 % flat; the lookahead grade is sampled 0.3 s (3 m) ahead.
            TrainerController controller = TrainerRun.Controller();
            Func<double, double> profile = s => 5.0 * Math.Max(0.0, Math.Min(1.0, s / 100.0));
            double ahead = controller.LookaheadDistanceM(10.0);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(14.0), t =>
            {
                TrainerInputs inputs = TrainerRun.Road(profile(10.0 * t));
                inputs.LookaheadGradePercent = profile((10.0 * t) + ahead);
                return inputs;
            });

            int[] perSecond = TrainerRun.PerSecond(sent, 14);
            double[] intervals = TrainerRun.Intervals(sent);
            TestContext.Out.WriteLine("writes per second: " + string.Join(", ", perSecond));

            Assert.Multiple(() =>
            {
                Assert.That(ahead, Is.EqualTo(3.0).Within(1e-12));
                Assert.That(perSecond, Has.All.InRange(1, 5));
                Assert.That(perSecond.Take(9), Has.All.EqualTo(5), "the ramp moves 0.1 % every 0.2 s");
                Assert.That(intervals.Min(), Is.GreaterThanOrEqualTo(0.2 - 1e-9), "5 Hz at most");
                Assert.That(intervals.Max(), Is.LessThanOrEqualTo(1.0 + 1e-9), "keep-alive");
                Assert.That(sent.Last().Command.Simulation.GradePercent, Is.EqualTo(5.0));
                Assert.That(sent.First().Command.Simulation.GradePercent, Is.EqualTo(0.15).Within(1e-12), "the lookahead point is 3 m ahead");
            });
        }

        [Test]
        public void ASlopeChangeReachesTheBikeWithinTwoHundredMilliseconds()
        {
            // Grade sent within 200 ms of the avatar crossing a slope change (here without lookahead),
            // in the worst case: the change comes one tick after a keep-alive went out.
            TrainerController controller = TrainerRun.Controller();
            controller.LookaheadSeconds = 0.0;
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(5.0), t => TrainerRun.Road(t < 2.01 ? 0.0 : 8.0));

            SentCommand first8 = sent.First(s => s.Command.Simulation.GradePercent == 8.0);
            Assert.That(sent.Any(s => Math.Abs(s.TimeS - 2.0) < 1e-9), Is.True, "keep-alive at 2.00 s");
            Assert.That(first8.TimeS - 2.02, Is.InRange(0.0, 0.2 + 1e-9));
        }

        [Test]
        public void AGradeChangeBelowATenthWaitsForTheKeepAlive()
        {
            TrainerController controller = TrainerRun.Controller();
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(1.5), t => TrainerRun.Road(t < 0.1 ? 0.0 : 0.09));

            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 1.0 }).Within(1e-9));
            Assert.That(sent[1].Command.Simulation.GradeRaw, Is.EqualTo(9));
        }

        [Test]
        public void AGradeChangeOfATenthIsSentAtOnce()
        {
            TrainerController controller = TrainerRun.Controller();
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(0.9), t => TrainerRun.Road(t < 0.5 ? 1.0 : 1.1));

            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 0.5 }).Within(1e-9));
        }

        [Test]
        public void ChangesInsideTheRateLimitAreCoalescedAndTheLatestWins()
        {
            TrainerController controller = TrainerRun.Controller();
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(0.5), t => TrainerRun.Road(t < 0.01 ? 0.0 : (t < 0.1 ? 3.0 : 4.0)));

            Assert.Multiple(() =>
            {
                Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 0.2 }).Within(1e-9));
                Assert.That(sent[1].Command.Simulation.GradePercent, Is.EqualTo(4.0), "3 % never went out");
            });
        }

        [TestCase(0.3, true)]
        [TestCase(0.29, false)]
        public void AWindChangeOfThreeTenthsTriggersASend(double wind, bool sentAtOnce)
        {
            TrainerController controller = TrainerRun.Controller();
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(0.9), t =>
            {
                TrainerInputs inputs = TrainerRun.Road(0.0);
                inputs.EnvironmentWindMps = t < 0.5 ? 0.0 : wind;
                return inputs;
            });

            Assert.That(sent.Count, Is.EqualTo(sentAtOnce ? 2 : 1));
        }

        [Test]
        public void ASurfaceChangeTriggersASend()
        {
            TrainerController controller = TrainerRun.Controller();
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(0.9), t =>
            {
                TrainerInputs inputs = TrainerRun.Road(0.0);
                inputs.Crr = t < 0.5 ? 0.004 : 0.008;
                return inputs;
            });

            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 0.5 }).Within(1e-9));
            Assert.That(sent[1].Command.Simulation.CrrRaw, Is.EqualTo(80));
        }

        [TestCase(100.0, 10.0, 10.0)]
        [TestCase(50.0, 10.0, 5.0)]
        [TestCase(0.0, 10.0, 0.0)]
        [TestCase(50.0, -8.0, -4.0)]
        [TestCase(150.0, 10.0, 10.0)]
        public void DifficultyScalesTheGradeSentOnBothSigns(double difficulty, double grade, double expected)
        {
            TrainerController controller = TrainerRun.Controller();
            controller.DifficultyPercent = difficulty;

            Assert.That(controller.Update(0.0, TrainerRun.Road(grade)).Simulation.GradePercent, Is.EqualTo(expected));
        }

        [Test]
        public void TheLookaheadGradeIsSentAndTheAvatarGradeIsTheFallback()
        {
            TrainerInputs inputs = TrainerRun.Road(4.0);
            inputs.LookaheadGradePercent = 6.0;

            TrainerController ahead = TrainerRun.Controller();
            TrainerController none = TrainerRun.Controller();
            none.LookaheadSeconds = 0.0;
            TrainerController endOfRoute = TrainerRun.Controller();
            TrainerInputs unknown = inputs;
            unknown.LookaheadGradePercent = double.NaN;
            TrainerController notSampled = TrainerRun.Controller();
            TrainerInputs unset = inputs;
            unset.LookaheadGradePercent = null;

            Assert.Multiple(() =>
            {
                Assert.That(ahead.Update(0.0, inputs).Simulation.GradePercent, Is.EqualTo(6.0));
                Assert.That(none.Update(0.0, inputs).Simulation.GradePercent, Is.EqualTo(4.0));
                Assert.That(endOfRoute.Update(0.0, unknown).Simulation.GradePercent, Is.EqualTo(4.0));
                Assert.That(notSampled.Update(0.0, unset).Simulation.GradePercent, Is.EqualTo(4.0), "the default is the avatar grade, never a flat road");
                Assert.That(default(TrainerInputs).LookaheadGradePercent.HasValue, Is.False);
            });
        }

        [Test]
        public void TheInputsComeFromThePlayersDynamics()
        {
            // A drafting player in the supertuck at 1000 m on wet gravel: the trainer gets the same speed, draft,
            // Crr, CdA (tuck included, draft excluded) and air density as the avatar physics used.
            var rider = new RiderDynamics(RidePhysicsConfig.Default, RiderSetup.Reference);
            rider.Reset(70.0 / 3.6);
            var physics = new RiderInputs
            {
                GradePercent = -8.0,
                Surface = SurfaceType.Gravel,
                Wet = true,
                AltitudeM = 1000.0,
                DraftSaving = 0.2,
            };
            for (int i = 0; i < 100; i++)
            {
                rider.Step(TrainerRun.Tick, physics);
            }

            TrainerInputs inputs = TrainerInputs.FromRider(rider, -8.0, -8.5, 1.5, 0.0);

            Assert.Multiple(() =>
            {
                Assert.That(rider.InSupertuck, Is.True);
                Assert.That(inputs.SpeedMps, Is.EqualTo(rider.SpeedMps));
                Assert.That(inputs.DraftSaving, Is.EqualTo(0.2));
                Assert.That(inputs.Crr, Is.EqualTo(0.014 * 1.1).Within(1e-12));
                Assert.That(inputs.CdaM2, Is.EqualTo(0.32 * 0.65).Within(1e-12));
                Assert.That(inputs.AirDensityKgM3, Is.EqualTo(1.225 * Math.Exp(-1000.0 / 8500.0)).Within(1e-12));
                Assert.That(inputs.RouteGradePercent, Is.EqualTo(-8.0));
                Assert.That(inputs.LookaheadGradePercent, Is.EqualTo(-8.5));
                Assert.That(inputs.EnvironmentWindMps, Is.EqualTo(1.5));
                Assert.That(TrainerRun.Controller().Update(0.0, inputs).Simulation.CwRaw, Is.EqualTo(23), "100 x 1.0890 x 0.208 = 22.65");
            });
        }

        [Test]
        public void TheLookaheadIsSpeedTimesTimeAndStaysWithinZeroToOneSecond()
        {
            TrainerController controller = TrainerRun.Controller();

            Assert.Multiple(() =>
            {
                Assert.That(controller.LookaheadSeconds, Is.EqualTo(0.3));
                Assert.That(controller.LookaheadDistanceM(12.0), Is.EqualTo(3.6).Within(1e-12));
                Assert.That(controller.LookaheadDistanceM(-1.0), Is.EqualTo(0.0));
                controller.LookaheadSeconds = 1.5;
                Assert.That(controller.LookaheadSeconds, Is.EqualTo(1.0));
                controller.LookaheadSeconds = -0.5;
                Assert.That(controller.LookaheadSeconds, Is.EqualTo(0.0));
                Assert.That(controller.DifficultyPercent, Is.EqualTo(100.0));
            });
        }

        [Test]
        public void TheDraftIsFeltAsTheEquivalentTailWind()
        {
            TrainerInputs inputs = TrainerRun.Road(0.0);
            inputs.DraftSaving = 0.3;
            TrainerController feel = TrainerRun.Controller();
            TrainerController noFeel = TrainerRun.Controller();
            noFeel.DraftFeel = false;

            Assert.Multiple(() =>
            {
                Assert.That(feel.DraftFeel, Is.True, "DraftFeel is on by default");
                Assert.That(feel.Update(0.0, inputs).Simulation.WindMps, Is.EqualTo(10.0 * (Math.Sqrt(0.7) - 1.0)).Within(0.0005));
                Assert.That(noFeel.Update(0.0, inputs).Simulation.WindMps, Is.EqualTo(0.0));
            });
        }

        [TestCase(10.0, 0.0, 0.3)]
        [TestCase(10.0, 3.0, 0.3)]
        [TestCase(12.0, -4.0, 0.45)]
        [TestCase(8.0, 2.0, 0.0)]
        public void TheDraftWindKeepsTheBikesAeroForceEqualToTheApps(double speed, double environmentWind, double saving)
        {
            // Bike: K (v + w_sent)^2 sign. App: 0.5 rho CdA (1 - s) (v + w_env)^2 sign, with K = 0.5 rho CdA.
            double sent = TrainerController.DraftFeelWindMps(speed, environmentWind, saving);
            double bike = (speed + sent) * Math.Abs(speed + sent);
            double app = (1.0 - saving) * (speed + environmentWind) * Math.Abs(speed + environmentWind);

            Assert.That(bike, Is.EqualTo(app).Within(1e-9));
            if (environmentWind == 0.0)
            {
                Assert.That(sent, Is.EqualTo(speed * (Math.Sqrt(1.0 - saving) - 1.0)).Within(1e-12), "the formula when there is no wind");
            }
        }

        [Test]
        public void TheWindSentIsClampedToTenMetresPerSecond()
        {
            TrainerInputs bunch = TrainerRun.Road(0.0, 27.0);
            bunch.DraftSaving = 0.5;
            bunch.EnvironmentWindMps = -5.0;
            TrainerInputs gale = TrainerRun.Road(0.0, 5.0);
            gale.EnvironmentWindMps = 15.0;

            Assert.Multiple(() =>
            {
                Assert.That(TrainerRun.Controller().Update(0.0, bunch).Simulation.WindMps, Is.EqualTo(-10.0));
                Assert.That(TrainerRun.Controller().Update(0.0, gale).Simulation.WindMps, Is.EqualTo(10.0));
            });
        }

        [TestCase(BikeGeneration.Infinity, 39)]
        [TestCase(BikeGeneration.ZBike20, 20)]
        public void TheCwByteFollowsTheBikeGeneration(BikeGeneration generation, int expected)
        {
            TrainerController controller = TrainerRun.Controller(generation);

            Assert.That(controller.Update(0.0, TrainerRun.Road(0.0)).Simulation.CwRaw, Is.EqualTo(expected));
        }

        [Test]
        public void ForceResendSendsTheCurrentRoadEvenIfNothingChanged()
        {
            TrainerController controller = TrainerRun.Controller();
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(0.9), t => TrainerRun.Road(1.0), tick =>
            {
                if (tick == TrainerRun.Ticks(0.5))
                {
                    controller.ForceResend();
                }
            });

            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 0.5 }).Within(1e-9));
        }

        [Test]
        public void ResetForgetsWhatWasSent()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.Update(0.0, TrainerRun.Road(1.0));
            controller.Reset();

            Assert.That(controller.LastCommand.IsNone, Is.True);
            Assert.That(controller.Update(0.0, TrainerRun.Road(1.0)).IsNone, Is.False);
        }

        [Test]
        public void TheReleaseCommandZeroesTheSlopeAndTheWind()
        {
            TrainerController controller = TrainerRun.Controller();
            TrainerInputs inputs = TrainerRun.Road(12.0);
            inputs.DraftSaving = 0.3;
            inputs.EnvironmentWindMps = 4.0;

            TrainerCommand release = controller.ReleaseCommand(inputs);

            Assert.Multiple(() =>
            {
                Assert.That(release.Simulation, Is.EqualTo(new SimulationCommand(0, 0, 40, 39)));
                Assert.That(controller.LastCommand.IsNone, Is.True, "not recorded as sent");
            });
        }

        [Test]
        public void BadInputsAreSanitised()
        {
            var inputs = new TrainerInputs
            {
                RouteGradePercent = double.NaN,
                LookaheadGradePercent = double.NaN,
                SpeedMps = double.NaN,
                EnvironmentWindMps = double.PositiveInfinity,
                DraftSaving = double.NaN,
                Crr = -1.0,
                CdaM2 = 0.32,
                AirDensityKgM3 = 0.0,
            };

            TrainerCommand command = TrainerRun.Controller().Update(0.0, inputs);

            Assert.That(command.Simulation, Is.EqualTo(new SimulationCommand(0, 0, 0, 39)), "air density falls back to sea level");
        }

        [Test]
        public void TheClockMustBeFinite()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => TrainerRun.Controller().Update(double.NaN, TrainerRun.Road(0.0)));
        }

        [Test]
        public void UpdateDoesNotAllocate()
        {
            TrainerController controller = TrainerRun.Controller();
            TrainerInputs inputs = TrainerRun.Road(3.0);
            inputs.DraftSaving = 0.2;
            for (int i = 0; i < 1000; i++)
            {
                inputs.RouteGradePercent = 3.0 + Math.Sin(i * 0.01);
                inputs.LookaheadGradePercent = 3.0 + Math.Sin((i + 15) * 0.01);
                controller.Update(i * TrainerRun.Tick, inputs);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 1000; i < 11000; i++)
            {
                inputs.RouteGradePercent = 3.0 + Math.Sin(i * 0.01);
                inputs.LookaheadGradePercent = 3.0 + Math.Sin((i + 15) * 0.01);
                controller.Update(i * TrainerRun.Tick, inputs);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0));
        }
    }
}
