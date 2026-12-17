#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>The pedal-stroke diagram: subscribed on request when the ATT MTU allows its 100-octet frame, decoded into RoseFrames.</summary>
    [TestFixture]
    public class ZBikeRoseTests
    {
        private static readonly double[] Stroke = Enumerable.Range(0, 24).Select(bin => 100.0 + (bin * 12.5)).ToArray();

        [Test]
        public void ASubscriptionDeliversEveryStrokeWithBalanceAndSmoothness()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();

            Task<ControlResult> subscribed = rig.Controller.SubscribeRoseAsync();
            rig.Pump();
            rig.Advance(TimeSpan.FromSeconds(0.25));
            rig.Bike.NotifyRose(Stroke);

            RoseFrame frame = rig.Roses.Single();
            Assert.Multiple(() =>
            {
                Assert.That(subscribed.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Link.Log, Does.Contain("subscribe db6d0004 notify"));
                Assert.That(rig.Controller.IsRoseSubscribed, Is.True);
                Assert.That(rig.Controller.Capabilities!.Rose, Is.True);
                Assert.That(Enumerable.Range(0, RoseFrame.BinCount).Select(frame.PowerW), Is.EqualTo(Stroke));
                Assert.That(RoseFrame.AngleDegrees(23), Is.EqualTo(345));
                Assert.That(frame.Diagram.IsPaddingCanonical, Is.True);
                Assert.That(frame.BalanceLeftPercent, Is.EqualTo(51.2).Within(1e-9), "from the latest Zycle Information");
                Assert.That(frame.SmoothnessPercent, Is.EqualTo(73.4).Within(1e-9));
                Assert.That(frame.ArrivalTime, Is.EqualTo(rig.Clock.Now));
            });
        }

        [Test]
        public void WithoutASubscriptionNothingIsEnabledAndNoStrokeArrives()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();

            rig.Bike.NotifyRose(Stroke);

            Assert.That(rig.Roses, Is.Empty);
            Assert.That(rig.Link.Touched.Select(FakeGattClient.Short), Has.None.EqualTo("db6d0004"));
        }

        [Test]
        public void UnsubscribingDisablesTheNotification()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.SubscribeRoseAsync();
            rig.Pump();

            Task<ControlResult> unsubscribed = rig.Controller.UnsubscribeRoseAsync();
            rig.Pump();
            rig.Bike.NotifyRose(Stroke);

            Assert.Multiple(() =>
            {
                Assert.That(unsubscribed.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Link.Log.Last(), Is.EqualTo("unsubscribe db6d0004"));
                Assert.That(rig.Link.IsSubscribed(KnownUuids.ZycleRose), Is.False);
                Assert.That(rig.Controller.IsRoseSubscribed, Is.False);
                Assert.That(rig.Roses, Is.Empty);
                Assert.That(rig.Controller.UnsubscribeRoseAsync().Result, Is.EqualTo(ControlResult.Success), "idempotent");
            });
        }

        [Test]
        public void TheDiagramNeedsAnMtuOfAtLeast103()
        {
            BikeProfile profile = BikeProfile.Infinity141();
            profile.MaxMtu = 100;
            var rig = new BikeRig(profile);
            rig.ConnectReady();

            Task<ControlResult> subscribed = rig.Controller.SubscribeRoseAsync();
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(subscribed.Result, Is.EqualTo(ControlResult.NotSupported));
                Assert.That(rig.Controller.Capabilities!.Rose, Is.False);
                Assert.That(rig.Link.Log, Has.None.StartsWith("subscribe db6d0004"));
            });
        }

        [Test]
        public void BikesWithoutTheZycleServiceHaveNoDiagram()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();

            Assert.That(rig.Controller.SubscribeRoseAsync().Result, Is.EqualTo(ControlResult.NotSupported));
            Assert.That(rig.Controller.Capabilities!.Rose, Is.False);
        }

        [Test]
        public void ARequestMadeBeforeConnectingIsAppliedDuringConfiguration()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            Assert.That(rig.Controller.SubscribeRoseAsync().Result, Is.EqualTo(ControlResult.Disconnected));
            rig.ConnectReady();

            int command = rig.Link.Log.IndexOf("subscribe db6d0005 notify");
            Assert.That(rig.Link.Log[command + 1], Is.EqualTo("subscribe db6d0004 notify"), "with the other notifications, before the Zycle commands");
            Assert.That(rig.Controller.IsRoseSubscribed, Is.True);
        }

        [Test]
        public void TheRequestStandsAcrossReconnections()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.SubscribeRoseAsync();
            rig.Pump();

            rig.Link.DropLink();
            rig.WaitReady();
            rig.Advance(TimeSpan.FromSeconds(0.25));
            rig.Bike.NotifyRose(Stroke);

            Assert.That(rig.Link.Log, Does.Contain("subscribe db6d0004 notify"));
            Assert.That(rig.Roses, Has.Count.EqualTo(1));
        }

        [Test]
        public void MalformedDiagramsAreIgnoredWithADiagnostic()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.SubscribeRoseAsync();
            rig.Pump();

            rig.Link.Notify(KnownUuids.ZycleRose, new byte[50]);

            Assert.That(rig.Roses, Is.Empty);
            Assert.That(rig.Diagnostics, Has.Some.Contains("Power Diagram frame of 50 octets ignored"));
        }

        [Test]
        public void WithoutFreshZycleInformationBalanceAndSmoothnessAreUnknown()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.SubscribeRoseAsync();
            rig.Pump();
            rig.Bike.Silent = true;
            rig.Advance(TimeSpan.FromSeconds(1));

            rig.Bike.NotifyRose(Stroke);

            RoseFrame frame = rig.Roses.Single();
            Assert.That(frame.BalanceLeftPercent, Is.Null);
            Assert.That(frame.SmoothnessPercent, Is.Null);
        }
    }
}
