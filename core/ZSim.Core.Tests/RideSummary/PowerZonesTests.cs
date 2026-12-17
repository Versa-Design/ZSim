#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.RideSummary
{
    [TestFixture]
    public class PowerZonesTests
    {
        // FTP 200 W: the zone limits are 110, 150, 180, 210, 240 and 300 W (55, 75, 90, 105, 120 and 150 %).
        [TestCase(0, 1)]
        [TestCase(110, 1)]
        [TestCase(111, 2)]
        [TestCase(150, 2)]
        [TestCase(151, 3)]
        [TestCase(180, 3)]
        [TestCase(181, 4)]
        [TestCase(210, 4)]
        [TestCase(211, 5)]
        [TestCase(240, 5)]
        [TestCase(241, 6)]
        [TestCase(300, 6)]
        [TestCase(301, 7)]
        [TestCase(1500, 7)]
        public void ZoneBoundariesBelongToTheLowerZone(int powerW, int expectedZone)
        {
            Assert.That(PowerZones.ZoneOf(powerW, 200), Is.EqualTo(expectedZone));
        }

        [Test]
        public void NegativePowerIsZoneOne()
        {
            Assert.That(PowerZones.ZoneOf(-20, 200), Is.EqualTo(1));
        }

        [Test]
        public void TheLimitsInWattsAreThePercentagesRoundedDown()
        {
            // FTP 250: 55 % = 137.5, 75 % = 187.5, 90 % = 225, 105 % = 262.5, 120 % = 300, 150 % = 375.
            int[] upper = new int[6];
            for (int zone = 1; zone <= 6; zone++)
            {
                upper[zone - 1] = PowerZones.UpperBoundW(zone, 250);
            }

            Assert.That(upper, Is.EqualTo(new[] { 137, 187, 225, 262, 300, 375 }));
            Assert.That(PowerZones.UpperBoundW(7, 250), Is.EqualTo(int.MaxValue));
        }

        [Test]
        public void EachZoneStartsOneWattAboveTheZoneBelow()
        {
            int[] lower = new int[7];
            for (int zone = 1; zone <= 7; zone++)
            {
                lower[zone - 1] = PowerZones.LowerBoundW(zone, 250);
            }

            Assert.That(lower, Is.EqualTo(new[] { 0, 138, 188, 226, 263, 301, 376 }));
        }

        [Test]
        public void TheLimitsAndTheClassificationAgree()
        {
            for (int ftp = 100; ftp <= 400; ftp += 7)
            {
                for (int zone = 1; zone <= 7; zone++)
                {
                    Assert.That(PowerZones.ZoneOf(PowerZones.LowerBoundW(zone, ftp), ftp), Is.EqualTo(zone), "lower bound of zone " + zone + " at FTP " + ftp);
                    if (zone < 7)
                    {
                        Assert.That(PowerZones.ZoneOf(PowerZones.UpperBoundW(zone, ftp), ftp), Is.EqualTo(zone), "upper bound of zone " + zone + " at FTP " + ftp);
                        Assert.That(PowerZones.ZoneOf(PowerZones.UpperBoundW(zone, ftp) + 1, ftp), Is.EqualTo(zone + 1), "just above zone " + zone + " at FTP " + ftp);
                    }
                }
            }
        }

        [Test]
        public void TheZonesHaveCogganNamesAndPercentages()
        {
            var names = new string[7];
            for (int zone = 1; zone <= 7; zone++)
            {
                names[zone - 1] = PowerZones.Name(zone);
            }

            Assert.That(names, Is.EqualTo(new[] { "Active Recovery", "Endurance", "Tempo", "Threshold", "VO2 Max", "Anaerobic Capacity", "Neuromuscular Power" }));
            Assert.That(PowerZones.UpperPercentOfFtp(1), Is.EqualTo(55));
            Assert.That(PowerZones.UpperPercentOfFtp(6), Is.EqualTo(150));
            Assert.That(PowerZones.Count, Is.EqualTo(7));
        }

        [Test]
        public void TimeInZonesCountsOneSecondPerSample()
        {
            // FTP 200: 10 s at 100 W (zone 1), 20 s at 140 W (2), 30 s at 170 W (3), 40 s at 200 W (4),
            // 50 s at 230 W (5), 60 s at 280 W (6), 70 s at 400 W (7).
            var power = new System.Collections.Generic.List<int>();
            int[] watts = { 100, 140, 170, 200, 230, 280, 400 };
            for (int i = 0; i < watts.Length; i++)
            {
                for (int s = 0; s < (i + 1) * 10; s++)
                {
                    power.Add(watts[i]);
                }
            }

            int[] seconds = PowerZones.TimeInZones(power.ToArray(), 200);

            Assert.That(seconds, Is.EqualTo(new[] { 10, 20, 30, 40, 50, 60, 70 }));
        }

        [Test]
        public void TimeInZonesOfNothingIsSevenZeros()
        {
            Assert.That(PowerZones.TimeInZones(ReadOnlySpan<int>.Empty, 250), Is.EqualTo(new int[7]));
        }

        [Test]
        public void InvalidArgumentsAreRefused()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.ZoneOf(200, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.ZoneOf(200, -1));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.Name(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.Name(8));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.UpperBoundW(0, 250));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.LowerBoundW(8, 250));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.UpperPercentOfFtp(7));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerZones.TimeInZones(new[] { 100 }, 0));
            });
        }
    }
}
