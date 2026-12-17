#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Garage;
using ZSim.Core.Npc;
using ZSim.Core.Physics;
using ZSim.Core.Profiles;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>Garage choices as the physics sees them, for the player and for NPCs, and the effects panel.</summary>
    [TestFixture]
    public class GarageSetupTests
    {
        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        private static RidePhysicsConfig Physics => RidePhysicsConfig.Default;

        [Test]
        public void TheReferenceConfigIsThePhysicsReferenceRider()
        {
            RiderSetup setup = GarageSetup.ToRiderSetup(AvatarConfig.Reference(), 75.0, 1.80, Catalog);
            RiderSetup reference = RiderSetup.Reference;
            Assert.That(setup.TotalMassKg, Is.EqualTo(reference.TotalMassKg));
            Assert.That(setup.Position, Is.EqualTo(reference.Position));
            Assert.That(setup.Wheels, Is.EqualTo(reference.Wheels));
            Assert.That(setup.AeroHelmet, Is.EqualTo(reference.AeroHelmet));
            Assert.That(setup.Tyres, Is.EqualTo(reference.Tyres));
            Assert.That(Physics.RiderCda(setup), Is.EqualTo(0.320).Within(1e-12));
            Assert.That(GarageSetup.Reference(75.0, 1.80, Catalog).TotalMassKg, Is.EqualTo(83.0));
        }

        [TestCase("frame_endurance", RidingPosition.RoadHoods, 8.0, false)]
        [TestCase("frame_aero", RidingPosition.AeroRoad, 7.8, false)]
        [TestCase("frame_tt", RidingPosition.TimeTrial, 8.8, true)]
        [TestCase("frame_gravel", RidingPosition.Gravel, 9.4, false)]
        [TestCase("frame_mtb", RidingPosition.Mountain, 12.0, false)]
        [TestCase("frame_classic", RidingPosition.RoadHoods, 10.2, false)]
        public void TheFrameSetsThePositionAndBikeMass(string frame, RidingPosition position, double bikeKg, bool timeTrial)
        {
            RiderSetup setup = GarageSetup.ToRiderSetup(new AvatarConfig { Frame = frame }, 70.0, 1.75, Catalog);
            Assert.That(setup.Position, Is.EqualTo(position));
            Assert.That(setup.BikeMassKg, Is.EqualTo(bikeKg).Within(1e-9));
            Assert.That(setup.IsTimeTrialBike, Is.EqualTo(timeTrial));
        }

        [Test]
        public void WheelsHelmetAndTyresReachThePhysics()
        {
            var config = new AvatarConfig { Frame = "frame_aero", Wheels = "wheels_disc", Helmet = "helmet_tt_short", Tyres = "tyre_semi32" };
            RiderSetup setup = GarageSetup.ToRiderSetup(config, 70.0, 1.75, Catalog);
            Assert.That(setup.Wheels, Is.EqualTo(WheelSet.Disc));
            Assert.That(setup.BikeMassKg, Is.EqualTo(7.8 + 0.4).Within(1e-9));
            Assert.That(setup.AeroHelmet, Is.True);
            Assert.That(setup.Tyres, Is.EqualTo(TyreClass.Road));
            RiderSetup gravel = GarageSetup.ToRiderSetup(new AvatarConfig { Frame = "frame_gravel", Tyres = "tyre_gravel40" }, 70.0, 1.75, Catalog);
            Assert.That(gravel.Tyres, Is.EqualTo(TyreClass.Gravel));
        }

        [Test]
        public void WhatTheFrameCannotTakeIsRiddenAsItsDefault()
        {
            var config = new AvatarConfig { Frame = "frame_mtb", Wheels = "wheels_80", Tyres = "tyre_slick25", Helmet = "nonsense" };
            RiderSetup setup = GarageSetup.ToRiderSetup(config, 70.0, 1.75, Catalog);
            Assert.That(setup.Wheels, Is.EqualTo(WheelSet.Standard));
            Assert.That(setup.BikeMassKg, Is.EqualTo(12.0));
            Assert.That(setup.Tyres, Is.EqualTo(TyreClass.Gravel));
            Assert.That(setup.AeroHelmet, Is.False);
        }

        [Test]
        public void AProfileGivesItsWeightAndHeight()
        {
            var profile = new RiderProfile("p") { WeightKg = 61.0, HeightCm = 168 };
            RiderSetup setup = GarageSetup.ToRiderSetup(AvatarConfig.Reference(), profile, Catalog);
            Assert.That(setup.RiderMassKg, Is.EqualTo(61.0));
            Assert.That(setup.HeightM, Is.EqualTo(1.68).Within(1e-12));
        }

        // ---- the effects panel (the design's example) ------------------------------------------------------------

        [Test]
        public void TheEffectsPanelMatchesTheMockupsExample()
        {
            var config = new AvatarConfig { Frame = "frame_aero", Wheels = "wheels_50", Helmet = "helmet_aero", Tyres = "tyre_slick25" };
            GarageEffects effects = GarageEffects.Of(config, 61.0, 1.68, Catalog, Physics);
            Assert.That(effects.CdaM2, Is.EqualTo(0.254).Within(0.0005));
            Assert.That(effects.CdaChange, Is.EqualTo(-0.09).Within(0.005));
            Assert.That(effects.Crr, Is.EqualTo(0.0040));
            Assert.That(effects.TotalMassKg, Is.EqualTo(69.0).Within(1e-9));
            Assert.That(effects.Drafts, Is.True);
            Assert.That(effects.SpeedKmh, Is.EqualTo(40.0).Within(0.15));
            Assert.That(effects.SpeedGainKmh, Is.EqualTo(1.2).Within(0.15));
        }

        [Test]
        public void TheReferenceBikeChangesNothingAndATimeTrialBikeDoesNotDraft()
        {
            GarageEffects reference = GarageEffects.Of(AvatarConfig.Reference(), 75.0, 1.80, Catalog, Physics);
            Assert.That(reference.CdaChange, Is.EqualTo(0.0).Within(1e-12));
            Assert.That(reference.SpeedGainKmh, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(GarageEffects.Of(new AvatarConfig { Frame = "frame_tt" }, 75.0, 1.80, Catalog, Physics).Drafts, Is.False);
        }

        // ---- NPCs ---------------------------------------------------------------------------------------------------------

        private static IReadOnlyList<NpcPersonality> Field()
        {
            var riders = new List<NpcPersonality>(NpcCatalog.Pacers);
            riders.AddRange(RaceFieldGenerator.Generate(new RaceFieldOptions { RiderCount = 60, Seed = 7, IdPrefix = "racer" }));
            return riders;
        }

        [Test]
        public void AnNpcRidesWhatItWears()
        {
            foreach (NpcPersonality npc in Field())
            {
                NpcAvatar avatar = NpcAvatars.For(npc, Catalog);
                RiderSetup worn = GarageSetup.ToRiderSetup(avatar.Config, npc.WeightKg, npc.HeightCm / 100.0, Catalog);
                RiderSetup ridden = GarageSetup.ForNpc(npc, Catalog);
                Assert.That(ridden.Position, Is.EqualTo(worn.Position), npc.Id);
                Assert.That(ridden.Wheels, Is.EqualTo(worn.Wheels), npc.Id);
                Assert.That(ridden.AeroHelmet, Is.EqualTo(worn.AeroHelmet), npc.Id);
                Assert.That(ridden.Tyres, Is.EqualTo(worn.Tyres), npc.Id);
                Assert.That(ridden.TotalMassKg, Is.EqualTo(worn.TotalMassKg), npc.Id);
                Assert.That(avatar.Config.SameAs(avatar.Config.Normalised(Catalog)), Is.True, npc.Id);
            }
        }

        [Test]
        public void AnNpcWearsItsKitOnItsBikeTypesFrameAndLooksTheSameEveryTime()
        {
            foreach (NpcPersonality npc in Field())
            {
                NpcAvatar a = NpcAvatars.For(npc, Catalog);
                Assert.That(a.Config.Jersey, Is.EqualTo(npc.Kit), npc.Id);
                Assert.That(a.Config.Frame, Is.EqualTo(NpcAvatars.FrameId(npc.BikeType)), npc.Id);
                Assert.That(a.HeightCm, Is.EqualTo(npc.HeightCm));
                Assert.That(NpcAvatars.For(npc, Catalog).Config.SameAs(a.Config), Is.True, npc.Id);
            }
        }

        [Test]
        public void AFieldOfSixtyLooksVaried()
        {
            var looks = Field().Select(n => NpcAvatars.For(n, Catalog)).ToList();
            Assert.That(looks.Select(l => l.Config.Hair).Distinct().Count(), Is.GreaterThanOrEqualTo(6));
            Assert.That(looks.Select(l => l.Config.SkinTone).Distinct().Count(), Is.GreaterThanOrEqualTo(6));
            Assert.That(looks.Select(l => l.Config.Helmet).Distinct().Count(), Is.GreaterThanOrEqualTo(3));
            Assert.That(looks.Select(l => l.Sex).Distinct().Count(), Is.EqualTo(2));
            Assert.That(looks.Select(l => l.Config.FrameColour).Distinct().Count(), Is.EqualTo(Catalog.FrameColours.Count));
        }

        [Test]
        public void TimeTrialNpcsWearATimeTrialHelmetOnDeepWheels()
        {
            for (uint hash = 0; hash < 16; hash++)
            {
                Assert.That(NpcAvatars.HelmetId(NpcBikeType.TimeTrial, hash), Does.StartWith("helmet_tt_"));
                Assert.That(NpcAvatars.WheelsId(NpcBikeType.TimeTrial, hash), Is.AnyOf("wheels_80", "wheels_disc"));
                Assert.That(NpcAvatars.HelmetId(NpcBikeType.Mtb, hash), Is.EqualTo("helmet_trail"));
            }
        }

        [Test]
        public void SettingUpAnNpcAllocatesNothing()
        {
            IReadOnlyList<NpcPersonality> field = Field();
            ItemCatalog catalog = Catalog;
            foreach (NpcPersonality npc in field)
            {
                GarageSetup.ForNpc(npc, catalog);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            double total = 0.0;
            for (int i = 0; i < field.Count; i++)
            {
                total += GarageSetup.ForNpc(field[i], catalog).TotalMassKg;
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(total, Is.GreaterThan(0.0));
            Assert.That(allocated, Is.EqualTo(0), "bytes allocated setting up " + field.Count + " NPCs");
        }
    }
}
