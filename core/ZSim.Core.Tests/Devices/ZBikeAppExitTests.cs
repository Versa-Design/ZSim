#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>
    /// The app-exit entry point: release the brake, because the firmware keeps the last target in force
    /// after a disconnect, then close the link without reconnecting.
    /// </summary>
    [TestFixture]
    public class ZBikeAppExitTests
    {
        [Test]
        public void ReleaseOnAppExitReleasesTheBrakeThenClosesTheLink()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.IsRideActive = true;
            rig.Controller.SetSimulationAsync(8.0, 0.0, 0.0051, 0.51);
            rig.Pump();

            Task<ControlResult> exit = rig.Controller.ReleaseOnAppExitAsync();
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(exit.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Link.Log.Skip(rig.Link.Log.Count - 2), Is.EqualTo(new[] { "write 2ad9 04 00", "disconnect" }));
                Assert.That(rig.Bike.Mode, Is.EqualTo(FakeBike.ModeBasic));
                Assert.That(rig.Bike.ResistanceLevel, Is.EqualTo(0));
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
                Assert.That(rig.Controller.IsRideActive, Is.False);
            });

            rig.Advance(TimeSpan.FromSeconds(20));
            Assert.That(rig.Connector.Attempts, Is.EqualTo(1), "no reconnection after exit");
        }

        [Test]
        public void ReleaseOnAppExitWaitsAtMostTheControlTimeout()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Bike.DropIndications = 1;

            Task<ControlResult> exit = rig.Controller.ReleaseOnAppExitAsync();
            rig.Advance(TimeSpan.FromMilliseconds(1990));
            Assert.That(exit.IsCompleted, Is.False);
            Assert.That(rig.Link.Log.Last(), Is.EqualTo("write 2ad9 04 00"), "the release went out at once");

            rig.Advance(TimeSpan.FromMilliseconds(20));

            Assert.That(exit.Result, Is.EqualTo(ControlResult.Timeout));
            Assert.That(rig.Link.Log.Last(), Is.EqualTo("disconnect"));
        }

        [Test]
        public void ReleaseOnAppExitWhileLostStopsTheReconnection()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Controller.IsRideActive = true;
            rig.Connector.FailAll = true;
            rig.Link.DropLink();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));

            Task<ControlResult> exit = rig.Controller.ReleaseOnAppExitAsync();
            rig.Advance(TimeSpan.FromSeconds(30));

            Assert.That(exit.Result, Is.EqualTo(ControlResult.Disconnected), "nothing to release without a link");
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
            Assert.That(rig.Connector.Attempts, Is.EqualTo(1));
        }

        [Test]
        public void ReleaseOnAppExitOnATrainerWithoutControlPointOnlyCloses()
        {
            BikeProfile profile = BikeProfile.ZDriveMax();
            profile.HasControlPoint = false;
            var rig = new BikeRig(profile);
            rig.ConnectReady();

            Task<ControlResult> exit = rig.Controller.ReleaseOnAppExitAsync();
            rig.Pump();

            Assert.That(exit.Result, Is.EqualTo(ControlResult.NotSupported));
            Assert.That(rig.Link.Log.Last(), Is.EqualTo("disconnect"));
            Assert.That(rig.Link.Log, Has.None.StartsWith("write 2ad9"));
        }

        [Test]
        public void ReleaseOnAppExitDropsPendingShifts()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), new ZBikeControllerOptions { UseBtpGearWrite = true }, gear: 5);
            Task<ControlResult> shift = rig.Controller.ShiftToAsync(9);

            Task<ControlResult> exit = rig.Controller.ReleaseOnAppExitAsync();
            rig.Advance(TimeSpan.FromSeconds(0.3));

            Assert.That(shift.Result, Is.EqualTo(ControlResult.Disconnected));
            Assert.That(exit.Result, Is.EqualTo(ControlResult.Success));
            Assert.That(rig.Bike.BtpWrites, Is.Empty);
        }
    }
}
