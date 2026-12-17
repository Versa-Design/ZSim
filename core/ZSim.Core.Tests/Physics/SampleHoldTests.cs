#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    /// <summary>Power sample-and-hold: interpolation, 2.5-period hold, no-data flag.</summary>
    [TestFixture]
    public class SampleHoldTests
    {
        private const double RaceModePeriod = 0.2;

        [Test]
        public void BeforeTheFirstSampleThereIsNoData()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5);

            Assert.That(hold.Read(0.0, out bool noData), Is.EqualTo(0.0));
            Assert.That(noData, Is.True);
            Assert.That(hold.HasSample, Is.False);
        }

        [Test]
        public void TheFirstSampleRampsUpOverOnePeriod()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5);
            hold.Push(200.0, 1.0);

            Assert.Multiple(() =>
            {
                Assert.That(Value(hold, 1.0), Is.EqualTo(0.0));
                Assert.That(Value(hold, 1.1), Is.EqualTo(100.0).Within(1e-9));
                Assert.That(Value(hold, 1.2), Is.EqualTo(200.0).Within(1e-9));
                Assert.That(Value(hold, 1.4), Is.EqualTo(200.0));
            });
        }

        [TestCase(0.2, TestName = "Infinity race mode, 5 Hz: stale after 0.5 s")]
        [TestCase(1.0, TestName = "ZBike 2.0, 1 Hz: stale after 2.5 s")]
        public void ASampleIsHeldForTwoAndAHalfPeriodsThenReadsZeroWithNoData(double period)
        {
            var hold = new SampleHold(period, 2.5) { Interpolate = false };
            hold.Push(180.0, 10.0);

            Assert.That(hold.Read(10.0 + (2.5 * period), out bool fresh), Is.EqualTo(180.0));
            Assert.That(fresh, Is.False, "still within 2.5 periods");

            Assert.That(hold.Read(10.0 + (2.5 * period) + 0.001, out bool stale), Is.EqualTo(0.0));
            Assert.That(stale, Is.True);
            Assert.That(hold.IsStale(10.0 + (3.0 * period)), Is.True);
        }

        [Test]
        public void ConsecutiveSamplesAreInterpolatedLinearly()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5);
            hold.Push(100.0, 0.0);
            hold.Push(300.0, 0.2);

            Assert.Multiple(() =>
            {
                Assert.That(Value(hold, 0.2), Is.EqualTo(100.0).Within(1e-9));
                Assert.That(Value(hold, 0.25), Is.EqualTo(150.0).Within(1e-9));
                Assert.That(Value(hold, 0.3), Is.EqualTo(200.0).Within(1e-9));
                Assert.That(Value(hold, 0.4), Is.EqualTo(300.0).Within(1e-9));
                Assert.That(Value(hold, 0.6), Is.EqualTo(300.0));
            });
        }

        [Test]
        public void ASampleArrivingMidRampStartsFromTheCurrentValue()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5);
            hold.Push(100.0, 0.0);
            hold.Push(300.0, 0.2);
            hold.Push(0.0, 0.25);

            Assert.Multiple(() =>
            {
                Assert.That(Value(hold, 0.25), Is.EqualTo(150.0).Within(1e-9), "no jump");
                Assert.That(Value(hold, 0.35), Is.EqualTo(75.0).Within(1e-9));
                Assert.That(Value(hold, 0.45), Is.EqualTo(0.0).Within(1e-9));
            });
        }

        [Test]
        public void WithoutInterpolationTheNewValueAppliesAtOnce()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5) { Interpolate = false };
            hold.Push(100.0, 0.0);
            hold.Push(300.0, 0.2);

            Assert.That(Value(hold, 0.2), Is.EqualTo(300.0));
        }

        [Test]
        public void AfterAGapTheChannelRampsUpFromZeroAgain()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5);
            hold.Push(250.0, 0.0);
            Assert.That(hold.IsStale(2.0), Is.True);

            hold.Push(250.0, 2.0);
            Assert.That(hold.Read(2.1, out bool noData), Is.EqualTo(125.0).Within(1e-9));
            Assert.That(noData, Is.False);
        }

        [Test]
        public void BadSamplesAreIgnoredAndLateOnesCountAsSimultaneous()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5) { Interpolate = false };
            hold.Push(200.0, 5.0);
            hold.Push(double.NaN, 5.1);
            hold.Push(300.0, double.PositiveInfinity);
            Assert.That(hold.LatestValue, Is.EqualTo(200.0));

            hold.Push(220.0, 4.0);
            Assert.That(hold.LatestArrivalTimeS, Is.EqualTo(5.0));
            Assert.That(Value(hold, 5.0), Is.EqualTo(220.0));
        }

        [Test]
        public void TheHoldLimitComesFromTheConfig()
        {
            RidePhysicsConfig config = RidePhysicsConfig.Default;
            config.PowerHoldPeriods = 4.0;
            SampleHold hold = SampleHold.Create(config, 1.0);

            Assert.That(hold.HoldPeriods, Is.EqualTo(4.0));
            Assert.That(SampleHold.Create(RidePhysicsConfig.Default, 1.0).HoldPeriods, Is.EqualTo(2.5));
            Assert.That(hold.MinHoldS, Is.EqualTo(1.2));
            Assert.That(hold.DecayS, Is.EqualTo(1.0));
            Assert.That(hold.NoDataAfterS, Is.EqualTo(3.0));
        }

        [Test]
        public void TheRideHoldKeepsAtLeast1point2SecondsThenFallsAndReportsNoDataAt3Seconds()
        {
            SampleHold hold = SampleHold.Create(RidePhysicsConfig.Default, RaceModePeriod);
            hold.Push(200.0, 0.0);

            Assert.That(hold.HoldS, Is.EqualTo(1.2));
            Assert.That(hold.Read(1.2, out bool heldNoData, out bool heldExpired), Is.EqualTo(200.0));
            Assert.That(heldNoData || heldExpired, Is.False);
            Assert.That(hold.Read(1.45, out bool fallingNoData, out bool fallingExpired), Is.EqualTo(150.0).Within(1e-9));
            Assert.That(fallingExpired && !fallingNoData, Is.True);
            Assert.That(hold.Read(2.9, out bool zeroNoData), Is.EqualTo(0.0));
            Assert.That(zeroNoData, Is.False);
            Assert.That(hold.IsStale(3.01), Is.True);

            hold.NominalPeriodS = 1.0;
            Assert.That(hold.HoldS, Is.EqualTo(2.5), "2.5 periods once longer than 1.2 s");
        }

        [Test]
        public void ResetForgetsTheSamples()
        {
            var hold = new SampleHold(RaceModePeriod, 2.5);
            hold.Push(200.0, 0.0);
            hold.Reset();

            Assert.That(hold.HasSample, Is.False);
            Assert.That(hold.IsStale(0.1), Is.True);
        }

        [Test]
        public void ThePeriodAndTheHoldLimitMustBePositive()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new SampleHold(0.0, 2.5));
                Assert.Throws<ArgumentOutOfRangeException>(() => new SampleHold(0.2, 0.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => new SampleHold(double.NaN, 2.5));
            });
        }

        [Test]
        public void TheRiderCoastsWithANoDataFlagWhenThePowerChannelGoesQuiet()
        {
            // 5 Hz power at 250 W until t = 10 s, then nothing: the hold expires 0.5 s after the last sample.
            var hold = new SampleHold(RaceModePeriod, 2.5);
            RiderDynamics rider = RiderDynamicsTests.NewRider();
            double speedAtLastSample = 0.0;
            bool sawNoDataBeforeExpiry = false;
            for (int i = 0; i <= 600; i++)
            {
                double now = i * 0.02;
                if (i % 10 == 0 && now <= 10.0)
                {
                    hold.Push(250.0, now);
                }

                double power = hold.Read(now, out bool noData);
                rider.Step(0.02, new RiderInputs { PedalPowerW = power, NoPowerData = noData });
                if (i == 500)
                {
                    speedAtLastSample = rider.SpeedMps;
                }

                if (now > 0.0 && now <= 10.5 + 1e-9 && rider.NoPowerData)
                {
                    sawNoDataBeforeExpiry = true;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(sawNoDataBeforeExpiry, Is.False, "held for 2.5 periods after the last sample");
                Assert.That(rider.NoPowerData, Is.True);
                Assert.That(rider.PedalPowerW, Is.EqualTo(0.0));
                Assert.That(rider.SpeedMps, Is.LessThan(speedAtLastSample), "coasting");
            });
        }

        private static double Value(SampleHold hold, double now)
        {
            return hold.Read(now, out bool _);
        }
    }
}
