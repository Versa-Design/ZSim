#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Garage;
using ZSim.Core.Npc;
using ZSim.Core.Profiles;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>What a rider's head shows, for the head mesh and the kit shader.</summary>
    [TestFixture]
    public class HeadLookTests
    {
        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        [Test]
        public void TheReferenceHasCroppedDarkHairTheEvenFaceAndWrapGlassesUnderTheRoadHelmet()
        {
            HeadLook look = HeadLook.For(AvatarConfig.Reference(), Sex.Male, Catalog);
            Assert.That(look.Hair, Is.EqualTo(HairStyle.Crop));
            Assert.That(look.HairColour, Is.EqualTo(0x3B2417u));
            Assert.That(look.Face, Is.EqualTo(0));
            Assert.That(new[] { look.Jaw, look.Cheeks, look.NoseLength, look.NoseWidth, look.Chin, look.Brow, look.Lips }, Is.All.EqualTo(0.0));
            Assert.That(look.FacialHair, Is.EqualTo(FacialHair.None));
            Assert.That(look.Glasses, Is.EqualTo(GlassesShape.Wrap));
            Assert.That(look.GlassesFrame, Is.EqualTo(0x111216u));
            Assert.That(look.MirrorLens, Is.False);
            Assert.That(look.Helmet, Is.True);
            Assert.That(look.HelmetId, Is.EqualTo("helmet_road"));
            Assert.That(look.Cap, Is.False);
        }

        [Test]
        public void EveryHairstyleAndGlassesItemHasItsOwnShape()
        {
            var styles = Catalog.Of(ItemCategory.Hair).Select(h => HeadLook.For(new AvatarConfig { Hair = h.Id }, Sex.Male, Catalog).Hair).ToList();
            Assert.That(styles.Distinct().Count(), Is.EqualTo(10));
            var shapes = new HashSet<GlassesShape>();
            foreach (CatalogItem glasses in Catalog.Of(ItemCategory.Glasses))
            {
                GlassesShape shape = HeadLook.For(new AvatarConfig { Glasses = glasses.Id }, Sex.Male, Catalog).Glasses;
                Assert.That(shape == GlassesShape.None, Is.EqualTo(glasses.IsNone), glasses.Id);
                shapes.Add(shape);
            }

            Assert.That(shapes, Is.EquivalentTo(new[] { GlassesShape.None, GlassesShape.Wrap, GlassesShape.Shield, GlassesShape.HalfRim, GlassesShape.Round }));
        }

        [Test]
        public void TheSixFacesDifferAndOnlyMaleFacesCarryFacialHair()
        {
            var figures = new HashSet<string>();
            var facialHair = new HashSet<FacialHair>();
            foreach (CatalogItem face in Catalog.Of(ItemCategory.Face))
            {
                HeadLook male = HeadLook.For(new AvatarConfig { Face = face.Id }, Sex.Male, Catalog);
                HeadLook female = HeadLook.For(new AvatarConfig { Face = face.Id }, Sex.Female, Catalog);
                figures.Add(string.Join(",", male.Jaw, male.Cheeks, male.NoseLength, male.NoseWidth, male.Chin, male.Brow, male.Lips));
                facialHair.Add(male.FacialHair);
                Assert.That(female.FacialHair, Is.EqualTo(FacialHair.None), face.Id);
                Assert.That(female.Jaw, Is.LessThan(male.Jaw).Or.EqualTo(-1.0), face.Id);
                Assert.That(female.Brow, Is.LessThan(male.Brow).Or.EqualTo(-1.0), face.Id);
                Assert.That(female.BrowWeight, Is.LessThan(male.BrowWeight), face.Id);
                foreach (double figure in new[] { female.Jaw, female.Cheeks, female.NoseLength, female.NoseWidth, female.Chin, female.Brow, female.Lips })
                {
                    Assert.That(figure, Is.InRange(-1.0, 1.0), face.Id);
                }
            }

            Assert.That(figures, Has.Count.EqualTo(HeadLook.FaceCount));
            Assert.That(facialHair, Is.EquivalentTo(new[] { FacialHair.None, FacialHair.Stubble, FacialHair.Beard, FacialHair.Goatee, FacialHair.Moustache }));
        }

        [Test]
        public void ATimeTrialVisorTakesThePlaceOfTheGlasses()
        {
            Assert.That(HeadLook.For(new AvatarConfig { Helmet = "helmet_tt_long" }, Sex.Male, Catalog).Glasses, Is.EqualTo(GlassesShape.None));
            Assert.That(HeadLook.For(new AvatarConfig { Helmet = "helmet_tt_short" }, Sex.Female, Catalog).Glasses, Is.EqualTo(GlassesShape.None));
            Assert.That(HeadLook.For(new AvatarConfig { Helmet = "helmet_aero" }, Sex.Male, Catalog).Glasses, Is.EqualTo(GlassesShape.Wrap));
            HeadLook bare = HeadLook.For(new AvatarConfig { Helmet = "helmet_none" }, Sex.Male, Catalog);
            Assert.That(bare.Helmet, Is.False);
            Assert.That(bare.Glasses, Is.EqualTo(GlassesShape.Wrap));
        }

        [Test]
        public void LensesFollowTheItem()
        {
            HeadLook mirror = HeadLook.For(new AvatarConfig { Glasses = "glasses_wrap_mirror" }, Sex.Male, Catalog);
            Assert.That(mirror.MirrorLens, Is.True);
            Assert.That(mirror.GlassesLens, Is.EqualTo(0x7DD3FCu));
            Assert.That(mirror.GlassesFrame, Is.EqualTo(0x111216u));
            HeadLook clear = HeadLook.For(new AvatarConfig { Glasses = "glasses_shield_clear" }, Sex.Male, Catalog);
            Assert.That(KitLook.Luma(clear.GlassesLens), Is.GreaterThan(0.6));
            HeadLook red = HeadLook.For(new AvatarConfig { Glasses = "glasses_shield_red" }, Sex.Male, Catalog);
            Assert.That(red.GlassesFrame, Is.EqualTo(0xC8102Eu));
            Assert.That(KitLook.Luma(red.GlassesLens), Is.LessThan(0.2));
        }

        [Test]
        public void TheKitCapTakesTheJerseysMainColour()
        {
            HeadLook kit = HeadLook.For(new AvatarConfig { Cap = "cap_kit", Jersey = "zycle_red" }, Sex.Male, Catalog);
            Assert.That(kit.Cap, Is.True);
            Assert.That(kit.CapColour, Is.EqualTo(KitLook.For(new AvatarConfig { Jersey = "zycle_red" }, Catalog).Main));
            HeadLook white = HeadLook.For(new AvatarConfig { Cap = "cap_white" }, Sex.Male, Catalog);
            Assert.That(white.CapColour, Is.EqualTo(0xF3F4F6u));
            Assert.That(HeadLook.For(AvatarConfig.Reference(), Sex.Male, Catalog).Cap, Is.False);
        }

        [Test]
        public void TheShapeKeyIgnoresColoursButNotShapes()
        {
            int key(AvatarConfig c, Sex s = Sex.Male) => HeadLook.For(c, s, Catalog).ShapeKey;
            int reference = key(AvatarConfig.Reference());
            Assert.That(key(new AvatarConfig { HairColour = 6, SkinTone = 7, Glasses = "glasses_wrap_mirror", Helmet = "helmet_climber" }), Is.EqualTo(reference));
            Assert.That(key(new AvatarConfig { Cap = "cap_white" }), Is.EqualTo(key(new AvatarConfig { Cap = "cap_kit" })));
            var keys = new HashSet<int>
            {
                reference,
                key(AvatarConfig.Reference(), Sex.Female),
                key(new AvatarConfig { Face = "face_2" }),
                key(new AvatarConfig { Hair = "hair_bun" }),
                key(new AvatarConfig { Helmet = "helmet_none" }),
                key(new AvatarConfig { Cap = "cap_white" }),
                key(new AvatarConfig { Glasses = "glasses_round" }),
                key(new AvatarConfig { Glasses = "glasses_none" }),
            };
            Assert.That(keys, Has.Count.EqualTo(8));
        }

        [Test]
        public void UnknownIdsFallBack()
        {
            HeadLook look = HeadLook.For(new AvatarConfig { Hair = "hair_mohawk", Face = "face_99", Glasses = "glasses_monocle", Cap = "cap_top_hat", HairColour = 42 }, Sex.Female, Catalog);
            Assert.That(look.Hair, Is.EqualTo(HairStyle.Crop));
            Assert.That(look.Face, Is.EqualTo(0));
            Assert.That(look.Glasses, Is.EqualTo(GlassesShape.Wrap));
            Assert.That(look.Cap, Is.False);
            Assert.That(look.HairColour, Is.EqualTo(KitLook.Parse(Catalog.HairColours[Catalog.HairColours.Count - 1], 0)));
        }

        [Test]
        public void SomeNpcsWearACapUnderTheHelmet()
        {
            var field = new List<NpcPersonality>(NpcCatalog.Pacers);
            field.AddRange(RaceFieldGenerator.Generate(new RaceFieldOptions { RiderCount = 60, Seed = 7, IdPrefix = "racer" }));
            var heads = field.Select(n => NpcAvatars.For(n, Catalog)).Select(a => HeadLook.For(a.Config, a.Sex, Catalog)).ToList();
            int caps = heads.Count(h => h.Cap);
            Assert.That(caps, Is.InRange(1, heads.Count / 4));
            Assert.That(heads.All(h => h.Helmet), Is.True, "NPCs always wear a helmet");
            Assert.That(heads.Select(h => h.Face).Distinct().Count(), Is.EqualTo(HeadLook.FaceCount));
        }
    }
}
