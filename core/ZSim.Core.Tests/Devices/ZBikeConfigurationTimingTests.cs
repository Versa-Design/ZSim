#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>
    /// Race mode first, because every Zycle answer waits for the bike's next periodic tick. The fake
    /// bike sweeps first at 1 s and re-arms its timer at once when race mode changes, as the firmware does.
    /// </summary>
    [TestFixture]
    public class ZBikeConfigurationTimingTests
    {
        [Test]
        public void ABikeWithRaceModeOnConfiguresInAboutOneSecond()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Clock.Now.TotalSeconds, Is.InRange(0.7, 1.1), "one tick to learn the repeated frame, three answers 200 ms apart");
                Assert.That(rig.Bike.ZycleCommandWrites.Select(FakeGattClient.Hex).First(), Is.EqualTo("30 07"), "race mode is read first");
                Assert.That(rig.Controller.IsRaceModeActive, Is.True);
                Assert.That(rig.Controller.ZycleResponses.RaceModeEnabled, Is.True);
                Assert.That(rig.Controller.ZycleResponses.RawCogTeeth.ToArray(), Is.EqualTo(rig.Bike.Cogs), "the whole sequence ran at 5 Hz");
            });
        }

        [Test]
        public void TheSameSequenceAtOneHertzTakesAboutFourSeconds()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Bike.RaceMode = false;

            rig.ConnectReady();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Clock.Now.TotalSeconds, Is.InRange(3.9, 4.3), "one tick to learn the repeated frame, three answers a second apart");
                Assert.That(rig.Bike.ZycleCommandWrites.Select(FakeGattClient.Hex).First(), Is.EqualTo("30 07"), "race mode is read first");
                Assert.That(rig.Controller.IsRaceModeActive, Is.False);
                Assert.That(rig.Controller.ZycleResponses.RaceModeEnabled, Is.False);
            });
        }

        [TestCase("1.39")]
        [TestCase("1.40")]
        public void FirmwareBeforeRaceModeAnswersCaAndStillConfiguresAtOneHertz(string version)
        {
            BikeProfile profile = version == "1.39" ? BikeProfile.Infinity139() : BikeProfile.Infinity140();
            var rig = new BikeRig(profile);

            rig.ConnectReady();

            ZycleCommandResponses responses = rig.Controller.ZycleResponses;
            Assert.Multiple(() =>
            {
                Assert.That(rig.Clock.Now.TotalSeconds, Is.LessThanOrEqualTo(7.3), "CA repeats the frame seen before the write, so it is taken on its second arrival");
                Assert.That(rig.Bike.ZycleCommandWrites.Select(FakeGattClient.Hex).First(), Is.EqualTo("30 07"));
                Assert.That(responses.RaceModeUnsupported, Is.True);
                Assert.That(responses.RaceModeEnabled, Is.Null);
                Assert.That(rig.Controller.IsRaceModeActive, Is.False, "raceMode recorded as false");
                Assert.That(rig.Controller.NominalTelemetryPeriod, Is.EqualTo(TimeSpan.FromSeconds(1)));
                Assert.That(rig.Controller.TelemetryStaleAfter, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                Assert.That(rig.Bike.RaceMode, Is.False);
                Assert.That(rig.Diagnostics, Has.Some.Contains("answered CA"));
                Assert.That(responses.FirmwareVersion, Is.EqualTo(new FirmwareRevision(1, profile.VersionMinor, string.Empty)));
                Assert.That(responses.RawCogTeeth.ToArray(), Is.EqualTo(rig.Bike.Cogs), "Version and Get Cogs still follow");
                Assert.That(rig.Controller.GearTable!.Count, Is.EqualTo(24));
            });
        }
    }
}
