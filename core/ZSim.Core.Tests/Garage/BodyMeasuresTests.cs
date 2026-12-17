#nullable enable
using NUnit.Framework;
using ZSim.Core.Garage;
using ZSim.Core.Npc;
using ZSim.Core.Profiles;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>The rider's body from sex, height and build.</summary>
    [TestFixture]
    public class BodyMeasuresTests
    {
        [Test]
        public void TheReferenceIsTheDemoRidersRig()
        {
            BodyMeasures m = BodyMeasures.Reference;
            Assert.That(m.HeightM, Is.EqualTo(1.80));
            Assert.That(m.ThighM, Is.EqualTo(0.45).Within(1e-12));
            Assert.That(m.ShinM, Is.EqualTo(0.44).Within(1e-12));
            Assert.That(m.UpperArmM, Is.EqualTo(0.31).Within(1e-12));
            Assert.That(m.ForearmM, Is.EqualTo(0.32).Within(1e-12));
            Assert.That(m.ThighRadiusM, Is.EqualTo(0.075).Within(1e-12));
            Assert.That(m.CalfRadiusM, Is.EqualTo(0.055).Within(1e-12));
            Assert.That(m.UpperArmRadiusM, Is.EqualTo(0.048).Within(1e-12));
            Assert.That(m.ForearmRadiusM, Is.EqualTo(0.04).Within(1e-12));
            Assert.That(m.TorsoRadiusM, Is.EqualTo(0.15).Within(1e-12));
            Assert.That(m.ShoulderHalfWidthM, Is.EqualTo(0.17).Within(1e-12));
        }

        [Test]
        public void LengthsFollowTheHeightWithinTheProfilesRange()
        {
            BodyMeasures short_ = BodyMeasures.For(Sex.Male, 1.50, BodyBuild.Athletic);
            BodyMeasures tall = BodyMeasures.For(Sex.Male, 2.00, BodyBuild.Athletic);
            Assert.That(short_.ThighM / tall.ThighM, Is.EqualTo(0.75).Within(1e-9));
            Assert.That(short_.ShinM + short_.ThighM, Is.LessThan(tall.ShinM + tall.ThighM));
            Assert.That(BodyMeasures.For(Sex.Male, 1.20, BodyBuild.Athletic).HeightM, Is.EqualTo(1.50), "held to the profile's least");
            Assert.That(BodyMeasures.For(Sex.Male, 2.40, BodyBuild.Athletic).HeightM, Is.EqualTo(2.00), "and its most");
            Assert.That(BodyMeasures.For(Sex.Male, double.NaN, BodyBuild.Athletic).HeightM, Is.EqualTo(1.80));
        }

        [Test]
        public void BuildsChangeGirthNotLength()
        {
            BodyMeasures slim = BodyMeasures.For(Sex.Male, 1.80, BodyBuild.Slim);
            BodyMeasures heavy = BodyMeasures.For(Sex.Male, 1.80, BodyBuild.Heavy);
            Assert.That(slim.ThighM, Is.EqualTo(heavy.ThighM));
            Assert.That(slim.ThighRadiusM, Is.LessThan(BodyMeasures.Reference.ThighRadiusM));
            Assert.That(heavy.ThighRadiusM, Is.GreaterThan(BodyMeasures.Reference.ThighRadiusM));
            Assert.That(heavy.TorsoRadiusM / BodyMeasures.Reference.TorsoRadiusM, Is.GreaterThan(heavy.ThighRadiusM / BodyMeasures.Reference.ThighRadiusM), "the trunk most");
        }

        [Test]
        public void AFemaleBodyHasNarrowerShouldersAndWiderHips()
        {
            BodyMeasures male = BodyMeasures.For(Sex.Male, 1.68, BodyBuild.Athletic);
            BodyMeasures female = BodyMeasures.For(Sex.Female, 1.68, BodyBuild.Athletic);
            Assert.That(female.ShoulderHalfWidthM, Is.LessThan(male.ShoulderHalfWidthM));
            Assert.That(female.HipHalfWidthM, Is.GreaterThan(male.HipHalfWidthM));
            Assert.That(female.UpperArmRadiusM, Is.LessThan(male.UpperArmRadiusM));
            Assert.That(female.ThighM, Is.EqualTo(male.ThighM), "the same leg for the same height");
        }

        [Test]
        public void ProfilesAndNpcsGiveTheirBodies()
        {
            var profile = new RiderProfile("p") { HeightCm = 165, Sex = Sex.Female };
            BodyMeasures mine = BodyMeasures.For(profile, new AvatarConfig { Build = BodyBuild.Slim });
            Assert.That(mine.HeightM, Is.EqualTo(1.65).Within(1e-9));
            Assert.That(mine.Sex, Is.EqualTo(Sex.Female));
            Assert.That(mine.Build, Is.EqualTo(BodyBuild.Slim));

            NpcPersonality npc = NpcCatalog.Pacers[0];
            NpcAvatar avatar = NpcAvatars.For(npc, ItemCatalog.BuiltIn);
            BodyMeasures theirs = BodyMeasures.For(avatar);
            Assert.That(theirs.HeightM, Is.EqualTo(System.Math.Max(1.5, System.Math.Min(2.0, npc.HeightCm / 100.0))).Within(1e-9));
            Assert.That(theirs.Sex, Is.EqualTo(avatar.Sex));
            Assert.That(theirs.Build, Is.EqualTo(avatar.Config.Build));
        }
    }
}
