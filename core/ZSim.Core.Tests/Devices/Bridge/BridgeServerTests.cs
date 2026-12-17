#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices.Bridge
{
    /// <summary>
    /// The bridge side of the protocol, line by line, over an emulated ZBike Infinity: what ZSim.BleBridge.exe answers
    /// on stdout to each request on stdin, with the Windows Runtime replaced by the fake back end.
    /// </summary>
    [TestFixture]
    public class BridgeServerTests
    {
        private const string Address = "C8:10:2E:00:00:01";
        private const string Ftms = "00001826-0000-1000-8000-00805f9b34fb";
        private const string ControlPoint = "00002ad9-0000-1000-8000-00805f9b34fb";

        [Test]
        public void HelloAnswersTheVersionsTheRadioAndTheClock()
        {
            var f = new Fixture();
            f.Send("{\"id\":1,\"op\":\"hello\",\"protocol\":1,\"client\":\"test\"}");

            JObject hello = f.Response(1);
            Assert.Multiple(() =>
            {
                Assert.That((bool)hello["ok"]!, Is.True);
                Assert.That((int)hello["protocol"]!, Is.EqualTo(1));
                Assert.That((string?)hello["bridge"], Is.EqualTo("1.2.3"));
                Assert.That((string?)hello["os"], Is.EqualTo("TestOS"));
                Assert.That((string?)hello["radio"], Is.EqualTo("on"));
                Assert.That((long)hello["ts"]!, Is.EqualTo(1000));
            });
        }

        [Test]
        public void AByteOrderMarkBeforeTheFirstRequestIsIgnored()
        {
            // Windows PowerShell and .NET Framework process writers start the pipe with one (seen on the laptop, 16 Oct 2026).
            var f = new Fixture();
            f.Send("﻿{\"id\":1,\"op\":\"hello\",\"protocol\":1}");

            Assert.That((bool)f.Response(1)["ok"]!, Is.True);
            Assert.That(f.Events("log"), Is.Empty);
        }

        [Test]
        public void AnotherProtocolVersionIsRefusedAndTheBridgeStaysNotReady()
        {
            var f = new Fixture();
            f.Send("{\"id\":1,\"op\":\"hello\",\"protocol\":2}");
            f.Send("{\"id\":2,\"op\":\"scan.start\"}");

            Assert.Multiple(() =>
            {
                Assert.That((string?)f.Response(1)["error"], Is.EqualTo("protocolMismatch"));
                Assert.That((int)f.Response(1)["protocol"]!, Is.EqualTo(1), "the mismatch names the version the bridge speaks");
                Assert.That((string?)f.Response(2)["error"], Is.EqualTo("notReady"));
                Assert.That(f.Backend.ActiveScans, Is.Zero);
            });
        }

        [Test]
        public void MalformedRequestsAreLoggedOrRefused()
        {
            var f = new Fixture();
            f.Send("garbage");
            f.Send("{\"op\":\"hello\",\"protocol\":1}");
            f.Send("{\"id\":5}");
            f.Hello(6);
            f.Send("{\"id\":7,\"op\":\"teleport\"}");
            f.Send("{\"id\":8,\"op\":\"connect\",\"address\":\"ZInfinity\"}");
            f.Send("{\"id\":9,\"op\":\"scan.start\",\"services\":\"1826\"}");
            f.Send("{\"id\":10,\"op\":\"read\",\"service\":\"1826\",\"characteristic\":\"2ad6\"}");

            Assert.Multiple(() =>
            {
                Assert.That(f.Events("log").Select(e => (string?)e["level"]), Is.EqualTo(new[] { "warning", "warning" }), "lines without an id cannot be answered");
                Assert.That((string?)f.Response(5)["error"], Is.EqualTo("badRequest"));
                Assert.That((string?)f.Response(7)["error"], Is.EqualTo("unknownOp"));
                Assert.That((string?)f.Response(8)["error"], Is.EqualTo("badRequest"));
                Assert.That((string?)f.Response(9)["error"], Is.EqualTo("badRequest"));
                Assert.That((string?)f.Response(10)["error"], Is.EqualTo("badRequest"), "no conn");
            });
        }

        [Test]
        public void TheScanFiltersOnServicesOrNamePrefixesUntilReplacedOrStopped()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Send("{\"id\":2,\"op\":\"scan.start\",\"services\":[\"1826\"],\"namePrefixes\":[\"ZBike\"]}");
            f.Backend.Advertise(Advertisement(Address, "ZInfinity", KnownUuids.FtmsService));
            f.Backend.Advertise(Advertisement("C8:10:2E:00:00:02", "ZBike2.0", null));
            f.Backend.Advertise(Advertisement("E4:5F:01:AA:BB:CC", "MX Master 3", BleUuid.FromUInt16(0x1812)));

            Assert.That((bool)f.Response(2)["ok"]!, Is.True);
            Assert.That(f.Events("advertisement").Select(e => (string?)e["name"]), Is.EqualTo(new[] { "ZInfinity", "ZBike2.0" }));
            JObject bike = f.Events("advertisement")[0];
            Assert.Multiple(() =>
            {
                Assert.That((string?)bike["address"], Is.EqualTo(Address));
                Assert.That((string?)bike["addressType"], Is.EqualTo("random"));
                Assert.That((int)bike["rssi"]!, Is.EqualTo(-58));
                Assert.That(bike["services"]!.Values<string>(), Is.EqualTo(new[] { Ftms }));
                Assert.That((string?)bike["serviceData"]![0]!["hex"], Is.EqualTo("0102"));
                Assert.That((int)bike["manufacturerData"]![0]!["company"]!, Is.EqualTo(0x0059));
                Assert.That((int)bike["appearance"]!, Is.EqualTo(0x0484));
                Assert.That((bool)bike["connectable"]!, Is.True);
                Assert.That((long)bike["ts"]!, Is.EqualTo(77));
            });

            f.Send("{\"id\":3,\"op\":\"scan.start\"}");
            f.Backend.Advertise(Advertisement("E4:5F:01:AA:BB:CC", "MX Master 3", BleUuid.FromUInt16(0x1812)));
            Assert.That(f.Events("advertisement"), Has.Count.EqualTo(3), "an empty filter passes everything");
            Assert.That(f.Backend.ActiveScans, Is.EqualTo(1), "scan.start replaces the running scan");
            Assert.That(f.Backend.ScanStarts, Is.EqualTo(2));

            f.Send("{\"id\":4,\"op\":\"scan.stop\"}");
            f.Backend.Advertise(Advertisement(Address, "ZInfinity", KnownUuids.FtmsService));
            Assert.That((bool)f.Response(4)["ok"]!, Is.True);
            Assert.That(f.Backend.ActiveScans, Is.Zero);
            Assert.That(f.Events("advertisement"), Has.Count.EqualTo(3));
        }

        [Test]
        public void AScanEndedByThePlatformIsReported()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Send("{\"id\":2,\"op\":\"scan.start\"}");
            f.Backend.StopScanFromPlatform("radioNotAvailable");
            f.Backend.Advertise(Advertisement(Address, "ZInfinity", KnownUuids.FtmsService));

            Assert.That(f.Events("scan.stopped").Select(e => (string?)e["reason"]), Is.EqualTo(new[] { "radioNotAvailable" }));
            Assert.That(f.Events("advertisement"), Is.Empty);
        }

        [Test]
        public void ARadioThatIsOffRefusesScanAndConnect()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Backend.Radio = BridgeRadioState.Off;
            f.Send("{\"id\":2,\"op\":\"scan.start\"}");
            f.Send("{\"id\":3,\"op\":\"connect\",\"address\":\"" + Address + "\"}");

            Assert.That((string?)f.Response(2)["error"], Is.EqualTo("radioOff"));
            Assert.That((string?)f.Response(3)["error"], Is.EqualTo("radioOff"));
            Assert.That(f.Backend.ConnectAttempts, Is.Empty);
        }

        [Test]
        public void ConnectDiscoverSubscribeAndWriteAreAnsweredAndTheIndicationFollows()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Send("{\"id\":2,\"op\":\"connect\",\"address\":\"c8-10-2e-00-00-01\",\"timeoutMs\":5000}");
            JObject connected = f.Response(2);
            int responseIndex = f.Lines.IndexOf(connected);
            JObject connectedEvent = f.Events("connected").Single();

            Assert.Multiple(() =>
            {
                Assert.That((bool)connected["ok"]!, Is.True);
                Assert.That((int)connected["conn"]!, Is.EqualTo(1));
                Assert.That((string?)connected["address"], Is.EqualTo(Address));
                Assert.That((string?)connected["name"], Is.EqualTo("ZInfinity"));
                Assert.That((int)connected["mtu"]!, Is.EqualTo(23));
                Assert.That((bool)connected["paired"]!, Is.False);
                Assert.That(f.Lines.IndexOf(connectedEvent), Is.EqualTo(responseIndex + 1), "the answer, then the event");
                Assert.That(f.Backend.ConnectAttempts, Is.EqualTo(new[] { Address }));
            });

            f.Send("{\"id\":3,\"op\":\"mtu.request\",\"conn\":1,\"mtu\":185}");
            f.Send("{\"id\":4,\"op\":\"discover\",\"conn\":1}");
            f.Send("{\"id\":5,\"op\":\"subscribe\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad9\",\"indicate\":true}");
            f.Send("{\"id\":6,\"op\":\"write\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad9\",\"hex\":\"00\",\"withResponse\":true}");
            f.Send("{\"id\":7,\"op\":\"read\",\"conn\":1,\"service\":\"" + Ftms + "\",\"characteristic\":\"00002AD6-0000-1000-8000-00805F9B34FB\"}");

            JArray services = (JArray)f.Response(4)["services"]!;
            JToken ftms = services.Single(s => (string?)s["uuid"] == Ftms);
            JToken controlPoint = ftms["characteristics"]!.Single(c => (string?)c["uuid"] == ControlPoint);
            JObject indication = f.Events("notification").Single();
            Assert.Multiple(() =>
            {
                Assert.That((int)f.Response(3)["mtu"]!, Is.EqualTo(185));
                Assert.That(services.Select(s => (string?)s["uuid"]), Does.Contain("db6dba4b-a18d-44ae-90f1-38d01dec8f51"));
                Assert.That((int)controlPoint["properties"]!, Is.EqualTo(0x28), "write and indicate");
                Assert.That((bool)f.Response(5)["ok"]!, Is.True);
                Assert.That(f.Device.Gatt.IsIndicating(KnownUuids.FtmsControlPoint), Is.True);
                Assert.That((bool)f.Response(6)["ok"]!, Is.True);
                Assert.That(f.Bike.ControlPointWrites.Single(), Is.EqualTo(new byte[] { 0x00 }));
                Assert.That((int)indication["conn"]!, Is.EqualTo(1));
                Assert.That((string?)indication["service"], Is.EqualTo(Ftms));
                Assert.That((string?)indication["characteristic"], Is.EqualTo(ControlPoint));
                Assert.That((string?)indication["hex"], Is.EqualTo("800001"));
                Assert.That((string?)f.Response(7)["hex"], Is.EqualTo("000014000100"));
            });
        }

        [Test]
        public void GattRequestsAreRefusedWithPreciseCodes()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Connect(2);
            f.Send("{\"id\":3,\"op\":\"read\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad6\"}");
            f.Send("{\"id\":4,\"op\":\"discover\",\"conn\":1}");
            f.Send("{\"id\":5,\"op\":\"read\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2a00\"}");
            f.Send("{\"id\":6,\"op\":\"subscribe\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad2\",\"indicate\":true}");
            f.Send("{\"id\":7,\"op\":\"write\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad9\",\"hex\":\"0g\"}");
            f.Send("{\"id\":8,\"op\":\"read\",\"conn\":9,\"service\":\"1826\",\"characteristic\":\"2ad6\"}");
            f.Send("{\"id\":9,\"op\":\"mtu.request\",\"conn\":1,\"mtu\":12}");

            Assert.Multiple(() =>
            {
                Assert.That((string?)f.Response(3)["error"], Is.EqualTo("notFound"), "nothing discovered yet");
                Assert.That((string?)f.Response(5)["error"], Is.EqualTo("notFound"));
                Assert.That((string?)f.Response(6)["error"], Is.EqualTo("notSupported"), "Indoor Bike Data only notifies");
                Assert.That((string?)f.Response(7)["error"], Is.EqualTo("badRequest"));
                Assert.That((string?)f.Response(8)["error"], Is.EqualTo("notConnected"));
                Assert.That((string?)f.Response(9)["error"], Is.EqualTo("badRequest"));
            });
        }

        [Test]
        public void DisconnectSendsTheEventBeforeTheAnswerAndNothingAfterIt()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Connect(2);
            f.Send("{\"id\":3,\"op\":\"discover\",\"conn\":1}");
            f.Send("{\"id\":4,\"op\":\"subscribe\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad2\"}");
            f.Bike.Sweep();
            int notifications = f.Events("notification").Count;

            f.Send("{\"id\":5,\"op\":\"disconnect\",\"conn\":1}");
            JObject disconnected = f.Events("disconnected").Single();
            f.Bike.Sweep();

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Is.EqualTo(1));
                Assert.That((string?)disconnected["reason"], Is.EqualTo("local"));
                Assert.That(f.Lines.IndexOf(disconnected), Is.LessThan(f.Lines.IndexOf(f.Response(5))));
                Assert.That((bool)f.Response(5)["ok"]!, Is.True);
                Assert.That(f.Events("notification"), Has.Count.EqualTo(notifications));
                Assert.That(f.Device.Gatt.IsConnected, Is.False);
                Assert.That(f.Server.ConnectionCount, Is.Zero);
            });
        }

        [Test]
        public void ALinkDropIsReportedAsLinkLossAndClosesTheConnection()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Connect(2);
            f.Device.Gatt.DropLink();
            f.Send("{\"id\":3,\"op\":\"discover\",\"conn\":1}");

            Assert.That((string?)f.Events("disconnected").Single()["reason"], Is.EqualTo("linkLoss"));
            Assert.That((string?)f.Response(3)["error"], Is.EqualTo("notConnected"));
        }

        [Test]
        public void ConnectFailuresKeepTheBackEndCode()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Backend.FailNextConnect = new BridgeException("accessDenied", "Windows denied GATT access.");
            f.Send("{\"id\":2,\"op\":\"connect\",\"address\":\"" + Address + "\"}");

            Assert.That((string?)f.Response(2)["error"], Is.EqualTo("accessDenied"));
            Assert.That((string?)f.Response(2)["message"], Is.EqualTo("Windows denied GATT access."));
        }

        [Test]
        public void APairedDeviceIsFlaggedAndLogged()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Backend.ReportPaired = true;
            f.Connect(2);

            Assert.That((bool)f.Response(2)["paired"]!, Is.True);
            Assert.That((string?)f.Events("log").Single()["message"], Does.Contain("paired in Windows Settings"));
        }

        [Test]
        public void CancelEndsAPendingConnect()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Backend.HangNextConnect = true;
            f.Send("{\"id\":2,\"op\":\"connect\",\"address\":\"" + Address + "\"}");
            f.Send("{\"id\":3,\"op\":\"connect\",\"address\":\"" + Address + "\"}");
            f.Send("{\"id\":4,\"op\":\"cancel\",\"request\":2}");
            f.Send("{\"id\":5,\"op\":\"cancel\",\"request\":99}");

            Assert.Multiple(() =>
            {
                Assert.That((string?)f.Response(2)["error"], Is.EqualTo("cancelled"));
                Assert.That((bool)f.Response(3)["ok"]!, Is.True, "a second connect is independent");
                Assert.That((bool)f.Response(4)["found"]!, Is.True);
                Assert.That((bool)f.Response(5)["found"]!, Is.False);
            });
        }

        [Test]
        public async Task AConnectThatOutlivesItsTimeoutIsAnsweredTimeout()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Backend.HangNextConnect = true;
            f.Send("{\"id\":2,\"op\":\"connect\",\"address\":\"" + Address + "\",\"timeoutMs\":30}");

            DateTime giveUp = DateTime.UtcNow.AddSeconds(5);
            while (!f.HasResponse(2) && DateTime.UtcNow < giveUp)
            {
                await Task.Delay(10).ConfigureAwait(false);
            }

            Assert.That((string?)f.Response(2)["error"], Is.EqualTo("timeout"));
            Assert.That((string?)f.Response(2)["message"], Is.EqualTo("connect did not complete within 30 ms."));
        }

        [Test]
        public void ARequestIdStillInFlightCannotBeReused()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Backend.HangNextConnect = true;
            f.Send("{\"id\":2,\"op\":\"connect\",\"address\":\"" + Address + "\"}");
            f.Send("{\"id\":2,\"op\":\"scan.start\"}");

            Assert.That((string?)f.Response(2)["error"], Is.EqualTo("badRequest"));
        }

        [Test]
        public async Task QuitLetsARunningOperationFinishBrieflyThenCancelsIt()
        {
            var f = new Fixture(TimeSpan.FromMilliseconds(100));
            f.Hello(1);
            f.Backend.HangNextConnect = true;
            f.Send("{\"id\":2,\"op\":\"connect\",\"address\":\"" + Address + "\"}");

            Task quit = f.Server.HandleLineAsync("{\"id\":3,\"op\":\"quit\"}");
            Assert.That(quit.IsCompleted, Is.False, "quit waits for the operation under way (a brake release, say)");
            Assert.That(await Task.WhenAny(quit, Task.Delay(5000)).ConfigureAwait(false), Is.SameAs(quit));

            Assert.Multiple(() =>
            {
                Assert.That((string?)f.Response(2)["error"], Is.EqualTo("cancelled"));
                Assert.That((bool)f.Response(3)["ok"]!, Is.True);
                Assert.That(f.Lines.IndexOf(f.Response(2)), Is.LessThan(f.Lines.IndexOf(f.Response(3))));
            });
        }

        [Test]
        public void QuitClosesEveryConnectionThenAnswers()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Connect(2);
            f.Send("{\"id\":3,\"op\":\"scan.start\"}");
            f.Send("{\"id\":4,\"op\":\"quit\"}");
            f.Send("{\"id\":5,\"op\":\"scan.start\"}");

            Assert.Multiple(() =>
            {
                Assert.That((string?)f.Events("disconnected").Single()["reason"], Is.EqualTo("local"));
                Assert.That(f.Lines.IndexOf(f.Events("disconnected").Single()), Is.LessThan(f.Lines.IndexOf(f.Response(4))));
                Assert.That((bool)f.Response(4)["ok"]!, Is.True);
                Assert.That(f.Server.IsQuitRequested, Is.True);
                Assert.That(f.Backend.ActiveScans, Is.Zero);
                Assert.That(f.Device.Gatt.IsConnected, Is.False);
                Assert.That((string?)f.Response(5)["error"], Is.EqualTo("notReady"));
            });

            Assert.That(f.Server.ShutdownAsync().IsCompleted, Is.True, "shutdown is idempotent");
        }

        [Test]
        public void TheTraceRecordsWritesValuesAndLinkEventsInTheDesignFormat()
        {
            var f = new Fixture();
            f.Hello(1);
            f.Connect(2);
            f.Send("{\"id\":3,\"op\":\"discover\",\"conn\":1}");
            f.Send("{\"id\":4,\"op\":\"subscribe\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad9\",\"indicate\":true}");
            f.Send("{\"id\":5,\"op\":\"write\",\"conn\":1,\"service\":\"1826\",\"characteristic\":\"2ad9\",\"hex\":\"0400\"}");
            f.Send("{\"id\":6,\"op\":\"scan.start\",\"services\":[\"1826\"]}");
            f.Backend.Advertise(Advertisement(Address, "ZInfinity", KnownUuids.FtmsService));

            string[] lines = f.Trace.Select(entry => entry.Format()).ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(lines, Does.Contain("77 0 EV adv " + Address + " random -58 dBm name=ZInfinity services=1826 data=fff0:0102 mfr=0059:aa appearance=0484 connectable"));
                Assert.That(lines, Does.Contain("1000 1 TX 2ad9 04 00"));
                Assert.That(lines, Does.Contain("1000 1 RX 2ad9 80 04 01"));
                Assert.That(lines.Any(line => line.StartsWith("1000 1 EV subscribe 2ad9 indicate", StringComparison.Ordinal)), Is.True, string.Join(Environment.NewLine, lines));
                Assert.That(lines.Any(line => line.StartsWith("1000 1 EV connected " + Address, StringComparison.Ordinal)), Is.True);
                Assert.That(lines.Any(line => line.StartsWith("1000 0 EV hello", StringComparison.Ordinal)), Is.True);
            });
        }

        private static BridgeAdvertisement Advertisement(string address, string name, BleUuid? service)
        {
            return new BridgeAdvertisement(
                address,
                "random",
                name,
                -58,
                service.HasValue ? new[] { service.Value } : null,
                new[] { new BleServiceData(BleUuid.FromUInt16(0xFFF0), new byte[] { 0x01, 0x02 }) },
                new[] { new BridgeManufacturerData(0x0059, new byte[] { 0xAA }) },
                0x0484,
                true,
                77);
        }

        private sealed class Fixture
        {
            public Fixture(TimeSpan? shutdownDrain = null)
            {
                Bike = new FakeBike(BikeProfile.Infinity141(), Clock);
                Backend = new FakeBridgeBackend(Bike);
                var options = new BridgeServerOptions { BridgeVersion = "1.2.3", OsDescription = "TestOS", Timestamp = () => 1000 + (Clock.Now.Ticks / 10) };
                if (shutdownDrain.HasValue)
                {
                    options.ShutdownDrain = shutdownDrain.Value;
                }

                Server = new BridgeServer(
                    Backend,
                    line =>
                    {
                        Assert.That(line, Does.Not.Contain("\n"));
                        lock (Lines)
                        {
                            Lines.Add(JObject.Parse(line));
                        }
                    },
                    options);
                Server.Traced += entry => Trace.Add(entry);
            }

            public ManualClock Clock { get; } = new ManualClock();

            public FakeBike Bike { get; }

            public FakeBridgeBackend Backend { get; }

            public BridgeServer Server { get; }

            public List<JObject> Lines { get; } = new List<JObject>();

            public List<BridgeTraceEntry> Trace { get; } = new List<BridgeTraceEntry>();

            public FakeBridgeDevice Device
            {
                get { return Backend.Devices.Last(); }
            }

            public void Send(string line)
            {
                Task handled = Server.HandleLineAsync(line);
                Assert.That(handled.IsCompleted, Is.True);
            }

            public void Hello(long id)
            {
                Send("{\"id\":" + id + ",\"op\":\"hello\",\"protocol\":1}");
                Assert.That((bool)Response(id)["ok"]!, Is.True);
            }

            public void Connect(long id)
            {
                Send("{\"id\":" + id + ",\"op\":\"connect\",\"address\":\"" + Address + "\"}");
                Assert.That((bool)Response(id)["ok"]!, Is.True);
            }

            public bool HasResponse(long id)
            {
                lock (Lines)
                {
                    return Lines.Any(line => line["id"] != null && (long)line["id"]! == id);
                }
            }

            public JObject Response(long id)
            {
                lock (Lines)
                {
                    List<JObject> answers = Lines.Where(line => line["id"] != null && (long)line["id"]! == id).ToList();
                    Assert.That(answers, Has.Count.EqualTo(1), "one answer to request " + id + "; lines: " + string.Join(" | ", Lines));
                    return answers[0];
                }
            }

            public List<JObject> Events(string name)
            {
                lock (Lines)
                {
                    return Lines.Where(line => (string?)line["event"] == name).ToList();
                }
            }
        }
    }
}
