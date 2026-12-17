#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Session;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>No NaN anywhere, no allocation per step, whatever the telemetry does.</summary>
    [TestFixture]
    public class RideRobustnessTests
    {
        /// <summary>The engine on a manual clock fed by a hand-written 5 Hz telemetry stream.</summary>
        private sealed class ManualRide
        {
            public ManualRide(RideSetup setup)
            {
                Clock = new ManualClock();
                Telemetry = new PlayerTelemetryBuffer();
                Engine = new RideEngine(setup, Clock, Telemetry, Telemetry);
            }

            public ManualClock Clock { get; }

            public PlayerTelemetryBuffer Telemetry { get; }

            public RideEngine Engine { get; }

            public int CommandCount { get; private set; }

            public void Step(double powerW, double cadenceRpm)
            {
                Clock.Advance(RideEngine.StepMs);
                if (Clock.NowMs % 200 == 0)
                {
                    Telemetry.PushBike(Clock.NowMs, powerW, cadenceRpm, 9, 2.26);
                }

                if (Clock.NowMs % 1000 == 0)
                {
                    Telemetry.PushHeartRate(Clock.NowMs, 140);
                }

                Engine.Step(default);
                while (Engine.TryDequeueTrainerCommand(out TrainerCommand _))
                {
                    CommandCount++;
                }
            }
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        [Test]
        public void NoNaNAnywhereInARaceFedWithBrokenTelemetry()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, RideTestSupport.FixtureLoop(), seed: 5);
            setup.Npc.RaceFieldSize = 20;
            var ride = new ManualRide(setup);
            double[] junk = { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -500.0, 1e9, 250.0 };
            int bad = 0;
            for (int i = 0; i < 240 * 50; i++)
            {
                double power = i % 997 < 30 ? junk[(i / 7) % junk.Length] : 240.0;
                double cadence = i % 1499 < 20 ? double.NaN : 90.0;
                ride.Step(power, cadence);
                RidePlayerState p = ride.Engine.Player;
                if (!Finite(p.PositionS) || !Finite(p.RouteDistanceM) || !Finite(p.DistanceM) || !Finite(p.SpeedMps) || !Finite(p.PowerW)
                    || !Finite(p.CadenceRpm) || !Finite(p.LaneM) || !Finite(p.DraftSaving) || !Finite(p.GradePercent) || !Finite(p.AltitudeM)
                    || !Finite(ride.Engine.ElapsedS) || !Finite(ride.Engine.MovingTimeS) || p.SpeedKmh > 100.0 + 1e-9)
                {
                    bad++;
                }

                for (int n = 0; n < ride.Engine.Npcs.Count; n++)
                {
                    RideNpc npc = ride.Engine.Npcs[n];
                    if (!Finite(npc.PositionS) || !Finite(npc.RouteDistanceM) || !Finite(npc.SpeedMps) || !Finite(npc.PowerW) || !Finite(npc.LaneM) || !Finite(npc.DraftSaving))
                    {
                        bad++;
                    }
                }

                for (int k = 0; k < ride.Engine.Session.LastTickSnapshots.Count; k++)
                {
                    RiderSnapshot s = ride.Engine.Session.LastTickSnapshots[k];
                    if (!Finite(s.DistanceM) || !Finite(s.LaneM) || !Finite(s.SpeedMps))
                    {
                        bad++;
                    }
                }
            }

            RideResult result = ride.Engine.BuildResult();
            Assert.Multiple(() =>
            {
                Assert.That(bad, Is.EqualTo(0));
                Assert.That(ride.Engine.Player.DistanceM, Is.GreaterThan(1000.0), "the ride went on");
                Assert.That(ride.CommandCount, Is.GreaterThan(100));
                Assert.That(Finite(result.Summary!.DistanceM) && Finite(result.Summary.AveragePowerW) && Finite(result.Summary.AverageSpeedMps), Is.True);
            });
        }

        [Test]
        public void ASilenceIsHeldThenFadesAndReadsNoDataOnlyAfterThreeSeconds()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new ManualRide(setup);
            for (int i = 0; i < 60 * 50; i++)
            {
                ride.Step(220.0, 90.0);
            }

            double speed = ride.Engine.Player.SpeedMps;
            Silence(ride, 1200);
            Assert.That(ride.Engine.Player.PowerW, Is.EqualTo(220.0), "held 1.2 s at 5 Hz, not 2.5 periods (500 ms)");

            Silence(ride, 500);
            Assert.That(ride.Engine.Player.PowerW, Is.EqualTo(110.0).Within(1e-6), "then falling over 1 s");
            Assert.That(ride.Engine.Player.NoPowerData, Is.False);

            Silence(ride, 600);
            Assert.That(ride.Engine.Player.PowerW, Is.EqualTo(0.0));
            Assert.That(ride.Engine.Player.NoPowerData, Is.False, "no 'no bike data' yet at 2.3 s");

            Silence(ride, 1000);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Player.NoPowerData, Is.True, "no data after 3 s");
                Assert.That(ride.Engine.Player.PowerW, Is.EqualTo(0.0));
                Assert.That(ride.Engine.Player.SpeedMps, Is.LessThan(speed));
                Assert.That((ride.Engine.Session.LastTickSnapshots[0].Flags & RiderSnapshotFlags.NoData) != 0, Is.True);
                Assert.That(ride.Engine.PlayerTelemetryGaps.NoDataEpisodes, Is.EqualTo(1), "one episode past the hold, from 1.2 s");
            });
        }

        [Test]
        public void AJittered5HzFeedWith900MsGapsNeverReadsNoData()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(20000.0));
            var clock = new ManualClock();
            var telemetry = new PlayerTelemetryBuffer(0.2);
            var engine = new RideEngine(setup, clock, telemetry, telemetry);
            long nextSampleMs = 0;
            int sample = 0;
            bool everNoData = false;
            double lowestPower = double.MaxValue;
            for (int i = 0; i < 60 * 50; i++)
            {
                clock.Advance(RideEngine.StepMs);
                if (clock.NowMs >= nextSampleMs)
                {
                    telemetry.PushBike(clock.NowMs, 200.0, 85.0);
                    sample++;
                    // 5 Hz with a 900 ms silence every fifth sample, as several bikes on one adapter can give.
                    nextSampleMs = clock.NowMs + (sample % 5 == 0 ? 900 : 200);
                }

                engine.Step(default);
                if (clock.NowMs > 2000)
                {
                    everNoData |= engine.Player.NoPowerData;
                    lowestPower = Math.Min(lowestPower, engine.Player.PowerW);
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(everNoData, Is.False);
                Assert.That(lowestPower, Is.EqualTo(200.0), "the power is held through each gap");
                Assert.That(engine.PlayerTelemetryGaps.NoDataEpisodes, Is.EqualTo(0));
                Assert.That(engine.PlayerTelemetryGaps.MaxGapMs, Is.EqualTo(900));
            });
        }

        [Test]
        public void ALinkDownReadsNoDataAtOnce()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new ManualRide(setup);
            for (int i = 0; i < 10 * 50; i++)
            {
                ride.Step(220.0, 90.0);
            }

            ride.Telemetry.LinkDown = true;
            Silence(ride, 20);

            Assert.That(ride.Engine.Player.NoPowerData, Is.True);
            Assert.That(ride.Engine.Player.PowerW, Is.EqualTo(0.0));
        }

        [Test]
        public void TheHoldFollowsTheBikesPeriod()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new ManualRide(setup);
            for (int i = 0; i < 10 * 50; i++)
            {
                ride.Clock.Advance(RideEngine.StepMs);
                if (ride.Clock.NowMs % 1000 == 0)
                {
                    // Race mode went off after a reconnect: 1 Hz, while the ride started with 0.2 s.
                    ride.Telemetry.PushBike(ride.Clock.NowMs, 220.0, 90.0, period: 1.0);
                }

                ride.Engine.Step(default);
            }

            Silence(ride, 2400);

            Assert.That(ride.Engine.Player.PowerW, Is.EqualTo(220.0), "held 2.5 periods of 1 s");
        }

        private static void Silence(ManualRide ride, int ms)
        {
            for (int t = 0; t < ms; t += RideEngine.StepMs)
            {
                ride.Clock.Advance(RideEngine.StepMs);
                ride.Engine.Step(default);
            }
        }

        [Test]
        public void ATickAllocatesNothingInA60SecondRaceWith20Npcs()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(10000.0), seed: 9);
            setup.Npc.RaceFieldSize = 20;
            var ride = new ManualRide(setup);
            for (int i = 0; i < 20 * 50; i++)
            {
                ride.Step(240.0, 90.0);
            }

            Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "warmed up past go");
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60 * 50; i++)
            {
                ride.Step(240.0, 90.0);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.Out.WriteLine("allocated over 3000 ticks with 20 NPCs: " + allocated + " bytes");
            Assert.Multiple(() =>
            {
                Assert.That(allocated, Is.EqualTo(0), "no per-step allocation");
                Assert.That(ride.Engine.Npcs, Has.Count.EqualTo(20));
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding));
                Assert.That(ride.Engine.RecordedSampleCount, Is.GreaterThanOrEqualTo(74));
            });
        }

        [Test]
        public void ATickAllocatesNothingInAFreeRideWithTrafficAWorkoutOrAGhost()
        {
            RideSetup traffic = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatLoop(2500.0), seed: 9);
            traffic.Npc.TrafficCount = 20;
            traffic.Npc.TrafficWindowM = 300.0;
            Assert.That(SteadyAllocation(traffic, 60.0), Is.EqualTo(0), "free ride with 20 traffic riders streaming round a loop");

            RideSetup workout = RideTestSupport.Setup(RideMode.Workout, HeadlessRide.FlatRoute(10000.0));
            workout.Workout = ZSim.Core.Workouts.WorkoutLibrary.Get("sweet-spot-2x20");
            Assert.That(SteadyAllocation(workout, 60.0), Is.EqualTo(0), "sweet spot workout");

            RideSetup ghost = RideTestSupport.Setup(RideMode.Ghost, HeadlessRide.FlatRoute(10000.0));
            ghost.Ghost = new GhostTrace("g", "G", new[] { 0.0, 3600.0 }, new[] { 0.0, 30000.0 });
            Assert.That(SteadyAllocation(ghost, 60.0), Is.EqualTo(0), "ghost ride");
        }

        [Test]
        public void OnlyTicksWithRideEventsAllocateOnARouteWithSegmentsAndAJunction()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, RideTestSupport.FixtureLoop(), seed: 9);
            setup.Npc.TrafficCount = 20;
            var ride = new ManualRide(setup);
            for (int i = 0; i < 20 * 50; i++)
            {
                ride.Step(250.0, 90.0);
            }

            const RideEvents Results = RideEvents.SegmentEntered | RideEvents.SegmentCompleted | RideEvents.LapCompleted | RideEvents.JunctionPassed;
            int quietTicksThatAllocated = 0;
            long eventBytes = 0;
            for (int i = 0; i < 300 * 50; i++)
            {
                ride.Clock.Advance(RideEngine.StepMs);
                if (ride.Clock.NowMs % 200 == 0)
                {
                    ride.Telemetry.PushBike(ride.Clock.NowMs, 250.0, 90.0, 9, 2.26);
                }

                long before = GC.GetAllocatedBytesForCurrentThread();
                RideStepResult step = ride.Engine.Step(default);
                while (ride.Engine.TryDequeueTrainerCommand(out TrainerCommand _))
                {
                }

                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated > 0)
                {
                    if ((step.Events & Results) == 0)
                    {
                        quietTicksThatAllocated++;
                    }
                    else
                    {
                        eventBytes += allocated;
                    }
                }
            }

            TestContext.Out.WriteLine("bytes allocated by the recorder's lap and segment lists at ride events: " + eventBytes);
            Assert.Multiple(() =>
            {
                Assert.That(quietTicksThatAllocated, Is.EqualTo(0));
                Assert.That(ride.Engine.SegmentResults, Has.Count.GreaterThanOrEqualTo(2), "segments were ridden");
                Assert.That(eventBytes, Is.LessThan(4096));
            });
        }

        private static long SteadyAllocation(RideSetup setup, double seconds)
        {
            var ride = new ManualRide(setup);
            for (int i = 0; i < 20 * 50; i++)
            {
                ride.Step(200.0, 90.0);
            }

            int steps = (int)(seconds * 50);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < steps; i++)
            {
                ride.Step(200.0, 90.0);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void ALateStepCatchesUpAtMostOneSecondAndSkipsTheRest()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var ride = new ManualRide(setup);
            ride.Clock.Advance(3010);
            RideStepResult step = ride.Engine.Step(default);

            Assert.Multiple(() =>
            {
                Assert.That(step.Ticks, Is.EqualTo(RideEngine.MaxTicksPerStep));
                Assert.That(ride.Engine.SkippedMs, Is.EqualTo(2000));
                Assert.That(ride.Engine.TimeMs, Is.EqualTo(3000));
            });
        }

        [Test]
        public void TheSetupIsValidated()
        {
            RouteTrack road = HeadlessRide.FlatRoute(1000.0);
            Assert.Multiple(() =>
            {
                Assert.That(() => new RideEngine(new RideSetup(), new ManualClock(), new PlayerTelemetryBuffer()), Throws.InvalidOperationException.With.Message.Contains("Route"));
                Assert.That(() => new RideEngine(new RideSetup { Route = road, Mode = RideMode.Workout }, new ManualClock(), new PlayerTelemetryBuffer()), Throws.InvalidOperationException.With.Message.Contains("Workout"));
                Assert.That(() => new RideEngine(new RideSetup { Route = road, Mode = RideMode.Ghost }, new ManualClock(), new PlayerTelemetryBuffer()), Throws.InvalidOperationException.With.Message.Contains("Ghost"));
                Assert.That(() => new RideEngine(new RideSetup { Route = road, Laps = 0 }, new ManualClock(), new PlayerTelemetryBuffer()), Throws.InvalidOperationException.With.Message.Contains("Laps"));
                Assert.That(() => new RideEngine(new RideSetup { Route = road, StartDistanceM = 5000.0 }, new ManualClock(), new PlayerTelemetryBuffer()), Throws.InvalidOperationException.With.Message.Contains("StartDistanceM"));
                Assert.That(() => new RideEngine(new RideSetup { Route = road, DifficultyPercent = 150.0 }, new ManualClock(), new PlayerTelemetryBuffer()), Throws.InvalidOperationException.With.Message.Contains("DifficultyPercent"));
                Assert.That(() => new RideEngine(new RideSetup { Route = road, Npc = new RideNpcOptions { RaceFieldSize = 5 } }, new ManualClock(), new PlayerTelemetryBuffer()), Throws.InvalidOperationException.With.Message.Contains("RaceFieldSize"));
                Assert.That(() => new RideEngine(new RideSetup { Route = road }, null!, new PlayerTelemetryBuffer()), Throws.ArgumentNullException);
            });
        }
    }
}
