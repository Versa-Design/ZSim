#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    /// <summary>The temporary per-rider changes behind the boosts.</summary>
    [TestFixture]
    public class RiderModifiersTests
    {
        private const double Dt = 0.02;

        private static RiderDynamics NewRider()
        {
            return new RiderDynamics(RidePhysicsConfig.Default, RiderSetup.Reference);
        }

        private static void Ride(RiderDynamics rider, RiderInputs inputs, double seconds)
        {
            int steps = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                rider.Step(Dt, inputs);
            }
        }

        [Test]
        public void NoModifiersChangeNothingBitForBit()
        {
            RiderDynamics plain = NewRider();
            RiderDynamics neutral = NewRider();
            neutral.SetModifiers(new RiderModifiers(riderMassFactor: 0.9, cdaFactor: 0.75, bonusSpeedMps: 3.0));
            neutral.SetModifiers(RiderModifiers.None);
            RiderDynamics spelledOut = NewRider();
            spelledOut.SetModifiers(new RiderModifiers(1.0, 0.0, 1.0, 1.0, 0.0, 0.0));
            for (int i = 0; i < 20000; i++)
            {
                var inputs = new RiderInputs
                {
                    PedalPowerW = 180.0 + (90.0 * Math.Sin(i / 300.0)),
                    GradePercent = 4.0 * Math.Sin(i / 900.0),
                    DraftSaving = i % 2000 < 700 ? 0.25 : 0.0,
                };
                plain.Step(Dt, inputs);
                neutral.Step(Dt, inputs);
                spelledOut.Step(Dt, inputs);
            }

            Assert.Multiple(() =>
            {
                Assert.That(default(RiderModifiers).IsNone, Is.True);
                Assert.That(new RiderModifiers().Equals(RiderModifiers.None), Is.True);
                Assert.That(neutral.SpeedMps, Is.EqualTo(plain.SpeedMps), "exactly, not within a tolerance");
                Assert.That(neutral.DistanceM, Is.EqualTo(plain.DistanceM));
                Assert.That(spelledOut.SpeedMps, Is.EqualTo(plain.SpeedMps));
                Assert.That(spelledOut.DistanceM, Is.EqualTo(plain.DistanceM));
                Assert.That(neutral.ModifiedMassKg, Is.EqualTo(plain.TotalMassKg));
                Assert.That(neutral.CdaWithoutDraftM2, Is.EqualTo(plain.RiderCdaM2));
            });
        }

        [Test]
        public void TheRiderMassFactorLightensTheRiderButNotTheBikeOrTheCda()
        {
            RiderDynamics rider = NewRider();
            rider.SetModifiers(new RiderModifiers(riderMassFactor: 0.9));
            RiderDynamics plain = NewRider();
            var climb = new RiderInputs { PedalPowerW = 250.0, GradePercent = 8.0 };
            Ride(rider, climb, 120.0);
            Ride(plain, climb, 120.0);

            Assert.Multiple(() =>
            {
                Assert.That(rider.ModifiedMassKg, Is.EqualTo(83.0 - 7.5).Within(1e-9), "75 kg rider minus 10 %, the 8 kg bike unchanged");
                Assert.That(rider.TotalMassKg, Is.EqualTo(83.0), "the setup itself is untouched");
                Assert.That(rider.RiderCdaM2, Is.EqualTo(plain.RiderCdaM2), "no body-factor change");
                Assert.That(rider.SpeedMps, Is.GreaterThan(plain.SpeedMps * 1.05), "a lighter rider climbs faster");
            });
        }

        [Test]
        public void ExtraMassMakesADescentFaster()
        {
            RiderDynamics rider = NewRider();
            rider.SetModifiers(new RiderModifiers(extraMassKg: 41.5));
            RiderDynamics plain = NewRider();
            var descent = new RiderInputs { PedalPowerW = 0.0, GradePercent = -6.0 };
            Ride(rider, descent, 180.0);
            Ride(plain, descent, 180.0);

            Assert.Multiple(() =>
            {
                Assert.That(rider.ModifiedMassKg, Is.EqualTo(124.5).Within(1e-9));
                Assert.That(rider.SpeedMps, Is.GreaterThan(plain.SpeedMps * 1.15), "terminal speed grows with the square root of the mass");
            });
        }

        [Test]
        public void TheCdaFactorReachesTheCdaTheTrainerIsToldAbout()
        {
            RiderDynamics rider = NewRider();
            rider.SetModifiers(new RiderModifiers(cdaFactor: 0.75));
            RiderDynamics plain = NewRider();
            var flat = new RiderInputs { PedalPowerW = 250.0 };
            Ride(rider, flat, 240.0);
            Ride(plain, flat, 240.0);

            Assert.Multiple(() =>
            {
                Assert.That(rider.CdaWithoutDraftM2, Is.EqualTo(0.75 * plain.RiderCdaM2).Within(1e-12));
                Assert.That(rider.CdaEffectiveM2, Is.EqualTo(0.75 * plain.RiderCdaM2).Within(1e-12));
                Assert.That(rider.SpeedMps, Is.GreaterThan(plain.SpeedMps * 1.07));
            });
        }

        [Test]
        public void TheDraftFactorScalesTheSavingUpToTheRaisedCap()
        {
            double cap = RidePhysicsConfig.Default.DraftBunchCap;
            RiderDynamics rider = NewRider();
            rider.SetModifiers(new RiderModifiers(draftFactor: 1.5, draftCapBonus: 0.15));
            rider.Step(Dt, new RiderInputs { PedalPowerW = 200.0, DraftSaving = 0.30 });
            double oneWheel = rider.DraftSaving;
            rider.Step(Dt, new RiderInputs { PedalPowerW = 200.0, DraftSaving = cap });
            double bunch = rider.DraftSaving;
            rider.Step(Dt, new RiderInputs { PedalPowerW = 200.0, DraftSaving = 0.0 });
            double alone = rider.DraftSaving;

            RiderDynamics noBonus = NewRider();
            noBonus.SetModifiers(new RiderModifiers(draftFactor: 1.5));
            noBonus.Step(Dt, new RiderInputs { PedalPowerW = 200.0, DraftSaving = cap });

            Assert.Multiple(() =>
            {
                Assert.That(oneWheel, Is.EqualTo(0.45).Within(1e-12));
                Assert.That(bunch, Is.EqualTo(cap + 0.15).Within(1e-12), "capped at the raised cap");
                Assert.That(alone, Is.EqualTo(0.0), "no wheel, no help");
                Assert.That(noBonus.DraftSaving, Is.EqualTo(cap).Within(1e-12), "without the bonus the plain cap holds");
            });
        }

        [Test]
        public void BonusSpeedMovesTheRiderWithoutTouchingThePhysics()
        {
            RiderDynamics rider = NewRider();
            RiderDynamics plain = NewRider();
            var climb = new RiderInputs { PedalPowerW = 200.0, GradePercent = 6.0 };
            Ride(rider, climb, 240.0);
            Ride(plain, climb, 240.0);
            double before = rider.DistanceM;
            rider.SetModifiers(new RiderModifiers(bonusSpeedMps: 12.0 / 3.6));
            Ride(rider, climb, 10.0);
            Ride(plain, climb, 10.0);

            Assert.Multiple(() =>
            {
                Assert.That(rider.PhysicalSpeedMps, Is.EqualTo(plain.SpeedMps), "the forces see the plain speed, bit for bit");
                Assert.That(rider.SpeedMps, Is.EqualTo(plain.SpeedMps + (12.0 / 3.6)).Within(1e-12), "the reported speed carries the bonus");
                Assert.That(rider.DistanceM - before, Is.EqualTo((plain.DistanceM - before) + (10.0 * 12.0 / 3.6)).Within(1e-6), "and so does the distance");
                Assert.That(rider.PedalPowerW, Is.EqualTo(200.0), "the rider's own watts");
            });

            rider.SetModifiers(RiderModifiers.None);
            Assert.That(rider.SpeedMps, Is.EqualTo(plain.SpeedMps), "nothing stored once it ends");
        }

        [Test]
        public void TheModifiersSurviveAChangeOfPosition()
        {
            RiderDynamics rider = NewRider();
            rider.SetModifiers(new RiderModifiers(riderMassFactor: 0.9, cdaFactor: 0.75));
            rider.Configure(RiderSetup.Reference.WithPosition(RidingPosition.RoadDrops));
            var drops = new RiderDynamics(RidePhysicsConfig.Default, RiderSetup.Reference.WithPosition(RidingPosition.RoadDrops));

            Assert.Multiple(() =>
            {
                Assert.That(rider.ModifiedMassKg, Is.EqualTo(75.5).Within(1e-9));
                Assert.That(rider.CdaWithoutDraftM2, Is.EqualTo(0.75 * drops.RiderCdaM2).Within(1e-12));
            });
        }

        [Test]
        public void ValuesThatWouldBreakThePhysicsAreRefused()
        {
            Assert.Multiple(() =>
            {
                Assert.That(() => new RiderModifiers(riderMassFactor: 0.0), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(() => new RiderModifiers(cdaFactor: -1.0), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(() => new RiderModifiers(extraMassKg: -5.0), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(() => new RiderModifiers(draftFactor: double.NaN), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(() => new RiderModifiers(draftCapBonus: -0.1), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(() => new RiderModifiers(bonusSpeedMps: double.PositiveInfinity), Throws.TypeOf<ArgumentOutOfRangeException>());
            });
        }
    }
}
