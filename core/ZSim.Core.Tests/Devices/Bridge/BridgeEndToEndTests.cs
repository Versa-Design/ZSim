#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices.Bridge
{
    /// <summary>
    /// The whole Windows path without Windows: ZBikeDeviceController → BridgeClient → JSON lines → BridgeServer → an
    /// emulated bike. The controller cannot tell the bridge from a platform plugin.
    /// </summary>
    [TestFixture]
    public class BridgeEndToEndTests
    {
        private static IEnumerable<BikeProfile> Profiles()
        {
            yield return BikeProfile.Infinity141();
            yield return BikeProfile.Infinity139();
            yield return BikeProfile.ZBike20();
        }

        [TestCaseSource(nameof(Profiles))]
        public void TheControllerConfiguresTheBikeThroughTheBridgeAndTelemetryFlows(BikeProfile profile)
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
                Assert.That(rig.Diagnostics.Where(d => d.Contains("Malformed") || d.Contains("unknown")), Is.Empty);
            });
        }

        [Test]
        public void TheConnectionSequenceKeepsTheGuideOrderOnTheWire()
        {
            var rig = new Rig(BikeProfile.Infinity141());
            rig.ConnectReady();
            List<string> requests = rig.Link.Transcript.Where(line => line.StartsWith("> ", StringComparison.Ordinal)).ToList();

            int mtu = requests.FindIndex(line => line.Contains("\"op\":\"mtu.request\""));
            int firstSubscribe = requests.FindIndex(line => line.Contains("\"op\":\"subscribe\""));
            int controlPointSubscribe = requests.FindIndex(line => line.Contains("\"op\":\"subscribe\"") && line.Contains("00002ad9"));
            int firstControlPointWrite = requests.FindIndex(line => line.Contains("\"op\":\"write\"") && line.Contains("00002ad9"));

            Assert.Multiple(() =>
            {
                Assert.That(requests[0], Does.Contain("\"op\":\"hello\""));
                Assert.That(mtu, Is.GreaterThan(0).And.LessThan(firstSubscribe), "MTU before any CCCD (public guide rule 2)");
                Assert.That(controlPointSubscribe, Is.LessThan(firstControlPointWrite), "indications on before the first control point write (rule 4)");
                Assert.That(requests[controlPointSubscribe], Does.Contain("\"indicate\":true"));
            });
        }

        [Test]
        public void ScanningFindsTheBikeThroughTheBridge()
        {
            var rig = new Rig(BikeProfile.Infinity141());
            var found = new List<(BleAdvertisement Advertisement, BikeModel Model)>();
            rig.Controller.BikeDiscovered += (advertisement, model) => found.Add((advertisement, model));
            rig.Controller.StartScan();
            rig.Pump();
            rig.Backend.Advertise(new BridgeAdvertisement(Rig.PlatformId, "random", "ZInfinity", -61, new[] { KnownUuids.FtmsService }, null, null, 0x0484, true, 1));
            rig.Backend.Advertise(new BridgeAdvertisement("E4:5F:01:AA:BB:CC", "public", "MX Master 3", -70, new[] { BleUuid.FromUInt16(0x1812) }, null, null, 0x03C2, true, 2));
            rig.Pump();

            Assert.That(found.Select(item => item.Advertisement.PlatformId), Is.EqualTo(new[] { Rig.PlatformId }));
            Assert.That(found[0].Model, Is.EqualTo(BikeModel.ZBikeInfinity));
            Assert.That(rig.Link.Transcript.Any(line => line.StartsWith("> ", StringComparison.Ordinal) && line.Contains("scan.start") && line.Contains("ZInfinity")), Is.True);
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
                Assert.That(rig.Bike.ResistanceLevel, Is.EqualTo(0));
                Assert.That(rig.Bike.Current!.IsConnected, Is.False);
                Assert.That(rig.Link.Transcript.Any(line => line.Contains("\"event\":\"disconnected\"") && line.Contains("\"reason\":\"local\"")), Is.True);
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
            });
        }

        [Test]
        public void ALinkLossIsReconnectedThroughTheBridge()
        {
            var rig = new Rig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Controller.IsRideActive = true;

            rig.Bike.Current!.DropLink();
            rig.Pump();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));

            rig.WaitReady();
            Assert.That(rig.Backend.ConnectAttempts, Has.Count.EqualTo(2));
            Assert.That(rig.Client.ConnectionCount, Is.EqualTo(1));
        }

        [Test]
        public void ABridgeRestartDropsTheBikeAndTheControllerReconnectsAfterTheHandshake()
        {
            var rig = new Rig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Controller.IsRideActive = true;

            rig.Link.Kill("exit code -1073741510");
            rig.Pump();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));
            Assert.That(rig.Client.State, Is.EqualTo(BridgeClientState.Stopped));

            rig.Advance(TimeSpan.FromSeconds(3));
            Assert.That(rig.Controller.State, Is.Not.EqualTo(ConnectionState.Ready), "no bridge, no connection");

            rig.Link.Open();
            rig.WaitReady();
            Assert.That(rig.Client.State, Is.EqualTo(BridgeClientState.Ready));
            Assert.That(rig.Backend.ConnectAttempts, Has.Count.EqualTo(2));
        }

        /// <summary>A ZBike controller wired to an emulated bike through the bridge protocol, on a manual clock and a queued dispatcher.</summary>
        private sealed class Rig
        {
            public const string PlatformId = "C8:10:2E:00:00:01";

            private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

            public Rig(BikeProfile profile)
            {
                Bike = new FakeBike(profile, Clock);
                Backend = new FakeBridgeBackend(Bike);
                Link = new LoopbackBridgeLink(Backend, Clock);
                Client = new BridgeClient(Link, Dispatcher, Clock);
                Client.Diagnostic += Diagnostics.Add;
                Controller = new ZBikeDeviceController(Client.Connector, Client.Scanner, Dispatcher, Clock);
                Controller.Diagnostic += Diagnostics.Add;
                Controller.TelemetryReceived += Telemetry.Add;
                Link.Open();
                Pump();
            }

            public ManualClock Clock { get; } = new ManualClock();

            public QueuedDispatcher Dispatcher { get; } = new QueuedDispatcher();

            public FakeBike Bike { get; }

            public FakeBridgeBackend Backend { get; }

            public LoopbackBridgeLink Link { get; }

            public BridgeClient Client { get; }

            public ZBikeDeviceController Controller { get; }

            public List<string> Diagnostics { get; } = new List<string>();

            public List<BikeTelemetry> Telemetry { get; } = new List<BikeTelemetry>();

            public void Pump()
            {
                // The loopback answers inside Send, so one pump can queue more work: drain until quiet.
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
