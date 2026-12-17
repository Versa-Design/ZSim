#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Ride;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The device's personal bests file: per rider, round trip, damaged input.</summary>
    [TestFixture]
    public class PersonalBestFileTests
    {
        [Test]
        public void BestsRoundTripPerRider()
        {
            var a = new PersonalBestStore();
            a.SetSegmentBest("sea_azahar_coast", "kom_cap_rise", 95.25);
            a.SetRouteBest("sea_azahar_coast", 2, 3010.5);
            var b = new PersonalBestStore();
            b.SetSegmentBest("city_old_town", "sprint_old_town", 21.0);

            var file = new PersonalBestFile();
            file.Update("rider-a", a);
            file.Update("rider-b", b);
            PersonalBestFile read = PersonalBestFile.Parse(file.ToJson());

            PersonalBestStore readA = read.StoreFor("rider-a");
            PersonalBestStore readB = read.StoreFor("rider-b");
            Assert.Multiple(() =>
            {
                Assert.That(read.Riders, Is.EquivalentTo(new[] { "rider-a", "rider-b" }));
                Assert.That(readA.TryGetSegmentBest("sea_azahar_coast", "kom_cap_rise", out double kom) && kom == 95.25, Is.True);
                Assert.That(readA.TryGetRouteBest("sea_azahar_coast", 2, out double route) && route == 3010.5, Is.True);
                Assert.That(readA.TryGetRouteBest("sea_azahar_coast", 1, out _), Is.False, "laps are part of the key");
                Assert.That(readB.Count, Is.EqualTo(1));
                Assert.That(read.StoreFor("nobody").Count, Is.Zero);
            });
        }

        [Test]
        public void TheStoreForARideIsACopy()
        {
            var file = new PersonalBestFile();
            var bests = new PersonalBestStore();
            bests.SetSegmentBest("r", "s", 50.0);
            file.Update("rider", bests);

            PersonalBestStore ride = file.StoreFor("rider");
            ride.SetSegmentBest("r", "s", 40.0);
            Assert.That(file.StoreFor("rider").TryGetSegmentBest("r", "s", out double kept) && kept == 50.0, Is.True, "until Update");

            file.Update("rider", ride);
            Assert.That(file.StoreFor("rider").TryGetSegmentBest("r", "s", out double updated) && updated == 40.0, Is.True);
        }

        [Test]
        public void ARiderWithoutBestsAndARemovedRiderLeaveTheFile()
        {
            var file = new PersonalBestFile();
            var bests = new PersonalBestStore();
            bests.SetSegmentBest("r", "s", 50.0);
            file.Update("a", bests);
            file.Update("b", bests);
            file.Update("a", new PersonalBestStore());
            Assert.That(file.Remove("b"), Is.True);
            Assert.That(file.Riders, Is.Empty);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not json")]
        [TestCase("{\"version\": 1}")]
        [TestCase("{\"riders\": []}")]
        public void UnreadableFilesGiveAnEmptyFile(string? json)
        {
            Assert.That(PersonalBestFile.Parse(json).Riders, Is.Empty);
        }

        [Test]
        public void DamagedEntriesAreSkippedAndTheRestKept()
        {
            const string json = "{\"version\":1,\"riders\":{\"a\":{\"segment:r/s\":12.5,\"segment:r/bad\":\"x\",\"segment:r/neg\":-3,\"other\":7,\"route:r/1\":600},\"b\":5}}";
            PersonalBestFile file = PersonalBestFile.Parse(json);
            PersonalBestStore a = file.StoreFor("a");
            Assert.Multiple(() =>
            {
                Assert.That(file.Riders.ToList(), Is.EqualTo(new[] { "a" }));
                Assert.That(a.Count, Is.EqualTo(2));
                Assert.That(a.TryGetSegmentBest("r", "s", out double s) && s == 12.5, Is.True);
                Assert.That(a.TryGetRouteBest("r", 1, out double r) && r == 600.0, Is.True);
            });
        }
    }
}
