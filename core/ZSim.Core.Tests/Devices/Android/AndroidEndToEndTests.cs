#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>
    /// The whole Android path without a phone: ZBikeDeviceController → AndroidBleClient → event lines → a plugin emulated
    /// over an emulated bike. The controller cannot tell the Android plugin from the Windows bridge.
    /// </summary>
    [TestFixture]
    public class AndroidEndToEndTests
    {
        private static IEnumerable<BikeProfile> Profiles()
        {
            yield return BikeProfile.Infinity141();
            yield return BikeProfile.Infinity139();
            yield return BikeProfile.ZBike20();
        }

        [TestCaseSource(nameof(Profiles))]
        public void TheControllerConfiguresTheBikeThroughThePluginAndTelemetryFlows(BikeProfile profile)
        {
            var rig = new Rig(profile);
            rig.ConnectReady();
            int before = rig.Telemetry.Count;
            rig.Advance(TimeSpan.FromSeconds(3));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Capabilities!.ResistanceMax, Is.EqualTo(profile.ResistanceMax));
                Assert.That(rig.Controller.NegotiatedMtu, Is.EqualTo(Math.Min(185, profile.MaxMtu)));
                Assert.That(rig.Telemetry.Count - before, Is.GreaterThanOrEqualTo(profile.SupportsRaceMode ? 14 : 3));
                Assert.That(rig.Controller.RequestControlResult, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Client.ConnectionCount, Is.EqualTo(1));
                Assert.That(rig.Diagnostics.Where(note => note.Contains("malformed")), Is.Empty);
            });
        }

        [Test]
        public void TheConnectionSequenceKeepsTheGuideOrderThroughThePlugin()
        {
            var rig = new Rig(BikeProfile.Infinity141());
            rig.ConnectReady();
            List<string> calls = rig.Plugin.Transcript;

            int mtu = calls.FindIndex(call => call.StartsWith("mtu ", StringComparison.Ordinal));
            int firstCccd = calls.FindIndex(call => call.StartsWith("notify ", StringComparison.Ordinal));
            int controlPointIndicate = calls.FindIndex(call => call.StartsWith("notify ", StringComparison.Ordinal) && call.Contains(" 2ad9 "));
            int firstControlPointWrite = calls.FindIndex(call => call.StartsWith("write ", StringComparison.Ordinal) && call.Contains(" 2ad9 "));

            Assert.Multiple(() =>
            {
                Assert.That(calls[0], Is.EqualTo("connect 1"));
                Assert.That(mtu, Is.GreaterThan(0).And.LessThan(firstCccd), "MTU before any CCCD (public guide rule 2)");
                Assert.That(calls[controlPointIndicate], Does.EndWith(" " + AndroidBleProtocol.NotifyIndications), "indications on the control point");
                Assert.That(controlPointIndicate, Is.LessThan(firstControlPointWrite), "indications on before the first control point write (rule 4)");
                Assert.That(calls[firstControlPointWrite], Does.EndWith(" rsp"), "control point writes are Write Requests");
            });
        }

        [Test]
        public void ScanningFindsTheBikeThroughThePlugin()
        {
            var rig = new Rig(BikeProfile.Infinity141());
            var found = new List<(BleAdvertisement Advertisement, BikeModel Model)>();
            rig.Controller.BikeDiscovered += (advertisement, model) => found.Add((advertisement, model));
            rig.Controller.StartScan();
            rig.Advance(TimeSpan.FromMilliseconds(200));

            rig.Plugin.Emit(AndroidBleEvent.FormatScan(Rig.PlatformId, -61, true, "ZInfinity", new[] { KnownUuids.FtmsService, BleUuid.FromUInt16(0x1818) }, null));
            rig.Plugin.Emit(AndroidBleEvent.FormatScan("E4:5F:01:AA:BB:CC", -70, true, "MX Master 3", new[] { BleUuid.FromUInt16(0x1812) }, null));
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(found.Select(item => item.Advertisement.PlatformId), Is.EqualTo(new[] { Rig.PlatformId }));
                Assert.That(found[0].Model, Is.EqualTo(BikeModel.ZBikeInfinity));
                Assert.That(rig.Plugin.ScanStarts, Is.EqualTo(1));
                Assert.That(rig.Plugin.LastScanServices, Is.EquivalentTo(new[] { "00001826-0000-1000-8000-00805f9b34fb", "db6dba4b-a18d-44ae-90f1-38d01dec8f51", "f03eee01-4910-473c-be46-960948c2f59c" }));
                Assert.That(rig.Plugin.LastScanNames, Is.EquivalentTo(new[] { "ZInfinity", "ZBike2.0", "Zycle ZPro" }));
            });
        }

        [Test]
        public void ALinkLossIsReconnectedThroughThePlugin()
        {
            var rig = new Rig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.IsRideActive = true;

            rig.Bike.Current!.DropLink();
            rig.Pump();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));

            rig.WaitReady();
            Assert.That(rig.Plugin.ConnectAttempts, Has.Count.EqualTo(2));
            Assert.That(rig.Client.ConnectionCount, Is.EqualTo(1));
            Assert.That(rig.Client.Log.Snapshot().Any(entry => entry.Message.Contains("LinkLoss")), Is.True);
        }

        [Test]
        public void ReleaseOnAppExitWritesResistanceZeroThenClosesTheLink()
        {
            var rig = new Rig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.SetSimulationAsync(6.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromMilliseconds(100));

            Task<ControlResult> exit = rig.Controller.ReleaseOnAppExitAsync();
            bool done = rig.RunUntil(() => exit.IsCompleted, TimeSpan.FromSeconds(5));

            Assert.Multiple(() =>
            {
                Assert.That(done, Is.True);
                Assert.That(exit.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Bike.ControlPointWrites.Last(), Is.EqualTo(new byte[] { 0x04, 0x00 }));
                Assert.That(rig.Bike.Current!.IsConnected, Is.False);
                Assert.That(rig.Plugin.Transcript.Last(), Is.EqualTo("disconnect 1"));
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
                Assert.That(rig.Plugin.LinkCount, Is.Zero);
            });
        }

        /// <summary>A ZBike controller wired to an emulated bike through the Android plugin protocol, on a manual clock and a queued dispatcher.</summary>
        private sealed class Rig
        {
            public const string PlatformId = "C8:10:2E:00:00:01";

            private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

            public Rig(BikeProfile profile)
            {
                Bike = new FakeBike(profile, Clock);
                Plugin = new EmulatedAndroidPlugin(Bike);
                Client = new AndroidBleClient(Plugin, Permissions, Dispatcher, Clock);
                Client.Diagnostic += Diagnostics.Add;
                Controller = new ZBikeDeviceController(Client.Connector, Client.Scanner, Dispatcher, Clock);
                Controller.Diagnostic += Diagnostics.Add;
                Controller.TelemetryReceived += Telemetry.Add;
                Pump();
            }

            public ManualClock Clock { get; } = new ManualClock();

            public QueuedDispatcher Dispatcher { get; } = new QueuedDispatcher();

            public FakeAndroidPermissions Permissions { get; } = new FakeAndroidPermissions();

            public FakeBike Bike { get; }

            public EmulatedAndroidPlugin Plugin { get; }

            public AndroidBleClient Client { get; }

            public ZBikeDeviceController Controller { get; }

            public List<string> Diagnostics { get; } = new List<string>();

            public List<BikeTelemetry> Telemetry { get; } = new List<BikeTelemetry>();

            public void Pump()
            {
                // The emulated plugin answers inside its calls, so one pump can queue more work: drain until quiet.
                while (Dispatcher.Pump() > 0)
                {
                }

                Client.Tick();
                Controller.Tick();
                while (Dispatcher.Pump() > 0)
                {
                }
            }

            public void Advance(TimeSpan duration)
            {
                TimeSpan end = Clock.Now + duration;
                while (Clock.Now < end)
                {
                    TimeSpan remaining = end - Clock.Now;
                    Clock.Advance(remaining < Step ? remaining : Step);
                    Bike.Advance(Clock.Now);
                    Pump();
                }
            }

            public bool RunUntil(Func<bool> condition, TimeSpan timeout)
            {
                Pump();
                TimeSpan end = Clock.Now + timeout;
                while (!condition())
                {
                    if (Clock.Now >= end)
                    {
                        return false;
                    }

                    Advance(Step);
                }

                return true;
            }

            public void ConnectReady()
            {
                Controller.Connect(PlatformId, Bike.Profile.AdvertisedName);
                WaitReady();
            }

            public void WaitReady()
            {
                bool ready = RunUntil(() => Controller.State == ConnectionState.Ready, TimeSpan.FromSeconds(20));
                Assert.That(ready, Is.True, "not Ready; state " + Controller.State + ", last error " + Controller.LastError + "; " + string.Join(" | ", Diagnostics));
            }
        }
    }
}
