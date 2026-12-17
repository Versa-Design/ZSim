#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Gears;

namespace ZSim.Core.Tests.Gears
{
    [TestFixture]
    public class GearSpeedTests
    {
        [Test]
        public void TheDefaultWheelIs70CentimetresAround2199Millimetres()
        {
            Assert.Multiple(() =>
            {
                Assert.That(GearSpeed.DefaultWheelDiameterM, Is.EqualTo(0.70));
                Assert.That(GearSpeed.DefaultWheelCircumferenceM, Is.EqualTo(0.70 * Math.PI));
                Assert.That(GearSpeed.DefaultWheelCircumferenceM, Is.EqualTo(2.199).Within(0.0002), "0.70 m x pi");
            });
        }

        [Test]
        public void SpeedIsRatioTimesCadenceTimesCircumferenceOverSixty()
        {
            // The formula with the rounded circumference: ratio x cadence x 2.199 m / 60.
            Assert.Multiple(() =>
            {
                Assert.That(GearSpeed.PedalSpeedMps(1.0, 60.0), Is.EqualTo(2.199).Within(0.0002), "one wheel turn per second");
                Assert.That(GearSpeed.PedalSpeedMps(2.0, 90.0), Is.EqualTo(2.0 * 90.0 * 2.199 / 60.0).Within(0.001));
                Assert.That(GearSpeed.PedalSpeedMps(1.37, 80.0), Is.EqualTo(1.37 * 80.0 * 2.199 / 60.0).Within(0.001));
                Assert.That(GearSpeed.PedalSpeedMps(3.47, 110.0), Is.EqualTo(3.47 * 110.0 * 2.199 / 60.0).Within(0.002));
            });
        }

        [Test]
        public void SpeedInKilometresPerHourIsThreePointSixTimesMetresPerSecond()
        {
            Assert.That(GearSpeed.PedalSpeedKmh(2.0, 90.0), Is.EqualTo(GearSpeed.PedalSpeedMps(2.0, 90.0) * 3.6).Within(1e-12));
        }

        [Test]
        public void AppendixDGivesTheSpeedsAtOneHundredRpm()
        {
            // V(km/h) = ratio x 13.19 at 100 rpm; 0.61 -> 8.0 km/h, 5.78 -> 76.3 km/h.
            Assert.Multiple(() =>
            {
                Assert.That(Math.Round(GearSpeed.PedalSpeedKmh(0.61, 100.0), 1), Is.EqualTo(8.0));
                Assert.That(Math.Round(GearSpeed.PedalSpeedKmh(5.78, 100.0), 1), Is.EqualTo(76.3));
                Assert.That(GearSpeed.PedalSpeedKmh(1.0, 100.0), Is.EqualTo(13.19).Within(0.01));
            });
        }

        [Test]
        public void TheSpeedsOfTheTwoDefaultTablesAtNinetyRpm()
        {
            Assert.Multiple(() =>
            {
                Assert.That(GearSpeed.PedalSpeedKmh(TestGears.Infinity1x20.GetRatio(1), 90.0), Is.EqualTo(7.26).Within(0.01), "52/85");
                Assert.That(GearSpeed.PedalSpeedKmh(TestGears.Infinity1x20.GetRatio(20), 90.0), Is.EqualTo(68.6).Within(0.05), "52/9");
                Assert.That(GearSpeed.PedalSpeedKmh(GearTable.ZBike20.GetRatio(1), 90.0), Is.EqualTo(11.87).Within(0.01), "1.0");
                Assert.That(GearSpeed.PedalSpeedKmh(GearTable.ZBike20.GetRatio(15), 90.0), Is.EqualTo(57.0).Within(0.02), "4.8");
            });
        }

        [Test]
        public void ZeroCadenceOrZeroRatioIsZeroSpeed()
        {
            Assert.Multiple(() =>
            {
                Assert.That(GearSpeed.PedalSpeedMps(2.0, 0.0), Is.EqualTo(0.0));
                Assert.That(GearSpeed.PedalSpeedMps(0.0, 90.0), Is.EqualTo(0.0));
                Assert.That(GearSpeed.PedalSpeedKmh(0.0, 0.0), Is.EqualTo(0.0));
            });
        }

        [Test]
        public void SpeedIsLinearInRatioAndInCadence()
        {
            double baseSpeed = GearSpeed.PedalSpeedMps(1.5, 60.0);

            Assert.Multiple(() =>
            {
                Assert.That(GearSpeed.PedalSpeedMps(3.0, 60.0), Is.EqualTo(2.0 * baseSpeed).Within(1e-12));
                Assert.That(GearSpeed.PedalSpeedMps(1.5, 120.0), Is.EqualTo(2.0 * baseSpeed).Within(1e-12));
            });
        }

        [Test]
        public void AnotherWheelChangesTheSpeedInProportion()
        {
            double circumference = 0.65 * Math.PI;

            Assert.Multiple(() =>
            {
                Assert.That(GearSpeed.PedalSpeedMps(2.0, 90.0, circumference), Is.EqualTo(2.0 * 90.0 * circumference / 60.0).Within(1e-12));
                Assert.That(GearSpeed.PedalSpeedMps(2.0, 90.0, GearSpeed.DefaultWheelCircumferenceM), Is.EqualTo(GearSpeed.PedalSpeedMps(2.0, 90.0)));
            });
        }
    }
}
