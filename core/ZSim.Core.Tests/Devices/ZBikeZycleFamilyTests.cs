#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>
    /// Every Zycle trainer and only Zycle trainers. A trainer is Zycle by its Zycle service, else its legacy BTP
    /// service; the name and the DIS strings only name it on screen.
    /// </summary>
    [TestFixture]
    public class ZBikeZycleFamilyTests
    {
        private const string GetCogs = "write db6d0005 11 00 (no rsp)";

        [Test]
        public void AZBike20OnV116RidesThroughTheZycleService()
        {
            var rig = new BikeRig(BikeProfile.ZBike20V116());
            rig.Controller.SetMassesAsync(80.0, 12.0);

            rig.ConnectReady();
            rig.RunUntil(() => rig.Controller.MassesSupport != MassesSupport.Unknown, TimeSpan.FromSeconds(5));
            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Bike.ShiftToGear(5);
            rig.Advance(TimeSpan.FromSeconds(1.1));

            BikeCapabilities capabilities = rig.Controller.Capabilities!;
            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.ZBike20));
                Assert.That(capabilities.HasZycleService, Is.True);
                Assert.That(capabilities.GearReadout, Is.EqualTo(GearReadoutSources.Periodic), "Zycle Information; BTP is gone");
                Assert.That(capabilities.HasGears, Is.True);
                Assert.That(capabilities.VirtualShifting, Is.False);
                Assert.That(capabilities.RaceMode, Is.True);
                Assert.That(capabilities.AeroHalfFactor, Is.True, "fixed in V1.16");
                Assert.That(capabilities.SpeedScaleBug, Is.False);
                Assert.That(rig.Controller.MassesSupport, Is.EqualTo(MassesSupport.Supported));
                Assert.That(rig.Controller.CurrentGear?.TableIndex, Is.EqualTo(5));
                Assert.That(rig.Link.Log, Has.None.EqualTo(GetCogs), "cogs are the Infinity's");
                Assert.That(rig.Link.Log, Has.None.StartsWith("subscribe f03e"));
            });
        }

        [Test]
        public void TheZProV2RidesWithoutGearsAndUsesItsOwnRanges()
        {
            var rig = new BikeRig(BikeProfile.ZProV2());
            rig.Controller.SetMassesAsync(75.0, 10.0);

            rig.ConnectReady();
            rig.RunUntil(() => rig.Controller.MassesSupport != MassesSupport.Unknown, TimeSpan.FromSeconds(5));

            BikeCapabilities capabilities = rig.Controller.Capabilities!;
            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.OtherZycle));
                Assert.That(rig.Controller.ProductName, Is.EqualTo("Zycle ZPro"));
                Assert.That(rig.Controller.RefusalOf(BikeRig.PlatformId), Is.EqualTo(BikeRefusal.None));
                Assert.That(capabilities.HasZycleService, Is.True);
                Assert.That(capabilities.HasGears, Is.False);
                Assert.That(capabilities.VirtualShifting, Is.False);
                Assert.That(capabilities.RaceMode, Is.True);
                Assert.That(capabilities.ResistanceMax, Is.EqualTo(200));
                Assert.That(capabilities.PowerMax, Is.EqualTo(4000));
                Assert.That(rig.Controller.MassesSupport, Is.EqualTo(MassesSupport.Supported));
                Assert.That(rig.Link.Log, Has.None.EqualTo(GetCogs));
            });
        }

        [Test]
        public void TheZProV1IsZycleByItsBtpService()
        {
            var rig = new BikeRig(BikeProfile.ZProV1());

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.OtherZycle));
                Assert.That(rig.Controller.ProductName, Is.EqualTo("Zycle ZPro"));
                Assert.That(rig.Controller.Capabilities!.HasGears, Is.False);
                Assert.That(rig.Controller.Capabilities!.RaceMode, Is.False);
                Assert.That(rig.Link.Log, Has.None.StartsWith("subscribe f03e"), "the BTP page is read only for a ZBike 2.0's gear");
            });
        }

        [Test]
        public void AZDriveIsZycleByItsBtpService()
        {
            var rig = new BikeRig(BikeProfile.ZDriveMax());

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.OtherZycle));
                Assert.That(rig.Controller.ProductName, Is.EqualTo("ZDrive MAX"));
                Assert.That(rig.Controller.Capabilities!.HasGears, Is.False);
            });
        }

        [Test]
        public void ATrainerNamedLikeAZBikeIsStillRefusedWithoutAZycleService()
        {
            BikeProfile impostor = BikeProfile.GenericFtms();
            impostor.AdvertisedName = "ZInfinity";
            impostor.ModelNumber = "ZInfinity";
            var rig = new BikeRig(impostor);

            rig.Controller.Connect(BikeRig.PlatformId, impostor.AdvertisedName);
            rig.Advance(TimeSpan.FromSeconds(3));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.State, Is.Not.EqualTo(ConnectionState.Ready));
                Assert.That(rig.Controller.RefusalOf(BikeRig.PlatformId), Is.EqualTo(BikeRefusal.NotZycle));
            });
        }

        [Test]
        public void AZycleUnitWithoutFitnessMachineIsRefused()
        {
            BikeProfile profile = BikeProfile.ZProV2();
            profile.HasFtms = false;
            var rig = new BikeRig(profile);
            var refused = new List<BikeRefusal>();
            rig.Controller.Refused += (id, reason) => refused.Add(reason);

            rig.Controller.Connect(BikeRig.PlatformId, profile.AdvertisedName);
            rig.Advance(TimeSpan.FromSeconds(3));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.State, Is.Not.EqualTo(ConnectionState.Ready));
                Assert.That(refused.FirstOrDefault(), Is.EqualTo(BikeRefusal.NoFitnessMachine));
                Assert.That(rig.Controller.LastError, Does.Contain("has no Fitness Machine Service"));
            });
        }

        [Test]
        public void ARefusalIsForgottenWhenTheTrainerIsAccepted()
        {
            BikeProfile profile = BikeProfile.GenericFtms();
            var rig = new BikeRig(profile);
            rig.Controller.Connect(BikeRig.PlatformId, profile.AdvertisedName);
            rig.Advance(TimeSpan.FromSeconds(3));
            Assert.That(rig.Controller.RefusalOf(BikeRig.PlatformId), Is.EqualTo(BikeRefusal.NotZycle));

            rig.Controller.DisconnectAsync();
            rig.Advance(TimeSpan.FromSeconds(1));
            profile.HasBtp = true;
            rig.ConnectReady();

            Assert.That(rig.Controller.RefusalOf(BikeRig.PlatformId), Is.EqualTo(BikeRefusal.None));
        }
    }
}
