#nullable enable
using NUnit.Framework;
using ZSim.Core.Garage;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>The Garage's four bars: every bike fills most of each bar, and the bars follow the physics.</summary>
    [TestFixture]
    public class GarageRatingsTests
    {
        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        private static GarageRatingScale Scale(double massKg = 75.0, double heightM = 1.80)
        {
            return GarageRatingScale.For(Catalog, RidePhysicsConfig.Default, massKg, heightM);
        }

        [TestCase(55.0, 1.60)]
        [TestCase(75.0, 1.80)]
        [TestCase(110.0, 1.98)]
        public void NoCombinationShowsFewerThanTheFloorAndTheBestShowsAll(double massKg, double heightM)
        {
            GarageRatingScale scale = Scale(massKg, heightM);
            int fewest = GarageRatings.Segments;
            int most = 0;
            foreach (CatalogItem frame in Catalog.Of(ItemCategory.Frame))
            {
                foreach (string wheels in frame.AllowedWheels)
                {
                    foreach (string tyres in frame.AllowedTyres)
                    {
                        foreach (string helmet in new[] { "helmet_road", "helmet_tt_short" })
                        {
                            GarageRatings r = scale.Rate(new AvatarConfig { Frame = frame.Id, Wheels = wheels, Tyres = tyres, Helmet = helmet });
                            foreach (double fill in new[] { r.FlatSpeed, r.Climbing, r.Lightness, r.Aero })
                            {
                                Assert.That(fill, Is.InRange(GarageRatings.FloorSegments / 10.0 - 1e-9, 1.0 + 1e-9));
                                fewest = System.Math.Min(fewest, GarageRatings.Lit(fill));
                                most = System.Math.Max(most, GarageRatings.Lit(fill));
                            }
                        }
                    }
                }
            }

            Assert.That(fewest, Is.EqualTo(GarageRatings.FloorSegments), "the worst combination sits on the floor");
            Assert.That(most, Is.EqualTo(GarageRatings.Segments), "the best fills the bar");
        }

        [Test]
        public void TheEnduranceAeroAndMountainBikesLandWhereExpected()
        {
            GarageRatingScale scale = Scale();
            GarageRatings endurance = scale.Rate(AvatarConfig.Reference());
            GarageRatings aero = scale.Rate(new AvatarConfig { Frame = "frame_aero", Wheels = "wheels_80", Tyres = "tyre_slick25", Helmet = "helmet_aero" });
            GarageRatings mtb = scale.Rate(new AvatarConfig { Frame = "frame_mtb", Wheels = "wheels_shallow", Tyres = "tyre_knobby" });

            Assert.That(aero.FlatSpeed, Is.GreaterThan(endurance.FlatSpeed));
            Assert.That(aero.Aero, Is.GreaterThan(endurance.Aero));
            Assert.That(endurance.FlatSpeed, Is.GreaterThan(mtb.FlatSpeed));
            Assert.That(endurance.Climbing, Is.GreaterThan(mtb.Climbing));
            Assert.That(endurance.Lightness, Is.GreaterThan(mtb.Lightness));
            Assert.That(GarageRatings.Lit(mtb.Lightness), Is.EqualTo(GarageRatings.FloorSegments), "the mountain bike is the heaviest choice");
            Assert.That(GarageRatings.Lit(endurance.FlatSpeed), Is.InRange(7, 9), "the reference bike is in the middle of the flat bar");
            Assert.That(endurance.Drafts && aero.Drafts && mtb.Drafts, Is.True);
        }

        [Test]
        public void TheTimeTrialBikeDoesNotDraftAndLeadsOnAero()
        {
            GarageRatings tt = Scale().Rate(new AvatarConfig { Frame = "frame_tt", Wheels = "wheels_disc", Helmet = "helmet_tt_short", Tyres = "tyre_slick25" });
            Assert.That(tt.Drafts, Is.False);
            Assert.That(GarageRatings.Lit(tt.Aero), Is.EqualTo(GarageRatings.Segments));
            Assert.That(GarageRatings.Lit(tt.FlatSpeed), Is.EqualTo(GarageRatings.Segments));
        }

        [Test]
        public void TheBarsAreMonotonicInDragAndMass()
        {
            GarageRatingScale scale = Scale();
            GarageRatings shallow = scale.Rate(new AvatarConfig { Frame = "frame_aero", Wheels = "wheels_shallow" });
            GarageRatings deep = scale.Rate(new AvatarConfig { Frame = "frame_aero", Wheels = "wheels_80" });
            Assert.That(deep.CdaM2, Is.LessThan(shallow.CdaM2));
            Assert.That(deep.Aero, Is.GreaterThan(shallow.Aero));
            Assert.That(deep.TotalMassKg, Is.GreaterThan(shallow.TotalMassKg));
            Assert.That(deep.Lightness, Is.LessThan(shallow.Lightness));

            GarageRatings classic = scale.Rate(new AvatarConfig { Frame = "frame_classic" });
            GarageRatings endurance = scale.Rate(new AvatarConfig { Frame = "frame_endurance" });
            Assert.That(classic.TotalMassKg, Is.GreaterThan(endurance.TotalMassKg));
            Assert.That(classic.Lightness, Is.LessThan(endurance.Lightness));
            Assert.That(classic.Climbing, Is.LessThan(endurance.Climbing));
        }

        [Test]
        public void ACosmeticItemChangesNothing()
        {
            GarageRatingScale scale = Scale();
            GarageRatings plain = scale.Rate(AvatarConfig.Reference());
            AvatarConfig dressed = AvatarConfig.Reference();
            dressed.Jersey = "zycle_black";
            dressed.Glasses = "glasses_none";
            dressed.Hair = "hair_long";
            dressed.Socks = "socks_tall_plain";
            GarageRatings other = scale.Rate(dressed);
            Assert.That(other.FlatSpeed, Is.EqualTo(plain.FlatSpeed));
            Assert.That(other.Climbing, Is.EqualTo(plain.Climbing));
            Assert.That(other.Lightness, Is.EqualTo(plain.Lightness));
            Assert.That(other.Aero, Is.EqualTo(plain.Aero));
        }
    }
}
