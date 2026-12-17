#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Demo
{
    [TestFixture]
    public class SimulatedBikeTests
    {
        [Test]
        public void NotificationsArriveAt5HertzInRaceModeAnd1HertzOtherwise()
        {
            var clock = new ManualClock(1000);
            var race = new SimulatedBike(clock, new XorShiftRandom(1));
            var normal = new SimulatedBike(clock, new XorShiftRandom(1), options: new SimulatedBikeOptions { RaceMode = false });
            race.SetPedalInput(85.0, 0.0);
            normal.SetPedalInput(85.0, 0.0);

            var raceTimes = new List<long>();
            var normalTimes = new List<long>();
            for (int frame = 0; frame < 600; frame++)
            {
                clock.Advance(16);
                race.Update();
                normal.Update();
                raceTimes.AddRange(ReadAll(race).Select(t => t.TimeMs));
                normalTimes.AddRange(ReadAll(normal).Select(t => t.TimeMs));
            }

            Assert.That(raceTimes.Count, Is.EqualTo(9600 / 200));
            Assert.That(normalTimes.Count, Is.EqualTo(9600 / 1000));
            Assert.That(raceTimes.Zip(raceTimes.Skip(1), (a, b) => b - a), Is.All.EqualTo(200));
        }

        [Test]
        public void LatencyDelaysEveryNotification()
        {
            var clock = new ManualClock();
            var bike = new SimulatedBike(clock, new XorShiftRandom(1)) { LinkConditions = new NetworkConditions(300) };
            bike.SetPedalInput(85.0, 0.0);

            clock.Advance(1000);
            bike.Update();
            List<SimulatedBikeTelemetry> early = ReadAll(bike);
            clock.Advance(300);
            bike.Update();
            List<SimulatedBikeTelemetry> later = ReadAll(bike);

            Assert.That(early.Select(t => t.TimeMs), Is.EqualTo(new long[] { 200, 400, 600 }), "generated at 800 and 1000: still in flight");
            Assert.That(later.Select(t => t.TimeMs), Is.EqualTo(new long[] { 800, 1000 }), "1200 is generated at 1200 and due at 1500");
        }

        [Test]
        public void ADropoutLosesTheNotificationsInsideIt()
        {
            var clock = new ManualClock();
            var bike = new SimulatedBike(clock, new XorShiftRandom(1));
            bike.SetPedalInput(85.0, 0.0);
            bike.AddDropout(2000, 1000);

            var times = new List<long>();
            for (int i = 0; i < 250; i++)
            {
                clock.Advance(20);
                bike.Update();
                times.AddRange(ReadAll(bike).Select(t => t.TimeMs));
            }

            Assert.That(times.Where(t => t >= 2000 && t < 3000), Is.Empty);
            Assert.That(times.Count, Is.EqualTo(25 - 5));
            Assert.That(bike.DropoutLostCount, Is.EqualTo(5));
            Assert.That(bike.IsInDropout(2999), Is.True);
            Assert.That(bike.IsInDropout(3000), Is.False);
        }

        [Test]
        public void LinkLossIsSeeded()
        {
            int Delivered(ulong seed)
            {
                var clock = new ManualClock();
                var bike = new SimulatedBike(clock, new XorShiftRandom(seed)) { LinkConditions = new NetworkConditions(0, 0, 0.5) };
                bike.SetPedalInput(85.0, 0.0);
                clock.Advance(100000);
                bike.Update();
                Assert.That(bike.LinkLostCount + ReadAll(bike).Count, Is.EqualTo(500));
                return (int)(500 - bike.LinkLostCount);
            }

            Assert.That(Delivered(8), Is.EqualTo(Delivered(8)));
            Assert.That(Delivered(8), Is.InRange(250 - 56, 250 + 56));
        }

        [Test]
        public void TheVirtualRiderDrivesTheBikeAndReportsHeartRateOncePerSecond()
        {
            var clock = new ManualClock();
            var rider = new VirtualRider(new SteadyPowerProfile(180.0), new XorShiftRandom(12), new VirtualRiderOptions { FtpW = 240.0 });
            var bike = new SimulatedBike(clock, new XorShiftRandom(13), rider);
            bike.SetSimulation(new IndoorBikeSimulationParameters(0.0, 2.0, 0.004, 0.51));

            for (int i = 0; i < 120; i++)
            {
                clock.Advance(1000);
                bike.Update();
            }

            List<SimulatedBikeTelemetry> notes = ReadAll(bike);
            var heartRates = new List<HeartRateSample>();
            while (bike.TryReadHeartRate(out HeartRateSample sample))
            {
                heartRates.Add(sample);
            }

            Assert.Multiple(() =>
            {
                Assert.That(notes.Count, Is.EqualTo(600));
                Assert.That(notes.Skip(100).Select(n => n.PowerW), Is.All.InRange(170, 190), "the rider's 180 W, with 2 % variability");
                Assert.That(notes.Last().SpeedMps, Is.GreaterThan(5.0));
                Assert.That(heartRates.Select(h => h.TimeMs), Is.EqualTo(Enumerable.Range(1, 120).Select(i => i * 1000L)));
                Assert.That(heartRates.Last().Bpm, Is.GreaterThan(heartRates.First().Bpm + 40), "the heart rate rose towards its steady state");
            });
        }

        [Test]
        public void CommandsReachTheModel()
        {
            var clock = new ManualClock();
            var bike = new SimulatedBike(clock, new XorShiftRandom(1));

            Assert.That(bike.SetTargetPower(220), Is.True);
            Assert.That(bike.Model.ErgTargetPowerW, Is.EqualTo(220));
            Assert.That(bike.SetResistanceLevel(7), Is.True);
            Assert.That(bike.Model.BasicResistanceLevel, Is.EqualTo(7));
            Assert.That(bike.Shift(3), Is.EqualTo(3));
            bike.SetRaceMode(false);
            Assert.That(bike.Model.RaceMode, Is.False);
            bike.SetRiderMass(68.0, 8.0);
            Assert.That(bike.Model.TotalMassKg, Is.EqualTo(76.0));
        }

        private static List<SimulatedBikeTelemetry> ReadAll(SimulatedBike bike)
        {
            var notes = new List<SimulatedBikeTelemetry>();
            while (bike.TryReadTelemetry(out SimulatedBikeTelemetry telemetry))
            {
                notes.Add(telemetry);
            }

            return notes;
        }
    }
}
