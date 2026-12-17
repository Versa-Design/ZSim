#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    [TestFixture]
    public class RidePhysicsConfigTests
    {
        [Test]
        public void DefaultsAreTheAppendixBValues()
        {
            RidePhysicsConfig c = RidePhysicsConfig.Default;

            Assert.Multiple(() =>
            {
                Assert.That(c.GravityMps2, Is.EqualTo(9.81), "g");
                Assert.That(c.SeaLevelAirDensityKgM3, Is.EqualTo(1.225), "rho0");
                Assert.That(c.AirDensityScaleHeightM, Is.EqualTo(8500.0), "scale height");
                Assert.That(c.DrivetrainEfficiency, Is.EqualTo(0.975), "eta");
                Assert.That(c.WheelInertiaMassKg, Is.EqualTo(0.9), "wheel inertia");
                Assert.That(c.BodyReferenceHeightM, Is.EqualTo(1.80));
                Assert.That(c.BodyHeightExponent, Is.EqualTo(0.725));
                Assert.That(c.BodyReferenceMassKg, Is.EqualTo(75.0));
                Assert.That(c.BodyMassExponent, Is.EqualTo(0.425));
                Assert.That(c.WheelCdaFactor(WheelSet.Aero50mm), Is.EqualTo(0.99).Within(1e-12));
                Assert.That(c.WheelCdaFactor(WheelSet.Aero80mm), Is.EqualTo(0.98).Within(1e-12));
                Assert.That(c.WheelCdaFactor(WheelSet.Disc), Is.EqualTo(0.97).Within(1e-12));
                Assert.That(c.HelmetCdaFactor(true), Is.EqualTo(0.98).Within(1e-12));
                Assert.That(c.WetCrrMultiplier, Is.EqualTo(1.10));
                Assert.That(c.DraftSingleWheelMax, Is.EqualTo(0.33));
                Assert.That(c.DraftStackingFactor, Is.EqualTo(0.75));
                Assert.That(c.DraftBunchCap, Is.EqualTo(0.50));
                Assert.That(c.DraftMinGapM, Is.EqualTo(0.6));
                Assert.That(c.DraftMaxGapM, Is.EqualTo(8.0));
                Assert.That(c.DraftMaxLateralOffsetM, Is.EqualTo(0.8));
                Assert.That(c.SupertuckCdaFactor, Is.EqualTo(0.65));
                Assert.That(c.SupertuckMaxGradePercent, Is.EqualTo(-3.0));
                Assert.That(c.SupertuckMinSpeedKmh, Is.EqualTo(58.0));
                Assert.That(c.SupertuckMaxPowerW, Is.EqualTo(10.0));
                Assert.That(c.SupertuckEntryDelayS, Is.EqualTo(2.0));
                Assert.That(c.BrakeForceFactor, Is.EqualTo(0.4));
                Assert.That(c.FixedStepS, Is.EqualTo(0.02));
                Assert.That(c.MinSpeedKmh, Is.EqualTo(0.0));
                Assert.That(c.MaxSpeedKmh, Is.EqualTo(100.0));
                Assert.That(c.MaxAccelerationMps2, Is.EqualTo(3.0));
                Assert.That(c.MinSpeedForPowerMps, Is.EqualTo(0.5));
                Assert.That(c.PowerHoldPeriods, Is.EqualTo(2.5));
            });
        }

        [TestCase(RidingPosition.RoadHoods, 0.320)]
        [TestCase(RidingPosition.RoadDrops, 0.290)]
        [TestCase(RidingPosition.AeroRoad, 0.300)]
        [TestCase(RidingPosition.TimeTrial, 0.250)]
        [TestCase(RidingPosition.Gravel, 0.340)]
        [TestCase(RidingPosition.Mountain, 0.400)]
        public void CdaBasePerPosition(RidingPosition position, double expected)
        {
            Assert.That(RidePhysicsConfig.Default.CdaBase(position), Is.EqualTo(expected));
        }

        [TestCase(SurfaceType.Asphalt, TyreClass.Road, 0.0040)]
        [TestCase(SurfaceType.Asphalt, TyreClass.Gravel, 0.0040)]
        [TestCase(SurfaceType.Cobbles, TyreClass.Road, 0.0080)]
        [TestCase(SurfaceType.Cobbles, TyreClass.Gravel, 0.0080)]
        [TestCase(SurfaceType.WoodenTrack, TyreClass.Road, 0.0025)]
        [TestCase(SurfaceType.WoodenTrack, TyreClass.Gravel, 0.0025)]
        [TestCase(SurfaceType.Gravel, TyreClass.Gravel, 0.0080)]
        [TestCase(SurfaceType.Gravel, TyreClass.Road, 0.0140)]
        [TestCase(SurfaceType.Dirt, TyreClass.Gravel, 0.0100)]
        [TestCase(SurfaceType.Dirt, TyreClass.Road, 0.0200)]
        public void RollingResistanceTable(SurfaceType surface, TyreClass tyres, double expected)
        {
            RidePhysicsConfig c = RidePhysicsConfig.Default;

            Assert.Multiple(() =>
            {
                Assert.That(c.RollingResistance(surface, tyres, false), Is.EqualTo(expected), "dry");
                Assert.That(c.RollingResistance(surface, tyres, true), Is.EqualTo(expected * 1.10).Within(1e-15), "wet");
            });
        }

        [Test]
        public void BodyFactorIsOneForTheReferenceRider()
        {
            Assert.That(RidePhysicsConfig.Default.BodyFactor(1.80, 75.0), Is.EqualTo(1.0));
        }

        [Test]
        public void BodyFactorFollowsTheDuBoisScaling()
        {
            RidePhysicsConfig c = RidePhysicsConfig.Default;
            double expected = Math.Exp((0.725 * Math.Log(1.90 / 1.80)) + (0.425 * Math.Log(85.0 / 75.0)));

            Assert.Multiple(() =>
            {
                Assert.That(c.BodyFactor(1.90, 85.0), Is.EqualTo(expected).Within(1e-12));
                Assert.That(c.BodyFactor(1.90, 85.0), Is.EqualTo(1.0968).Within(1e-4), "a 1.90 m / 85 kg rider has about 10 % more frontal area");
                Assert.That(c.BodyFactor(1.65, 55.0), Is.LessThan(1.0));
            });
        }

        [Test]
        public void RiderCdaCombinesBaseBodyWheelsAndHelmet()
        {
            RidePhysicsConfig c = RidePhysicsConfig.Default;
            var tt = new RiderSetup(75.0, 1.80, 9.0, RidingPosition.TimeTrial, WheelSet.Disc, aeroHelmet: true);
            var big = new RiderSetup(85.0, 1.90, 8.0, RidingPosition.RoadDrops, WheelSet.Aero50mm);

            Assert.Multiple(() =>
            {
                Assert.That(c.RiderCda(RiderSetup.Reference), Is.EqualTo(0.320), "the reference rider is the hoods base");
                Assert.That(c.RiderCda(tt), Is.EqualTo(0.250 * 0.97 * 0.98).Within(1e-12));
                Assert.That(c.RiderCda(big), Is.EqualTo(0.290 * c.BodyFactor(1.90, 85.0) * 0.99).Within(1e-12));
            });
        }

        [Test]
        public void AirDensityFallsExponentiallyWithAltitude()
        {
            RidePhysicsConfig c = RidePhysicsConfig.Default;

            Assert.Multiple(() =>
            {
                Assert.That(c.AirDensity(0.0), Is.EqualTo(1.225));
                Assert.That(c.AirDensity(8500.0), Is.EqualTo(1.225 / Math.E).Within(1e-12));
                Assert.That(c.AirDensity(1000.0), Is.EqualTo(1.0890).Within(1e-4));
            });
        }

        [Test]
        public void DefaultIsANewInstanceEveryTime()
        {
            RidePhysicsConfig first = RidePhysicsConfig.Default;
            first.CrrAsphalt = 0.01;

            Assert.That(RidePhysicsConfig.Default.CrrAsphalt, Is.EqualTo(0.0040));
            Assert.That(RidePhysicsConfig.Default, Is.Not.SameAs(RidePhysicsConfig.Default));
        }

        [Test]
        public void CloneIsIndependent()
        {
            RidePhysicsConfig original = RidePhysicsConfig.Default;
            RidePhysicsConfig copy = original.Clone();
            copy.DraftBunchCap = 0.4;

            Assert.Multiple(() =>
            {
                Assert.That(original.DraftBunchCap, Is.EqualTo(0.50));
                Assert.That(Serialize(original.Clone()), Is.EqualTo(Serialize(original)));
            });
        }

        [Test]
        public void ValidateAcceptsTheDefaults()
        {
            Assert.DoesNotThrow(() => RidePhysicsConfig.Default.Validate());
        }

        [TestCase(nameof(RidePhysicsConfig.GravityMps2), double.NaN)]
        [TestCase(nameof(RidePhysicsConfig.SeaLevelAirDensityKgM3), 0.0)]
        [TestCase(nameof(RidePhysicsConfig.DrivetrainEfficiency), 0.0)]
        [TestCase(nameof(RidePhysicsConfig.DrivetrainEfficiency), 1.1)]
        [TestCase(nameof(RidePhysicsConfig.CdaTimeTrialM2), -0.25)]
        [TestCase(nameof(RidePhysicsConfig.CrrAsphalt), -0.001)]
        [TestCase(nameof(RidePhysicsConfig.DraftBunchCap), 1.0)]
        [TestCase(nameof(RidePhysicsConfig.DraftMaxGapM), 0.5)]
        [TestCase(nameof(RidePhysicsConfig.SupertuckCdaFactor), 0.0)]
        [TestCase(nameof(RidePhysicsConfig.FixedStepS), 0.0)]
        [TestCase(nameof(RidePhysicsConfig.MaxSpeedKmh), 0.0)]
        [TestCase(nameof(RidePhysicsConfig.MaxAccelerationMps2), double.PositiveInfinity)]
        [TestCase(nameof(RidePhysicsConfig.MinSpeedForPowerMps), 0.0)]
        [TestCase(nameof(RidePhysicsConfig.PowerHoldPeriods), -1.0)]
        public void ValidateNamesTheFieldItRejects(string field, double value)
        {
            RidePhysicsConfig c = RidePhysicsConfig.Default;
            FieldInfo info = typeof(RidePhysicsConfig).GetField(field)!;
            info.SetValue(c, value);

            var error = Assert.Throws<InvalidOperationException>(() => c.Validate());
            Assert.That(error!.Message, Does.Contain(field));
        }

        [Test]
        public void TheConsumersValidateTheConfig()
        {
            RidePhysicsConfig c = RidePhysicsConfig.Default;
            c.DrivetrainEfficiency = 2.0;

            Assert.Multiple(() =>
            {
                Assert.Throws<InvalidOperationException>(() => new RiderDynamics(c, RiderSetup.Reference));
                Assert.Throws<InvalidOperationException>(() => new DraftModel(c));
                Assert.Throws<InvalidOperationException>(() => PhysicsReferenceTable.BuildCsv(c));
            });
        }

        [Test]
        public void TheCommittedJsonIsTheConfigurationOfRecord()
        {
            string json = File.ReadAllText(PhysicsTestData.ConfigJsonPath);
            RidePhysicsConfig? loaded = JsonSerializer.Deserialize<RidePhysicsConfig>(json, PhysicsTestData.JsonOptions);

            Assert.That(loaded, Is.Not.Null);
            Assert.That(Serialize(loaded!), Is.EqualTo(Serialize(RidePhysicsConfig.Default)), PhysicsTestData.RegenerateHint);
        }

        [Test]
        public void TheCommittedJsonNamesEveryField()
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(PhysicsTestData.ConfigJsonPath));
            string[] inFile = document.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
            string[] fields = typeof(RidePhysicsConfig).GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => f.Name).ToArray();

            Assert.That(inFile, Is.EquivalentTo(fields), PhysicsTestData.RegenerateHint);
        }

        [Test]
        public void JsonRoundTripKeepsEveryValue()
        {
            RidePhysicsConfig edited = RidePhysicsConfig.Default;
            edited.CdaRoadHoodsM2 = 0.333;
            edited.WetCrrMultiplier = 1.25;
            edited.SupertuckMinSpeedKmh = 55.5;

            RidePhysicsConfig? back = JsonSerializer.Deserialize<RidePhysicsConfig>(Serialize(edited), PhysicsTestData.JsonOptions);

            Assert.That(back, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(Serialize(back!), Is.EqualTo(Serialize(edited)));
                Assert.That(back!.CdaRoadHoodsM2, Is.EqualTo(0.333));
                Assert.That(back.WetCrrMultiplier, Is.EqualTo(1.25));
                Assert.That(back.SupertuckMinSpeedKmh, Is.EqualTo(55.5));
            });
        }

        private static string Serialize(RidePhysicsConfig config)
        {
            return JsonSerializer.Serialize(config, PhysicsTestData.JsonOptions);
        }
    }
}
