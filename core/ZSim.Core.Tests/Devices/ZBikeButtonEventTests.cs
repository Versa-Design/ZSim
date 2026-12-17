#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>Shifter presses from the Button Event characteristic of firmware 1.42.</summary>
    [TestFixture]
    public class ZBikeButtonEventTests
    {
        [Test]
        public void ABikeWithTheCharacteristicReportsEveryPressOnce()
        {
            var rig = new BikeRig(BikeProfile.Infinity142());
            rig.ConnectReady();

            rig.Bike.PressButton(3);
            rig.Bike.PressButton(3, longPress: true, function: 0x56);
            rig.Bike.PressButton(7, function: 0x33);

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.HasButtonEvents, Is.True);
                Assert.That(rig.Link.Log, Does.Contain("subscribe db6d0007 notify"));
                Assert.That(rig.Buttons, Has.Count.EqualTo(3));
                Assert.That(rig.Buttons[0], Is.EqualTo(new ZycleButtonEvent(1, 3, ZycleButtonPress.Short, 0x50)));
                Assert.That(rig.Buttons[1], Is.EqualTo(new ZycleButtonEvent(2, 3, ZycleButtonPress.Long, 0x56)));
                Assert.That(rig.Buttons[2].IsInnerButton, Is.False, "a shift button is reported too");
                Assert.That(rig.Diagnostics.Any(message => message.Contains("Button Event")), Is.False);
            });
        }

        [Test]
        public void ARepeatedFrameIsOnePressAndABadOneIsReported()
        {
            var rig = new BikeRig(BikeProfile.Infinity142());
            rig.ConnectReady();

            rig.Bike.NotifyButtonFrame(new byte[] { 0x09, 0x04, 0x00, 0x53 });
            rig.Bike.NotifyButtonFrame(new byte[] { 0x09, 0x04, 0x00, 0x53 });
            rig.Bike.NotifyButtonFrame(new byte[] { 0x0A, 0x0C, 0x00, 0x53 });
            rig.Bike.NotifyButtonFrame(new byte[] { 0x0B, 0x04, 0x00, 0x53 });

            Assert.Multiple(() =>
            {
                Assert.That(rig.Buttons.Select(press => press.Sequence), Is.EqualTo(new byte[] { 0x09, 0x0B }));
                Assert.That(rig.Diagnostics.Count(message => message.Contains("Button Event: unreadable frame")), Is.EqualTo(1));
            });
        }

        [Test]
        public void TheSequenceWrapsWithoutLosingAPress()
        {
            var rig = new BikeRig(BikeProfile.Infinity142());
            rig.ConnectReady();
            rig.Bike.ButtonSequence = 254;

            rig.Bike.PressButton(5);
            rig.Bike.PressButton(5);
            rig.Bike.PressButton(5);

            Assert.That(rig.Buttons.Select(press => press.Sequence), Is.EqualTo(new byte[] { 255, 0, 1 }));
        }

        [Test]
        public void TheSubscriptionComesBackAfterAReconnection()
        {
            var rig = new BikeRig(BikeProfile.Infinity142());
            rig.ConnectReady();
            rig.Bike.PressButton(3);
            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromMilliseconds(500));
            Assert.That(rig.Controller.HasButtonEvents, Is.False, "no link, no button events");

            rig.Advance(TimeSpan.FromSeconds(10));
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready));

            // The bike kept counting while the app was away and sends the same sequence number the app saw last.
            rig.Bike.ButtonSequence = 0;
            rig.Bike.PressButton(4);

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.HasButtonEvents, Is.True);
                Assert.That(rig.Buttons, Has.Count.EqualTo(2), "the first press on a new link always counts");
                Assert.That(rig.Buttons[1].Button, Is.EqualTo(4));
            });
        }

        [Test]
        public void Firmware141HasNoButtonEventsAndNothingElseChanges()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.PressButton(3);

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.HasButtonEvents, Is.False);
                Assert.That(rig.Buttons, Is.Empty);
                Assert.That(rig.Link.Touched.Select(FakeGattClient.Short), Has.None.EqualTo("db6d0007"));
                Assert.That(rig.Link.Touched.Any(uuid => uuid.ToString().Contains("7c1d-4b6e")), Is.False, "the other vendor's service is never touched");
            });
        }

        [Test]
        public void FourOctetFramesStillCountAndAVirtualPressIsMarked()
        {
            var rig = new BikeRig(BikeProfile.Infinity142());
            rig.ConnectReady();

            rig.Bike.NotifyButtonFrame(new byte[] { 0x01, 0x03, 0x01, 0x56 });
            rig.Bike.ButtonSequence = 1;
            rig.Bike.PressButton(8, function: 0x30, virtualPress: true);

            Assert.Multiple(() =>
            {
                Assert.That(rig.Buttons, Has.Count.EqualTo(2));
                Assert.That(rig.Buttons[0], Is.EqualTo(new ZycleButtonEvent(1, 3, ZycleButtonPress.Long, ZycleButtonFunction.Enable)));
                Assert.That(rig.Buttons[1].Source, Is.EqualTo(ZycleButtonSource.Virtual));
            });
        }

        [Test]
        public void AJumpInTheSequenceIsReportedAsLostPresses()
        {
            var rig = new BikeRig(BikeProfile.Infinity142());
            rig.ConnectReady();

            rig.Bike.PressButton(3);
            rig.Bike.ButtonSequence = 4;
            rig.Bike.PressButton(3);

            Assert.Multiple(() =>
            {
                Assert.That(rig.Buttons.Select(press => press.Sequence), Is.EqualTo(new byte[] { 1, 5 }));
                Assert.That(rig.Diagnostics, Has.Some.Contains("3 press(es) lost before #5"));
            });
        }

        [Test]
        public void TheFactoryCharacteristicIsNotTakenForButtonEvents()
        {
            BikeProfile profile = BikeProfile.Infinity141();
            profile.HasFactory = true;
            var rig = new BikeRig(profile);
            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.HasButtonEvents, Is.False, "0x0006 is Factory; Button Event is 0x0007");
                Assert.That(rig.Link.Touched.Select(FakeGattClient.Short), Has.None.EqualTo("db6d0006"));
            });
        }

        [Test]
        public void TheZBike20HasNoButtonEvents()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.HasButtonEvents, Is.False);
                Assert.That(rig.Link.IsSubscribed(KnownUuids.ZycleButtonEvent), Is.False);
            });
        }
    }
}
