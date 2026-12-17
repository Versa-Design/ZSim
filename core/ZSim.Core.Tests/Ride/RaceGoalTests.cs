#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Physics;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Session;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>
    /// A split-screen ride on a manual clock with one hand-fed 1 Hz telemetry stream per human (index 0: the player),
    /// for the race-goal and boost tests.
    /// </summary>
    internal sealed class SplitRideHarness
    {
        private readonly PlayerTelemetryBuffer[] buffers;

        public SplitRideHarness(RideSetup setup, int guestCount, double[]? lanes = null, double[]? riderKg = null)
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
            setup.Npc.TrafficCount = 0;
            if (lanes != null)
            {
                setup.PlayerLaneM = lanes[0];
            }

            if (riderKg != null)
            {
                setup.Rider = new RiderSetup(riderKg[0], 1.80, 8.0);
            }

            for (int i = 0; i < guestCount; i++)
            {
                setup.Guests.Add(new RideGuestSetup
                {
                    Id = "guest-" + (i + 1),
                    Name = "Guest " + (i + 1),
                    LaneM = lanes != null ? lanes[i + 1] : 0.7 * (i + 1),
                    Rider = riderKg != null ? new RiderSetup(riderKg[i + 1], 1.80, 8.0) : RiderSetup.Reference,
                    Bike = new RideBikeSetup { TelemetryPeriodS = 1.0 },
                    Telemetry = buffers[i + 1],
                });
            }

            Engine = new RideEngine(setup, Clock, buffers[0], buffers[0]);
            LastSimulation = new SimulationCommand[buffers.Length];
        }

        /// <summary>The last simulation command each human's bike was sent.</summary>
        public SimulationCommand[] LastSimulation { get; }

        public ManualClock Clock { get; }

        public RideEngine Engine { get; }

        /// <summary>Every event raised since the last <see cref="TakeEvents"/>.</summary>
        public RideEvents Events { get; private set; }

        public RideEvents TakeEvents()
        {
            RideEvents seen = Events;
            Events = RideEvents.None;
            return seen;
        }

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
            Events |= result.Events;
            for (int i = 0; i < buffers.Length; i++)
            {
                while (Engine.TryDequeueTrainerCommand(i, out TrainerCommand command))
                {
                    if (command.Kind == TrainerCommandKind.Simulation)
                    {
                        LastSimulation[i] = command.Simulation;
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

        /// <summary>Steps until <paramref name="condition"/> holds; false when it did not within <paramref name="maxSeconds"/>.</summary>
        public bool RunUntil(Func<bool> condition, double maxSeconds, params double[] powerW)
        {
            int steps = (int)Math.Round(maxSeconds / RideEngine.StepS);
            for (int i = 0; i < steps; i++)
            {
                if (condition())
                {
                    return true;
                }

                Step(powerW);
            }

            return condition();
        }
    }

    /// <summary>Races over a chosen distance or time, and the cut-off after the first finisher.</summary>
    [TestFixture]
    public class RaceGoalTests
    {
        private static readonly double[] Apart = { -1.5, 1.5 };

        private static RideSetup FreeRide(RouteTrack route, RaceGoal goal)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, route);
            setup.RaceGoal = goal;
            return setup;
        }

        [Test]
        public void ADistanceRaceOnALoopEndsAtTheDistanceHoweverManyLapsThatIs()
        {
            var ride = new SplitRideHarness(FreeRide(HeadlessRide.FlatLoop(1000.0), RaceGoal.Distance(2500.0)), 1, Apart);
            RideEngine engine = ride.Engine;
            Assert.That(engine.HumanDistanceToFinishM(0), Is.EqualTo(2500.0).Within(1e-6), "the line is known from the start");
            Assert.That(engine.TryGetFinishLine(0, out _, out double lineS), Is.True);
            Assert.That(lineS, Is.EqualTo(500.0).Within(1.0), "half way round the third lap");

            ride.Run(900.0, 250.0, 180.0);

            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(engine.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd), "everybody arrived before the cut-off");
                Assert.That(engine.HumanFinished(0) && engine.HumanFinished(1), Is.True);
                Assert.That(engine.HumanFinishTimeS(0), Is.LessThan(engine.HumanFinishTimeS(1)));
                Assert.That(engine.HumanFinishTimeS(0), Is.EqualTo(2500.0 / (36.9 / 3.6)).Within(12.0), "250 W on the flat, from a standing start");
                Assert.That(engine.HumanRank(0), Is.EqualTo(1));
                Assert.That(engine.HumanRank(1), Is.EqualTo(2));
                Assert.That(engine.RaceLineDistanceM, Is.EqualTo(2500.0));
            });
        }

        [Test]
        public void ADistanceBeyondAPointToPointRoadEndsAtItsEnd()
        {
            RouteTrack road = RideTestSupport.Straight("short", 800.0);
            var ride = new SplitRideHarness(FreeRide(road, RaceGoal.Distance(5000.0)), 1, Apart);
            Assert.That(ride.Engine.HumanDistanceToFinishM(1), Is.EqualTo(800.0).Within(1e-6));
            ride.Run(600.0, 220.0, 200.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(ride.Engine.HumanFinished(0) && ride.Engine.HumanFinished(1), Is.True);
            });
        }

        [Test]
        public void ADistanceRaceOfASingleRiderEndsAtTheLine()
        {
            var ride = new SplitRideHarness(FreeRide(HeadlessRide.FlatLoop(1000.0), RaceGoal.Distance(1500.0)), 0);
            ride.Run(600.0, 200.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(ride.Engine.FinishReason, Is.EqualTo(RideFinishReason.RouteEnd));
                Assert.That(ride.Engine.Player.DistanceM, Is.EqualTo(1500.0).Within(1.0));
            });
        }

        [Test]
        public void WhenTheTimeIsUpTheLineStandsFiveHundredMetresAheadOfTheLeader()
        {
            var ride = new SplitRideHarness(FreeRide(HeadlessRide.FlatLoop(1000.0), RaceGoal.Time(60.0)), 1, Apart);
            RideEngine engine = ride.Engine;
            ride.Run(30.0, 250.0, 150.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.RaceTimeLeftS, Is.EqualTo(60.0 - engine.ElapsedS).Within(1e-9), "the ride went with the first pedal stroke");
                Assert.That(engine.RaceTimeLeftS, Is.InRange(29.0, 32.0));
                Assert.That(double.IsNaN(engine.HumanDistanceToFinishM(0)), Is.True, "no line yet");
                Assert.That(double.IsNaN(engine.RaceLineDistanceM), Is.True);
                Assert.That(engine.TryGetFinishLine(0, out _, out _), Is.False);
                Assert.That(engine.RaceTimeUp, Is.False);
            });

            ride.TakeEvents();
            Assert.That(ride.RunUntil(() => engine.RaceTimeUp, 35.0, 250.0, 150.0), Is.True);
            double leader = engine.HumanRaceDistanceM(0);
            double chaser = engine.HumanRaceDistanceM(1);
            Assert.Multiple(() =>
            {
                Assert.That(ride.TakeEvents() & RideEvents.RaceTimeUp, Is.EqualTo(RideEvents.RaceTimeUp));
                Assert.That(engine.ElapsedS, Is.EqualTo(60.0).Within(0.03));
                Assert.That(engine.RaceTimeLeftS, Is.EqualTo(0.0));
                Assert.That(engine.RaceLineDistanceM, Is.EqualTo(leader + 500.0).Within(0.5));
                Assert.That(engine.HumanDistanceToFinishM(0), Is.EqualTo(500.0).Within(0.5));
                Assert.That(engine.HumanDistanceToFinishM(1), Is.EqualTo(500.0 + (leader - chaser)).Within(0.5), "one line for everybody");
            });

            ride.Run(600.0, 250.0, 150.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(engine.HumanFinished(0) && engine.HumanFinished(1), Is.True);
                Assert.That(engine.HumanFinishTimeS(0), Is.EqualTo(60.0 + (500.0 / (36.9 / 3.6))).Within(3.0));
                Assert.That(engine.RaceTimeUp, Is.True);
            });
        }

        [Test]
        public void TheRideIsCutOffAfterTheFirstFinisher()
        {
            RideSetup setup = FreeRide(HeadlessRide.FlatLoop(1000.0), RaceGoal.Distance(1200.0));
            setup.RaceCutOffS = 20.0;
            var ride = new SplitRideHarness(setup, 2, new[] { -1.5, 0.0, 1.5 });
            RideEngine engine = ride.Engine;
            Assert.That(double.IsNaN(engine.RaceCutOffLeftS), Is.True, "no countdown before anybody finishes");
            Assert.That(ride.RunUntil(() => engine.HumanFinished(0), 300.0, 260.0, 90.0, 60.0), Is.True);
            double first = engine.HumanFinishTimeS(0);
            ride.Run(5.0, 260.0, 90.0, 60.0);
            Assert.That(engine.RaceCutOffLeftS, Is.EqualTo(first + 20.0 - engine.ElapsedS).Within(1e-6));
            ride.Run(60.0, 260.0, 90.0, 60.0);

            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(engine.FinishReason, Is.EqualTo(RideFinishReason.CutOff));
                Assert.That(engine.ElapsedS, Is.EqualTo(first + 20.0).Within(0.03));
                Assert.That(engine.HumanFinished(1), Is.False);
                Assert.That(engine.HumanFinished(2), Is.False);
                Assert.That(engine.HumanRank(0), Is.EqualTo(1));
                Assert.That(engine.HumanRank(1), Is.EqualTo(2), "still on the road: placed by distance");
                Assert.That(engine.HumanRank(2), Is.EqualTo(3));
            });
        }

        [Test]
        public void WithoutAGoalNothingChanges()
        {
            var ride = new SplitRideHarness(RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatLoop(1000.0)), 1, Apart);
            ride.Run(200.0, 250.0, 150.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "a free ride on a loop never ends");
                Assert.That(ride.Engine.RaceGoal.Kind, Is.EqualTo(RaceGoalKind.None));
                Assert.That(double.IsNaN(ride.Engine.RaceTimeLeftS), Is.True);
                Assert.That(double.IsNaN(ride.Engine.RaceCutOffLeftS), Is.True);
                Assert.That(double.IsNaN(ride.Engine.HumanDistanceToFinishM(0)), Is.True);
            });
        }

        [Test]
        public void ARiderWhoTakesAJunctionKeepsItsRace()
        {
            var junction = new RouteJunction(300.0, new[] { new RouteBranch("side_road", 0) }, "side_road");
            RouteTrack main = RideTestSupport.Straight("main_road", 4000.0, junctions: new[] { junction });
            RouteTrack side = RideTestSupport.Straight("side_road", 4000.0);
            RideSetup setup = FreeRide(main, RaceGoal.Distance(1000.0));
            setup.Routes = new RouteCatalog(new[] { main, side });
            var ride = new SplitRideHarness(setup, 1, Apart);
            RideEngine engine = ride.Engine;
            Assert.That(ride.RunUntil(() => engine.CurrentRoute.Id == "side_road", 120.0, 220.0, 220.0), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(engine.HumanRaceDistanceM(0), Is.EqualTo(300.0).Within(1.0), "the distance ridden carries over");
                Assert.That(engine.HumanDistanceToFinishM(0), Is.EqualTo(700.0).Within(1.0));
            });

            ride.Run(300.0, 220.0, 220.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(engine.Player.DistanceM, Is.GreaterThanOrEqualTo(1000.0));
                Assert.That(engine.HumanFinishTimeS(0), Is.EqualTo(engine.HumanFinishTimeS(1)).Within(0.05), "equal riders, equal race");
            });
        }

        [Test]
        public void TheGoalIsValidated()
        {
            RouteTrack road = HeadlessRide.FlatRoute(2000.0);
            Assert.Multiple(() =>
            {
                Assert.That(() => RaceGoal.Distance(0.0), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(() => RaceGoal.Time(double.NaN), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(RaceGoal.None.Kind, Is.EqualTo(RaceGoalKind.None));
                Assert.That(RaceGoal.Distance(15000.0).ToString(), Is.EqualTo("15.0 km"));
                Assert.That(RaceGoal.Time(2700.0).ToString(), Is.EqualTo("45 min"));
                Assert.That(() => FreeRide(road, RaceGoal.Distance(1000.0)).Validate(), Throws.Nothing);
                Assert.That(
                    () =>
                    {
                        RideSetup setup = RideTestSupport.Setup(RideMode.TimeTrial, road);
                        setup.RaceGoal = RaceGoal.Time(60.0);
                        setup.Validate();
                    },
                    Throws.InvalidOperationException);
                Assert.That(
                    () =>
                    {
                        RideSetup setup = FreeRide(road, RaceGoal.Time(60.0));
                        setup.RaceCutOffS = 0.0;
                        setup.Validate();
                    },
                    Throws.InvalidOperationException);
            });
        }
    }
}
