#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Physics;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The boosts of the local split screen: gates, who gets what, and what each one does.</summary>
    [TestFixture]
    public class RideBoostTests
    {
        private static readonly double[] Apart = { -1.5, 1.5 };

        private static RideSetup Boosted(RouteTrack route, Action<BoostConfig>? edit = null, ulong seed = 42)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, route, seed: seed);
            var config = new BoostConfig();
            edit?.Invoke(config);
            setup.Boosts = config;
            return setup;
        }

        private static void Certain(BoostConfig config)
        {
            config.PickupChance = new[] { 1.0, 1.0, 1.0, 1.0 };
        }

        private static double[] Only(BoostKind kind)
        {
            var weights = new double[BoostConfig.KindCount];
            weights[(int)kind - 1] = 1.0;
            return weights;
        }

        private static RouteTrack Descent()
        {
            return SyntheticPathGenerator.Generate(
                ElevationProfile.FromGradeSteps(900.0, new[] { (400.0, 0.0), (8000.0, -5.0) }),
                new SyntheticPathOptions { Id = "flat_then_descent", Name = "Flat then descent", Seed = 5 });
        }

        [Test]
        public void TheGatesAreSeededAndIrregularlySpaced()
        {
            RouteTrack road = HeadlessRide.FlatRoute(20000.0);
            IReadOnlyList<double> gates = new SplitRideHarness(Boosted(road), 1).Engine.BoostGates;
            IReadOnlyList<double> again = new SplitRideHarness(Boosted(road), 1).Engine.BoostGates;
            IReadOnlyList<double> other = new SplitRideHarness(Boosted(road, seed: 43), 1).Engine.BoostGates;
            double[] spacing = Enumerable.Range(1, gates.Count - 1).Select(i => gates[i] - gates[i - 1]).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(gates.Count, Is.InRange(15, 26), "about one a kilometre over 20 km");
                Assert.That(gates[0], Is.InRange(600.0, 900.0));
                Assert.That(spacing.Min(), Is.GreaterThanOrEqualTo(750.0));
                Assert.That(spacing.Max(), Is.LessThanOrEqualTo(1250.0));
                Assert.That(spacing.Max() - spacing.Min(), Is.GreaterThan(100.0), "not evenly spaced");
                Assert.That(gates[gates.Count - 1], Is.LessThan(road.LastS - 300.0));
                Assert.That(again, Is.EqualTo(gates), "the same seed, the same gates");
                Assert.That(other, Is.Not.EqualTo(gates));
            });
        }

        [Test]
        public void ALoopHasItsGatesOnceRoundAndTheyCountEveryLap()
        {
            RouteTrack loop = HeadlessRide.FlatLoop(3000.0);
            var ride = new SplitRideHarness(Boosted(loop, config => { Certain(config); }), 0);
            RideEngine engine = ride.Engine;
            IReadOnlyList<double> gates = engine.BoostGates;
            Assert.That(gates.Count, Is.InRange(2, 3));
            Assert.That(gates, Is.Ordered);

            int used = 0;
            for (int i = 0; i < 700 * 50; i++)
            {
                ride.Step(250.0);
                if (engine.HumanBoost(0).Held != BoostKind.None && engine.GrantBoost(0, BoostKind.None))
                {
                    used++;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(engine.Player.DistanceM, Is.GreaterThan(2.0 * 3000.0));
                Assert.That(used, Is.GreaterThanOrEqualTo(2 * gates.Count), "every gate gave again on the second lap");
            });
        }

        [Test]
        public void TheOrderThroughAGateDecidesTheOdds()
        {
            RideSetup setup = Boosted(HeadlessRide.FlatRoute(20000.0), config => config.PickupChance = new[] { 1.0, 0.0 });
            var ride = new SplitRideHarness(setup, 2, new[] { -1.5, 0.0, 1.5 });
            RideEngine engine = ride.Engine;
            double gate = engine.BoostGates[0];
            Assert.That(ride.RunUntil(() => engine.HumanState(2).PositionS > gate + 5.0, 400.0, 150.0, 280.0, 120.0), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Events & RideEvents.BoostPickedUp, Is.EqualTo(RideEvents.BoostPickedUp));
                Assert.That(engine.HumanBoost(1).Held, Is.Not.EqualTo(BoostKind.None), "first through: a certain boost");
                Assert.That(engine.HumanBoost(1).Pickups, Is.EqualTo(1));
                Assert.That(engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.None), "second through: the 0 % of this test");
                Assert.That(engine.HumanBoost(2).Held, Is.EqualTo(BoostKind.None), "third: the last value of the table");
            });
        }

        [Test]
        public void ARiderHoldingABoostGetsNothingAtTheNextGate()
        {
            var ride = new SplitRideHarness(Boosted(HeadlessRide.FlatRoute(20000.0), Certain), 0);
            RideEngine engine = ride.Engine;
            Assert.That(ride.RunUntil(() => engine.Player.PositionS > engine.BoostGates[2] + 5.0, 900.0, 250.0), Is.True);
            BoostKind held = engine.HumanBoost(0).Held;
            Assert.Multiple(() =>
            {
                Assert.That(held, Is.Not.EqualTo(BoostKind.None));
                Assert.That(engine.HumanBoost(0).Pickups, Is.EqualTo(1), "three gates passed, one boost: the slot was full");
            });

            Assert.That(engine.ActivateBoost(0), Is.EqualTo(held == BoostKind.Ballast ? BoostUse.Refused : BoostUse.Used));
        }

        [Test]
        public void TheDrawSlidesWithTheGapToTheLeader()
        {
            RideSetup setup = Boosted(HeadlessRide.FlatRoute(20000.0), config =>
            {
                Certain(config);
                config.WeightsAtFront = Only(BoostKind.Drs);
                config.WeightsBehind = Only(BoostKind.Turbo);
            });
            var ride = new SplitRideHarness(setup, 1, Apart);
            RideEngine engine = ride.Engine;
            double gate = engine.BoostGates[0];
            Assert.That(ride.RunUntil(() => engine.HumanState(1).PositionS > gate + 5.0, 600.0, 320.0, 110.0), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(engine.HumanGapToLeaderM(1), Is.GreaterThan(300.0), "the second rider is far behind by then");
                Assert.That(engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.Drs), "the leader draws from the front weights");
                Assert.That(engine.HumanBoost(1).Held, Is.EqualTo(BoostKind.Turbo), "300 m or more behind: the catch-up weights");
            });
        }

        [Test]
        public void TheBallastIsOnlyDrawnWithADescentAhead()
        {
            Action<BoostConfig> ballastOrDrs = config =>
            {
                Certain(config);
                config.WeightsAtFront = new[] { 0.0, 0.0, 0.001, 1000.0, 0.0 };
                config.WeightsBehind = config.WeightsAtFront;
            };
            var flat = new SplitRideHarness(Boosted(HeadlessRide.FlatRoute(20000.0), ballastOrDrs), 0);
            var down = new SplitRideHarness(Boosted(Descent(), ballastOrDrs), 0);
            Assert.That(flat.RunUntil(() => flat.Engine.HumanBoost(0).Pickups > 0, 300.0, 250.0), Is.True);
            Assert.That(down.RunUntil(() => down.Engine.HumanBoost(0).Pickups > 0, 300.0, 250.0), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(flat.Engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.Drs), "no descent within 3 km: the Ballast is out of the draw");
                Assert.That(down.Engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.Ballast));
            });
        }

        [Test]
        public void NoGateGivesABoostJustBeforeTheFinishLine()
        {
            RouteTrack road = HeadlessRide.FlatRoute(20000.0);
            double first = new SplitRideHarness(Boosted(road, Certain), 0).Engine.BoostGates[0];
            RideSetup setup = Boosted(road, Certain);
            setup.RaceGoal = RaceGoal.Distance(first + 200.0);
            var ride = new SplitRideHarness(setup, 0);
            ride.Run(600.0, 250.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(ride.Engine.HumanBoost(0).Pickups, Is.EqualTo(0), "the gate stood 200 m before the line");
            });
        }

        [Test]
        public void TheLightweightMakesARiderClimbFasterForAMinute()
        {
            var ride = new SplitRideHarness(Boosted(HeadlessRide.ClimbRoute(7.0, 12000.0)), 1, Apart);
            RideEngine engine = ride.Engine;
            ride.Run(90.0, 250.0, 250.0);
            Assert.That(engine.HumanState(1).SpeedMps, Is.EqualTo(engine.Player.SpeedMps).Within(1e-9), "equal riders until the boost");
            Assert.That(engine.GrantBoost(1, BoostKind.Lightweight), Is.True);
            ride.TakeEvents();
            Assert.That(engine.ActivateBoost(1), Is.EqualTo(BoostUse.Used));
            ride.Run(1.0, 250.0, 250.0);
            Assert.That(ride.TakeEvents() & RideEvents.BoostStarted, Is.EqualTo(RideEvents.BoostStarted));
            Assert.That(engine.HumanBoost(1).LightweightLeftS, Is.EqualTo(59.0).Within(0.03));
            ride.Run(58.5, 250.0, 250.0);
            double boosted = engine.HumanState(1).SpeedMps;
            double plain = engine.Player.SpeedMps;
            Assert.That(engine.HumanBoost(1).AnyActive, Is.True);
            ride.Run(1.0, 250.0, 250.0);
            bool ended = (ride.TakeEvents() & RideEvents.BoostEnded) != 0;
            ride.Run(60.0, 250.0, 250.0);

            Assert.Multiple(() =>
            {
                Assert.That(boosted, Is.GreaterThan(plain * 1.20), "30 % of the rider's mass less on a 7 % climb");
                Assert.That(ended, Is.True);
                Assert.That(engine.HumanBoost(1).AnyActive, Is.False);
                Assert.That(engine.HumanBoost(1).Held, Is.EqualTo(BoostKind.None));
                Assert.That(engine.HumanState(1).SpeedMps, Is.EqualTo(engine.Player.SpeedMps).Within(0.01), "back to the plain model");
                Assert.That(engine.HumanRaceDistanceM(1), Is.GreaterThan(engine.HumanRaceDistanceM(0) + 5.0), "and it kept what it gained");
            });
        }

        [Test]
        public void DrsCutsTheDragAndTheBikeIsToldTheNewCw()
        {
            RideSetup setup = Boosted(HeadlessRide.FlatRoute(20000.0));
            setup.DraftFeel = false;
            var ride = new SplitRideHarness(setup, 1, Apart);
            RideEngine engine = ride.Engine;
            ride.Run(120.0, 250.0, 250.0);
            double before = ride.LastSimulation[1].CwKgPerM;
            engine.GrantBoost(1, BoostKind.Drs);
            Assert.That(engine.ActivateBoost(1), Is.EqualTo(BoostUse.Used));
            ride.Run(29.0, 250.0, 250.0);
            double during = ride.LastSimulation[1].CwKgPerM;
            double gain = engine.HumanState(1).SpeedMps - engine.Player.SpeedMps;
            ride.Run(5.0, 250.0, 250.0);

            Assert.Multiple(() =>
            {
                Assert.That(gain, Is.GreaterThan(1.0), "40 % less CdA at 37 km/h");
                Assert.That(during, Is.EqualTo(0.60 * before).Within(0.011), "the Cw byte follows");
                Assert.That(ride.LastSimulation[1].CwKgPerM, Is.EqualTo(before).Within(1e-9), "and comes back");
                Assert.That(ride.LastSimulation[0].CwKgPerM, Is.EqualTo(before).Within(1e-9), "the other bike never changed");
            });
        }

        [Test]
        public void TheTurboAddTwelveKmhWithoutChangingThePhysicsOrThePower()
        {
            const double bonus = 12.0 / 3.6;
            var ride = new SplitRideHarness(Boosted(HeadlessRide.FlatRoute(20000.0)), 1, Apart);
            RideEngine engine = ride.Engine;
            ride.Run(120.0, 200.0, 200.0);
            double startGap = engine.HumanRaceDistanceM(0) - engine.HumanRaceDistanceM(1);
            engine.GrantBoost(0, BoostKind.Turbo);
            Assert.That(engine.ActivateBoost(0), Is.EqualTo(BoostUse.Used));
            ride.Run(0.26, 200.0, 200.0);
            double rampIn = engine.Player.SpeedMps - engine.HumanState(1).SpeedMps;
            ride.Run(5.74, 200.0, 200.0);
            double hold = engine.Player.SpeedMps - engine.HumanState(1).SpeedMps;
            double shown = engine.Player.PowerW;
            ride.Run(5.26, 200.0, 200.0);
            double rampOut = engine.Player.SpeedMps - engine.HumanState(1).SpeedMps;
            ride.Run(0.84, 200.0, 200.0);
            double after = engine.Player.SpeedMps - engine.HumanState(1).SpeedMps;
            double gained = engine.HumanRaceDistanceM(0) - engine.HumanRaceDistanceM(1) - startGap;

            Assert.Multiple(() =>
            {
                Assert.That(rampIn, Is.EqualTo(0.5 * bonus).Within(0.1), "half way up the 0.5 s ramp");
                Assert.That(hold, Is.EqualTo(bonus).Within(1e-9), "+12 km/h on the hold, the physics untouched");
                Assert.That(shown, Is.EqualTo(200.0), "the HUD and the recording keep the rider's watts");
                Assert.That(rampOut, Is.EqualTo(0.5 * bonus).Within(0.1), "half way down the 1.5 s ramp");
                Assert.That(engine.HumanBoost(0).TurboLeftS, Is.EqualTo(0.0), "twelve seconds, no more");
                Assert.That(after, Is.EqualTo(0.0).Within(1e-9), "back at its own speed, nothing stored");
                Assert.That(gained, Is.EqualTo(bonus * 11.0).Within(0.5), "about 37 m: 12 s less half of each ramp");
            });
        }

        [Test]
        public void SlipstreamOnlyHelpsOnAWheel()
        {
            var ride = new SplitRideHarness(Boosted(HeadlessRide.FlatRoute(20000.0)), 1, new[] { -0.7, 0.7 });
            RideEngine engine = ride.Engine;
            engine.GrantBoost(0, BoostKind.None);
            double plainBest = 0.0;
            double slipstreamBest = 0.0;
            double leaderSaving = 0.0;
            double ratioLow = double.MaxValue;
            double ratioHigh = 0.0;
            var draft = new DraftModel(RidePhysicsConfig.Default);
            bool granted = false;
            for (int i = 0; i < 400 * 50; i++)
            {
                ride.Step(300.0, 215.0);
                double gap = engine.Player.RouteDistanceM - engine.HumanState(1).RouteDistanceM;
                if (gap > 40.0)
                {
                    break;
                }

                double saving = engine.HumanState(1).DraftSaving;
                if (!granted)
                {
                    plainBest = Math.Max(plainBest, saving);
                    if (saving > 0.15)
                    {
                        engine.GrantBoost(0, BoostKind.Slipstream);
                        engine.GrantBoost(1, BoostKind.Slipstream);
                        engine.ActivateBoost(0);
                        engine.ActivateBoost(1);
                        granted = true;
                    }
                }
                else if (engine.HumanBoost(1).SlipstreamLeftS > 0.0)
                {
                    slipstreamBest = Math.Max(slipstreamBest, saving);
                    leaderSaving = Math.Max(leaderSaving, engine.Player.DraftSaving);
                    double plain = draft.WheelSaving(gap, engine.HumanState(1).LaneM - engine.Player.LaneM);
                    if (plain > 0.1)
                    {
                        ratioLow = Math.Min(ratioLow, saving / plain);
                        ratioHigh = Math.Max(ratioHigh, saving / plain);
                    }
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(granted, Is.True, "the guest got onto the wheel");
                Assert.That(plainBest, Is.LessThanOrEqualTo(0.33 + 1e-9), "one wheel gives at most 33 %");
                Assert.That(ratioLow, Is.EqualTo(1.5).Within(0.03), "1.5 times what that wheel gives at that gap ...");
                Assert.That(ratioHigh, Is.EqualTo(1.5).Within(0.03), "... all the time it runs");
                Assert.That(slipstreamBest, Is.LessThanOrEqualTo(0.495 + 1e-9), "1.5 times one wheel at most");
                Assert.That(leaderSaving, Is.EqualTo(0.0), "in clean air the Slipstream does nothing");
            });
        }

        [Test]
        public void TheBallastIsRefusedOffADescentAndSpeedsOneUp()
        {
            var ride = new SplitRideHarness(Boosted(Descent()), 1, Apart);
            RideEngine engine = ride.Engine;
            ride.Run(10.0, 200.0, 200.0);
            engine.GrantBoost(0, BoostKind.Ballast);
            Assert.Multiple(() =>
            {
                Assert.That(engine.Player.GradePercent, Is.EqualTo(0.0).Within(0.2));
                Assert.That(engine.ActivateBoost(0), Is.EqualTo(BoostUse.Refused), "still on the flat");
                Assert.That(engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.Ballast), "and the rider keeps it");
            });

            Assert.That(ride.RunUntil(() => engine.Player.GradePercent < -4.5, 200.0, 200.0, 200.0), Is.True);
            ride.Run(40.0, 0.0, 0.0);
            Assert.That(engine.ActivateBoost(0), Is.EqualTo(BoostUse.Used));
            ride.Run(14.9, 0.0, 0.0);
            double gain = engine.Player.SpeedMps - engine.HumanState(1).SpeedMps;
            ride.Run(0.2, 0.0, 0.0);

            Assert.Multiple(() =>
            {
                Assert.That(gain, Is.GreaterThan(0.5), "half as heavy again, coasting down 5 %");
                Assert.That(engine.HumanBoost(0).BallastLeftS, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void ABikeWithoutAButtonStartsItsBoostAtTheGate()
        {
            RideSetup setup = Boosted(HeadlessRide.FlatRoute(20000.0), config =>
            {
                Certain(config);
                config.WeightsAtFront = Only(BoostKind.Drs);
                config.WeightsBehind = Only(BoostKind.Drs);
            });
            setup.AutoBoost = true;
            var ride = new SplitRideHarness(setup, 1, Apart);
            RideEngine engine = ride.Engine;
            bool everHeld = false;
            double leftAtPickup = double.NaN;
            for (int i = 0; i < 300 * 50 && engine.HumanBoost(1).Pickups == 0; i++)
            {
                ride.Step(250.0, 240.0);
                RideBoostState boost = engine.HumanBoost(0);
                everHeld |= boost.Held != BoostKind.None;
                if (double.IsNaN(leftAtPickup) && boost.Pickups == 1)
                {
                    leftAtPickup = boost.DrsLeftS;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(engine.HumanBoost(0).Pickups, Is.EqualTo(1));
                Assert.That(everHeld, Is.False, "nothing to press for: it never sits in the slot");
                Assert.That(leftAtPickup, Is.EqualTo(30.0), "started in the step of the pickup");
                Assert.That(ride.Events & RideEvents.BoostStarted, Is.EqualTo(RideEvents.BoostStarted));
                Assert.That(engine.ActivateBoost(0), Is.EqualTo(BoostUse.NothingHeld));
                Assert.That(engine.HumanBoost(1).Held, Is.EqualTo(BoostKind.Drs), "the other rider has a button and keeps its boost");
                Assert.That(engine.HumanBoost(1).DrsLeftS, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void AnAutomaticBallastOffADescentRunsOutWithoutEffect()
        {
            RideSetup setup = Boosted(HeadlessRide.FlatRoute(20000.0));
            setup.AutoBoost = true;
            var ride = new SplitRideHarness(setup, 1, Apart);
            RideEngine engine = ride.Engine;
            ride.Run(60.0, 200.0, 200.0);
            double before = engine.Player.SpeedMps - engine.HumanState(1).SpeedMps;
            engine.GrantBoost(0, BoostKind.Ballast);
            ride.Step(200.0, 200.0);
            RideBoostState started = engine.HumanBoost(0);
            ride.Run(14.0, 200.0, 200.0);
            double during = engine.Player.SpeedMps - engine.HumanState(1).SpeedMps;
            double leftLate = engine.HumanBoost(0).BallastLeftS;
            ride.Run(1.2, 200.0, 200.0);

            Assert.Multiple(() =>
            {
                Assert.That(started.Held, Is.EqualTo(BoostKind.None), "bad luck: it starts on the flat");
                Assert.That(started.BallastLeftS, Is.EqualTo(15.0));
                Assert.That(leftLate, Is.EqualTo(1.0).Within(0.05));
                Assert.That(during, Is.EqualTo(before).Within(1e-9), "no extra weight off a descent");
                Assert.That(engine.HumanBoost(0).BallastLeftS, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void AGuestWithoutAButtonIsAutomaticToo()
        {
            RideSetup setup = Boosted(HeadlessRide.FlatRoute(20000.0));
            setup.Guests.Add(new RideGuestSetup
            {
                Id = "auto",
                Name = "Auto",
                LaneM = 1.5,
                Bike = new RideBikeSetup { TelemetryPeriodS = 1.0 },
                Telemetry = new PlayerTelemetryBuffer(1.0),
                AutoBoost = true,
            });
            var ride = new SplitRideHarness(setup, 0);
            RideEngine engine = ride.Engine;
            ride.Run(5.0, 200.0);
            engine.GrantBoost(0, BoostKind.Drs);
            engine.GrantBoost(1, BoostKind.Drs);
            ride.Step(200.0);

            Assert.Multiple(() =>
            {
                Assert.That(engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.Drs), "the player waits for its button");
                Assert.That(engine.HumanBoost(1).Held, Is.EqualTo(BoostKind.None));
                Assert.That(engine.HumanBoost(1).DrsLeftS, Is.EqualTo(30.0));
            });
        }

        [Test]
        public void ThePressIsAnsweredWhateverTheRiderHolds()
        {
            var ride = new SplitRideHarness(Boosted(HeadlessRide.FlatRoute(20000.0)), 1, Apart);
            RideEngine engine = ride.Engine;
            engine.GrantBoost(0, BoostKind.Drs);
            Assert.That(engine.ActivateBoost(0), Is.EqualTo(BoostUse.Refused), "the ride has not gone yet");
            ride.Run(5.0, 200.0, 200.0);
            Assert.Multiple(() =>
            {
                Assert.That(engine.ActivateBoost(1), Is.EqualTo(BoostUse.NothingHeld));
                Assert.That(engine.ActivateBoost(7), Is.EqualTo(BoostUse.NothingHeld), "no such rider");
                Assert.That(engine.ActivateBoost(0), Is.EqualTo(BoostUse.Used));
                Assert.That(engine.ActivateBoost(0), Is.EqualTo(BoostUse.NothingHeld), "one press, one boost");
                Assert.That(engine.HumanBoost(0).LeftS(BoostKind.Drs), Is.EqualTo(30.0));
            });

            var plain = new SplitRideHarness(RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0)), 1, Apart);
            plain.Run(5.0, 200.0, 200.0);
            Assert.Multiple(() =>
            {
                Assert.That(plain.Engine.BoostsEnabled, Is.False);
                Assert.That(plain.Engine.BoostGates, Is.Empty);
                Assert.That(plain.Engine.GrantBoost(0, BoostKind.Lightweight), Is.False);
                Assert.That(plain.Engine.ActivateBoost(0), Is.EqualTo(BoostUse.NothingHeld));
                Assert.That(plain.Engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.None));
            });
        }

        [Test]
        public void TheSameSeedAndInputsGiveTheSameBoostedRide()
        {
            string Ride()
            {
                RideSetup boosted = Boosted(RideTestSupport.FixtureLoop());
                boosted.AutoBoost = true;
                var ride = new SplitRideHarness(boosted, 3);
                RideEngine engine = ride.Engine;
                var log = new System.Text.StringBuilder();
                for (int i = 0; i < 600 * 50; i++)
                {
                    double t = i * RideEngine.StepS;
                    ride.Step(180.0 + (40.0 * Math.Sin(t / 7.0)), 220.0, 150.0 + (t % 30.0), 260.0 - (t % 11.0));
                    if (i % 250 == 0)
                    {
                        for (int h = 0; h < 4; h++)
                        {
                            if (engine.ActivateBoost(h) == BoostUse.Used)
                            {
                                log.Append(h).Append('@').Append(i).Append(' ');
                            }
                        }
                    }
                }

                for (int h = 0; h < 4; h++)
                {
                    log.Append(engine.HumanBoost(h).Pickups).Append('/').Append(engine.HumanBoost(h).Held).Append('/')
                        .Append(engine.HumanState(h).RouteDistanceM.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
                }

                return log.ToString();
            }

            string first = Ride();
            Assert.That(first, Does.Contain("@"), "boosts were picked up and used");
            Assert.That(Ride(), Is.EqualTo(first));
        }

        [Test]
        public void ATickAllocatesNothingWithBoostsRunning()
        {
            RideSetup setup = Boosted(HeadlessRide.FlatRoute(40000.0), Certain);
            setup.RaceGoal = RaceGoal.Time(3600.0);
            setup.AutoBoost = true;
            var ride = new SplitRideHarness(setup, 3);
            RideEngine engine = ride.Engine;
            double[] power = { 200.0, 210.0, 190.0, 205.0 };
            for (int i = 0; i < 150 * 50; i++)
            {
                ride.Step(power);
                if (i % 50 == 0)
                {
                    engine.ActivateBoost(i / 50 % 4);
                }
            }

            int used = 0;
            double sum = 0.0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300 * 50; i++)
            {
                ride.Step(power);
                if (i % 50 == 0 && engine.ActivateBoost(i / 50 % 4) == BoostUse.Used)
                {
                    used++;
                }

                RideBoostState boost = engine.HumanBoost(i % 4);
                sum += boost.LightweightLeftS + boost.Pickups + engine.RaceTimeLeftS + engine.HumanRaceDistanceM(i % 4);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Multiple(() =>
            {
                Assert.That(allocated, Is.EqualTo(0), "no per-step allocation");
                Assert.That(used, Is.GreaterThan(3), "boosts were picked up and used meanwhile");
                Assert.That(sum, Is.GreaterThan(0.0));
            });
        }

        [Test]
        public void TheConfigIsValidated()
        {
            RouteTrack road = HeadlessRide.FlatRoute(2000.0);
            Assert.Multiple(() =>
            {
                Assert.That(() => new BoostConfig().Validate(), Throws.Nothing);
                Assert.That(() => new BoostConfig { PickupChance = new[] { 1.2 } }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { WeightsAtFront = new[] { 1.0, 2.0 } }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { WeightsBehind = new double[BoostConfig.KindCount] }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { GateSpacingMinM = 10.0 }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { BallastGradePercent = 1.0 }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { DrsCdaFactor = 0.0 }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { TurboSpeedKmh = -1.0 }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { TurboRampInS = 8.0, TurboRampOutS = 8.0 }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { ClimbWindowM = 0.0 }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { LightweightClimbGradePercent = double.NaN }.Validate(), Throws.InvalidOperationException);
                Assert.That(() => new BoostConfig { DrsLookaheadM = 0.0 }.Validate(), Throws.InvalidOperationException);
                Assert.That(
                    () =>
                    {
                        // Races take boosts; a time trial does not.
                        RideSetup setup = RideTestSupport.Setup(RideMode.TimeTrial, road);
                        setup.Boosts = new BoostConfig();
                        setup.Validate();
                    },
                    Throws.InvalidOperationException);
            });
        }
    }
}
