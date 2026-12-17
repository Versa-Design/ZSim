#nullable enable
using System;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ZSim.Core.Garage;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>Presets and the garage file.</summary>
    [TestFixture]
    public class GarageStoreTests
    {
        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        // ---- AvatarConfig ------------------------------------------------------------------------------------------------

        [Test]
        public void UnknownIdsFallBackToTheFirstItemOfTheirCategory()
        {
            var config = new AvatarConfig { Jersey = "rainbow", Helmet = "zycle_red", Hair = null!, Frame = "frame_rocket" };
            AvatarConfig n = config.Normalised(Catalog);
            Assert.That(n.Jersey, Is.EqualTo("zycle_official"), "the official kit");
            Assert.That(n.Helmet, Is.EqualTo("helmet_road"), "an id of another category does not count");
            Assert.That(n.Hair, Is.EqualTo("hair_crop"));
            Assert.That(n.Frame, Is.EqualTo("frame_endurance"));
        }

        [Test]
        public void TyresAndWheelsTheFrameCannotTakeBecomeItsDefaults()
        {
            AvatarConfig aero = new AvatarConfig { Frame = "frame_aero", Tyres = "tyre_knobby", Wheels = "wheels_80" }.Normalised(Catalog);
            Assert.That(aero.Tyres, Is.EqualTo("tyre_slick25"));
            Assert.That(aero.Wheels, Is.EqualTo("wheels_80"));
            AvatarConfig mtb = new AvatarConfig { Frame = "frame_mtb", Tyres = "tyre_gravel40", Wheels = "wheels_disc" }.Normalised(Catalog);
            Assert.That(mtb.Tyres, Is.EqualTo("tyre_gravel40"));
            Assert.That(mtb.Wheels, Is.EqualTo("wheels_shallow"));
        }

        [Test]
        public void IndicesBottlesAndNamesAreKeptInRange()
        {
            AvatarConfig n = new AvatarConfig { SkinTone = 99, HairColour = -1, FrameColour = 6, Bottles = 5, Name = "   ", Build = (BodyBuild)7 }.Normalised(Catalog);
            Assert.That(n.SkinTone, Is.EqualTo(0));
            Assert.That(n.HairColour, Is.EqualTo(0));
            Assert.That(n.FrameColour, Is.EqualTo(0));
            Assert.That(n.Bottles, Is.EqualTo(2));
            Assert.That(n.Name, Is.Null);
            Assert.That(n.Build, Is.EqualTo(BodyBuild.Athletic));
            Assert.That(new AvatarConfig { Name = "  A very long preset name indeed  " }.Normalised(Catalog).Name, Is.EqualTo("A very long preset n"));
        }

        [Test]
        public void TheReferenceConfigIsAlreadyNormal()
        {
            Assert.That(AvatarConfig.Reference().Normalised(Catalog).SameAs(AvatarConfig.Reference()), Is.True);
        }

        [Test]
        public void AConfigSurvivesAJsonRoundTrip()
        {
            var config = new AvatarConfig
            {
                Name = "Sunday",
                Build = BodyBuild.Slim,
                SkinTone = 5,
                Hair = "hair_braid",
                HairColour = 4,
                Face = "face_3",
                Helmet = "helmet_tt_long",
                Glasses = "glasses_none",
                Cap = "cap_kit",
                Jersey = "soto_red",
                Bib = "bib_kit",
                Socks = "socks_high_stripe",
                Shoes = "shoes_fluo",
                Gloves = "gloves_full",
                Frame = "frame_tt",
                FrameColour = 3,
                Wheels = "wheels_disc",
                Tyres = "tyre_slick25",
                Bottles = 0,
                BarComputer = true,
                NumberPlates = false,
            };
            Assert.That(AvatarConfig.FromJObject(config.ToJObject()).SameAs(config), Is.True);
        }

        [Test]
        public void FieldsOfTheWrongTypeKeepTheirDefaults()
        {
            var o = JObject.Parse("{\"jersey\": 7, \"skin\": \"dark\", \"bottles\": 1.5, \"barComputer\": \"yes\", \"build\": \"2\", \"frame\": \"frame_mtb\"}");
            AvatarConfig c = AvatarConfig.FromJObject(o);
            var d = new AvatarConfig();
            Assert.That(c.Jersey, Is.EqualTo(d.Jersey));
            Assert.That(c.SkinTone, Is.EqualTo(d.SkinTone));
            Assert.That(c.Bottles, Is.EqualTo(d.Bottles));
            Assert.That(c.BarComputer, Is.EqualTo(d.BarComputer));
            Assert.That(c.Build, Is.EqualTo(d.Build));
            Assert.That(c.Frame, Is.EqualTo("frame_mtb"));
        }

        // ---- RiderGarage and GarageStore ---------------------------------------------------------------------------------

        [Test]
        public void ANewRiderHasTheRoadRaceAndGravelPresetsWithTheRoadOneActive()
        {
            RiderGarage garage = new GarageStore(Catalog).For("rider-1");
            Assert.That(garage.Presets, Has.Count.EqualTo(3));
            Assert.That(garage.ActiveIndex, Is.EqualTo(0));
            Assert.That(garage.Active.SameAs(AvatarConfig.Reference()), Is.True, "what every rider rode before the garage");
            Assert.That(garage.Presets[1].Frame, Is.EqualTo("frame_aero"));
            Assert.That(garage.Presets[2].Frame, Is.EqualTo("frame_gravel"));
            Assert.That(RiderGarage.DefaultNameKey(0), Is.EqualTo("garage.preset.1"));
            Assert.That(RiderGarage.DefaultNameKey(1), Is.EqualTo("garage.preset.2"));
            Assert.That(RiderGarage.DefaultNameKey(2), Is.EqualTo("garage.preset.3"));
            for (int i = 0; i < 3; i++)
            {
                Assert.That(garage.Presets[i].Name, Is.Null);
                Assert.That(garage.Presets[i].SameAs(garage.Presets[i].Normalised(Catalog)), Is.True);
            }
        }

        [Test]
        public void ActiveIsACopyAndSetNormalises()
        {
            RiderGarage garage = new GarageStore(Catalog).For("r");
            garage.Active.Jersey = "alta_blue";
            Assert.That(garage.Active.Jersey, Is.EqualTo("zycle_official"));
            garage.Set(0, new AvatarConfig { Frame = "frame_gravel", Tyres = "tyre_slick25" });
            Assert.That(garage.Presets[0].Tyres, Is.EqualTo("tyre_gravel40"));
            garage.ActiveIndex = 5;
            Assert.That(garage.ActiveIndex, Is.EqualTo(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => garage.Set(3, new AvatarConfig()));
        }

        [Test]
        public void RenameAndResetKeepWhatTheySay()
        {
            RiderGarage garage = new GarageStore(Catalog).For("r");
            garage.Set(1, new AvatarConfig { Jersey = "costa_yellow" });
            garage.Rename(1, "  Crit  ");
            Assert.That(garage.Presets[1].Name, Is.EqualTo("Crit"));
            Assert.That(garage.Presets[1].Jersey, Is.EqualTo("costa_yellow"));
            garage.Reset(1);
            Assert.That(garage.Presets[1].Name, Is.EqualTo("Crit"), "RESET keeps the name");
            Assert.That(garage.Presets[1].Frame, Is.EqualTo("frame_aero"));
            Assert.That(garage.Presets[1].Jersey, Is.EqualTo("zycle_aero"));
            garage.Rename(1, "");
            Assert.That(garage.Presets[1].Name, Is.Null);
        }

        [Test]
        public void TheStoreSurvivesAJsonRoundTrip()
        {
            var store = new GarageStore(Catalog);
            RiderGarage a = store.For("a");
            a.Set(2, new AvatarConfig { Name = "Winter", Jersey = "escarcha_navy", Frame = "frame_classic" });
            a.ActiveIndex = 2;
            store.For("b").ActiveIndex = 1;

            GarageStore back = GarageStore.Parse(store.ToJson(), Catalog);
            Assert.That(back.RiderIds, Is.EquivalentTo(new[] { "a", "b" }));
            Assert.That(back.For("a").ActiveIndex, Is.EqualTo(2));
            Assert.That(back.For("a").Active.SameAs(a.Active), Is.True);
            Assert.That(back.For("b").ActiveIndex, Is.EqualTo(1));
            Assert.That(back.ToJson(), Is.EqualTo(store.ToJson()));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not json")]
        [TestCase("[1, 2]")]
        [TestCase("{\"riders\": 4}")]
        public void AnUnreadableFileGivesAnEmptyStore(string? json)
        {
            GarageStore store = GarageStore.Parse(json, Catalog);
            Assert.That(store.RiderIds, Is.Empty);
            Assert.That(store.For("x").Active.SameAs(AvatarConfig.Reference()), Is.True);
        }

        [Test]
        public void ABadPresetOrActiveIndexFallsBackSlotBySlot()
        {
            string json = "{\"version\": 1, \"riders\": {\"r\": {\"active\": 9, \"presets\": [\"oops\", {\"jersey\": \"riu_blue\", \"frame\": \"frame_none\"}]}, \"\": {}, \"s\": 3}}";
            GarageStore store = GarageStore.Parse(json, Catalog);
            RiderGarage r = store.For("r");
            Assert.That(r.ActiveIndex, Is.EqualTo(0));
            Assert.That(r.Presets[0].SameAs(RiderGarage.DefaultPreset(0)), Is.True);
            Assert.That(r.Presets[1].Jersey, Is.EqualTo("riu_blue"));
            Assert.That(r.Presets[1].Frame, Is.EqualTo("frame_endurance"));
            Assert.That(r.Presets[2].Frame, Is.EqualTo("frame_gravel"));
            Assert.That(store.RiderIds, Is.EquivalentTo(new[] { "r" }));
        }

        [Test]
        public void RemovingARiderForgetsTheirGarage()
        {
            var store = new GarageStore(Catalog);
            store.For("gone").ActiveIndex = 2;
            Assert.That(store.Remove("gone"), Is.True);
            Assert.That(store.For("gone").ActiveIndex, Is.EqualTo(0));
        }
    }
}
