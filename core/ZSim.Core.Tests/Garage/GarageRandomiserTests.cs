#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Garage;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>The Garage's RANDOMISE.</summary>
    [TestFixture]
    public class GarageRandomiserTests
    {
        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        [Test]
        public void EveryLookIsValidAndKeepsTheRidersBodyAndTheName()
        {
            var current = new AvatarConfig { Name = "Sunday", Build = BodyBuild.Heavy, SkinTone = 6 };
            for (uint seed = 0; seed < 500; seed++)
            {
                AvatarConfig look = GarageRandomiser.Coherent(seed, current, Catalog);
                string json = look.ToJObject().ToString();
                Assert.That(look.Normalised(Catalog).ToJObject().ToString(), Is.EqualTo(json), "seed " + seed + ": already valid");
                Assert.That(look.Name, Is.EqualTo("Sunday"));
                Assert.That(look.Build, Is.EqualTo(BodyBuild.Heavy));
                Assert.That(look.SkinTone, Is.EqualTo(6));
                CatalogItem frame = Catalog.Find(look.Frame)!;
                Assert.That(frame.AllowedWheels, Does.Contain(look.Wheels), "seed " + seed);
                Assert.That(frame.AllowedTyres, Does.Contain(look.Tyres), "seed " + seed);
            }
        }

        [Test]
        public void TheSameSeedGivesTheSameLookAndSeedsSpreadOverTheCatalogue()
        {
            var current = new AvatarConfig();
            Assert.That(GarageRandomiser.Coherent(42, current, Catalog).ToJObject().ToString(),
                Is.EqualTo(GarageRandomiser.Coherent(42, current, Catalog).ToJObject().ToString()));

            var frames = new HashSet<string>();
            var jerseys = new HashSet<string>();
            var looks = new HashSet<string>();
            for (uint seed = 0; seed < 200; seed++)
            {
                AvatarConfig look = GarageRandomiser.Coherent(seed, current, Catalog);
                frames.Add(look.Frame);
                jerseys.Add(look.Jersey);
                looks.Add(look.ToJObject().ToString());
            }

            Assert.That(frames, Has.Count.EqualTo(6), "every frame");
            Assert.That(jerseys, Has.Count.EqualTo(21), "every jersey");
            Assert.That(looks, Has.Count.EqualTo(200), "consecutive seeds differ");
        }

        [Test]
        public void TheHelmetSuitsTheBike()
        {
            for (uint seed = 0; seed < 300; seed++)
            {
                AvatarConfig look = GarageRandomiser.Coherent(seed, new AvatarConfig(), Catalog);
                if (look.Frame == "frame_tt")
                {
                    Assert.That(look.Helmet, Does.StartWith("helmet_tt"), "seed " + seed);
                }
                else
                {
                    Assert.That(look.Helmet, Does.Not.StartWith("helmet_tt"), "seed " + seed);
                }

                if (look.Frame == "frame_mtb")
                {
                    Assert.That(look.Helmet, Is.EqualTo("helmet_trail"), "seed " + seed);
                }
            }
        }
    }
}
