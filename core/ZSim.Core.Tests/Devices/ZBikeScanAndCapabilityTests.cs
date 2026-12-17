#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class ZBikeScanTests
    {
        [Test]
        public void ScanningReportsZBikesWithTheirModel()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            var found = new List<(string Id, BikeModel Model)>();
            rig.Controller.BikeDiscovered += (advertisement, model) => found.Add((advertisement.PlatformId, model));

            rig.Controller.StartScan();
            rig.Scanner.Advertise(new BleAdvertisement("inf", "ZInfinity", new[] { KnownUuids.FtmsService, BleUuid.FromUInt16(0x1818), BleUuid.FromUInt16(0xFFF0) }, null, -55));
            rig.Scanner.Advertise(new BleAdvertisement("z20", "ZBike2.0", new[] { KnownUuids.FtmsService, BleUuid.FromUInt16(0x1818) }, null, -70));
            rig.Scanner.Advertise(new BleAdvertisement("kick", "TrainerX 42", new[] { KnownUuids.FtmsService }, null, -60));
            rig.Scanner.Advertise(new BleAdvertisement("hr", "Strap", new[] { KnownUuids.HeartRateService }, null, -40));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Scanning));
                Assert.That(found, Is.EqualTo(new[] { ("inf", BikeModel.ZBikeInfinity), ("z20", BikeModel.ZBike20), ("kick", BikeModel.Unknown) }), "any FTMS trainer is listed; a strap is not");
                Assert.That(rig.Scanner.Filter!.ServiceUuids, Is.EqualTo(new[] { KnownUuids.FtmsService, KnownUuids.ZycleService, KnownUuids.BtpService }));
                Assert.That(rig.Scanner.Filter!.Names, Is.EqualTo(new[] { "ZInfinity", "ZBike2.0", "Zycle ZPro" }));
            });
        }

        [Test]
        public void EveryTrainerIsListedUntilItIsConnected()
        {
            var rig = new BikeRig(BikeProfile.ZDriveMax());
            var found = new List<BikeModel>();
            rig.Controller.BikeDiscovered += (advertisement, model) => found.Add(model);

            rig.Controller.StartScan();
            rig.Scanner.Advertise(new BleAdvertisement("kick", "TrainerX 42", new[] { KnownUuids.FtmsService }, null, -60));
            rig.Scanner.Advertise(new BleAdvertisement("old", "BkoolSmartPro3", new[] { KnownUuids.BtpService }, null, -60));
            rig.Scanner.Advertise(new BleAdvertisement("strap", "HRM", new[] { KnownUuids.HeartRateService }, null, -60));

            Assert.That(found, Is.EqualTo(new[] { BikeModel.Unknown, BikeModel.Unknown }), "an FTMS or BTP trainer is a candidate; a strap is not");
        }

        [Test]
        public void StopScanReturnsToIdleAndConnectStopsTheScan()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.Controller.StartScan();
            rig.Controller.StopScan();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Idle));
            Assert.That(rig.Scanner.ActiveScans, Is.EqualTo(0));

            rig.Controller.StartScan();
            rig.Controller.Connect(BikeRig.PlatformId, "ZBike2.0");
            rig.WaitReady();

            Assert.That(rig.Scanner.ActiveScans, Is.EqualTo(0));
            Assert.That(rig.States, Is.EqualTo(new[]
            {
                ConnectionState.Scanning,
                ConnectionState.Idle,
                ConnectionState.Scanning,
                ConnectionState.Connecting,
                ConnectionState.Discovering,
                ConnectionState.Configuring,
                ConnectionState.Ready,
            }));
        }

        [Test]
        public void AdvertisementsAfterStopScanAreDropped()
        {
            var rig = new BikeRig(BikeProfile.ZBike20(), queued: true);
            int found = 0;
            rig.Controller.BikeDiscovered += (advertisement, model) => found++;
            rig.Controller.StartScan();

            rig.Scanner.Advertise(new BleAdvertisement("z20", "ZBike2.0", new[] { KnownUuids.FtmsService }, null, -70));
            rig.Controller.StopScan();
            rig.Pump();

            Assert.That(found, Is.EqualTo(0), "queued before the stop, delivered after it");
        }

        [Test]
        public void ScanningWhileConnectedIsRefused()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();

            Assert.Throws<InvalidOperationException>(() => rig.Controller.StartScan());
        }
    }

    [TestFixture]
    public class BikeCapabilitiesTests
    {
        private static readonly FtmsSupportedRange Resistance20 = new FtmsSupportedRange(0, 20, 1);
        private static readonly FtmsSupportedRange Resistance200 = new FtmsSupportedRange(0, 200, 1);
        private static readonly FtmsSupportedRange Power2000 = new FtmsSupportedRange(0, 2000, 1);
        private static readonly FtmsSupportedRange Power4000 = new FtmsSupportedRange(0, 4000, 1);

        [Test]
        public void TheRangesDecideTheInfinityGeneration()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBikeInfinity, null, Resistance20, Power2000), Is.EqualTo(FirmwareGeneration.Infinity140OrLater));
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBikeInfinity, null, Resistance200, Power4000), Is.EqualTo(FirmwareGeneration.Infinity139));
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBikeInfinity, null, null, Power2000), Is.EqualTo(FirmwareGeneration.Infinity140OrLater));
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBike20, null, Resistance20, Power2000), Is.EqualTo(FirmwareGeneration.ZBike20));
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.OtherZycle, null, Resistance200, Power4000), Is.EqualTo(FirmwareGeneration.Unknown));
            });
        }

        [Test]
        public void TheRangesWinOverTheFirmwareString()
        {
            FirmwareRevision v141 = FirmwareRevision.Parse("V1.41 - Oct 14 2026 - 10:21:07");

            Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBikeInfinity, v141, Resistance200, Power4000), Is.EqualTo(FirmwareGeneration.Infinity139));
        }

        [Test]
        public void WithoutRangesTheFirmwareStringDecides()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBikeInfinity, FirmwareRevision.Parse("V1.40 - Sep  9 2026 - 08:00:00"), null, null), Is.EqualTo(FirmwareGeneration.Infinity140OrLater));
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBikeInfinity, FirmwareRevision.Parse("V1.39"), null, null), Is.EqualTo(FirmwareGeneration.Infinity139));
                Assert.That(BikeCapabilities.DeriveGeneration(BikeModel.ZBikeInfinity, null, null, null), Is.EqualTo(FirmwareGeneration.Unknown));
            });
        }

        [TestCase("V1.14 - Jan 10 2026 - 10:00:00", true)]
        [TestCase("V1.15 - Jul  6 2026 - 11:31:24", true)]
        [TestCase("V1.16 - Nov 24 2026 - 08:38:01", false)]
        [TestCase("V2.0", false)]
        public void TheZBike20SpeedScaleBugEndsWithV116(string firmwareText, bool expected)
        {
            FirmwareRevision firmware = FirmwareRevision.Parse(firmwareText);
            BikeCapabilities zbike20 = BikeCapabilities.Derive(BikeModel.ZBike20, firmware, Resistance200, Power4000, hasZycleService: false, hasControlPoint: true, hasInstantGearEvents: true);

            Assert.That(zbike20.SpeedScaleBug, Is.EqualTo(expected));
        }

        [Test]
        public void SpeedScaleBugOnlyOnTheZBike20()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeCapabilities.HasSpeedScaleBug(BikeModel.ZBike20, null), Is.True, "unknown firmware keeps the old behaviour");
                Assert.That(BikeCapabilities.HasSpeedScaleBug(BikeModel.ZBikeInfinity, FirmwareRevision.Parse("V1.15")), Is.False);
                Assert.That(BikeCapabilities.HasSpeedScaleBug(BikeModel.OtherZycle, null), Is.False);
                Assert.That(BikeCapabilities.HasSpeedScaleBug(BikeModel.ZBike20, FirmwareRevision.Parse("V1.16 - Dec  1 2026 - 14:17:32")), Is.False);
            });
        }

        [Test]
        public void PerModelFlags()
        {
            BikeCapabilities infinity = BikeCapabilities.Derive(BikeModel.ZBikeInfinity, null, Resistance20, Power2000, hasZycleService: true, hasControlPoint: true, hasInstantGearEvents: false);
            BikeCapabilities zbike20 = BikeCapabilities.Derive(BikeModel.ZBike20, null, Resistance200, Power4000, hasZycleService: false, hasControlPoint: true, hasInstantGearEvents: true);
            BikeCapabilities generic = BikeCapabilities.Derive(BikeModel.OtherZycle, null, null, null, hasZycleService: false, hasControlPoint: true, hasInstantGearEvents: false);

            Assert.Multiple(() =>
            {
                Assert.That(infinity.GearReadout, Is.EqualTo(GearReadoutSources.Periodic));
                Assert.That(infinity.RaceMode && infinity.AeroHalfFactor && !infinity.SpeedScaleBug, Is.True);
                Assert.That(infinity.HasGears && infinity.VirtualShifting, Is.True);
                Assert.That(zbike20.HasGears && !zbike20.VirtualShifting, Is.True, "the ZBike 2.0's gear from the BTP page");
                Assert.That(generic.HasGears || generic.VirtualShifting || generic.RaceMode, Is.False);
                Assert.That(generic.AeroHalfFactor, Is.True, "standard FTMS drag on other trainers");
                Assert.That(infinity.ConcurrentLinks, Is.EqualTo(2));
                Assert.That(zbike20.GearReadout, Is.EqualTo(GearReadoutSources.Instant));
                Assert.That(!zbike20.RaceMode && !zbike20.AeroHalfFactor && zbike20.SpeedScaleBug && !zbike20.SendsStatus, Is.True);
                Assert.That(zbike20.ConcurrentLinks, Is.EqualTo(1));
                Assert.That(generic.ResistanceMax, Is.Null);
                Assert.That(generic.PowerMax, Is.Null);
                Assert.That(generic.GearReadout, Is.EqualTo(GearReadoutSources.None));
            });
        }
    }
}
