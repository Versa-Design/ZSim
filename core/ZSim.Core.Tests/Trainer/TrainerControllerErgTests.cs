#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Trainer
{
    /// <summary>ERG, Watt Lock and resistance modes of the trainer controller, with the spiral-of-death guard.</summary>
    [TestFixture]
    public class TrainerControllerErgTests
    {
        [Test]
        public void ErgSendsTheTargetAtOnceAndNeedsNoKeepAlive()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(200);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(10.0), t => TrainerRun.Road(5.0));

            Assert.Multiple(() =>
            {
                Assert.That(controller.Mode, Is.EqualTo(TrainerMode.Erg));
                Assert.That(sent.Count, Is.EqualTo(1));
                Assert.That(sent[0].TimeS, Is.EqualTo(0.0));
                Assert.That(sent[0].Command, Is.EqualTo(TrainerCommand.ForTargetPower(200)));
            });
        }

        [Test]
        public void EveryIntervalChangeIsSentEvenWhenTheTargetRepeats()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(200);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(6.0), t => TrainerRun.Road(0.0), tick =>
            {
                if (tick == TrainerRun.Ticks(2.0))
                {
                    controller.SetErgTarget(200);
                }

                if (tick == TrainerRun.Ticks(4.0))
                {
                    controller.SetErgTarget(320);
                }
            });

            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 2.0, 4.0 }).Within(1e-9));
            Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(new[] { 200, 200, 320 }));
        }

        [Test]
        public void OneWattEditsAreSent()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(200);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(3.0), t => TrainerRun.Road(0.0), tick =>
            {
                if (tick == TrainerRun.Ticks(1.0))
                {
                    controller.AdjustErgTarget(+1);
                }

                if (tick == TrainerRun.Ticks(2.0))
                {
                    controller.AdjustErgTarget(-1);
                }
            });

            Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(new[] { 200, 201, 200 }));
            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 1.0, 2.0 }).Within(1e-9));
        }

        [Test]
        public void ABurstOfEditsIsCoalescedAtFiveHertzAndTheLatestWins()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(200);
            int first = TrainerRun.Ticks(1.0);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(2.0), t => TrainerRun.Road(0.0), tick =>
            {
                if (tick >= first && tick < first + 4)
                {
                    controller.AdjustErgTarget(+1);
                }
            });

            Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 1.0, 1.2 }).Within(1e-9));
            Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(new[] { 200, 201, 204 }));
        }

        [Test]
        public void AFortyIntervalWorkoutSendsOneTargetPerInterval()
        {
            TrainerController controller = TrainerRun.Controller();
            int interval = TrainerRun.Ticks(30.0);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, (40 * interval) - 1, t => TrainerRun.Road(0.0), tick =>
            {
                if (tick % interval == 0)
                {
                    int target = (tick / interval) % 2 == 0 ? 150 : 300;
                    if (tick == 0)
                    {
                        controller.SelectErg(target);
                    }
                    else
                    {
                        controller.SetErgTarget(target);
                    }
                }
            });

            Assert.Multiple(() =>
            {
                Assert.That(sent.Count, Is.EqualTo(40));
                Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(Enumerable.Range(0, 40).Select(k => k * 30.0)).Within(1e-6));
                Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(Enumerable.Range(0, 40).Select(k => k % 2 == 0 ? 150 : 300)));
            });
        }

        [Test]
        public void FiveSecondsBelowFortyFiveRpmCutTheTargetByThirtyPercent()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(250);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(8.0), t => Cadence(t < 1.0 ? 90.0 : 40.0));

            Assert.Multiple(() =>
            {
                Assert.That(controller.ErgGuardEnabled, Is.True, "on by default");
                Assert.That(controller.ErgGuardEngaged, Is.True);
                Assert.That(controller.EffectiveErgTargetW, Is.EqualTo(175));
                Assert.That(controller.ErgTargetW, Is.EqualTo(250), "the workout target itself is kept");
                Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 6.0 }).Within(1e-9), "1 s + 5 s");
                Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(new[] { 250, 175 }));
            });
        }

        [Test]
        public void TheTargetComesBackAfterFiveSecondsOfRecoveredCadence()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(250);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(20.0), t => Cadence(t < 1.0 ? 90.0 : (t < 10.0 ? 40.0 : 85.0)));

            Assert.Multiple(() =>
            {
                Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 6.0, 15.0 }).Within(1e-9));
                Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(new[] { 250, 175, 250 }));
                Assert.That(controller.ErgGuardEngaged, Is.False);
            });
        }

        [Test]
        public void ShortDipsAndShortRecoveriesDoNothing()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(250);

            // 4.9 s low, 1 s fine, 4.9 s low: never 5 s in a row.
            List<SentCommand> dips = TrainerRun.Run(controller, 0, TrainerRun.Ticks(12.0), t => Cadence(t < 4.9 ? 30.0 : (t < 5.9 ? 90.0 : (t < 10.8 ? 30.0 : 90.0))));
            Assert.That(dips.Count, Is.EqualTo(1), "only the initial target");

            // Engage, then recover for 4.9 s, dip again: still engaged.
            TrainerController second = TrainerRun.Controller();
            second.SelectErg(250);
            TrainerRun.Run(second, 0, TrainerRun.Ticks(20.0), t => Cadence(t < 6.0 ? 30.0 : (t < 10.9 ? 90.0 : 30.0)));
            Assert.That(second.ErgGuardEngaged, Is.True);
        }

        [Test]
        public void MissingCadenceCountsAsStruggling()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(250);
            TrainerRun.Run(controller, 0, TrainerRun.Ticks(6.0), t => Cadence(double.NaN));

            Assert.That(controller.ErgGuardEngaged, Is.True);
        }

        [Test]
        public void WithTheGuardOffTheTargetIsNeverReduced()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.ErgGuardEnabled = false;
            controller.SelectErg(250);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(20.0), t => Cadence(20.0));

            Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(new[] { 250 }));
            Assert.That(controller.ErgGuardEngaged, Is.False);
        }

        [Test]
        public void TheGuardNeedsAnActiveTarget()
        {
            TrainerController sim = TrainerRun.Controller();
            TrainerRun.Run(sim, 0, TrainerRun.Ticks(10.0), t => Cadence(10.0));
            TrainerController zero = TrainerRun.Controller();
            zero.SelectErg(0);
            TrainerRun.Run(zero, 0, TrainerRun.Ticks(10.0), t => Cadence(10.0));

            Assert.That(sim.ErgGuardEngaged, Is.False, "SIM mode");
            Assert.That(zero.ErgGuardEngaged, Is.False, "0 W target");
        }

        [Test]
        public void WattLockHoldsAnErgTargetAndUsesTheGuardToo()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectWattLock(230);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(7.0), t => Cadence(t < 1.0 ? 90.0 : 30.0));

            Assert.Multiple(() =>
            {
                Assert.That(controller.Mode, Is.EqualTo(TrainerMode.WattLock));
                Assert.That(sent.Select(s => s.Command.TargetPowerW), Is.EqualTo(new[] { 230, 161 }));
            });
        }

        [Test]
        public void TargetsAreClampedToTheBikesPowerRange()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SetPowerRange(new FtmsSupportedRange(0, 2000, 1));
            controller.SelectErg(2500);
            TrainerCommand first = controller.Update(0.0, Cadence(90.0));
            controller.AdjustErgTarget(-3000);
            TrainerCommand second = controller.Update(1.0, Cadence(90.0));

            Assert.Multiple(() =>
            {
                Assert.That(first.TargetPowerW, Is.EqualTo(2000), "firmware 1.40+ refuses more than 2000 W");
                Assert.That(second.TargetPowerW, Is.EqualTo(0));
                Assert.That(controller.ErgTargetW, Is.EqualTo(0), "never negative");
            });

            controller.ClearRanges();
            controller.SetErgTarget(2500);
            Assert.That(controller.Update(2.0, Cadence(90.0)).TargetPowerW, Is.EqualTo(2500), "without a range only the SINT16 field limits it");
        }

        [Test]
        public void ResistanceModeSendsTheLevelClampedToTheBikesRange()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SetResistanceRange(new FtmsSupportedRange(0, 20, 1));
            controller.SelectResistance(25);
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(3.0), t => TrainerRun.Road(4.0), tick =>
            {
                if (tick == TrainerRun.Ticks(1.0))
                {
                    controller.SetResistanceLevel(5);
                }

                if (tick == TrainerRun.Ticks(2.0))
                {
                    controller.SetResistanceLevel(5);
                }
            });

            Assert.Multiple(() =>
            {
                Assert.That(controller.Mode, Is.EqualTo(TrainerMode.Resistance));
                Assert.That(sent.Select(s => s.Command), Is.EqualTo(new[] { TrainerCommand.ForResistanceLevel(20), TrainerCommand.ForResistanceLevel(5) }));
                Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 1.0 }).Within(1e-9));
            });
        }

        [Test]
        public void WithoutARangeTheLevelIsClampedToItsOctet()
        {
            TrainerController controller = TrainerRun.Controller(BikeGeneration.ZBike20);
            controller.SelectResistance(300);
            Assert.That(controller.Update(0.0, Cadence(90.0)).ResistanceLevel, Is.EqualTo(255));

            controller.SetResistanceLevel(-3);
            Assert.That(controller.Update(1.0, Cadence(90.0)).ResistanceLevel, Is.EqualTo(0));
        }

        [Test]
        public void AModeChangeIsSentAtOnceWithinTheRateLimit()
        {
            TrainerController controller = TrainerRun.Controller();
            List<SentCommand> sent = TrainerRun.Run(controller, 0, TrainerRun.Ticks(1.5), t => TrainerRun.Road(3.0), tick =>
            {
                if (tick == TrainerRun.Ticks(0.1))
                {
                    controller.SelectErg(180);
                }

                if (tick == TrainerRun.Ticks(1.0))
                {
                    controller.SelectSimulation();
                }
            });

            Assert.Multiple(() =>
            {
                Assert.That(sent.Select(s => s.TimeS), Is.EqualTo(new[] { 0.0, 0.2, 1.0 }).Within(1e-9));
                Assert.That(sent.Select(s => s.Command.Kind), Is.EqualTo(new[] { TrainerCommandKind.Simulation, TrainerCommandKind.TargetPower, TrainerCommandKind.Simulation }));
                Assert.That(sent[2].Command.Simulation.GradePercent, Is.EqualTo(3.0));
            });
        }

        [Test]
        public void SettingAnErgTargetInSimModeSendsNothing()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.Update(0.0, TrainerRun.Road(1.0));
            controller.SetErgTarget(250);

            Assert.That(controller.Update(0.5, TrainerRun.Road(1.0)).IsNone, Is.True);
            Assert.That(controller.ErgTargetW, Is.EqualTo(250));
        }

        [Test]
        public void TheReleaseCommandMatchesTheMode()
        {
            TrainerController erg = TrainerRun.Controller();
            erg.SelectErg(250);
            TrainerController resistance = TrainerRun.Controller();
            resistance.SetResistanceRange(new FtmsSupportedRange(0, 20, 1));
            resistance.SelectResistance(12);

            Assert.Multiple(() =>
            {
                Assert.That(erg.ReleaseCommand(Cadence(90.0)), Is.EqualTo(TrainerCommand.ForTargetPower(0)));
                Assert.That(resistance.ReleaseCommand(Cadence(90.0)), Is.EqualTo(TrainerCommand.ForResistanceLevel(0)));
            });
        }

        [Test]
        public void ErgUpdatesDoNotAllocate()
        {
            TrainerController controller = TrainerRun.Controller();
            controller.SelectErg(220);
            TrainerInputs inputs = Cadence(30.0);
            for (int i = 0; i < 1000; i++)
            {
                inputs.CadenceRpm = (i / 300) % 2 == 0 ? 30.0 : 90.0;
                controller.Update(i * TrainerRun.Tick, inputs);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 1000; i < 11000; i++)
            {
                inputs.CadenceRpm = (i / 300) % 2 == 0 ? 30.0 : 90.0;
                if (i % 500 == 0)
                {
                    controller.AdjustErgTarget(1);
                }

                controller.Update(i * TrainerRun.Tick, inputs);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0));
        }

        private static TrainerInputs Cadence(double rpm)
        {
            TrainerInputs inputs = TrainerRun.Road(0.0);
            inputs.CadenceRpm = rpm;
            return inputs;
        }
    }
}
