#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Garage;
using ZSim.Core.Npc;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>What a rider's bike is.</summary>
    [TestFixture]
    public class BikeLookTests
    {
        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        [Test]
        public void TheReferenceRidesARedEnduranceBikeInSizeL()
        {
            BikeLook look = BikeLook.Reference(Catalog);
            Assert.That(look.Family, Is.EqualTo(FrameFamily.Endurance));
            Assert.That(look.Size, Is.EqualTo(FrameSize.L));
            Assert.That(look.FrameColour, Is.EqualTo(0xC8102Eu));
            Assert.That(look.Accent, Is.EqualTo(0xF3F4F6u), "white decals on red");
            Assert.That(look.Wheels, Is.EqualTo(WheelSet.Standard));
            Assert.That(look.FrontRimM, Is.EqualTo(0.025));
            Assert.That(look.CrankLengthM, Is.EqualTo(0.1725));
            Assert.That(look.Crank, Is.EqualTo(CrankKind.Compact));
            Assert.That(look.Saddle, Is.EqualTo(SaddleKind.Road));
        }

        [Test]
        public void EveryFrameColourHasAnAccentThatStandsOut()
        {
            for (int i = 0; i < Catalog.FrameColours.Count; i++)
            {
                BikeLook look = BikeLook.For(new AvatarConfig { FrameColour = i }, Catalog, 1.75);
                Assert.That(look.Accent, Is.Not.EqualTo(look.FrameColour), Catalog.FrameColours[i]);
            }

            Assert.That(BikeLook.For(new AvatarConfig { FrameColour = 1 }, Catalog, 1.75).Accent, Is.EqualTo(0xC8102Eu), "red on black");
            Assert.That(BikeLook.For(new AvatarConfig { FrameColour = 2 }, Catalog, 1.75).Accent, Is.EqualTo(0x15161Au), "black on white");
        }

        [Test]
        public void TheWheelsRollAtTheirTyresSizeAndStayNearTheFramesWheel()
        {
            foreach (CatalogItem frame in Catalog.Of(ItemCategory.Frame))
            {
                foreach (string tyre in frame.AllowedTyres)
                {
                    BikeLook look = BikeLook.For(new AvatarConfig { Frame = frame.Id, Tyres = tyre }, Catalog, 1.75);
                    double radius = look.WheelDiameterM * 0.5;
                    Assert.That(radius, Is.InRange(0.325, 0.37), frame.Id + " " + tyre);
                    Assert.That(Math.Abs(radius - look.Geometry.WheelRadiusM), Is.LessThan(0.011), frame.Id + " " + tyre + ": the axles stay within a centimetre of the ground's height");
                }
            }

            BikeLook knobby = BikeLook.For(new AvatarConfig { Frame = "frame_mtb", Tyres = "tyre_knobby" }, Catalog, 1.75);
            Assert.That(knobby.Tread, Is.EqualTo(TyreTread.Knobby));
            Assert.That(knobby.TyreWidthM, Is.EqualTo(0.056).Within(1e-9));
        }

        [Test]
        public void ADiscGoesAtTheBackWithADeepFront()
        {
            BikeLook look = BikeLook.For(new AvatarConfig { Frame = "frame_tt", Wheels = "wheels_disc" }, Catalog, 1.75);
            Assert.That(look.RearDisc, Is.True);
            Assert.That(look.FrontRimM, Is.EqualTo(0.08));
            Assert.That(BikeLook.For(new AvatarConfig { Frame = "frame_aero", Wheels = "wheels_50" }, Catalog, 1.75).RearRimM, Is.EqualTo(0.05));
        }

        [Test]
        public void SizeAndCrankFollowTheRidersHeight()
        {
            Assert.That(BikeLook.For(AvatarConfig.Reference(), Catalog, 1.55).Size, Is.EqualTo(FrameSize.XS));
            Assert.That(BikeLook.For(AvatarConfig.Reference(), Catalog, 1.55).CrankLengthM, Is.EqualTo(0.165));
            Assert.That(BikeLook.For(AvatarConfig.Reference(), Catalog, 1.70).CrankLengthM, Is.EqualTo(0.170));
            Assert.That(BikeLook.For(AvatarConfig.Reference(), Catalog, 1.98).Size, Is.EqualTo(FrameSize.XL));
            Assert.That(BikeLook.For(AvatarConfig.Reference(), Catalog, 1.98).CrankLengthM, Is.EqualTo(0.175));
        }

        [Test]
        public void BottlesFitTheFramesCages()
        {
            Assert.That(BikeLook.For(new AvatarConfig { Frame = "frame_endurance", Bottles = 2 }, Catalog, 1.75).Bottles, Is.EqualTo(2));
            Assert.That(BikeLook.For(new AvatarConfig { Frame = "frame_tt", Bottles = 2 }, Catalog, 1.75).Bottles, Is.EqualTo(1));
            Assert.That(BikeLook.For(new AvatarConfig { Frame = "frame_mtb", Bottles = 2 }, Catalog, 1.75).Bottles, Is.EqualTo(1));
            Assert.That(BikeLook.For(new AvatarConfig { Bottles = 0 }, Catalog, 1.75).Bottles, Is.EqualTo(0));
        }

        [Test]
        public void EveryNpcBikeTypeRidesItsFamily()
        {
            foreach (NpcBikeType type in (NpcBikeType[])Enum.GetValues(typeof(NpcBikeType)))
            {
                var config = new AvatarConfig { Frame = NpcAvatars.FrameId(type), Wheels = NpcAvatars.WheelsId(type, 7u), Tyres = string.Empty };
                BikeLook look = BikeLook.For(config, Catalog, 1.75);
                Assert.That(Catalog.Find(config.Frame)!.Family, Is.EqualTo(look.Family), type.ToString());
            }
        }
    }
}
