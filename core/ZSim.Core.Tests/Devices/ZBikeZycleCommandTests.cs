#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Gears;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Tests.Devices.Fakes;
using ZSim.Core.Tests.Gears;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>Zycle commands through <see cref="ZycleCommandCodec"/>: typed answers at connect and the Bike Setup commands at run time.</summary>
    [TestFixture]
    public class ZBikeZycleCommandTests
    {
        [Test]
        public void TheConfigurationAnswersAreDecodedIntoTypedResults()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            ZycleCommandResponses responses = rig.Controller.ZycleResponses;
            var cogs = new byte[ZycleCommandCodec.CogsLength];
            responses.CogsResponse!.Value.CopyCogsTo(cogs);
            Assert.Multiple(() =>
            {
                Assert.That(responses.FirmwareVersion, Is.EqualTo(new FirmwareRevision(1, 41, string.Empty)));
                Assert.That(responses.VersionResponse!.Value.Command, Is.EqualTo(ZycleCommand.Version));
                Assert.That(cogs, Is.EqualTo(rig.Bike.Cogs));
                Assert.That(responses.RaceModeResponse!.Value.Command, Is.EqualTo(ZycleCommand.GetRaceMode));
                Assert.That(responses.RaceModeEnabled, Is.True);
                Assert.That(responses.RaceModeUnsupported, Is.False);
            });
        }

        [Test]
        public void AQueryIsAnsweredOnTheNextTick()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();

            Task<ZycleCommandResult> raceMode = rig.Controller.QueryZycleAsync(ZycleCommand.GetRaceMode);
            rig.Pump();

            Assert.That(raceMode.IsCompleted, Is.False, "no echo: the answer goes out with the next sweep");
            Assert.That(rig.Link.Log.Last(), Is.EqualTo("write db6d0005 30 07 (no rsp)"));

            rig.Advance(TimeSpan.FromSeconds(0.25));

            Assert.Multiple(() =>
            {
                Assert.That(raceMode.Result.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(raceMode.Result.Response.RaceMode, Is.True);
                Assert.That(raceMode.Result.Frame.Length, Is.EqualTo(ZycleCommandCodec.ResponseLength));
            });
        }

        [Test]
        public void CommandsAreSentOneAtATime()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            int before = rig.Bike.ZycleCommandWrites.Count;

            Task<ZycleCommandResult> version = rig.Controller.QueryZycleAsync(ZycleCommand.Version);
            Task<ZycleCommandResult> raceMode = rig.Controller.QueryZycleAsync(ZycleCommand.GetRaceMode);
            Task<ZycleCommandResult> cogs = rig.Controller.QueryZycleAsync(ZycleCommand.GetCogs);
            rig.Pump();
            Assert.That(rig.Bike.ZycleCommandWrites.Skip(before).Select(FakeGattClient.Hex), Is.EqualTo(new[] { "00 01" }), "the next waits for this answer");

            rig.Advance(TimeSpan.FromSeconds(0.25));
            Assert.That(version.IsCompleted, Is.True);
            Assert.That(rig.Bike.ZycleCommandWrites.Skip(before).Select(FakeGattClient.Hex), Is.EqualTo(new[] { "00 01", "30 07" }));

            rig.Advance(TimeSpan.FromSeconds(0.5));

            var teeth = new byte[ZycleCommandCodec.CogsLength];
            cogs.Result.Response.CopyCogsTo(teeth);
            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.ZycleCommandWrites.Skip(before).Select(FakeGattClient.Hex), Is.EqualTo(new[] { "00 01", "30 07", "11 00" }));
                Assert.That(version.Result.Response.FirmwareMinor, Is.EqualTo(41));
                Assert.That(raceMode.Result.Response.RaceMode, Is.True);
                Assert.That(teeth, Is.EqualTo(rig.Bike.Cogs));
            });
        }

        [Test]
        public void ACommandWithParametersIsNotAQuery()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            int before = rig.Bike.ZycleCommandWrites.Count;

            ZycleCommandResult refused = rig.Controller.QueryZycleAsync(ZycleCommand.SetMasses).Result;

            Assert.That(refused.Result, Is.EqualTo(ControlResult.InvalidParameter));
            Assert.That(rig.Bike.ZycleCommandWrites.Count, Is.EqualTo(before));
        }

        [Test]
        public void RaceModeChangedOnTheBikeIsSeenWhenItIsReadAgain()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            Assert.That(rig.Controller.IsRaceModeActive, Is.True);
            rig.Bike.RaceMode = false;

            Task<ZycleCommandResult> read = rig.Controller.QueryZycleAsync(ZycleCommand.GetRaceMode);
            rig.Advance(TimeSpan.FromSeconds(2.1));

            Assert.Multiple(() =>
            {
                Assert.That(read.Result.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(read.Result.Response.RaceMode, Is.False);
                Assert.That(rig.Controller.IsRaceModeActive, Is.False);
                Assert.That(rig.Controller.TelemetryStaleAfter, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                Assert.That(rig.Bike.ZycleCommandWrites.Select(FakeGattClient.Hex), Has.None.StartsWith("30 06"), "never written");
            });
        }

        [Test]
        public void FirmwareWithoutRaceModeAnswersCaWhichIsNotSupported()
        {
            var rig = new BikeRig(BikeProfile.Infinity139());
            rig.ConnectReady();

            Task<ZycleCommandResult> read = rig.Controller.QueryZycleAsync(ZycleCommand.GetRaceMode);
            rig.Advance(TimeSpan.FromSeconds(2.1));

            Assert.Multiple(() =>
            {
                Assert.That(read.Result.Result, Is.EqualTo(ControlResult.NotSupported));
                Assert.That(read.Result.IsInvalidCommand, Is.True);
                Assert.That(read.Result.Frame.Span[0], Is.EqualTo(ZycleCommandCodec.InvalidCommandMarker));
                Assert.That(rig.Controller.IsRaceModeActive, Is.False);
            });
        }

        [Test]
        public void GetCogsRefreshesTheGearTableWhenAnotherAppChangedTheCassette()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.SetGear(8);
            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(0.5));
            rig.Bike.Cogs = TestGears.Infinity1x20Cogs();
            rig.Bike.SetGear(3);

            Task<ZycleCommandResult> read = rig.Controller.QueryZycleAsync(ZycleCommand.GetCogs);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Assert.Multiple(() =>
            {
                Assert.That(read.Result.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Controller.GearTable!.Count, Is.EqualTo(20));
                Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(3));
                Assert.That(rig.Controller.CurrentGear!.Value.Ratio, Is.EqualTo(52f / 61f));
            });
        }

        [Test]
        public void ABikeWithoutTheZycleServiceDoesNotSupportZycleCommands()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();

            Assert.That(rig.Controller.QueryZycleAsync(ZycleCommand.Version).Result.Result, Is.EqualTo(ControlResult.NotSupported));
            Assert.That(rig.Controller.QueryZycleAsync(ZycleCommand.GetCogs).Result.Result, Is.EqualTo(ControlResult.NotSupported));
        }

        [Test]
        public void CommandsBeforeReadyAreDisconnected()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            Assert.That(rig.Controller.QueryZycleAsync(ZycleCommand.Version).Result.Result, Is.EqualTo(ControlResult.Disconnected));
            Assert.That(rig.Controller.QueryZycleAsync(ZycleCommand.GetCogs).Result.Result, Is.EqualTo(ControlResult.Disconnected));
        }

        [Test]
        public void AnUnansweredCommandTimesOut()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.Silent = true;

            Task<ZycleCommandResult> version = rig.Controller.QueryZycleAsync(ZycleCommand.Version);
            rig.Advance(TimeSpan.FromSeconds(2.9));
            Assert.That(version.IsCompleted, Is.False);
            rig.Advance(TimeSpan.FromSeconds(0.2));

            Assert.That(version.Result.Result, Is.EqualTo(ControlResult.Timeout));
            Assert.That(rig.Diagnostics, Has.Some.Contains("timed out"));
        }

        [Test]
        public void ALinkLossWhileWaitingForTheAnswerReturnsDisconnected()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();

            Task<ZycleCommandResult> version = rig.Controller.QueryZycleAsync(ZycleCommand.Version);
            rig.Pump();
            rig.Link.DropLink();

            Assert.That(version.IsCompleted, Is.True);
            Assert.That(version.Result.Result, Is.EqualTo(ControlResult.Disconnected));
        }
    }
}
