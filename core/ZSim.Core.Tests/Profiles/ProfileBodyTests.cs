#nullable enable
using NUnit.Framework;
using ZSim.Core.Profiles;

namespace ZSim.Core.Tests.Profiles
{
    /// <summary>Sex and height in the profile.</summary>
    [TestFixture]
    public class ProfileBodyTests
    {
        [Test]
        public void HeightIsKeptBetween150And200Cm()
        {
            var profile = new RiderProfile("p");
            Assert.That(profile.HeightCm, Is.EqualTo(175));
            Assert.That(profile.Sex, Is.EqualTo(Sex.Male));
            profile.HeightCm = 140;
            Assert.That(profile.HeightCm, Is.EqualTo(150));
            profile.HeightCm = 230;
            Assert.That(profile.HeightCm, Is.EqualTo(200));
        }

        [Test]
        public void SexAndHeightSurviveTheFileAndACopy()
        {
            var store = new ProfileStore(() => "a");
            store.Active.HeightCm = 168;
            store.Active.Sex = Sex.Female;
            RiderProfile back = ProfileStore.Parse(store.ToJson()).Active;
            Assert.That(back.HeightCm, Is.EqualTo(168));
            Assert.That(back.Sex, Is.EqualTo(Sex.Female));
            RiderProfile copy = back.Copy("b");
            Assert.That(copy.HeightCm, Is.EqualTo(168));
            Assert.That(copy.Sex, Is.EqualTo(Sex.Female));
        }

        [Test]
        public void AProfileFromBeforeM6GetsTheDefaults()
        {
            const string json = "{\"version\": 1, \"active\": \"x\", \"profiles\": [{\"id\": \"x\", \"name\": \"Ana\", \"ftpW\": 240, \"weightKg\": 62.5, \"units\": \"metric\"}]}";
            RiderProfile profile = ProfileStore.Parse(json).Active;
            Assert.That(profile.Name, Is.EqualTo("Ana"));
            Assert.That(profile.HeightCm, Is.EqualTo(RiderProfile.DefaultHeightCm));
            Assert.That(profile.Sex, Is.EqualTo(Sex.Male));
        }

        [Test]
        public void ABadHeightOrSexInTheFileIsIgnored()
        {
            const string json = "{\"profiles\": [{\"id\": \"x\", \"heightCm\": \"tall\", \"sex\": 1}]}";
            RiderProfile profile = ProfileStore.Parse(json).Active;
            Assert.That(profile.HeightCm, Is.EqualTo(RiderProfile.DefaultHeightCm));
            Assert.That(profile.Sex, Is.EqualTo(Sex.Male));
        }
    }
}
