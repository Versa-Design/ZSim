#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class ZBikeControlTests
    {
        [Test]
        public void SimulationPowerAndResistanceAreWrittenAndAcknowledged()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            var statuses = new List<FtmsStatus>();
            rig.Controller.StatusReceived += statuses.Add;
            rig.ConnectReady();

            Task<ControlResult> simulation = rig.Controller.SetSimulationAsync(5.0, 0.0, 0.0051, 0.51);
            Task<ControlResult> power = rig.Controller.SetTargetPowerAsync(250);
            Task<ControlResult> resistance = rig.Controller.SetResistanceAsync(5);
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(simulation.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(power.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(resistance.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Link.Log.Skip(rig.Link.Log.Count - 3), Is.EqualTo(new[]
                {
                    "write 2ad9 11 00 00 F4 01 33 33",
                    "write 2ad9 05 FA 00",
                    "write 2ad9 04 05",
                }));
                Assert.That(statuses.Select(s => s.OpCode), Is.EqualTo(new[]
                {
                    FtmsStatusOpCode.IndoorBikeSimulationParametersChanged,
                    FtmsStatusOpCode.TargetPowerChanged,
                    FtmsStatusOpCode.TargetResistanceLevelChanged,
                }));
            });
        }

        [Test]
        public void ControlNotPermittedSurfacesWhileTelemetryKeepsFlowing()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.ControlHeldByOther = true;

            Task<ControlResult> refused = rig.Controller.SetTargetPowerAsync(200);
            rig.Pump();
            int samplesBefore = rig.Telemetry.Count;
            rig.Advance(TimeSpan.FromSeconds(3));

            Assert.Multiple(() =>
            {
                Assert.That(refused.Result, Is.EqualTo(ControlResult.ControlNotPermitted));
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready));
                Assert.That(rig.Telemetry.Count - samplesBefore, Is.GreaterThanOrEqualTo(14), "5 Hz telemetry for 3 s");
                Assert.That(rig.Controller.IsTelemetryStale, Is.False);
            });

            rig.Bike.ControlHeldByOther = false;
            Task<ControlResult> retried = rig.Controller.SetTargetPowerAsync(200);
            rig.Pump();
            Assert.That(retried.Result, Is.EqualTo(ControlResult.Success));
        }

        [Test]
        public void AnIndicationTimeoutReportsTimeoutAndTheRetrySucceeds()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Bike.DropIndications = 1;

            Task<ControlResult> first = rig.Controller.SetTargetPowerAsync(250);
            rig.Advance(TimeSpan.FromMilliseconds(1990));
            Assert.That(first.IsCompleted, Is.False, "still waiting just before 2 s");
            rig.Advance(TimeSpan.FromMilliseconds(20));
            Assert.That(first.Result, Is.EqualTo(ControlResult.Timeout));

            Task<ControlResult> retry = rig.Controller.SetTargetPowerAsync(250);
            rig.Pump();

            Assert.That(retry.Result, Is.EqualTo(ControlResult.Success));
            Assert.That(rig.Bike.ControlPointWrites.Skip(1).Select(FakeGattClient.Hex), Is.EqualTo(new[] { "05 FA 00", "05 FA 00" }));
        }

        [Test]
        public void WritesAreSerialisedWithOneInFlight()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.DropIndications = 1;
            int writesBefore = rig.Bike.ControlPointWrites.Count;

            Task<ControlResult> power = rig.Controller.SetTargetPowerAsync(100);
            Task<ControlResult> resistance = rig.Controller.SetResistanceAsync(3);
            rig.Pump();
            Assert.That(rig.Bike.ControlPointWrites.Count - writesBefore, Is.EqualTo(1), "the second write waits for the first indication");

            rig.Advance(TimeSpan.FromSeconds(2.1));

            Assert.Multiple(() =>
            {
                Assert.That(power.Result, Is.EqualTo(ControlResult.Timeout));
                Assert.That(resistance.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Bike.ControlPointWrites.Skip(writesBefore).Select(FakeGattClient.Hex), Is.EqualTo(new[] { "05 64 00", "04 03" }));
            });
        }

        [Test]
        public void SimulationWritesCoalesceToTheLatestWhileOneIsInFlight()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.DropIndications = 1;
            int writesBefore = rig.Bike.ControlPointWrites.Count;

            Task<ControlResult> first = rig.Controller.SetSimulationAsync(1.0, 0.0, 0.0051, 0.51);
            Task<ControlResult> second = rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            Task<ControlResult> third = rig.Controller.SetSimulationAsync(3.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(2.1));

            Assert.Multiple(() =>
            {
                Assert.That(third, Is.SameAs(second), "the superseded caller shares the result of the write that replaced it");
                Assert.That(first.Result, Is.EqualTo(ControlResult.Timeout));
                Assert.That(second.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Bike.ControlPointWrites.Skip(writesBefore).Select(FakeGattClient.Hex), Is.EqualTo(new[]
                {
                    "11 00 00 64 00 33 33",
                    "11 00 00 2C 01 33 33",
                }));
            });
        }

        [Test]
        public void OutOfRangeTargetsAreRefusedBeforeWritingOnFirmware140()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            int writesBefore = rig.Bike.ControlPointWrites.Count;

            Task<ControlResult> resistance = rig.Controller.SetResistanceAsync(150);
            Task<ControlResult> power = rig.Controller.SetTargetPowerAsync(2500);
            Task<ControlResult> negative = rig.Controller.SetTargetPowerAsync(-1);

            Assert.Multiple(() =>
            {
                Assert.That(resistance.Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(power.Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(negative.Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(rig.Bike.ControlPointWrites.Count, Is.EqualTo(writesBefore), "nothing written");
            });
        }

        [Test]
        public void TheSameTargetsAreAcceptedOnFirmware139()
        {
            var rig = new BikeRig(BikeProfile.Infinity139());
            rig.ConnectReady();

            Task<ControlResult> resistance = rig.Controller.SetResistanceAsync(150);
            Task<ControlResult> power = rig.Controller.SetTargetPowerAsync(2500);
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(resistance.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(power.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Bike.ControlPointWrites.Skip(1).Select(FakeGattClient.Hex), Is.EqualTo(new[] { "04 96", "05 C4 09" }));
            });
        }

        [Test]
        public void TheBikesInvalidParameterAnswerIsMapped()
        {
            BikeProfile profile = BikeProfile.ZDriveMax();
            profile.ResistanceRange = null;
            profile.ResistanceMax = 100;
            var rig = new BikeRig(profile);
            rig.ConnectReady();

            Task<ControlResult> result = rig.Controller.SetResistanceAsync(150);
            rig.Pump();

            Assert.That(rig.Controller.Capabilities!.ResistanceMax, Is.Null, "range unknown, so the bike decides");
            Assert.That(result.Result, Is.EqualTo(ControlResult.InvalidParameter));
            Assert.That(rig.Link.Log.Last(), Is.EqualTo("write 2ad9 04 96"));
        }

        [TestCase(400.0, 0.0, 0.0051, 0.51)]
        [TestCase(0.0, 40.0, 0.0051, 0.51)]
        [TestCase(0.0, 0.0, 0.03, 0.51)]
        [TestCase(0.0, 0.0, 0.0051, 2.6)]
        [TestCase(double.NaN, 0.0, 0.0051, 0.51)]
        public void SimulationValuesThatDoNotFitTheWireAreRefusedBeforeWriting(double grade, double wind, double crr, double cw)
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            int writesBefore = rig.Bike.ControlPointWrites.Count;

            Task<ControlResult> result = rig.Controller.SetSimulationAsync(grade, wind, crr, cw);

            Assert.That(result.Result, Is.EqualTo(ControlResult.InvalidParameter));
            Assert.That(rig.Bike.ControlPointWrites.Count, Is.EqualTo(writesBefore));
        }

        [Test]
        public void ControlCallsBeforeReadyReturnDisconnected()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.SetTargetPowerAsync(100).Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(rig.Controller.SetSimulationAsync(1.0, 0.0, 0.004, 0.5).Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(rig.Controller.SetResistanceAsync(10).Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(rig.Controller.RequestControlAsync().Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(rig.Controller.ReleaseBrakeAsync().Result, Is.EqualTo(ControlResult.Disconnected));
            });
        }

        [Test]
        public void ATrainerWithoutControlPointIsReadOnly()
        {
            BikeProfile profile = BikeProfile.ZDriveMax();
            profile.HasControlPoint = false;
            var rig = new BikeRig(profile);
            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Capabilities!.HasControlPoint, Is.False);
                Assert.That(rig.Controller.RequestControlResult, Is.Null);
                Assert.That(rig.Controller.SetTargetPowerAsync(100).Result, Is.EqualTo(ControlResult.NotSupported));
            });
        }

        [Test]
        public void RequestControlCanBeRetriedOnceTheOtherClientLetsGo()
        {
            var rig = new BikeRig(BikeProfile.ZDriveMax());
            rig.Bike.ControlHeldByOther = true;
            rig.ConnectReady();
            rig.Bike.ControlHeldByOther = false;

            Task<ControlResult> result = rig.Controller.RequestControlAsync();
            rig.Pump();

            Assert.That(result.Result, Is.EqualTo(ControlResult.Success));
            Assert.That(rig.Controller.RequestControlResult, Is.EqualTo(ControlResult.Success));
        }

        [Test]
        public void ReleaseBrakeWritesResistanceLevelZero()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.SetSimulationAsync(8.0, 0.0, 0.0051, 0.51);
            rig.Pump();

            Task<ControlResult> released = rig.Controller.ReleaseBrakeAsync();
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(released.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Link.Log.Last(), Is.EqualTo("write 2ad9 04 00"));
                Assert.That(rig.Bike.Mode, Is.EqualTo(FakeBike.ModeBasic));
                Assert.That(rig.Bike.ResistanceLevel, Is.EqualTo(0));
            });
        }

        [Test]
        public void UserDisconnectReleasesTheBrakeBeforeClosingTheLink()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.SetSimulationAsync(8.0, 0.0, 0.0051, 0.51);
            rig.Pump();

            Task disconnect = rig.Controller.DisconnectAsync();
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(disconnect.IsCompleted, Is.True);
                Assert.That(rig.Link.Log.Skip(rig.Link.Log.Count - 2), Is.EqualTo(new[] { "write 2ad9 04 00", "disconnect" }));
                Assert.That(rig.Bike.ResistanceLevel, Is.EqualTo(0));
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
            });

            rig.Advance(TimeSpan.FromSeconds(20));
            Assert.That(rig.Connector.Attempts, Is.EqualTo(1), "a user disconnect never reconnects");
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
        }

        [Test]
        public void UserDisconnectWaitsAtMostTheControlTimeoutForTheBrakeRelease()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Bike.DropIndications = 1;

            Task disconnect = rig.Controller.DisconnectAsync();
            rig.Advance(TimeSpan.FromMilliseconds(1990));
            Assert.That(rig.Link.Log, Does.Not.Contain("disconnect"));
            Assert.That(disconnect.IsCompleted, Is.False);

            rig.Advance(TimeSpan.FromMilliseconds(20));

            Assert.That(rig.Link.Log.Last(), Is.EqualTo("disconnect"));
            Assert.That(disconnect.IsCompleted, Is.True);
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
        }

        [Test]
        public void UserDisconnectDropsQueuedWritesAndRefusesNewOnes()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.DropIndications = 1;
            Task<ControlResult> inFlight = rig.Controller.SetTargetPowerAsync(100);
            Task<ControlResult> queued = rig.Controller.SetTargetPowerAsync(120);

            Task disconnect = rig.Controller.DisconnectAsync();
            Task<ControlResult> late = rig.Controller.SetTargetPowerAsync(140);

            Assert.Multiple(() =>
            {
                Assert.That(queued.Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(late.Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(inFlight.IsCompleted, Is.False);
            });

            rig.Advance(TimeSpan.FromSeconds(2.1));

            Assert.Multiple(() =>
            {
                Assert.That(inFlight.Result, Is.EqualTo(ControlResult.Timeout));
                Assert.That(disconnect.IsCompleted, Is.True);
                Assert.That(rig.Link.Log.Skip(rig.Link.Log.Count - 3), Is.EqualTo(new[] { "write 2ad9 05 64 00", "write 2ad9 04 00", "disconnect" }));
            });
        }

        [Test]
        public void ALinkLossFailsTheWriteInFlightWithDisconnected()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.DropIndications = 1;
            Task<ControlResult> inFlight = rig.Controller.SetTargetPowerAsync(100);

            rig.Link.DropLink();

            Assert.That(inFlight.Result, Is.EqualTo(ControlResult.Disconnected));
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));
            Assert.That(rig.Controller.SetTargetPowerAsync(100).Result, Is.EqualTo(ControlResult.Disconnected));
        }
    }
}
