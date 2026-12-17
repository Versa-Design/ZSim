#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Demo
{
    [TestFixture]
    public class SimulatedBikeModelTests
    {
        private const double C = SimulatedBikeModel.WheelCircumferenceM;
        private const double G = SimulatedBikeModel.Gravity;

        [Test]
        public void ItStartsInBasicModeOnItsEasiestGear()
        {
            var bike = new SimulatedBikeModel();

            Assert.Multiple(() =>
            {
                Assert.That(bike.Mode, Is.EqualTo(ZycleBikeMode.BasicResistance));
                Assert.That(bike.ResistanceLevel, Is.EqualTo(2));
                Assert.That(bike.GearIndex, Is.EqualTo(0));
                Assert.That(bike.GearRatio, Is.EqualTo(0.65));
                Assert.That(bike.GearTable.Count, Is.EqualTo(20));
                Assert.That(bike.GearTable[19].Ratio, Is.EqualTo(5.60));
                Assert.That(bike.TotalMassKg, Is.EqualTo(85.0));
                Assert.That(bike.AeroK, Is.EqualTo(0.196));
                Assert.That(bike.RollingResistance, Is.EqualTo(0.004));
                Assert.That(bike.RaceMode, Is.True);
                Assert.That(C, Is.EqualTo(2.1));
            });
        }

        [Test]
        public void SimulationOperandsAreConvertedFromTheirWireUnits()
        {
            var raw = new SimulatedBikeModel();
            var wire = new SimulatedBikeModel();
            raw.SetSimulation(-1500, 500, 51, 51);
            wire.SetSimulation(new IndoorBikeSimulationParameters(-1.5, 5.0, 0.0051, 0.51));

            Assert.Multiple(() =>
            {
                Assert.That(raw.Mode, Is.EqualTo(ZycleBikeMode.Simulation));
                Assert.That(raw.WindSpeedMps, Is.EqualTo(-1.5).Within(1e-12));
                Assert.That(raw.GradePercent, Is.EqualTo(5.0).Within(1e-12));
                Assert.That(raw.RollingResistance, Is.EqualTo(0.0051).Within(1e-12));
                Assert.That(raw.AeroK, Is.EqualTo(0.5 * 0.51).Within(1e-12), "K = 0.5 x Cw x 0.01");
                Assert.That(wire.WindSpeedMps, Is.EqualTo(raw.WindSpeedMps));
                Assert.That(wire.GradePercent, Is.EqualTo(raw.GradePercent));
                Assert.That(wire.RollingResistance, Is.EqualTo(raw.RollingResistance));
                Assert.That(wire.AeroK, Is.EqualTo(raw.AeroK));
            });
        }

        [Test]
        public void TheRoadForceIsGravityPlusAirPlusRolling()
        {
            var bike = new SimulatedBikeModel();
            bike.SetSimulation(0, 0, 40, 51);
            double flat = bike.RoadForceAt(10.0);
            bike.SetSimulation(2000, 800, 40, 51);
            double theta = Math.Atan(0.08);
            double climbingIntoWind = bike.RoadForceAt(5.0);

            Assert.That(flat, Is.EqualTo((0.255 * 100.0) + (0.004 * 85.0 * G)).Within(1e-9));
            Assert.That(climbingIntoWind, Is.EqualTo((85.0 * G * Math.Sin(theta)) + (0.255 * 49.0) + (Math.Cos(theta) * 0.004 * 85.0 * G)).Within(1e-9));
        }

        [Test]
        public void ErgHoldsTheTargetWhateverTheCadence()
        {
            var bike = new SimulatedBikeModel();
            Assert.That(bike.SetTargetPower(200), Is.True);
            var notified = new List<SimulatedBikeTelemetry>();
            for (int ms = 0; ms < 40000; ms += 20)
            {
                double cadence = ms < 5000 ? 80.0 : 70.0 + (30.0 * Math.Min(1.0, (ms - 5000) / 30000.0));
                bike.SetPedalInput(cadence, 50.0);
                bike.Advance(20);
                Drain(bike, notified);
            }

            Assert.Multiple(() =>
            {
                Assert.That(bike.Mode, Is.EqualTo(ZycleBikeMode.Power));
                Assert.That(notified.Where(n => n.TimeMs >= 3000 && n.TimeMs <= 5000).Select(n => n.PowerW), Is.All.EqualTo(200), "steady cadence: exactly the target");
                Assert.That(notified.Where(n => n.TimeMs > 6000).Select(n => n.PowerW), Is.All.InRange(195, 205), "cadence 70 to 100 rpm: the target holds");
                Assert.That(notified.Last().TargetPowerW, Is.EqualTo(200));
                Assert.That(notified.Last().CadenceRpm, Is.EqualTo(100));
            });
        }

        [Test]
        public void ErgOutputStopsWithThePedals()
        {
            var bike = new SimulatedBikeModel();
            bike.SetTargetPower(250);
            bike.SetPedalInput(90.0, 0.0);
            bike.Advance(5000);
            bike.SetPedalInput(0.0, 0.0);
            bike.Advance(400);

            Assert.That(bike.PowerW, Is.EqualTo(0.0));
            Assert.That(bike.IsStopped, Is.True);
        }

        [Test]
        public void GradeRaisesTheTargetPower()
        {
            // Gear 13 (2.84) at 90 rpm pedals at about the speed 200 W holds on the flat.
            var bike = new SimulatedBikeModel();
            bike.SetSimulation(0, 0, 40, 51);
            bike.SetGearIndex(13);
            bike.SetPedalInput(90.0, 200.0);
            bike.Advance(60000);
            double flatTarget = bike.TargetPowerW;
            double pedalSpeed = bike.PedalSpeedMps;
            Assert.That(flatTarget, Is.EqualTo(200.0).Within(40.0), "on the flat the target is about the power ridden");

            bike.SetSimulation(0, 500, 40, 51);
            bike.Advance(SimulatedBikeModel.ControlPeriodMs);

            double expectedRise = 85.0 * G * Math.Sin(Math.Atan(0.05)) * pedalSpeed;
            Assert.That(bike.TargetPowerW - flatTarget, Is.EqualTo(expectedRise).Within(0.05 * expectedRise), "the gravity force felt through the gear");
            Assert.That(bike.TargetPowerW, Is.GreaterThan(flatTarget + 250.0));
        }

        [Test]
        public void AShiftChangesThePedalSpeedAndTheResistanceAtOnce()
        {
            var bike = new SimulatedBikeModel();
            bike.SetSimulation(0, 0, 40, 51);
            bike.SetGearIndex(13);
            bike.SetPedalInput(90.0, 200.0);
            bike.Advance(60000);
            double pedalBefore = bike.PedalSpeedMps;
            double targetBefore = bike.TargetPowerW;
            double roadForce = bike.RoadForceN;
            int levelBefore = bike.ResistanceLevel;

            int gear = bike.Shift(2);
            double pedalAfter = bike.PedalSpeedMps;
            double targetAfter = bike.TargetPowerW;
            bike.Advance(2000);

            Assert.Multiple(() =>
            {
                Assert.That(pedalBefore, Is.EqualTo(C * 90.0 * 2.84 / 60.0).Within(1e-12));
                Assert.That(gear, Is.EqualTo(15));
                Assert.That(bike.GearRatio, Is.EqualTo(3.56));
                Assert.That(pedalAfter, Is.EqualTo(C * 90.0 * 3.56 / 60.0).Within(1e-12));
                Assert.That(targetAfter - targetBefore, Is.EqualTo(roadForce * (pedalAfter - pedalBefore)).Within(1e-9), "the road load steps with the gear at once, before the next step");
                Assert.That(bike.ResistanceLevel, Is.GreaterThan(levelBefore));
                Assert.That(bike.Shift(-50), Is.EqualTo(0));
                Assert.That(bike.Shift(50), Is.EqualTo(19));
                Assert.That(bike.SetGearIndex(20), Is.False);
            });
        }

        [Test]
        public void SteadyPowerConvergesToTheSpeedWherePowerBalancesTheRoad()
        {
            var bike = new SimulatedBikeModel();
            bike.SetSimulation(0, 0, 40, 51);
            bike.SetGearIndex(9);
            bike.SetPedalInput(90.0, 200.0);
            bike.Advance(180000);

            double lo = 1.0;
            double hi = 30.0;
            for (int i = 0; i < 100; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (bike.RoadForceAt(mid) * mid > 200.0)
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                }
            }

            Assert.That(bike.ModelSpeedMps, Is.EqualTo(lo).Within(0.01 * lo));
            Assert.That(bike.SpeedMps, Is.EqualTo(bike.ModelSpeedMps), "the bike reports the model speed in simulation mode");
        }

        [Test]
        public void AStandingStartIsFinite()
        {
            // The drive force is P / v; from rest v counts as 2 m/s, so 1500 W push with 750 N, not with infinity.
            var bike = new SimulatedBikeModel();
            bike.SetSimulation(0, 0, 40, 51);
            bike.SetGearIndex(19);
            bike.SetPedalInput(120.0, 1500.0);
            double atRest = bike.RoadForceAt(0.0);

            bike.Advance(SimulatedBikeModel.ControlPeriodMs);

            Assert.That(bike.AccelerationMps2, Is.EqualTo((750.0 - atRest) / 85.0).Within(1e-9));
            double previous = bike.ModelSpeedMps;
            for (int i = 0; i < 50; i++)
            {
                bike.Advance(SimulatedBikeModel.ControlPeriodMs);
                Assert.That(bike.ModelSpeedMps, Is.GreaterThan(previous).And.LessThan(30.0));
                previous = bike.ModelSpeedMps;
            }
        }

        [Test]
        public void WithoutCadenceTheBikeCoastsUntilBelowHalfAMetrePerSecondThenStops()
        {
            var bike = new SimulatedBikeModel();
            bike.SetSimulation(0, 0, 40, 51);
            bike.SetGearIndex(12);
            bike.SetPedalInput(90.0, 250.0);
            bike.Advance(60000);
            Assert.That(bike.ModelSpeedMps, Is.GreaterThan(8.0));

            bike.SetPedalInput(0.0, 0.0);
            var speeds = new List<double>();
            var coasting = new List<bool>();
            for (int i = 0; i < 2000 && !bike.IsStopped; i++)
            {
                bike.Advance(SimulatedBikeModel.ControlPeriodMs);
                speeds.Add(bike.ModelSpeedMps);
                coasting.Add(bike.IsCoasting);
                Assert.That(bike.TargetPowerW, Is.EqualTo(0.0), "coasting: the pedals are unloaded");
                Assert.That(bike.PowerW, Is.EqualTo(0.0));
            }

            int stop = speeds.IndexOf(0.0);
            double elapsedAtStop = bike.ElapsedTimeS;
            bike.Advance(5000);

            Assert.Multiple(() =>
            {
                Assert.That(stop, Is.GreaterThan(10), "it rolls on for a while");
                Assert.That(speeds.Take(stop), Is.Ordered.Descending, "the road forces slow it monotonically");
                Assert.That(speeds.Take(stop), Is.All.GreaterThanOrEqualTo(0.5), "still rolling while at or above 0.5 m/s");
                Assert.That(speeds[stop - 1], Is.LessThan(0.6), "it stops as soon as it would roll slower than 0.5 m/s");
                Assert.That(coasting.Take(stop), Is.All.True);
                Assert.That(bike.ModelSpeedMps, Is.EqualTo(0.0));
                Assert.That(bike.ElapsedTimeS, Is.EqualTo(elapsedAtStop), "elapsed time counts only while pedalling or coasting");
            });
        }

        [Test]
        public void BasicModeMapsTheLevelToACrankTorque()
        {
            var bike = new SimulatedBikeModel();
            Assert.That(bike.SetResistanceLevel(10), Is.True);
            bike.SetPedalInput(90.0, 0.0);
            bike.Advance(5000);

            double torque = 3.0 + (4.0 * 10);
            Assert.That(bike.PowerW, Is.EqualTo(torque * 90.0 * 2.0 * Math.PI / 60.0).Within(0.5));
            Assert.That(bike.ResistanceLevel, Is.EqualTo(10));
            Assert.That(bike.SpeedMps, Is.EqualTo(C * 90.0 * 0.65 / 60.0).Within(1e-12), "outside simulation mode: the pedal speed in the engaged gear");
        }

        [Test]
        public void EnteringSimulationSeedsTheSpeedFromThePedalSpeed()
        {
            var bike = new SimulatedBikeModel();
            bike.SetPedalInput(90.0, 150.0);
            bike.Advance(1000);
            double pedal = bike.PedalSpeedMps;

            bike.SetSimulation(0, 0, 40, 51);

            Assert.That(pedal, Is.GreaterThan(0.0));
            Assert.That(bike.ModelSpeedMps, Is.EqualTo(pedal));
        }

        [Test]
        public void OutOfRangeCommandsAreRefused()
        {
            var bike = new SimulatedBikeModel();

            Assert.Multiple(() =>
            {
                Assert.That(bike.SetTargetPower(2001), Is.False);
                Assert.That(bike.SetTargetPower(-1), Is.False);
                Assert.That(bike.SetResistanceLevel(21), Is.False);
                Assert.That(bike.Mode, Is.EqualTo(ZycleBikeMode.BasicResistance), "a refused command changes nothing");
                Assert.That(bike.SetTargetPower(2000), Is.True);
                Assert.Throws<ArgumentOutOfRangeException>(() => bike.SetPedalInput(-1.0, 0.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => bike.SetRiderMass(10.0, 10.0));
            });
        }

        [Test]
        public void RaceModeNotifiesAt5HertzOtherwiseAt1Hertz()
        {
            var race = new SimulatedBikeModel();
            var normal = new SimulatedBikeModel(new SimulatedBikeOptions { RaceMode = false });
            var raceNotes = new List<SimulatedBikeTelemetry>();
            var normalNotes = new List<SimulatedBikeTelemetry>();
            for (int ms = 0; ms < 10000; ms += 20)
            {
                race.Advance(20);
                normal.Advance(20);
                Drain(race, raceNotes);
                Drain(normal, normalNotes);
            }

            Assert.Multiple(() =>
            {
                Assert.That(raceNotes.Count, Is.EqualTo(50));
                Assert.That(normalNotes.Count, Is.EqualTo(10));
                Assert.That(raceNotes.Select(n => n.TimeMs), Is.EqualTo(Enumerable.Range(1, 50).Select(i => i * 200L)));
                Assert.That(normalNotes.Select(n => n.TimeMs), Is.EqualTo(Enumerable.Range(1, 10).Select(i => i * 1000L)));
            });

            race.SetRaceMode(false);
            raceNotes.Clear();
            race.Advance(5000);
            Drain(race, raceNotes);
            Assert.That(raceNotes.Select(n => n.TimeMs), Is.EqualTo(new long[] { 11000, 12000, 13000, 14000, 15000 }));
        }

        [Test]
        public void NotificationsCarryTheGearAsTheZycleServiceReportsIt()
        {
            var bike = new SimulatedBikeModel();
            bike.SetSimulation(0, 0, 40, 51);
            bike.SetGearIndex(6);
            bike.SetPedalInput(90.0, 250.0);
            bike.Advance(200);
            bike.TryDequeueTelemetry(out SimulatedBikeTelemetry note);

            Assert.Multiple(() =>
            {
                Assert.That(note.Mode, Is.EqualTo(ZycleBikeMode.Simulation));
                Assert.That(note.RingIndex, Is.EqualTo(1));
                Assert.That(note.SprocketIndex, Is.EqualTo(7), "ratio 1.28 is ring 1, sprocket 7");
                Assert.That(note.GearRatio, Is.EqualTo(1.28));
                Assert.That(note.PowerW, Is.EqualTo(250));
                Assert.That(note.CadenceRpm, Is.EqualTo(90));
            });
        }

        private static void Drain(SimulatedBikeModel bike, List<SimulatedBikeTelemetry> into)
        {
            while (bike.TryDequeueTelemetry(out SimulatedBikeTelemetry telemetry))
            {
                into.Add(telemetry);
            }
        }
    }
}
