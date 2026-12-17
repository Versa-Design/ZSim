#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class ZBikeConfigurationTests
    {
        private static readonly string[] CommonPrefix =
        {
            "mtu 185",
            "discover",
            "read 2a29",
            "read 2a24",
            "read 2a26",
            "read 2a25",
            "read 2a27",
            "read 2ad6",
            "read 2ad8",
            "subscribe 2ad9 indicate",
            "subscribe 2ad2 notify",
            "subscribe 2ada notify",
        };

        private static readonly string[] InfinitySequence = CommonPrefix.Concat(new[]
        {
            "subscribe db6d0001 notify",
            "subscribe db6d0005 notify",
            "write db6d0005 30 07 (no rsp)",
            "write db6d0005 00 01 (no rsp)",
            "write db6d0005 11 00 (no rsp)",
            "write 2ad9 00",
        }).ToArray();

        private static readonly string[] ZBike20Sequence = CommonPrefix.Concat(new[] { "subscribe f03ee002 notify", "write 2ad9 00" }).ToArray();

        [Test]
        public void Infinity141RunsTheConfigurationSequenceInOrder()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            Assert.That(rig.Link.Log, Is.EqualTo(InfinitySequence));
            Assert.That(rig.States, Is.EqualTo(new[] { ConnectionState.Connecting, ConnectionState.Discovering, ConnectionState.Configuring, ConnectionState.Ready }));
        }

        [Test]
        public void Infinity141DerivesTheFirmware140ContractFromItsRanges()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            BikeCapabilities capabilities = rig.Controller.Capabilities!;
            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.ZBikeInfinity));
                Assert.That(capabilities.Generation, Is.EqualTo(FirmwareGeneration.Infinity140OrLater));
                Assert.That(capabilities.ResistanceMax, Is.EqualTo(20));
                Assert.That(capabilities.PowerMax, Is.EqualTo(2000));
                Assert.That(capabilities.RefusesOutOfRangeOperands, Is.True);
                Assert.That(capabilities.HasZycleService, Is.True);
                Assert.That(capabilities.GearReadout, Is.EqualTo(GearReadoutSources.Periodic));
                Assert.That(capabilities.RaceMode, Is.True);
                Assert.That(capabilities.AeroHalfFactor, Is.True);
                Assert.That(capabilities.SpeedScaleBug, Is.False);
                Assert.That(capabilities.ConcurrentLinks, Is.EqualTo(2));
                Assert.That(capabilities.SendsStatus, Is.True);
                Assert.That(capabilities.HasControlPoint, Is.True);
                Assert.That(rig.Controller.NegotiatedMtu, Is.EqualTo(185));
                Assert.That(rig.Controller.RequestControlResult, Is.EqualTo(ControlResult.Success));
            });
        }

        [Test]
        public void Infinity141ConfirmsRaceModeAndTightensTheStaleness()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.RaceMode, Is.True, "as the rider left it");
                Assert.That(rig.Controller.IsRaceModeActive, Is.True);
                Assert.That(rig.Controller.NominalTelemetryPeriod, Is.EqualTo(TimeSpan.FromMilliseconds(200)));
                Assert.That(rig.Controller.TelemetryStaleAfter, Is.EqualTo(TimeSpan.FromMilliseconds(500)));
            });
        }

        [Test]
        public void Infinity141KeepsTheRawZycleResponses()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            ZycleCommandResponses responses = rig.Controller.ZycleResponses;
            Assert.Multiple(() =>
            {
                Assert.That(responses.Version.Length, Is.EqualTo(28));
                Assert.That(responses.Version.Slice(0, 2).ToArray(), Is.EqualTo(new byte[] { 0x01, 0x29 }));
                Assert.That(responses.RawCogTeeth.ToArray(), Is.EqualTo(rig.Bike.Cogs));
                Assert.That(responses.RaceMode.Span[0], Is.EqualTo(0x01));
            });
        }

        [Test]
        public void Infinity139DerivesTheLegacyContractAndStaysAtOneHertz()
        {
            var rig = new BikeRig(BikeProfile.Infinity139());

            rig.ConnectReady();

            BikeCapabilities capabilities = rig.Controller.Capabilities!;
            Assert.Multiple(() =>
            {
                Assert.That(rig.Link.Log, Is.EqualTo(InfinitySequence));
                Assert.That(capabilities.Generation, Is.EqualTo(FirmwareGeneration.Infinity139));
                Assert.That(capabilities.ResistanceMax, Is.EqualTo(200));
                Assert.That(capabilities.PowerMax, Is.EqualTo(4000));
                Assert.That(capabilities.RefusesOutOfRangeOperands, Is.False);
                Assert.That(rig.Controller.ZycleResponses.Version.Slice(0, 2).ToArray(), Is.EqualTo(new byte[] { 0x01, 0x27 }));
                Assert.That(rig.Controller.ZycleResponses.RaceMode.Span[0], Is.EqualTo(0xCA), "1.39 does not know 0x3007");
                Assert.That(rig.Controller.IsRaceModeActive, Is.False);
                Assert.That(rig.Controller.NominalTelemetryPeriod, Is.EqualTo(TimeSpan.FromSeconds(1)));
                Assert.That(rig.Controller.TelemetryStaleAfter, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            });
        }

        [Test]
        public void ZBike20ReadsItsGearFromBtpAndReportsItsQuirks()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());

            rig.ConnectReady();

            BikeCapabilities capabilities = rig.Controller.Capabilities!;
            Assert.Multiple(() =>
            {
                Assert.That(rig.Link.Log, Is.EqualTo(ZBike20Sequence));
                Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.ZBike20));
                Assert.That(capabilities.Generation, Is.EqualTo(FirmwareGeneration.ZBike20));
                Assert.That(capabilities.HasZycleService, Is.False);
                Assert.That(capabilities.GearReadout, Is.EqualTo(GearReadoutSources.Instant), "the BTP page without flags");
                Assert.That(capabilities.HasGears, Is.True);
                Assert.That(capabilities.VirtualShifting, Is.False);
                Assert.That(capabilities.RaceMode, Is.False);
                Assert.That(capabilities.AeroHalfFactor, Is.False);
                Assert.That(capabilities.SpeedScaleBug, Is.True);
                Assert.That(capabilities.ConcurrentLinks, Is.EqualTo(1));
                Assert.That(capabilities.ResistanceMax, Is.EqualTo(200));
                Assert.That(capabilities.PowerMax, Is.EqualTo(4000));
                Assert.That(capabilities.SendsStatus, Is.False);
                Assert.That(rig.Controller.ZycleResponses.Version.IsEmpty, Is.True);
                Assert.That(rig.Controller.NegotiatedMtu, Is.EqualTo(185));
                Assert.That(rig.Controller.NominalTelemetryPeriod, Is.EqualTo(TimeSpan.FromSeconds(1)));
            });
        }

        [Test]
        public void ZBike20WithTheBtpFlagSubscribesToTheBtpCommand()
        {
            var rig = new BikeRig(BikeProfile.ZBike20(), new ZBikeControllerOptions { UseBtpInstantGearEvents = true });

            rig.ConnectReady();

            Assert.That(rig.Link.Log, Is.EqualTo(CommonPrefix.Concat(new[] { "subscribe f03ee002 notify", "write 2ad9 00" })));
            Assert.That(rig.Controller.Capabilities!.GearReadout, Is.EqualTo(GearReadoutSources.Instant));
        }

        [Test]
        public void InfinityWithTheBtpFlagReadsTheGearFromBothChannels()
        {
            var rig = new BikeRig(BikeProfile.Infinity141(), new ZBikeControllerOptions { UseBtpInstantGearEvents = true });

            rig.ConnectReady();

            Assert.That(rig.Link.Log, Does.Contain("subscribe f03ee002 notify"));
            Assert.That(rig.Controller.Capabilities!.GearReadout, Is.EqualTo(GearReadoutSources.Periodic | GearReadoutSources.Instant));
        }

        [Test]
        public void ATrainerOfAnotherBrandIsRefusedAsNotZycle()
        {
            var rig = new BikeRig(BikeProfile.GenericFtms());
            var refused = new List<(string, BikeRefusal)>();
            rig.Controller.Refused += (id, reason) => refused.Add((id, reason));

            rig.Controller.Connect(BikeRig.PlatformId, "TrainerX 42");
            rig.Advance(TimeSpan.FromSeconds(20));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
                Assert.That(rig.Controller.LastError, Does.Contain("'TX-42' is not a Zycle device"));
                Assert.That(rig.Controller.RefusalOf(BikeRig.PlatformId), Is.EqualTo(BikeRefusal.NotZycle));
                Assert.That(refused, Is.EqualTo(new[] { (BikeRig.PlatformId, BikeRefusal.NotZycle) }));
                Assert.That(rig.Controller.Model, Is.Not.EqualTo(BikeModel.OtherZycle));
                Assert.That(rig.Link.Log.Last(), Is.EqualTo("disconnect"), "the link is closed");
                Assert.That(rig.Connector.Attempts, Is.EqualTo(1), "an unsupported device is not retried");
            });
        }

        [Test]
        public void AZycleTrainerWithoutTheZycleServiceUsesItsOwnRanges()
        {
            var rig = new BikeRig(BikeProfile.ZDriveMax());

            rig.ConnectReady();

            BikeCapabilities capabilities = rig.Controller.Capabilities!;
            Assert.Multiple(() =>
            {
                Assert.That(rig.Link.Log, Is.EqualTo(CommonPrefix.Where(line => line != "read 2a27").Concat(new[] { "write 2ad9 00" })), "no hardware revision, no Zycle service");
                Assert.That(rig.Controller.ProductName, Is.EqualTo("ZDrive MAX"));
                Assert.That(capabilities.HasGears, Is.False);
                Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.OtherZycle));
                Assert.That(capabilities.Generation, Is.EqualTo(FirmwareGeneration.Unknown));
                Assert.That(capabilities.ResistanceMax, Is.EqualTo(1000));
                Assert.That(capabilities.ResistanceRange!.Value.Increment, Is.EqualTo(10));
                Assert.That(capabilities.PowerMax, Is.EqualTo(1500));
                Assert.That(capabilities.ConcurrentLinks, Is.EqualTo(1));
                Assert.That(capabilities.AeroHalfFactor, Is.True);
                Assert.That(capabilities.SpeedScaleBug, Is.False);
                Assert.That(rig.Controller.DeviceInformation!.FirmwareRevisionText, Is.EqualTo("4.2.0"));
                Assert.That(rig.Controller.DeviceInformation!.FirmwareRevision, Is.Null);
                Assert.That(rig.Controller.DeviceInformation!.HardwareRevision, Is.Null);
                Assert.That(rig.Controller.NegotiatedMtu, Is.EqualTo(185));
            });
        }

        [Test]
        public void ATrainerThatRefusesRequestControlStillBecomesReady()
        {
            var rig = new BikeRig(BikeProfile.ZDriveMax());
            rig.Bike.ControlHeldByOther = true;

            rig.ConnectReady();

            Assert.That(rig.Controller.RequestControlResult, Is.EqualTo(ControlResult.ControlNotPermitted));
            Assert.That(rig.Diagnostics, Has.Some.Contains("Request Control answered ControlNotPermitted"));
        }

        [Test]
        public void ReadsAndParsesTheDeviceInformation()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            DeviceInformation information = rig.Controller.DeviceInformation!;
            Assert.Multiple(() =>
            {
                Assert.That(information.ManufacturerName, Is.EqualTo("ZYCLE"));
                Assert.That(information.ModelNumber, Is.EqualTo("ZInfinity"));
                Assert.That(information.SerialNumber, Is.EqualTo("A1B2C3D4-0000E5F6"));
                Assert.That(information.HardwareRevision, Is.EqualTo("00052840-41414430-00000400"));
                Assert.That(information.FirmwareRevision!.Value.Major, Is.EqualTo(1));
                Assert.That(information.FirmwareRevision!.Value.Minor, Is.EqualTo(41));
                Assert.That(information.FirmwareRevision!.Value.BuildText, Is.EqualTo("Oct 14 2026 - 10:21:07"));
            });
        }

        [Test]
        public void TheDisModelWinsOverTheAdvertisedName()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());

            rig.Controller.Connect(BikeRig.PlatformId, "ZInfinity");
            rig.WaitReady();

            Assert.That(rig.Controller.Model, Is.EqualTo(BikeModel.ZBike20));
        }

        [Test]
        public void NeverTouchesAnotherVendorsServiceNorTheReservedZycleCharacteristics()
        {
            var rig = new BikeRig(BikeProfile.Infinity141(), new ZBikeControllerOptions { UseBtpInstantGearEvents = true });

            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));

            string[] allowed =
            {
                "2a29", "2a24", "2a26", "2a25", "2a27", "2ad6", "2ad8", "2ad9", "2ad2", "2ada", "db6d0001", "db6d0005", "f03ee002",
            };
            Assert.That(rig.Link.Touched.Select(FakeGattClient.Short), Is.SubsetOf(allowed));
        }

        [Test]
        public void ABikeWithRaceModeOffIsLeftAtOneHertz()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Bike.RaceMode = false;

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Link.Log, Does.Contain("write db6d0005 30 07 (no rsp)"));
                Assert.That(rig.Link.Log, Has.None.StartsWith("write db6d0005 30 06"), "the setting is the rider's: read, never written");
                Assert.That(rig.Bike.RaceMode, Is.False);
                Assert.That(rig.Controller.IsRaceModeActive, Is.False);
                Assert.That(rig.Controller.NominalTelemetryPeriod, Is.EqualTo(TimeSpan.FromSeconds(1)));
                Assert.That(rig.Controller.ZycleResponses.RaceMode.Span[0], Is.EqualTo(0x00));
            });
        }

        [Test]
        public void ABikeWithRaceModeOnIsUsedAtFiveHertzAndNeverWritten()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Bike.RaceMode = true;

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.IsRaceModeActive, Is.True);
                Assert.That(rig.Controller.NominalTelemetryPeriod, Is.EqualTo(TimeSpan.FromMilliseconds(200)));
                Assert.That(rig.Link.Log, Has.None.StartsWith("write db6d0005 30 06"));
            });
        }

        [Test]
        public void AnMtuTooSmallForTheCommandFramesSkipsTheZycleCommands()
        {
            BikeProfile profile = BikeProfile.Infinity141();
            profile.MaxMtu = 23;
            var rig = new BikeRig(profile);

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Link.Log.Where(line => line.StartsWith("write db6d0005", StringComparison.Ordinal)), Is.Empty);
                Assert.That(rig.Controller.ZycleResponses.Version.IsEmpty, Is.True);
                Assert.That(rig.Diagnostics, Has.Some.Contains("too small"));
                Assert.That(rig.Controller.NegotiatedMtu, Is.EqualTo(23));
            });
        }

        [Test]
        public void ARepeatOfThePreviousResponseCrossingAWriteIsNotTakenForTheNewResponse()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Bike.OnConnectionCreated = client =>
            {
                Action<GattCharacteristic, byte[], bool> original = client.OnWrite!;
                client.OnWrite = (characteristic, value, withResponse) =>
                {
                    if (characteristic.Uuid == KnownUuids.ZycleCommand)
                    {
                        // The firmware's tick fires just before it processes the write: the old response goes out first.
                        client.Notify(KnownUuids.ZycleCommand, rig.Bike.CommandResponse());
                    }

                    original(characteristic, value, withResponse);
                };
            };

            rig.ConnectReady();

            ZycleCommandResponses responses = rig.Controller.ZycleResponses;
            Assert.Multiple(() =>
            {
                Assert.That(responses.Version.Slice(0, 2).ToArray(), Is.EqualTo(new byte[] { 0x01, 0x29 }));
                Assert.That(responses.RawCogTeeth.ToArray(), Is.EqualTo(rig.Bike.Cogs));
                Assert.That(responses.RaceMode.Span[0], Is.EqualTo(0x01));
            });
        }

        [Test]
        public void IdenticalResponsesToConsecutiveCommandsAreAcceptedOnTheirSecondArrival()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();

            Task<ZycleCommandResult> first = rig.Controller.QueryZycleAsync(ZycleCommand.GetRaceMode);
            Task<ZycleCommandResult> second = rig.Controller.QueryZycleAsync(ZycleCommand.GetRaceMode);
            rig.Advance(TimeSpan.FromSeconds(2));

            Assert.Multiple(() =>
            {
                Assert.That(first.Result.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(second.Result.Result, Is.EqualTo(ControlResult.Success), "the same frame again is still the answer");
                Assert.That(second.Result.Response.RaceMode, Is.True);
            });
        }

        [Test]
        public void ASilentCommandCharacteristicSkipsTheZycleCommandsAfterATimeout()
        {
            BikeProfile profile = BikeProfile.Infinity141();
            var rig = new BikeRig(profile);
            rig.Bike.OnConnectionCreated = client => client.OnWrite = null;
            rig.Bike.Silent = true;

            rig.Controller.Connect(BikeRig.PlatformId, "ZInfinity");
            rig.Advance(TimeSpan.FromSeconds(2));
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Configuring));
            rig.Advance(TimeSpan.FromSeconds(1.1));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Diagnostics, Has.Some.Contains("No Zycle Command notification"));
                Assert.That(rig.Link.Log.Where(line => line.StartsWith("write db6d0005", StringComparison.Ordinal)), Is.Empty);
            });
        }
    }
}
