#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Garage;
using ZSim.Core.Npc;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>What a rider wears, for the kit shader.</summary>
    [TestFixture]
    public class KitLookTests
    {
        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        [Test]
        public void TheReferenceWearsTheOfficialZycleKitAndFullGloves()
        {
            KitLook look = KitLook.For(AvatarConfig.Reference(), Catalog);
            Assert.That(look.JerseyId, Is.EqualTo("zycle_official"));
            Assert.That(look.Print, Is.EqualTo("KitZycleOfficial"));
            Assert.That(look.Pattern, Is.EqualTo(KitPattern.Plain));
            Assert.That(look.Cut, Is.EqualTo(JerseyCut.ShortSleeve));
            Assert.That(look.Main, Is.EqualTo(0xF7F7F7u));
            Assert.That(look.Trim, Is.EqualTo(0xC8102Eu), "the red collar inside");
            Assert.That(look.SleeveEnd, Is.EqualTo(KitLook.ShortSleeveEnd));
            Assert.That(look.Gloves, Is.EqualTo(GloveKind.Full));
            Assert.That(Catalog.First(ItemCategory.Jersey).Id, Is.EqualTo("zycle_official"), "first in the list");
        }

        [Test]
        public void TheZycleRedKitIsPlainRedWithWhiteTrim()
        {
            KitLook look = KitLook.For(new AvatarConfig { Jersey = "zycle_red" }, Catalog);
            Assert.That(look.Print, Is.Null);
            Assert.That(look.Pattern, Is.EqualTo(KitPattern.Plain));
            Assert.That(look.Main, Is.EqualTo(0xC8102Eu));
            Assert.That(look.Trim, Is.EqualTo(0xFFFFFFu));
        }

        [Test]
        public void EveryJerseyHasAKnownPatternOrAPrintAndThreeColours()
        {
            var patterns = new HashSet<KitPattern>();
            foreach (CatalogItem jersey in Catalog.Of(ItemCategory.Jersey))
            {
                // Printed kits are exempt from the pattern rule; their sheet is their pattern.
                Assert.That(jersey.Print != null || jersey.Pattern == "plain" || KitLook.PatternOf(jersey.Pattern) != KitPattern.Plain, jersey.Id + ": " + jersey.Pattern);
                Assert.That(jersey.Colours, Has.Count.EqualTo(3), jersey.Id);
                foreach (string colour in jersey.Colours)
                {
                    Assert.That(KitLook.Parse(colour, 0xFFFFFFFFu), Is.Not.EqualTo(0xFFFFFFFFu), jersey.Id + " " + colour);
                }

                patterns.Add(KitLook.For(new AvatarConfig { Jersey = jersey.Id }, Catalog).Pattern);
            }

            Assert.That(patterns, Has.Count.EqualTo(10), "all ten patterns are worn");
        }

        [Test]
        public void TheCutSetsTheSleeve()
        {
            Assert.That(KitLook.For(new AvatarConfig { Jersey = "zycle_black" }, Catalog).SleeveEnd, Is.EqualTo(KitLook.LongSleeveEnd));
            Assert.That(KitLook.For(new AvatarConfig { Jersey = "zycle_aero" }, Catalog).SleeveEnd, Is.EqualTo(KitLook.AeroSleeveEnd));
            Assert.That(KitLook.For(new AvatarConfig { Jersey = "brisa_gilet" }, Catalog).SleeveEnd, Is.EqualTo(KitLook.GiletSleeveEnd));
            Assert.That(KitLook.ShortSleeveEnd, Is.LessThan(KitLook.AeroSleeveEnd));
            Assert.That(KitLook.AeroSleeveEnd, Is.LessThan(KitLook.LongSleeveEnd));
        }

        [Test]
        public void TheKitBibTakesTheJerseysDarkerColour()
        {
            Assert.That(KitLook.For(new AvatarConfig { Jersey = "zycle_red", Bib = "bib_kit" }, Catalog).Bib, Is.EqualTo(0x0B0B0Du));
            Assert.That(KitLook.For(new AvatarConfig { Jersey = "azahar_orange", Bib = "bib_kit" }, Catalog).Bib, Is.EqualTo(0xF97316u));
            Assert.That(KitLook.For(new AvatarConfig { Bib = "bib_navy" }, Catalog).Bib, Is.EqualTo(0x1B2A4Au));
        }

        [Test]
        public void SocksHaveTheirLengthAndColours()
        {
            KitLook low = KitLook.For(new AvatarConfig { Jersey = "alta_blue", Socks = "socks_low_plain" }, Catalog);
            KitLook mid = KitLook.For(new AvatarConfig { Jersey = "alta_blue", Socks = "socks_mid_stripe" }, Catalog);
            KitLook high = KitLook.For(new AvatarConfig { Jersey = "alta_blue", Socks = "socks_high_kit" }, Catalog);
            Assert.That(low.SockTop, Is.GreaterThan(mid.SockTop), "a low sock ends nearer the ankle");
            Assert.That(mid.SockTop, Is.GreaterThan(high.SockTop));
            Assert.That(low.Sock, Is.EqualTo(low.SockStripe), "plain socks have no stripe");
            Assert.That(mid.Sock, Is.EqualTo(0xF3F4F6u));
            Assert.That(mid.SockStripe, Is.EqualTo(0x1E5BCCu), "stripes in the kit's main colour");
            Assert.That(high.Sock, Is.EqualTo(0x1E5BCCu), "kit socks in the kit's main colour");
        }

        [Test]
        public void ShoesGlovesAndSkin()
        {
            var config = new AvatarConfig { Shoes = "shoes_fluo", Gloves = "gloves_full", SkinTone = 0 };
            KitLook look = KitLook.For(config, Catalog);
            Assert.That(look.Shoe, Is.EqualTo(0xD9F99Du));
            Assert.That(look.Gloves, Is.EqualTo(GloveKind.Full));
            Assert.That(look.Skin, Is.EqualTo(KitLook.Parse(Catalog.SkinTones[0], 0)));
            Assert.That(KitLook.For(new AvatarConfig { Gloves = "gloves_none" }, Catalog).Gloves, Is.EqualTo(GloveKind.None));
            Assert.That(KitLook.For(new AvatarConfig { SkinTone = 99 }, Catalog).Skin, Is.EqualTo(KitLook.Parse(Catalog.SkinTones[Catalog.SkinTones.Count - 1], 0)));
        }

        [Test]
        public void UnknownIdsFallBackToTheFirstItem()
        {
            var config = new AvatarConfig { Jersey = "no_such_kit", Bib = "x", Socks = "y", Shoes = "z", Gloves = "w" };
            KitLook look = KitLook.For(config, Catalog);
            Assert.That(look.JerseyId, Is.EqualTo(Catalog.First(ItemCategory.Jersey).Id));
            Assert.That(look.JerseyId, Is.EqualTo("zycle_official"), "an unknown jersey falls back to the official one");
            Assert.That(look.Gloves, Is.EqualTo(GloveKind.Full), "an unknown glove id (a saved fingerless choice) gives full gloves");
            Assert.That(KitLook.For(new AvatarConfig { Gloves = "gloves_fingerless" }, Catalog).Gloves, Is.EqualTo(GloveKind.Full));
            Assert.That(look.Shoe, Is.EqualTo(KitLook.Parse(Catalog.First(ItemCategory.Shoes).Colours[0], 0)));
        }

        [Test]
        public void EveryNpcKitIsAJersey()
        {
            foreach (string kit in NpcNames.Kits)
            {
                Assert.That(Catalog.Find(kit, ItemCategory.Jersey), Is.Not.Null, kit);
            }
        }
    }
}
