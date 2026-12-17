#nullable enable
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Garage;
using ZSim.Core.Npc;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>The built-in garage and its JSON file testdata/garage/catalog.json.</summary>
    [TestFixture]
    public class ItemCatalogTests
    {
        private const string GoldenPath = "testdata/garage/catalog.json";

        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        [TestCase(ItemCategory.Jersey, 21)]
        [TestCase(ItemCategory.Bib, 6)]
        [TestCase(ItemCategory.Socks, 9)]
        [TestCase(ItemCategory.Shoes, 6)]
        [TestCase(ItemCategory.Gloves, 2)]
        [TestCase(ItemCategory.Helmet, 9)]
        [TestCase(ItemCategory.Glasses, 7)]
        [TestCase(ItemCategory.Cap, 4)]
        [TestCase(ItemCategory.Hair, 10)]
        [TestCase(ItemCategory.Face, 6)]
        [TestCase(ItemCategory.Frame, 6)]
        [TestCase(ItemCategory.Wheels, 4)]
        [TestCase(ItemCategory.Tyres, 5)]
        public void TheGarageHasThePlansItemCounts(ItemCategory category, int count)
        {
            Assert.That(Catalog.Of(category), Has.Count.EqualTo(count));
        }

        [Test]
        public void PalettesHaveEightSkinTonesEightHairColoursAndSixFrameColours()
        {
            Assert.That(Catalog.SkinTones, Has.Count.EqualTo(8));
            Assert.That(Catalog.HairColours, Has.Count.EqualTo(8));
            Assert.That(Catalog.FrameColours, Has.Count.EqualTo(6));
        }

        [Test]
        public void EightHelmetsAndNoneThreeOfThemAero()
        {
            Assert.That(Catalog.Of(ItemCategory.Helmet).Count(h => !h.IsNone), Is.EqualTo(8));
            Assert.That(Catalog.Of(ItemCategory.Helmet).Where(h => h.AeroHelmet).Select(h => h.Id),
                Is.EquivalentTo(new[] { "helmet_aero", "helmet_tt_long", "helmet_tt_short" }));
            Assert.That(Catalog.Of(ItemCategory.Glasses).Count(g => !g.IsNone), Is.EqualTo(6));
        }

        [Test]
        public void JerseysUseTenPatternsEveryCutAndIncludeEveryNpcKit()
        {
            var jerseys = Catalog.Of(ItemCategory.Jersey);
            Assert.That(jerseys.Where(j => j.Print == null).Select(j => j.Pattern).Distinct().Count(), Is.EqualTo(10));
            Assert.That(jerseys.Select(j => j.Cut).Distinct().Count(), Is.EqualTo(Enum.GetValues(typeof(JerseyCut)).Length));
            Assert.That(jerseys.Count(j => j.Id.StartsWith("zycle_", StringComparison.Ordinal)), Is.EqualTo(5), "the official kit and four Zycle team kits");
            foreach (string kit in NpcNames.Kits)
            {
                Assert.That(Catalog.Find(kit, ItemCategory.Jersey), Is.Not.Null, kit);
            }
        }

        [Test]
        public void EveryIdIsUniqueAndHasANameKey()
        {
            Assert.That(Catalog.Items.Select(i => i.Id).Distinct().Count(), Is.EqualTo(Catalog.Items.Count));
            Assert.That(Catalog.Items.All(i => i.NameKey == "garage.item." + i.Id), Is.True);
        }

        [TestCase("frame_endurance", RidingPosition.RoadHoods, 8.0, "tyre_slick28")]
        [TestCase("frame_aero", RidingPosition.AeroRoad, 7.8, "tyre_slick25")]
        [TestCase("frame_tt", RidingPosition.TimeTrial, 8.8, "tyre_slick25")]
        [TestCase("frame_gravel", RidingPosition.Gravel, 9.4, "tyre_gravel40")]
        [TestCase("frame_mtb", RidingPosition.Mountain, 12.0, "tyre_knobby")]
        [TestCase("frame_classic", RidingPosition.RoadHoods, 10.2, "tyre_slick25")]
        public void FramesHaveThePositionMassAndDefaultTyreOfDecisionSix(string id, RidingPosition position, double massKg, string defaultTyre)
        {
            CatalogItem frame = Catalog.Find(id, ItemCategory.Frame)!;
            Assert.That(frame.Position, Is.EqualTo(position));
            Assert.That(frame.MassKg, Is.EqualTo(massKg));
            Assert.That(frame.AllowedTyres[0], Is.EqualTo(defaultTyre));
            Assert.That(frame.AllowedWheels[0], Is.EqualTo("wheels_shallow"));
        }

        [Test]
        public void RoadFramesTakeRoadTyresAndOffRoadFramesTakeGravelTyres()
        {
            foreach (string road in new[] { "frame_endurance", "frame_aero", "frame_tt", "frame_classic" })
            {
                Assert.That(Catalog.Find(road)!.AllowedTyres, Is.EquivalentTo(new[] { "tyre_slick25", "tyre_slick28", "tyre_semi32" }), road);
            }

            Assert.That(Catalog.Find("frame_gravel")!.AllowedTyres, Is.EquivalentTo(new[] { "tyre_semi32", "tyre_gravel40" }));
            Assert.That(Catalog.Find("frame_mtb")!.AllowedTyres, Is.EquivalentTo(new[] { "tyre_gravel40", "tyre_knobby" }));
        }

        [Test]
        public void WheelsCarryTheirAeroClassAndMass()
        {
            Assert.That(Catalog.Find("wheels_shallow")!.Wheels, Is.EqualTo(WheelSet.Standard));
            Assert.That(Catalog.Find("wheels_50")!.MassKg, Is.EqualTo(0.2));
            Assert.That(Catalog.Find("wheels_80")!.Wheels, Is.EqualTo(WheelSet.Aero80mm));
            Assert.That(Catalog.Find("wheels_disc")!.MassKg, Is.EqualTo(0.4));
        }

        [Test]
        public void TheCatalogueSurvivesAJsonRoundTrip()
        {
            string json = ItemCatalogJson.Write(Catalog);
            ItemCatalog back = ItemCatalogJson.Parse(json);
            Assert.That(ItemCatalogJson.Write(back), Is.EqualTo(json));
            Assert.That(back.Items, Has.Count.EqualTo(Catalog.Items.Count));
        }

        /// <summary>
        /// testdata/garage/catalog.json is the built-in catalogue as written by <see cref="ItemCatalogJson.Write"/>. After a
        /// deliberate change, run the tests once with ZSIM_WRITE_GOLDEN=1 to rewrite it.
        /// </summary>
        [Test]
        public void TheCatalogueFileMatchesTheBuiltInCatalogue()
        {
            string json = ItemCatalogJson.Write(Catalog);
            string path = Path.Combine(RepositoryRoot(), GoldenPath.Replace('/', Path.DirectorySeparatorChar));
            if (Environment.GetEnvironmentVariable("ZSIM_WRITE_GOLDEN") == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, json.Replace("\r\n", "\n") + "\n");
            }

            Assert.That(File.Exists(path), Is.True, GoldenPath + " is missing: run the tests with ZSIM_WRITE_GOLDEN=1");
            string onDisk = File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n');
            Assert.That(onDisk, Is.EqualTo(json.Replace("\r\n", "\n")), GoldenPath + " is out of date: run the tests with ZSIM_WRITE_GOLDEN=1");
            Assert.That(ItemCatalogJson.Write(ItemCatalogJson.Parse(onDisk)).Replace("\r\n", "\n"), Is.EqualTo(onDisk));
        }

        [TestCase("{")]
        [TestCase("{\"version\": 2, \"palettes\": {}, \"items\": []}")]
        [TestCase("{\"version\": 1, \"items\": []}")]
        [TestCase("{\"version\": 1, \"palettes\": {\"skin\": [\"#000000\"], \"hair\": [\"#000000\"], \"frame\": [\"#000000\"]}, \"items\": [{\"id\": \"x\", \"category\": \"rocket\"}]}")]
        public void ABrokenCatalogueFileIsRefusedWithAReason(string json)
        {
            Assert.Throws<InvalidDataException>(() => ItemCatalogJson.Parse(json));
        }

        [Test]
        public void ACatalogueWithAFrameOnAnUnknownTyreIsRefused()
        {
            var root = Newtonsoft.Json.Linq.JObject.Parse(ItemCatalogJson.Write(Catalog));
            var mtb = root["items"]!.First(i => (string?)i["id"] == "frame_mtb");
            mtb["allowedTyres"] = new Newtonsoft.Json.Linq.JArray("tyre_tractor");
            Assert.Throws<InvalidDataException>(() => ItemCatalogJson.Parse(root.ToString()));
        }

        [Test]
        public void ACatalogueWithADuplicateIdIsRefused()
        {
            var items = Catalog.Items.ToList();
            items.Add(new CatalogItem("zycle_red", ItemCategory.Bib));
            Assert.Throws<ArgumentException>(() => new ItemCatalog(items, Catalog.SkinTones, Catalog.HairColours, Catalog.FrameColours));
        }

        private static string RepositoryRoot()
        {
            string? directory = TestContext.CurrentContext.TestDirectory;
            while (!string.IsNullOrEmpty(directory))
            {
                if (Directory.Exists(Path.Combine(directory, "testdata")) && Directory.Exists(Path.Combine(directory, "core")))
                {
                    return directory;
                }

                directory = Path.GetDirectoryName(directory);
            }

            throw new DirectoryNotFoundException("The repository root (with testdata/ and core/) was not found above " + TestContext.CurrentContext.TestDirectory + ".");
        }
    }
}
