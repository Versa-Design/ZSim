#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class ZBikeTelemetryTests
    {
        [Test]
        public void IndoorBikeDataBecomesTypedTelemetry()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Assert.That(rig.Controller.TryGetTelemetry(out BikeTelemetry sample), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(sample.PowerW, Is.EqualTo(180));
                Assert.That(sample.CadenceRpm, Is.EqualTo(88.0));
                Assert.That(sample.SpeedKmh, Is.EqualTo(32.4).Within(1e-9));
                Assert.That(sample.ReportedSpeedKmh, Is.EqualTo(32.4).Within(1e-9));
                Assert.That(sample.ResistanceLevel, Is.EqualTo(5));
                Assert.That(sample.TotalDistanceM, Is.EqualTo(16533));
                Assert.That(sample.ElapsedTimeS, Is.EqualTo(1837));
                Assert.That(rig.Telemetry.Last().ArrivalTime, Is.EqualTo(sample.ArrivalTime));
            });
        }

        [Test]
        public void TheZBike20SpeedIsCorrectedTenfold()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(1.1));

            Assert.That(rig.Controller.TryGetTelemetry(out BikeTelemetry sample), Is.True);
            Assert.That(sample.ReportedSpeedKmh, Is.EqualTo(3.24).Within(1e-9), "m/s x 36 in a 0.01 km/h field");
            Assert.That(sample.SpeedKmh, Is.EqualTo(32.4).Within(1e-9));
        }

        [TestCase(true, 32.4)]
        [TestCase(false, 3.24)]
        public void TheTenfoldCorrectionFollowsTheSpeedScaleBugFlag(bool speedScaleBug, double expectedKmh)
        {
            // Flags 0x0874: speed 3.24 km/h, cadence 80 rpm, distance 1234 m, resistance 23, power 100 W, elapsed 60 s.
            byte[] frame = { 0x74, 0x08, 0x44, 0x01, 0xA0, 0x00, 0xD2, 0x04, 0x00, 0x17, 0x00, 0x64, 0x00, 0x3C, 0x00 };
            IndoorBikeData data = FtmsIndoorBikeDataCodec.Decode(frame);
            BikeTelemetry sample = BikeTelemetry.FromIndoorBikeData(data, TimeSpan.Zero, speedScaleBug);

            Assert.Multiple(() =>
            {
                Assert.That(sample.SpeedKmh, Is.EqualTo(expectedKmh).Within(1e-9));
                Assert.That(sample.TotalDistanceM, Is.EqualTo(1234), "distance, not the elapsed time");
                Assert.That(sample.ElapsedTimeS, Is.EqualTo(60));
            });
        }

        [TestCase("Infinity141", 500)]
        [TestCase("Infinity139", 2500)]
        [TestCase("ZBike20", 2500)]
        public void TelemetryGoesStaleAfterTwoAndAHalfNominalPeriods(string profileName, int staleAfterMs)
        {
            var rig = new BikeRig(Profile(profileName));
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));
            Assert.That(rig.Controller.IsTelemetryStale, Is.False);

            rig.Bike.Silent = true;
            TimeSpan lastArrival = rig.Telemetry.Last().ArrivalTime;
            rig.Advance(lastArrival + TimeSpan.FromMilliseconds(staleAfterMs) - rig.Clock.Now);
            Assert.That(rig.Controller.IsTelemetryStale, Is.False, "exactly 2.5 periods old");

            rig.Advance(TimeSpan.FromMilliseconds(10));
            Assert.That(rig.Controller.IsTelemetryStale, Is.True);

            rig.Bike.Silent = false;
            rig.Advance(TimeSpan.FromSeconds(1.01));
            Assert.That(rig.Controller.IsTelemetryStale, Is.False, "fresh again with the next notification");
        }

        [Test]
        public void TelemetryIsStaleBeforeTheFirstSampleAndAfterTheLinkDrops()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            Assert.That(rig.Controller.IsTelemetryStale, Is.True);

            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(1.5));
            Assert.That(rig.Controller.IsTelemetryStale, Is.False);

            rig.Connector.FailAll = true;
            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromSeconds(2.6));
            Assert.That(rig.Controller.IsTelemetryStale, Is.True);
            Assert.That(rig.Controller.TryGetTelemetry(out _), Is.True, "the last sample is kept for display");
        }

        [Test]
        public void ZycleInformationIsCachedAndPublished()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            int published = 0;
            rig.Controller.ZycleInformationReceived += _ => published++;
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(1));

            Assert.That(rig.Controller.TryGetZycleInformation(out ZycleInformation information), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(information.PowerW, Is.EqualTo(180));
                Assert.That(information.Mode, Is.EqualTo(ZycleBikeMode.BasicResistance));
                Assert.That(information.OdometerM, Is.EqualTo(1234567u));
                Assert.That(rig.Controller.IsZycleInformationStale, Is.False);
                Assert.That(published, Is.GreaterThanOrEqualTo(5));
            });
        }

        [Test]
        public void PeriodicGearEventsFollowTheZycleInformationIndices()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            Assert.That(rig.Gears, Is.Empty, "no gear outside simulation mode");

            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(1));
            rig.Bike.Shift(1, 7, 53);
            rig.Advance(TimeSpan.FromSeconds(1));

            Assert.That(rig.Gears.Select(g => g.Source), Is.All.EqualTo(GearEventSource.Periodic));
            Assert.That(rig.Gears.Select(g => g.ChainringIndex + "/" + g.SprocketIndex), Is.EqualTo(new[] { "1/5", "1/7" }), "one event per change, not per frame");
            Assert.That(rig.Controller.LastGear!.Value.SprocketIndex, Is.EqualTo(7));
        }

        [Test]
        public void InstantGearEventsComeFromTheBtpPageAtOnce()
        {
            var rig = new BikeRig(BikeProfile.Infinity141(), new ZBikeControllerOptions { UseBtpInstantGearEvents = true });
            rig.ConnectReady();
            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(1));
            rig.Gears.Clear();

            rig.Bike.Shift(1, 7, 53);

            Assert.That(rig.Gears, Has.Count.EqualTo(1), "delivered before the next sweep");
            GearEvent instant = rig.Gears[0];
            Assert.Multiple(() =>
            {
                Assert.That(instant.Source, Is.EqualTo(GearEventSource.Instant));
                Assert.That(instant.RatioByte, Is.EqualTo(53));
                Assert.That(instant.Ratio, Is.EqualTo(1.59).Within(1e-9));
                Assert.That(instant.ArrivalTime, Is.EqualTo(rig.Clock.Now));
            });

            rig.Advance(TimeSpan.FromSeconds(1));
            Assert.That(rig.Gears.Skip(1).Select(g => g.Source), Is.EqualTo(new[] { GearEventSource.Periodic }), "the periodic channel confirms; BTP repeats are not events");
        }

        [Test]
        public void TheZBike20GearComesOnlyFromTheBtpPage()
        {
            var rig = new BikeRig(BikeProfile.ZBike20(), new ZBikeControllerOptions { UseBtpInstantGearEvents = true });
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));
            Assert.That(rig.Gears, Is.Empty, "basic-mode pages carry no gear");

            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(1.1));
            rig.Bike.Shift(1, 2, 66);
            rig.Advance(TimeSpan.FromSeconds(2));

            Assert.That(rig.Gears.Select(g => g.Source), Is.All.EqualTo(GearEventSource.Instant));
            Assert.That(rig.Gears.Select(g => (int)g.RatioByte!.Value), Is.EqualTo(new[] { 39, 66 }));
        }

        [Test]
        public void NotificationsAreStampedOnArrivalAndHandledOnThePump()
        {
            var rig = new BikeRig(BikeProfile.ZBike20(), queued: true);
            rig.ConnectReady();
            rig.Bike.Silent = true;
            rig.Advance(TimeSpan.FromSeconds(1));
            int before = rig.Telemetry.Count;

            rig.Bike.PowerW = 321;
            TimeSpan arrival = rig.Clock.Now;
            rig.Link.Notify(KnownUuids.FtmsIndoorBikeData, rig.Bike.IndoorBikeDataFrame());
            rig.Clock.Advance(TimeSpan.FromMilliseconds(40));

            Assert.That(rig.Telemetry.Count, Is.EqualTo(before), "nothing runs before the pump");
            rig.Pump();

            Assert.That(rig.Telemetry.Count, Is.EqualTo(before + 1));
            Assert.That(rig.Telemetry.Last().PowerW, Is.EqualTo(321));
            Assert.That(rig.Telemetry.Last().ArrivalTime, Is.EqualTo(arrival), "time-stamped when the plugin delivered it");
        }

        [Test]
        public void MalformedFramesAreIgnoredWithADiagnostic()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            int before = rig.Telemetry.Count;

            rig.Link.Notify(KnownUuids.FtmsIndoorBikeData, new byte[] { 0x74, 0x08, 0x10 });
            rig.Link.Notify(KnownUuids.ZycleInformation, new byte[] { 0x00, 0xFA });

            Assert.That(rig.Telemetry.Count, Is.EqualTo(before));
            Assert.That(rig.Diagnostics, Has.Some.Contains("Indoor Bike Data frame of 3 octets ignored"));
            Assert.That(rig.Diagnostics, Has.Some.Contains("Zycle Information frame of 2 octets ignored"));
        }

        private static BikeProfile Profile(string name)
        {
            switch (name)
            {
                case "Infinity141":
                    return BikeProfile.Infinity141();
                case "Infinity139":
                    return BikeProfile.Infinity139();
                case "ZBike20":
                    return BikeProfile.ZBike20();
                default:
                    return BikeProfile.ZDriveMax();
            }
        }
    }
}
