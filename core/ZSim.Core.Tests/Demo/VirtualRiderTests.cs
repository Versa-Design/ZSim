#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Demo
{
    [TestFixture]
    public class VirtualRiderTests
    {
        [Test]
        public void HeartRateFollowsPowerWithA30SecondLag()
        {
            var model = new HeartRateModel(ftpW: 250.0, restingBpm: 60.0, maxBpm: 190.0, tauS: 30.0);
            double target = model.SteadyStateBpm(250.0);
            for (int i = 0; i < 1500; i++)
            {
                model.Update(250.0, 0.02);
            }

            double afterTau = model.HeartRateBpm;
            for (int i = 0; i < 6000; i++)
            {
                model.Update(250.0, 0.02);
            }

            Assert.Multiple(() =>
            {
                Assert.That(target, Is.EqualTo(60.0 + (130.0 * 0.9)).Within(1e-9), "at FTP: 90 % of the reserve");
                Assert.That(afterTau, Is.EqualTo(60.0 + ((target - 60.0) * (1.0 - Math.Exp(-1.0)))).Within(1e-6), "63.2 % after one time constant");
                Assert.That(model.HeartRateBpm, Is.EqualTo(target).Within(0.01 * (target - 60.0)), "settled after five");
                Assert.That(HeartRateModel.IntensityResponse(0.0), Is.EqualTo(0.0));
                Assert.That(HeartRateModel.IntensityResponse(2.0), Is.EqualTo(1.0));
                Assert.That(HeartRateModel.IntensityResponse(0.5), Is.LessThan(HeartRateModel.IntensityResponse(0.8)));
            });
        }

        [Test]
        public void IntervalsAlternateOnAndOff()
        {
            var intervals = new IntervalsProfile(300.0, 30.0, 100.0, 60.0, repeats: 2);

            Assert.Multiple(() =>
            {
                Assert.That(intervals.PowerAt(10.0, 0.02), Is.EqualTo(300.0));
                Assert.That(intervals.PowerAt(45.0, 0.02), Is.EqualTo(100.0));
                Assert.That(intervals.PowerAt(100.0, 0.02), Is.EqualTo(300.0));
                Assert.That(intervals.PowerAt(150.0, 0.02), Is.EqualTo(100.0));
                Assert.That(intervals.PowerAt(185.0, 0.02), Is.EqualTo(100.0), "after the repeats: off");
                Assert.That(new SteadyPowerProfile(180.0).PowerAt(1234.0, 0.02), Is.EqualTo(180.0));
            });
        }

        [Test]
        public void SprinterSurgesAreRandomButReplayable()
        {
            List<double> Run(ulong seed, out int surges)
            {
                var profile = new SprinterProfile(200.0, 700.0, meanGapS: 30.0, surgeDurationS: 8.0, new XorShiftRandom(seed));
                var powers = new List<double>();
                for (int i = 1; i <= 30000; i++)
                {
                    powers.Add(profile.PowerAt(i * 0.02, 0.02));
                }

                surges = profile.SurgeCount;
                return powers;
            }

            List<double> a = Run(5, out int surgesA);
            List<double> b = Run(5, out _);
            List<double> c = Run(6, out _);

            Assert.Multiple(() =>
            {
                Assert.That(b, Is.EqualTo(a));
                Assert.That(c, Is.Not.EqualTo(a));
                Assert.That(surgesA, Is.InRange(8, 25), "about one surge per 38 s over 600 s");
                Assert.That(a.Distinct(), Is.EquivalentTo(new[] { 200.0, 700.0 }));
            });
        }

        [Test]
        public void FollowTargetRespondsLikeAPersonAndMirrorIsExact()
        {
            var follow = new FollowTargetProfile(t => t < 10.0 ? 150.0 : 250.0, responseS: 2.0);
            double at10 = 0.0;
            double at20 = 0.0;
            for (int i = 1; i <= 1000; i++)
            {
                double p = follow.PowerAt(i * 0.02, 0.02);
                if (i == 499)
                {
                    at10 = p;
                }

                at20 = p;
            }

            double source = 321.0;
            var mirrorRider = new VirtualRider(new MirrorProfile(() => source), new XorShiftRandom(1), new VirtualRiderOptions { PowerNoiseFraction = 0.05 });
            VirtualRiderOutput mirrored = mirrorRider.Update(0.02, Erg());

            Assert.Multiple(() =>
            {
                Assert.That(at10, Is.EqualTo(150.0 * (1.0 - Math.Exp(-9.98 / 2.0))).Within(0.01), "from 0 W with a 2 s response");
                Assert.That(at20, Is.EqualTo(250.0 - (100.0 * Math.Exp(-10.0 / 2.0))).Within(0.05));
                Assert.That(mirrored.PowerW, Is.EqualTo(321.0), "mirrored power gets no human noise");
            });
        }

        [Test]
        public void ThePreferredCadenceIsDrawnBetween85And95()
        {
            for (ulong seed = 0; seed < 50; seed++)
            {
                var rider = new VirtualRider(new SteadyPowerProfile(180.0), new XorShiftRandom(seed));
                Assert.That(rider.PreferredCadenceRpm, Is.InRange(85.0, 95.0));
            }

            var fixedRider = new VirtualRider(new SteadyPowerProfile(180.0), new XorShiftRandom(1), new VirtualRiderOptions { PreferredCadenceRpm = 88.0 });
            Assert.That(fixedRider.PreferredCadenceRpm, Is.EqualTo(88.0));
        }

        [Test]
        public void InSimulationModeCadenceTimesRatioTracksTheRoadSpeed()
        {
            var clock = new ManualClock();
            var rider = new VirtualRider(new SteadyPowerProfile(200.0), new XorShiftRandom(3), new VirtualRiderOptions { PreferredCadenceRpm = 90.0 });
            var bike = new SimulatedBike(clock, new XorShiftRandom(4), rider);
            bike.SetSimulation(new ZSim.Core.Protocol.Ftms.IndoorBikeSimulationParameters(0.0, 0.0, 0.004, 0.51));

            clock.Advance(180000);
            bike.Update();

            SimulatedBikeModel model = bike.Model;
            double legSpeed = rider.CadenceRpm * model.GearRatio * SimulatedBikeModel.WheelCircumferenceM / 60.0;
            Assert.Multiple(() =>
            {
                Assert.That(legSpeed, Is.EqualTo(model.ModelSpeedMps).Within(0.03 * model.ModelSpeedMps), "the legs follow the road through the gear");
                Assert.That(rider.CadenceRpm, Is.InRange(90.0 - 8.0 - 2.0, 90.0 + 8.0 + 2.0), "shifted into the preferred band");
                Assert.That(rider.ShiftCount, Is.GreaterThan(5), "it shifted up from the lowest gear");
                Assert.That(model.GearIndex, Is.InRange(12, 14));
            });
        }

        [Test]
        public void InErgModeTheRiderSpinsAtItsPreferredCadence()
        {
            var rider = new VirtualRider(new SteadyPowerProfile(150.0), new XorShiftRandom(9), new VirtualRiderOptions { PreferredCadenceRpm = 92.0 });
            var cadences = new List<double>();
            for (int i = 0; i < 5000; i++)
            {
                cadences.Add(rider.Update(0.02, Erg()).CadenceRpm);
            }

            Assert.That(cadences.Average(), Is.EqualTo(92.0).Within(1.0));
            Assert.That(cadences, Is.All.InRange(92.0 - 1.6, 92.0 + 1.6));
        }

        [Test]
        public void NoPowerMeansNoPedalling()
        {
            var rider = new VirtualRider(new IntervalsProfile(250.0, 10.0, 0.0, 10.0), new XorShiftRandom(2));
            VirtualRiderOutput on = rider.Update(5.0, Erg());
            VirtualRiderOutput off = rider.Update(10.0, Erg());

            Assert.That(on.CadenceRpm, Is.GreaterThan(0.0));
            Assert.That(off.CadenceRpm, Is.EqualTo(0.0));
            Assert.That(off.PowerW, Is.EqualTo(0.0));
        }

        private static VirtualRiderObservation Erg()
        {
            return new VirtualRiderObservation(ZycleBikeMode.Power, 8.0, 2.0, 8, 20, 11.0, 200.0);
        }
    }
}
