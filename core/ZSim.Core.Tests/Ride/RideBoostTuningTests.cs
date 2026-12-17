#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Ride;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>
    /// The boosts as tuned: what each one gains the reference
    /// rider (75 kg on 8 kg at 200 W) where it is drawn, where the draw puts Lightweight and DRS, and a boost at every gate.
    /// </summary>
    [TestFixture]
    public class RideBoostTuningTests
    {
        private static readonly double[] Apart = { -1.5, 1.5 };
        private static readonly double[] Four = { -2.25, -0.75, 0.75, 2.25 };

        /// <summary>No gate on the road: only the boost a test grants.</summary>
        private static RideSetup NoGates(RouteTrack route)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, route);
            setup.Boosts = new BoostConfig { FirstGateMinM = 100000.0, FirstGateMaxM = 100000.0 };
            return setup;
        }

        /// <summary>
        /// Metres the boosted one of two equal riders at 200 W gains over the boost and the minute after it (the table).
        /// </summary>
        private static double Gain(RouteTrack route, BoostKind kind)
        {
            var ride = new SplitRideHarness(NoGates(route), 1, Apart);
            RideEngine engine = ride.Engine;
            ride.Run(120.0, 200.0, 200.0);
            double before = engine.HumanRaceDistanceM(1) - engine.HumanRaceDistanceM(0);
            Assert.That(engine.GrantBoost(1, kind), Is.True);
            Assert.That(engine.ActivateBoost(1), Is.EqualTo(BoostUse.Used));
            ride.Run(new BoostConfig().DurationS(kind) + 60.0, 200.0, 200.0);
            return engine.HumanRaceDistanceM(1) - engine.HumanRaceDistanceM(0) - before;
        }

        [Test]
        public void EveryBoostGainsWhatThePlanSaysWhereItIsDrawn()
        {
            double lightweight4 = Gain(HeadlessRide.ClimbRoute(4.0, 12000.0), BoostKind.Lightweight);
            double lightweight8 = Gain(HeadlessRide.ClimbRoute(8.0, 12000.0), BoostKind.Lightweight);
            double drsFlat = Gain(HeadlessRide.FlatRoute(20000.0), BoostKind.Drs);
            double turboFlat = Gain(HeadlessRide.FlatRoute(20000.0), BoostKind.Turbo);
            double turboClimb = Gain(HeadlessRide.ClimbRoute(6.0, 12000.0), BoostKind.Turbo);
            TestContext.Out.WriteLine($"Lightweight 4 %: {lightweight4:0.0} m, 8 %: {lightweight8:0.0} m; DRS flat: {drsFlat:0.0} m; Turbo flat {turboFlat:0.0} m, 6 %: {turboClimb:0.0} m");

            Assert.Multiple(() =>
            {
                Assert.That(lightweight4, Is.EqualTo(67.0).Within(25).Percent, "Lightweight on 4 %");
                Assert.That(lightweight8, Is.EqualTo(56.0).Within(25).Percent, "Lightweight on 8 %");
                Assert.That(drsFlat, Is.EqualTo(42.0).Within(25).Percent, "DRS on the flat");
                Assert.That(turboFlat, Is.EqualTo(37.0).Within(25).Percent, "Turbo on the flat");
                Assert.That(turboClimb, Is.EqualTo(37.0).Within(25).Percent, "Turbo on 6 %");
                Assert.That(turboClimb, Is.EqualTo(turboFlat).Within(1.0), "the Turbo gain the same anywhere");
            });
        }

        /// <summary>The kinds drawn by four riders through closely spaced gates on <paramref name="route"/>.</summary>
        private static Dictionary<BoostKind, int> Draws(RouteTrack route, double seconds, double powerW)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, route);
            setup.Boosts = new BoostConfig { FirstGateMinM = 100.0, FirstGateMaxM = 150.0, GateSpacingMinM = 150.0, GateSpacingMaxM = 250.0 };
            var ride = new SplitRideHarness(setup, 3, Four);
            RideEngine engine = ride.Engine;
            var counts = new Dictionary<BoostKind, int>();
            int steps = (int)Math.Round(seconds / RideEngine.StepS);
            for (int s = 0; s < steps; s++)
            {
                ride.Step(powerW, powerW * 0.95, powerW * 0.9, powerW * 0.85);
                for (int i = 0; i < 4; i++)
                {
                    BoostKind held = engine.HumanBoost(i).Held;
                    if (held != BoostKind.None)
                    {
                        counts[held] = counts.TryGetValue(held, out int n) ? n + 1 : 1;
                        engine.GrantBoost(i, BoostKind.None);
                    }
                }
            }

            return counts;
        }

        [Test]
        public void LightweightIsNeverDrawnOnTheFlatNorDrsOnAClimb()
        {
            Dictionary<BoostKind, int> flat = Draws(HeadlessRide.FlatRoute(20000.0), 900.0, 250.0);
            Dictionary<BoostKind, int> climb = Draws(HeadlessRide.ClimbRoute(6.0, 12000.0), 900.0, 300.0);
            int Count(Dictionary<BoostKind, int> d, BoostKind k) => d.TryGetValue(k, out int n) ? n : 0;
            TestContext.Out.WriteLine("flat: " + string.Join(", ", flat) + "; climb: " + string.Join(", ", climb));

            Assert.Multiple(() =>
            {
                Assert.That(Count(flat, BoostKind.Lightweight), Is.EqualTo(0), "no Lightweight on the flat");
                Assert.That(Count(flat, BoostKind.Drs), Is.GreaterThan(5), "DRS is where it works");
                Assert.That(Count(climb, BoostKind.Drs), Is.EqualTo(0), "no DRS on a 6 % climb");
                Assert.That(Count(climb, BoostKind.Lightweight), Is.GreaterThan(5), "Lightweight is where it works");
                Assert.That(Count(flat, BoostKind.Ballast) + Count(climb, BoostKind.Ballast), Is.EqualTo(0), "no descent anywhere");
            });
        }

        [Test]
        public void EveryRiderWithAnEmptySlotGetsABoostAtAGate()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(20000.0));
            setup.Boosts = new BoostConfig();
            var ride = new SplitRideHarness(setup, 3, Four);
            RideEngine engine = ride.Engine;
            double gate = engine.BoostGates[0];
            Assert.That(ride.RunUntil(() => Last(engine) > gate + 5.0, 600.0, 260.0, 250.0, 240.0, 230.0), Is.True);

            Assert.Multiple(() =>
            {
                for (int i = 0; i < 4; i++)
                {
                    Assert.That(engine.HumanBoost(i).Held, Is.Not.EqualTo(BoostKind.None), "rider " + i + " got one");
                    Assert.That(engine.HumanBoost(i).Pickups, Is.EqualTo(1));
                }
            });
        }

        private static double Last(RideEngine engine)
        {
            double last = double.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                last = Math.Min(last, engine.HumanState(i).PositionS);
            }

            return last;
        }

        [Test]
        public void TheTurboRampIsSmoothAndEndsAtNothing()
        {
            var config = new BoostConfig();
            double full = 12.0 / 3.6;
            Assert.Multiple(() =>
            {
                Assert.That(config.TurboBonusMps(12.0), Is.EqualTo(0.0), "nothing at the very start");
                Assert.That(config.TurboBonusMps(11.75), Is.EqualTo(0.5 * full).Within(1e-9), "half way in");
                Assert.That(config.TurboBonusMps(11.5), Is.EqualTo(full).Within(1e-9));
                Assert.That(config.TurboBonusMps(6.0), Is.EqualTo(full));
                Assert.That(config.TurboBonusMps(0.75), Is.EqualTo(0.5 * full).Within(1e-9), "half way out");
                Assert.That(config.TurboBonusMps(0.0), Is.EqualTo(0.0));
                double previous = 0.0;
                for (double left = 12.0; left >= 0.0; left -= 0.02)
                {
                    double bonus = config.TurboBonusMps(left);
                    Assert.That(Math.Abs(bonus - previous), Is.LessThan(0.15), "no jolt at " + left.ToString("0.00") + " s left");
                    previous = bonus;
                }
            });
        }
    }
}
