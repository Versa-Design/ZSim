#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Physics;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;
using ZSim.Core.Session;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Several human riders in one ride (local split screen): the player and up to three guests.</summary>
    [TestFixture]
    public class RideGuestTests
    {
        /// <summary>The engine on a manual clock with one hand-fed 1 Hz telemetry stream per human (index 0: the player).</summary>
        private sealed class SharedRide
        {
            private readonly PlayerTelemetryBuffer[] buffers;

            public SharedRide(RideSetup setup, int guestCount, double[]? lanes = null)
            {
                Clock = new ManualClock();
                buffers = new PlayerTelemetryBuffer[guestCount + 1];
                for (int i = 0; i < buffers.Length; i++)
                {
                    buffers[i] = new PlayerTelemetryBuffer(1.0);
                }

                setup.Bike.TelemetryPeriodS = 1.0;
                setup.CountdownS = 0.0;
                setup.CadenceStartHoldS = 0.0;
                for (int i = 0; i < guestCount; i++)
                {
                    setup.Guests.Add(new RideGuestSetup
                    {
                        Id = "guest-" + (i + 1),
                        Name = "Guest " + (i + 1),
                        LaneM = lanes != null ? lanes[i + 1] : 0.7 * (i + 1),
                        Bike = new RideBikeSetup { TelemetryPeriodS = 1.0 },
                        Telemetry = buffers[i + 1],
                    });
                }

                if (lanes != null)
                {
                    setup.PlayerLaneM = lanes[0];
                }

                Engine = new RideEngine(setup, Clock, buffers[0], buffers[0]);
                Commands = new List<TrainerCommand>[buffers.Length];
                for (int i = 0; i < Commands.Length; i++)
                {
                    Commands[i] = new List<TrainerCommand>();
                }
            }

            public ManualClock Clock { get; }

            public RideEngine Engine { get; }

            /// <summary>The trainer commands each human's bike received, in order.</summary>
            public List<TrainerCommand>[] Commands { get; }

            public bool KeepCommands { get; set; } = true;

            /// <summary>One 20 ms step with the given power per human (cadence 90 rpm when pedalling).</summary>
            public RideStepResult Step(params double[] powerW)
            {
                Clock.Advance(RideEngine.StepMs);
                if (Clock.NowMs % 1000 == 0)
                {
                    for (int i = 0; i < buffers.Length; i++)
                    {
                        double power = i < powerW.Length ? powerW[i] : 0.0;
                        buffers[i].PushBike(Clock.NowMs, power, power > 0.0 ? 90.0 : 0.0, 9, 2.26);
                    }
                }

                RideStepResult result = Engine.Step(default);
                for (int i = 0; i < buffers.Length; i++)
                {
                    while (Engine.TryDequeueTrainerCommand(i, out TrainerCommand command))
                    {
                        if (KeepCommands)
                        {
                            Commands[i].Add(command);
                        }
                    }
                }

                return result;
            }

            public void Run(double seconds, params double[] powerW)
            {
                int steps = (int)Math.Round(seconds / RideEngine.StepS);
                for (int i = 0; i < steps && Engine.State != RideState.Finished; i++)
                {
                    Step(powerW);
                }
            }
        }

        private static RideSetup FreeRide(RouteTrack route)
        {
            return RideTestSupport.Setup(RideMode.FreeRide, route);
        }

        [Test]
        public void ASetupWithoutGuestsIsASingleRiderRide()
        {
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(5000.0)), 0);
            ride.Run(10.0, 200.0);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Guests, Is.Empty);
                Assert.That(ride.Engine.HumanCount, Is.EqualTo(1));
                Assert.That(ride.Engine.HumanRank(0), Is.EqualTo(1));
                Assert.That(ride.Engine.HumanGapToLeaderM(0), Is.EqualTo(0.0));
                Assert.That(ride.Engine.HumanState(0).RouteDistanceM, Is.EqualTo(ride.Engine.Player.RouteDistanceM));
            });
        }

        [Test]
        public void EveryHumanRidesItsOwnPowerThroughTheSamePhysics()
        {
            // The leader rides in clean air: 200 W on the flat is the reference anchor, 33.94 km/h.
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(20000.0)), 2);
            ride.Run(240.0, 100.0, 200.0, 150.0);
            RidePlayerState player = ride.Engine.Player;
            RidePlayerState strong = ride.Engine.Guests[0].State;
            RidePlayerState middle = ride.Engine.Guests[1].State;
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding));
                Assert.That(strong.SpeedKmh, Is.EqualTo(33.94).Within(0.15), "the 200 W guest at the reference speed");
                Assert.That(strong.PowerW, Is.EqualTo(200.0));
                Assert.That(middle.PowerW, Is.EqualTo(150.0));
                Assert.That(player.PowerW, Is.EqualTo(100.0));
                Assert.That(strong.RouteDistanceM, Is.GreaterThan(middle.RouteDistanceM));
                Assert.That(middle.RouteDistanceM, Is.GreaterThan(player.RouteDistanceM));
                Assert.That(strong.CadenceRpm, Is.EqualTo(90.0));
                Assert.That(strong.GearIndex, Is.EqualTo(9));
                Assert.That(strong.HeartRateBpm, Is.EqualTo(0), "no heart-rate straps in a split-screen ride");
            });
        }

        [Test]
        public void EveryRiderClimbsWithItsOwnWeight()
        {
            // Three riders at 250 W on 7 %: 60 kg, the reference 75 kg and 95 kg, well apart (no draft).
            var ride = new SplitRideHarness(
                FreeRide(HeadlessRide.ClimbRoute(7.0, 12000.0)),
                2,
                new[] { -1.6, 0.0, 1.6 },
                new[] { 60.0, 75.0, 95.0 });
            ride.Run(180.0, 250.0, 250.0, 250.0);
            RideEngine engine = ride.Engine;
            RidePhysicsConfig physics = RidePhysicsConfig.Default;
            double Expected(double riderKg)
            {
                var rider = new RiderSetup(riderKg, 1.80, 8.0);
                return RideForceModel.SteadyStateSpeed(physics, 250.0, rider.TotalMassKg, 7.0, 0.004, physics.RiderCda(rider), 0.0, engine.Player.AltitudeM);
            }

            Assert.Multiple(() =>
            {
                Assert.That(engine.Player.SpeedMps, Is.EqualTo(Expected(60.0)).Within(0.03));
                Assert.That(engine.Guests[0].State.SpeedMps, Is.EqualTo(Expected(75.0)).Within(0.03));
                Assert.That(engine.Guests[1].State.SpeedMps, Is.EqualTo(Expected(95.0)).Within(0.03));
                Assert.That(engine.HumanRank(0), Is.EqualTo(1), "the lightest rider leads up the climb");
                Assert.That(engine.HumanRank(2), Is.EqualTo(3));
                Assert.That(engine.Player.SpeedMps, Is.GreaterThan(engine.Guests[1].State.SpeedMps * 1.3));
            });
        }

        [Test]
        public void RanksAndGapsFollowTheDistanceRidden()
        {
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(20000.0)), 3);
            ride.Run(120.0, 150.0, 250.0, 100.0, 200.0);
            RideEngine engine = ride.Engine;
            Assert.Multiple(() =>
            {
                Assert.That(engine.HumanCount, Is.EqualTo(4));
                Assert.That(engine.HumanRank(1), Is.EqualTo(1), "250 W leads");
                Assert.That(engine.HumanRank(3), Is.EqualTo(2));
                Assert.That(engine.HumanRank(0), Is.EqualTo(3));
                Assert.That(engine.HumanRank(2), Is.EqualTo(4));
                Assert.That(engine.HumanGapToLeaderM(1), Is.EqualTo(0.0));
                Assert.That(engine.HumanGapToLeaderM(2), Is.EqualTo(engine.HumanState(1).RouteDistanceM - engine.HumanState(2).RouteDistanceM).Within(1e-9));
                Assert.That(engine.HumanGapToLeaderM(2), Is.GreaterThan(engine.HumanGapToLeaderM(0)));
            });
        }

        [Test]
        public void RidersWhoHaveNotMovedRankInSeatOrder()
        {
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(5000.0)), 3);
            Assert.That(Enumerable.Range(0, 4).Select(ride.Engine.HumanRank), Is.EqualTo(new[] { 1, 2, 3, 4 }));
        }

        [Test]
        public void TheRideGoesWhenAnyHumanPedals()
        {
            RideSetup setup = FreeRide(HeadlessRide.FlatRoute(5000.0));
            var ride = new SharedRide(setup, 1);
            ride.Run(3.0, 0.0, 0.0);
            Assert.That(ride.Engine.State, Is.EqualTo(RideState.WaitingForRider), "nobody pedals");
            ride.Run(3.0, 0.0, 180.0);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "the guest alone starts the ride");
                Assert.That(ride.Engine.Guests[0].State.SpeedMps, Is.GreaterThan(0.5));
                Assert.That(ride.Engine.Player.SpeedMps, Is.EqualTo(0.0), "the player has not pedalled yet");
            });
        }

        [Test]
        public void ASplitScreenRideNeverAutoPauses()
        {
            RideSetup setup = FreeRide(HeadlessRide.FlatRoute(5000.0));
            setup.AutoPause = true;
            setup.AutoPauseDelayS = 5.0;
            var ride = new SharedRide(setup, 1);
            ride.Run(10.0, 200.0, 200.0);
            ride.Run(20.0, 0.0, 0.0);
            Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "the player resting does not stop the guest's world");
        }

        [Test]
        public void ThePauseMenuStopsEverybody()
        {
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(5000.0)), 1);
            ride.Run(20.0, 200.0, 220.0);
            Assert.That(ride.Engine.Pause(), Is.True);
            double player = ride.Engine.Player.RouteDistanceM;
            double guest = ride.Engine.Guests[0].State.RouteDistanceM;
            ride.Run(10.0, 200.0, 220.0);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Paused));
                Assert.That(ride.Engine.Player.RouteDistanceM, Is.EqualTo(player));
                Assert.That(ride.Engine.Guests[0].State.RouteDistanceM, Is.EqualTo(guest));
            });
            Assert.That(ride.Engine.Resume(), Is.True);
            ride.Run(5.0, 200.0, 220.0);
            Assert.That(ride.Engine.Guests[0].State.RouteDistanceM, Is.GreaterThan(guest));
        }

        [Test]
        public void ARiderBehindMovesOntoTheWheelAndDrafts()
        {
            // The player rides away slowly; while the gap is 3 to 10 m the guest sits on the wheel and saves power.
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(20000.0)), 1, new[] { -0.7, 0.7 });
            RideEngine engine = ride.Engine;
            bool onTheWheel = false;
            double bestSaving = 0.0;
            for (int i = 0; i < 400 * 50; i++)
            {
                ride.Step(320.0, 190.0);
                double gap = engine.Player.RouteDistanceM - engine.Guests[0].State.RouteDistanceM;
                RidePlayerState guest = engine.Guests[0].State;
                if (gap > 4.0 && gap < 9.0 && Math.Abs(guest.LaneM - engine.Player.LaneM) < 0.05)
                {
                    onTheWheel = true;
                }

                bestSaving = Math.Max(bestSaving, guest.DraftSaving);
                if (gap > 40.0)
                {
                    break;
                }
            }

            RidePlayerState dropped = engine.Guests[0].State;
            Assert.Multiple(() =>
            {
                Assert.That(onTheWheel, Is.True, "the guest reached the player's line while 4 to 9 m behind");
                Assert.That(bestSaving, Is.GreaterThan(0.1), "and drafted");
                Assert.That(engine.Player.DraftSaving, Is.EqualTo(0.0), "the leader has clean air");
                Assert.That(engine.Player.RouteDistanceM - dropped.RouteDistanceM, Is.GreaterThan(12.0), "the stronger rider still gets away");
                Assert.That(dropped.LaneM, Is.EqualTo(0.7).Within(0.01), "once the wheel is gone the guest is back on its own line");
                Assert.That(dropped.DraftSaving, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void RidersSideBySideKeepTheirOwnLines()
        {
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(20000.0)), 3, new[] { -1.05, -0.35, 0.35, 1.05 });
            ride.Run(60.0, 200.0, 200.0, 200.0, 200.0);
            RideEngine engine = ride.Engine;
            Assert.Multiple(() =>
            {
                Assert.That(engine.Player.LaneM, Is.EqualTo(-1.05).Within(1e-9));
                Assert.That(engine.Guests[0].State.LaneM, Is.EqualTo(-0.35).Within(1e-9));
                Assert.That(engine.Guests[1].State.LaneM, Is.EqualTo(0.35).Within(1e-9));
                Assert.That(engine.Guests[2].State.LaneM, Is.EqualTo(1.05).Within(1e-9));
                Assert.That(engine.Guests[2].State.RouteDistanceM, Is.EqualTo(engine.Player.RouteDistanceM).Within(1e-6), "equal riders, equal power: level");
            });
        }

        [Test]
        public void EachBikeGetsTheGradeUnderItsOwnRider()
        {
            // 600 m flat, then 6 %: the strong guest is on the climb while the player is still on the flat.
            RouteTrack route = SyntheticPathGenerator.Generate(
                ElevationProfile.FromGradeSteps(50.0, new[] { (600.0, 0.0), (3000.0, 6.0) }),
                new SyntheticPathOptions { Id = "flat_then_climb", Name = "Flat then climb", Seed = 3 });
            RideSetup setup = FreeRide(route);
            setup.LookaheadS = 0.0;
            setup.DraftFeel = false;
            var ride = new SharedRide(setup, 1);
            ride.Run(40.0, 60.0, 400.0);
            for (int i = 0; i < 120 * 50 && ride.Engine.Guests[0].State.GradePercent < 5.9; i++)
            {
                ride.Step(60.0, 400.0);
            }

            ride.Commands[0].Clear();
            ride.Commands[1].Clear();
            ride.Run(3.0, 60.0, 400.0);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.Guests[0].State.GradePercent, Is.EqualTo(6.0).Within(0.1), "the guest climbs");
                Assert.That(ride.Engine.Player.GradePercent, Is.EqualTo(0.0).Within(0.1), "the player is on the flat");
                Assert.That(ride.Commands[1], Is.Not.Empty);
                Assert.That(ride.Commands[0], Is.Not.Empty);
                Assert.That(ride.Commands[1].All(command => command.Kind == TrainerCommandKind.Simulation), Is.True);
                Assert.That(ride.Commands[1].Last().Simulation.ToParameters().GradePercent, Is.EqualTo(6.0).Within(0.1));
                Assert.That(ride.Commands[0].Last().Simulation.ToParameters().GradePercent, Is.EqualTo(0.0).Within(0.1));
            });
        }

        [Test]
        public void OnAPointToPointRoadTheRideEndsWhenEveryHumanHasArrived()
        {
            var ride = new SharedRide(FreeRide(RideTestSupport.Straight("short", 600.0)), 1);
            RideEngine engine = ride.Engine;
            RideEvents seen = RideEvents.None;
            while (!engine.HumanFinished(1) && ride.Clock.NowMs < 600_000)
            {
                seen |= ride.Step(120.0, 300.0).Events;
            }

            double firstTime = engine.HumanFinishTimeS(1);
            Assert.Multiple(() =>
            {
                Assert.That(engine.Guests[0].HasFinished, Is.True);
                Assert.That(firstTime, Is.GreaterThan(30.0).And.LessThan(120.0));
                Assert.That(engine.State, Is.EqualTo(RideState.Riding), "the player is still on the road");
                Assert.That(engine.HumanFinished(0), Is.False);
                Assert.That((seen & RideEvents.RiderFinished) != 0, Is.True);
                Assert.That(engine.HumanRank(1), Is.EqualTo(1));
            });

            ride.Run(5.0, 120.0, 300.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.Guests[0].State.SpeedMps, Is.EqualTo(0.0), "the finisher waits at the end of the road");
                Assert.That(engine.Guests[0].State.RouteDistanceM, Is.EqualTo(engine.CurrentRoute.LastS).Within(1e-6));
            });

            ride.Run(600.0, 120.0, 300.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(engine.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(engine.HumanFinished(0), Is.True);
                Assert.That(engine.HumanFinishTimeS(0), Is.GreaterThan(firstTime));
                Assert.That(engine.ElapsedS, Is.EqualTo(engine.HumanFinishTimeS(0)).Within(1e-9), "the ride lasts until the last arrival");
                Assert.That(engine.HumanRank(1), Is.EqualTo(1), "finishers rank by time");
                Assert.That(engine.HumanRank(0), Is.EqualTo(2));
                Assert.That(ride.Commands[1].Last().Kind, Is.Not.EqualTo(TrainerCommandKind.None), "every bike got its release command");
            });
        }

        [Test]
        public void StopReleasesEveryBike()
        {
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(5000.0)), 2);
            ride.Run(10.0, 200.0, 200.0, 200.0);
            foreach (List<TrainerCommand> list in ride.Commands)
            {
                list.Clear();
            }

            Assert.That(ride.Engine.Stop(), Is.True);
            ride.Step(200.0, 200.0, 200.0);
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(ride.Commands[0], Has.Count.EqualTo(1));
                Assert.That(ride.Commands[1], Has.Count.EqualTo(1));
                Assert.That(ride.Commands[2], Has.Count.EqualTo(1));
            });
        }

        [Test]
        public void AGuestWhoseBikeGoesSilentCoastsWithTheNoDataFlag()
        {
            RideSetup setup = FreeRide(HeadlessRide.FlatRoute(5000.0));
            var telemetry = new PlayerTelemetryBuffer(1.0);
            var guestTelemetry = new PlayerTelemetryBuffer(1.0);
            setup.Bike.TelemetryPeriodS = 1.0;
            setup.CountdownS = 0.0;
            setup.CadenceStartHoldS = 0.0;
            setup.Guests.Add(new RideGuestSetup { Id = "g", Telemetry = guestTelemetry, Bike = new RideBikeSetup { TelemetryPeriodS = 1.0 } });
            var clock = new ManualClock();
            var engine = new RideEngine(setup, clock, telemetry);
            for (int i = 0; i < 60 * 50; i++)
            {
                clock.Advance(RideEngine.StepMs);
                if (clock.NowMs % 1000 == 0)
                {
                    telemetry.PushBike(clock.NowMs, 200.0, 90.0);
                    if (clock.NowMs <= 20_000)
                    {
                        guestTelemetry.PushBike(clock.NowMs, 200.0, 90.0);
                    }
                }

                engine.Step(default);
            }

            RidePlayerState guest = engine.Guests[0].State;
            Assert.Multiple(() =>
            {
                Assert.That(guest.NoPowerData, Is.True);
                Assert.That(guest.PowerW, Is.EqualTo(0.0));
                Assert.That(guest.SpeedMps, Is.LessThan(engine.Player.SpeedMps));
                Assert.That(engine.Player.NoPowerData, Is.False);
                Assert.That(engine.HumanRank(0), Is.EqualTo(1));
            });
        }

        [Test]
        public void GuestsArePublishedAsSnapshots()
        {
            var ride = new SharedRide(FreeRide(HeadlessRide.FlatRoute(5000.0)), 2);
            ride.Run(5.0, 200.0, 180.0, 160.0);
            IReadOnlyList<RiderSnapshot> snapshots = ride.Engine.Session.LastTickSnapshots;
            Assert.Multiple(() =>
            {
                Assert.That(snapshots.Select(s => s.RiderId), Is.EquivalentTo(new[] { "player", "guest-1", "guest-2" }));
                Assert.That(snapshots.Single(s => s.RiderId == "guest-1").PowerW, Is.EqualTo(180));
                Assert.That(snapshots.Single(s => s.RiderId == "guest-2").SpeedMps, Is.GreaterThan(1f));
            });
        }

        [Test]
        public void TrafficSpreadsOverTheHumans()
        {
            // The riders drift 2 km apart; each traffic rider stays within the window of the human it belongs to.
            RideSetup setup = FreeRide(HeadlessRide.FlatLoop(6000.0));
            setup.Npc.TrafficCount = 8;
            setup.Npc.TrafficWindowM = 300.0;
            var ride = new SharedRide(setup, 1);
            ride.KeepCommands = false;
            ride.Run(900.0, 120.0, 330.0);
            RideEngine engine = ride.Engine;
            double player = engine.Player.RouteDistanceM;
            double guest = engine.Guests[0].State.RouteDistanceM;
            int nearPlayer = engine.Npcs.Count(npc => Math.Abs(npc.RouteDistanceM - player) <= 320.0);
            int nearGuest = engine.Npcs.Count(npc => Math.Abs(npc.RouteDistanceM - guest) <= 320.0);
            Assert.Multiple(() =>
            {
                Assert.That(guest - player, Is.GreaterThan(1500.0));
                Assert.That(nearPlayer, Is.EqualTo(4));
                Assert.That(nearGuest, Is.EqualTo(4));
            });
        }

        [Test]
        public void TheSameInputsGiveTheSameRide()
        {
            double[] Ride()
            {
                RideSetup setup = FreeRide(RideTestSupport.FixtureLoop());
                setup.Npc.TrafficCount = 6;
                var ride = new SharedRide(setup, 3);
                ride.KeepCommands = false;
                for (int i = 0; i < 180 * 50; i++)
                {
                    double t = i * RideEngine.StepS;
                    ride.Step(180.0 + (40.0 * Math.Sin(t / 7.0)), 220.0, 150.0 + (t % 30.0), 260.0 - (t % 11.0));
                }

                return Enumerable.Range(0, 4).Select(i => ride.Engine.HumanState(i).RouteDistanceM)
                    .Concat(ride.Engine.Npcs.Select(npc => npc.RouteDistanceM)).ToArray();
            }

            Assert.That(Ride(), Is.EqualTo(Ride()));
        }

        [Test]
        public void ATickAllocatesNothingWithFourHumansAndTraffic()
        {
            RideSetup setup = FreeRide(HeadlessRide.FlatRoute(20000.0));
            setup.Npc.TrafficCount = 12;
            var ride = new SharedRide(setup, 3);
            ride.KeepCommands = false;
            double[] power = { 200.0, 210.0, 190.0, 205.0 };
            for (int i = 0; i < 20 * 50; i++)
            {
                ride.Step(power);
            }

            int rank = 0;
            double gap = 0.0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60 * 50; i++)
            {
                ride.Step(power);
                rank += ride.Engine.HumanRank(i % 4);
                gap += ride.Engine.HumanGapToLeaderM(i % 4) + ride.Engine.HumanState(i % 4).SpeedMps;
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Multiple(() =>
            {
                Assert.That(allocated, Is.EqualTo(0), "no per-step allocation");
                Assert.That(rank, Is.GreaterThan(0));
                Assert.That(gap, Is.GreaterThan(0.0));
            });
        }

        [Test]
        public void TheSetupIsValidated()
        {
            RouteTrack road = HeadlessRide.FlatRoute(2000.0);
            var telemetry = new PlayerTelemetryBuffer();
            RideSetup With(Action<RideSetup> edit)
            {
                RideSetup setup = FreeRide(road);
                edit(setup);
                return setup;
            }

            RideGuestSetup Guest(string id)
            {
                return new RideGuestSetup { Id = id, Telemetry = new PlayerTelemetryBuffer() };
            }

            Assert.Multiple(() =>
            {
                Assert.That(() => With(s => s.Guests.Add(Guest("a"))).Validate(), Throws.Nothing);
                Assert.That(
                    () => With(s =>
                    {
                        s.Guests.Add(Guest("a"));
                        s.Guests.Add(Guest("b"));
                        s.Guests.Add(Guest("c"));
                        s.Guests.Add(Guest("d"));
                    }).Validate(),
                    Throws.InvalidOperationException.With.Message.Contains("at most 3"));
                Assert.That(
                    () => With(s =>
                    {
                        s.Mode = RideMode.Race;
                        s.Guests.Add(Guest("a"));
                    }).Validate(),
                    Throws.InvalidOperationException.With.Message.Contains("Free ride"));
                Assert.That(
                    () => With(s =>
                    {
                        s.Guests.Add(Guest("a"));
                        s.Guests.Add(Guest("a"));
                    }).Validate(),
                    Throws.InvalidOperationException.With.Message.Contains("unique"));
                Assert.That(() => With(s => s.Guests.Add(Guest("player"))).Validate(), Throws.InvalidOperationException.With.Message.Contains("Id"));
                Assert.That(() => With(s => s.Guests.Add(new RideGuestSetup { Id = "a" })).Validate(), Throws.InvalidOperationException.With.Message.Contains("Telemetry"));
                Assert.That(() => With(s => s.Guests.Add(new RideGuestSetup { Id = "a", Telemetry = telemetry, LaneM = 9.0 })).Validate(), Throws.InvalidOperationException.With.Message.Contains("LaneM"));
                Assert.That(
                    () => With(s => s.Guests.Add(new RideGuestSetup { Id = "a", Telemetry = telemetry, Rider = new RiderSetup(0.0, 1.80, 8.0) })).Validate(),
                    Throws.InvalidOperationException.With.Message.Contains("Rider"));
            });
        }
    }
}
