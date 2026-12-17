#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Profiles;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.Profiles
{
    [TestFixture]
    public class ProfileTests
    {
        private static Func<string> Counter()
        {
            int next = 0;
            return () => "id" + (++next);
        }

        // ---- zones ---------------------------------------------------------------------------------------------------

        [Test]
        public void AutomaticZonesMatchCoggansTable()
        {
            ZoneScheme zones = ZoneScheme.Automatic;
            for (int power = 0; power <= 400; power++)
            {
                Assert.That(zones.ZoneOf(power, 200), Is.EqualTo(PowerZones.ZoneOf(power, 200)), "at " + power + " W");
            }

            Assert.That(zones.IsAutomatic, Is.True);
        }

        [Test]
        public void CustomZonesMoveTheBounds()
        {
            ZoneScheme zones = ZoneScheme.Custom(new[] { 60, 80, 95, 105, 115, 140 });
            Assert.Multiple(() =>
            {
                Assert.That(zones.IsAutomatic, Is.False);
                Assert.That(zones.UpperBoundW(1, 250), Is.EqualTo(150));
                Assert.That(zones.LowerBoundW(2, 250), Is.EqualTo(151));
                Assert.That(zones.ZoneOf(150, 250), Is.EqualTo(1));
                Assert.That(zones.ZoneOf(151, 250), Is.EqualTo(2));
                Assert.That(zones.ZoneOf(351, 250), Is.EqualTo(7));
                Assert.That(zones.UpperBoundW(7, 250), Is.EqualTo(int.MaxValue));
                Assert.That(zones.ZoneOfFraction(0.96), Is.EqualTo(4));
                Assert.That(zones.ZoneOfFraction(0.95), Is.EqualTo(3));
            });
        }

        [TestCase(new[] { 55, 75, 90, 105, 120 }, "Six")]
        [TestCase(new[] { 55, 75, 75, 105, 120, 150 }, "above zone 2")]
        [TestCase(new[] { 5, 75, 90, 105, 120, 150 }, "between 10 and 400")]
        [TestCase(new[] { 55, 75, 90, 105, 120, 450 }, "between 10 and 400")]
        public void InvalidCustomZonesAreRefusedWithAReason(int[] bounds, string reason)
        {
            Assert.That(ZoneScheme.Validate(bounds), Does.Contain(reason));
            Assert.Throws<ArgumentException>(() => ZoneScheme.Custom(bounds));
        }

        [TestCase(new[] { 55, 75, 90, 105, 120 }, ZoneProblemKind.WrongCount, 0)]
        [TestCase(new[] { 55, 75, 75, 105, 120, 150 }, ZoneProblemKind.NotRising, 3)]
        [TestCase(new[] { 5, 75, 90, 105, 120, 150 }, ZoneProblemKind.OutOfRange, 1)]
        [TestCase(new[] { 55, 75, 90, 105, 120, 450 }, ZoneProblemKind.OutOfRange, 6)]
        [TestCase(new[] { 55, 75, 90, 105, 120, 150 }, ZoneProblemKind.None, 0)]
        public void ZoneProblemsComeAsCodesForTheScreenToTranslate(int[] bounds, ZoneProblemKind kind, int zone)
        {
            ZoneProblem problem = ZoneScheme.Check(bounds);
            Assert.Multiple(() =>
            {
                Assert.That(problem.Kind, Is.EqualTo(kind));
                Assert.That(problem.Zone, Is.EqualTo(zone));
                Assert.That(problem.IsNone, Is.EqualTo(kind == ZoneProblemKind.None));
            });
        }

        // ---- units ---------------------------------------------------------------------------------------------------

        [Test]
        public void UnitConversionsUseTheExactFactors()
        {
            Assert.Multiple(() =>
            {
                Assert.That(Units.Distance(1609.344, UnitSystem.Imperial), Is.EqualTo(1.0).Within(1e-12));
                Assert.That(Units.Distance(2500.0, UnitSystem.Metric), Is.EqualTo(2.5).Within(1e-12));
                Assert.That(Units.Speed(10.0, UnitSystem.Metric), Is.EqualTo(36.0).Within(1e-12));
                Assert.That(Units.Speed(10.0, UnitSystem.Imperial), Is.EqualTo(22.369362920544).Within(1e-9));
                Assert.That(Units.Height(100.0, UnitSystem.Imperial), Is.EqualTo(328.083989501).Within(1e-6));
                Assert.That(Units.Weight(75.0, UnitSystem.Imperial), Is.EqualTo(165.346696).Within(1e-5));
                Assert.That(Units.WeightToKilograms(Units.Weight(75.0, UnitSystem.Imperial), UnitSystem.Imperial), Is.EqualTo(75.0).Within(1e-9));
                Assert.That(Units.SpeedUnit(UnitSystem.Imperial), Is.EqualTo("mph"));
                Assert.That(Units.HeightUnit(UnitSystem.Metric), Is.EqualTo("m"));
            });
        }

        // ---- profile -------------------------------------------------------------------------------------------------

        [Test]
        public void ProfileValuesAreClampedToUsableRanges()
        {
            var profile = new RiderProfile("a") { Name = "   ", FtpW = 5000, WeightKg = 12.0 };
            Assert.Multiple(() =>
            {
                Assert.That(profile.Name, Is.EqualTo(RiderProfile.DefaultName));
                Assert.That(profile.FtpW, Is.EqualTo(RiderProfile.MaxFtpW));
                Assert.That(profile.WeightKg, Is.EqualTo(RiderProfile.MinWeightKg));
            });

            profile.Name = "A rider with a very long name indeed";
            profile.WeightKg = 68.04;
            Assert.That(profile.Name.Length, Is.EqualTo(RiderProfile.MaxNameLength));
            Assert.That(profile.WeightKg, Is.EqualTo(68.0));
            Assert.That(profile.WattsPerKg(272.0), Is.EqualTo(4.0).Within(1e-12));
        }

        [Test]
        public void CustomZonesCanBeSetAndCleared()
        {
            var profile = new RiderProfile("a");
            Assert.That(profile.Zones.IsAutomatic, Is.True);
            profile.SetCustomZones(new[] { 60, 80, 95, 105, 115, 140 });
            Assert.That(profile.HasCustomZones, Is.True);
            Assert.That(profile.Zones.UpperPercent, Is.EqualTo(new[] { 60, 80, 95, 105, 115, 140 }));
            Assert.Throws<ArgumentException>(() => profile.SetCustomZones(new[] { 1, 2, 3, 4, 5, 6 }));
            Assert.That(profile.HasCustomZones, Is.True, "a refused change keeps the old zones");
            profile.UseAutomaticZones();
            Assert.That(profile.HasCustomZones, Is.False);
        }

        // ---- store ---------------------------------------------------------------------------------------------------

        [Test]
        public void AStoreAlwaysHasAnActiveProfile()
        {
            var store = new ProfileStore(Counter());
            Assert.That(store.Profiles.Count, Is.EqualTo(1));
            Assert.That(store.Remove(store.Active.Id), Is.False, "the last profile stays");

            RiderProfile second = store.Add("Ana")!;
            Assert.That(store.Active, Is.SameAs(second));
            Assert.That(store.Select("id1"), Is.True);
            Assert.That(store.Active.Id, Is.EqualTo("id1"));
            Assert.That(store.Select("nobody"), Is.False);

            Assert.That(store.Remove("id1"), Is.True);
            Assert.That(store.Active, Is.SameAs(second), "the next one takes over");
        }

        [Test]
        public void TheStoreIsFullAtEightProfiles()
        {
            var store = new ProfileStore(Counter());
            for (int i = 1; i < ProfileStore.MaxProfiles; i++)
            {
                Assert.That(store.Add(), Is.Not.Null);
            }

            Assert.That(store.CanAdd, Is.False);
            Assert.That(store.Add(), Is.Null);
        }

        [Test]
        public void ANewProfileTakesTheActiveRidersUnits()
        {
            var store = new ProfileStore(Counter());
            store.Active.Units = UnitSystem.Imperial;
            Assert.That(store.Add()!.Units, Is.EqualTo(UnitSystem.Imperial));
        }

        [Test]
        public void TheStoreRoundTripsThroughJson()
        {
            var store = new ProfileStore(Counter());
            store.Active.Name = "Oscar";
            store.Active.FtpW = 265;
            store.Active.WeightKg = 71.5;
            RiderProfile ana = store.Add("Ana")!;
            ana.Units = UnitSystem.Imperial;
            ana.SetCustomZones(new[] { 60, 80, 95, 105, 115, 140 });
            store.Select("id1");

            ProfileStore read = ProfileStore.Parse(store.ToJson(), Counter());
            Assert.Multiple(() =>
            {
                Assert.That(read.Profiles.Select(p => p.Id), Is.EqualTo(new[] { "id1", "id2" }));
                Assert.That(read.Active.Name, Is.EqualTo("Oscar"));
                Assert.That(read.Active.FtpW, Is.EqualTo(265));
                Assert.That(read.Active.WeightKg, Is.EqualTo(71.5));
                Assert.That(read.Active.HasCustomZones, Is.False);
                Assert.That(read.Profiles[1].Units, Is.EqualTo(UnitSystem.Imperial));
                Assert.That(read.Profiles[1].Zones.UpperPercent, Is.EqualTo(new[] { 60, 80, 95, 105, 115, 140 }));
            });
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not json")]
        [TestCase("{\"profiles\":[]}")]
        [TestCase("[1,2,3]")]
        public void AnUnreadableFileGivesOneDefaultProfile(string? json)
        {
            ProfileStore store = ProfileStore.Parse(json, Counter());
            Assert.That(store.Profiles.Count, Is.EqualTo(1));
            Assert.That(store.Active.FtpW, Is.EqualTo(RiderProfile.DefaultFtpW));
            Assert.That(store.Active.WeightKg, Is.EqualTo(RiderProfile.DefaultWeightKg));
        }

        [Test]
        public void BadFieldsFallBackOneByOne()
        {
            const string json = "{\"active\":\"gone\",\"profiles\":["
                + "{\"id\":\"x\",\"name\":\"Ana\",\"ftpW\":\"high\",\"weightKg\":1000,\"units\":\"furlongs\",\"zoneUpperPercent\":[1,2]},"
                + "{\"id\":\"x\",\"name\":42,\"ftpW\":180},"
                + "7]}";
            ProfileStore store = ProfileStore.Parse(json, Counter());
            Assert.Multiple(() =>
            {
                Assert.That(store.Profiles.Count, Is.EqualTo(2));
                Assert.That(store.Active.Id, Is.EqualTo("x"), "an unknown active id falls back to the first");
                Assert.That(store.Profiles[0].FtpW, Is.EqualTo(RiderProfile.DefaultFtpW));
                Assert.That(store.Profiles[0].WeightKg, Is.EqualTo(RiderProfile.MaxWeightKg));
                Assert.That(store.Profiles[0].Units, Is.EqualTo(UnitSystem.Metric));
                Assert.That(store.Profiles[0].HasCustomZones, Is.False);
                Assert.That(store.Profiles[1].Id, Is.Not.EqualTo("x"), "a duplicate id gets a new one");
                Assert.That(store.Profiles[1].Name, Is.EqualTo(RiderProfile.DefaultName));
                Assert.That(store.Profiles[1].FtpW, Is.EqualTo(180));
            });
        }
    }
}
