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
    /// <summary>Set Masses (0x3008): the rider's and the bike's mass for the bike's road model.</summary>
    [TestFixture]
    public class ZBikeMassesTests
    {
        [Test]
        public void MassesGivenBeforeConnectingGoOutOnceReady()
        {
            var rig = new BikeRig(BikeProfile.InfinityV115());

            Task<ZycleCommandResult> early = rig.Controller.SetMassesAsync(82.5, 8.0);
            rig.ConnectReady();
            rig.RunUntil(() => rig.Controller.MassesSupport != MassesSupport.Unknown, TimeSpan.FromSeconds(5));

            Assert.Multiple(() =>
            {
                Assert.That(early.Result.Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(rig.Controller.MassesSupport, Is.EqualTo(MassesSupport.Supported));
                Assert.That(rig.Bike.ZycleCommandWrites, Has.Some.EqualTo(new byte[] { 0x30, 0x08, 0x20, 0x3A, 0x03, 0x20 }));
                Assert.That(rig.Bike.RiderMassCentiKg, Is.EqualTo(8250));
                Assert.That(rig.Bike.BikeMassCentiKg, Is.EqualTo(800));
                Assert.That(rig.Controller.RiderMassInUseKg, Is.EqualTo(82.5).Within(1e-9));
                Assert.That(rig.Controller.BikeMassInUseKg, Is.EqualTo(8.0).Within(1e-9));
                Assert.That(rig.Diagnostics, Has.Some.Contains("Set Masses: rider 82.50 kg and bike 8.00 kg in use."));
            });
        }

        [Test]
        public void MassesGivenWhileReadyAreSentAndAnswered()
        {
            var rig = new BikeRig(BikeProfile.InfinityV115());
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));

            Task<ZycleCommandResult> set = rig.Controller.SetMassesAsync(68.0, 9.2);
            rig.RunUntil(() => set.IsCompleted, TimeSpan.FromSeconds(3));

            Assert.Multiple(() =>
            {
                Assert.That(set.Result.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(set.Result.Response.RiderMassKg, Is.EqualTo(68.0).Within(1e-9));
                Assert.That(rig.Bike.RiderMassCentiKg, Is.EqualTo(6800));
                Assert.That(rig.Bike.BikeMassCentiKg, Is.EqualTo(920));
                Assert.That(rig.Controller.MassesSupport, Is.EqualTo(MassesSupport.Supported));
            });
        }

        [Test]
        public void TheMassesAreSentAgainAfterAReconnection()
        {
            var rig = new BikeRig(BikeProfile.InfinityV115());
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));
            Task<ZycleCommandResult> set = rig.Controller.SetMassesAsync(90.0, 8.0);
            rig.RunUntil(() => set.IsCompleted, TimeSpan.FromSeconds(3));

            // The bike powered off and on: back at 75 + 10 kg.
            rig.Bike.RiderMassCentiKg = 7500;
            rig.Bike.BikeMassCentiKg = 1000;
            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromSeconds(12));
            rig.RunUntil(() => rig.Controller.MassesSupport == MassesSupport.Supported, TimeSpan.FromSeconds(5));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready));
                Assert.That(rig.Bike.ZycleCommandWrites.Count(write => write[0] == 0x30 && write[1] == 0x08), Is.EqualTo(2));
                Assert.That(rig.Bike.RiderMassCentiKg, Is.EqualTo(9000));
                Assert.That(rig.Bike.BikeMassCentiKg, Is.EqualTo(800));
            });
        }

        [Test]
        public void AMassOutsideTheBikesRangeIsBroughtIntoItAndReported()
        {
            var rig = new BikeRig(BikeProfile.InfinityV115());
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));

            Task<ZycleCommandResult> set = rig.Controller.SetMassesAsync(135.0, 2.0);
            rig.RunUntil(() => set.IsCompleted, TimeSpan.FromSeconds(3));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.RiderMassCentiKg, Is.EqualTo(12000));
                Assert.That(rig.Bike.BikeMassCentiKg, Is.EqualTo(300));
                Assert.That(rig.Diagnostics, Has.Some.Contains("135.00 + 2.00 kg brought into the bike's range as 120.00 + 3.00 kg"));
            });
        }

        [Test]
        public void AFieldTheBikeDidNotApplyIsReported()
        {
            var rig = new BikeRig(BikeProfile.InfinityV115());
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));
            rig.Bike.BikeMassCentiKg = 1000;

            // A firmware with a narrower bike range than the specification: simulated by answering with the old mass.
            rig.Bike.ShouldKeepBikeMass = true;
            Task<ZycleCommandResult> set = rig.Controller.SetMassesAsync(70.0, 8.0);
            rig.RunUntil(() => set.IsCompleted, TimeSpan.FromSeconds(3));

            Assert.That(rig.Diagnostics, Has.Some.Contains("the bike mass was not applied"));
        }

        [Test]
        public void AFirmwareWithoutTheCommandAnswersCaAndIsNotAskedAgain()
        {
            var rig = new BikeRig(BikeProfile.Infinity142());
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(3));

            Task<ZycleCommandResult> set = rig.Controller.SetMassesAsync(82.5, 8.0);
            rig.RunUntil(() => set.IsCompleted, TimeSpan.FromSeconds(3));
            int writes = rig.Bike.ZycleCommandWrites.Count;
            Task<ZycleCommandResult> again = rig.Controller.SetMassesAsync(80.0, 8.0);

            Assert.Multiple(() =>
            {
                Assert.That(set.Result.IsInvalidCommand, Is.True);
                Assert.That(rig.Controller.MassesSupport, Is.EqualTo(MassesSupport.NotSupported));
                Assert.That(rig.Controller.RiderMassInUseKg, Is.Null);
                Assert.That(rig.Diagnostics, Has.Some.Contains("Set Masses: the bike answered CA"));
                Assert.That(again.IsCompleted, Is.True);
                Assert.That(again.Result.Result, Is.EqualTo(ControlResult.NotSupported));
                Assert.That(rig.Bike.ZycleCommandWrites.Count, Is.EqualTo(writes), "nothing more is sent on this connection");
            });
        }

        [Test]
        public void ABikeWithoutTheZycleServiceIsNotSupportedSilently()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();

            ZycleCommandResult set = rig.Controller.SetMassesAsync(82.5, 8.0).Result;

            Assert.Multiple(() =>
            {
                Assert.That(set.Result, Is.EqualTo(ControlResult.NotSupported));
                Assert.That(rig.Controller.MassesSupport, Is.EqualTo(MassesSupport.NotSupported));
                Assert.That(rig.Diagnostics, Has.None.Contains("Set Masses"));
            });
        }

        [Test]
        public void NonsenseMassesAreRefusedBeforeWriting()
        {
            var rig = new BikeRig(BikeProfile.InfinityV115());
            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.SetMassesAsync(double.NaN, 8.0).Result.Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(rig.Controller.SetMassesAsync(75.0, 0.0).Result.Result, Is.EqualTo(ControlResult.InvalidParameter));
            });
        }
    }
}
