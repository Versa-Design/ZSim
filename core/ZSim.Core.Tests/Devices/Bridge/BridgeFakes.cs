#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices.Bridge
{
    /// <summary>
    /// A link the test drives by hand: it records what the client sends and feeds back the lines the test writes, as a
    /// bridge process would, synchronously on the test thread.
    /// </summary>
    public sealed class ScriptedBridgeLink : IBridgeLink
    {
        public event Action? Opened;

        public event Action<string>? LineReceived;

        public event Action<string>? Closed;

        public bool IsOpen { get; private set; }

        public List<string> Sent { get; } = new List<string>();

        /// <summary>When false, Send fails as if the process had just died.</summary>
        public bool AcceptSends { get; set; } = true;

        public List<JObject> Messages
        {
            get { return Sent.Select(JObject.Parse).ToList(); }
        }

        public bool Send(string line)
        {
            Assert.That(line, Does.Not.Contain("\n"), "a protocol line never contains a newline");
            if (!IsOpen || !AcceptSends)
            {
                return false;
            }

            Sent.Add(line);
            return true;
        }

        public void Open()
        {
            IsOpen = true;
            Opened?.Invoke();
        }

        public void Close(string reason = "exit code 1")
        {
            IsOpen = false;
            Closed?.Invoke(reason);
        }

        public void Receive(string line)
        {
            LineReceived?.Invoke(line);
        }

        /// <summary>The last request with this op (fails the test when there is none).</summary>
        public JObject Last(string op)
        {
            JObject? request = Messages.LastOrDefault(message => (string?)message["op"] == op);
            Assert.That(request, Is.Not.Null, "no '" + op + "' request was sent; sent: " + string.Join(" | ", Sent));
            return request!;
        }

        public int Count(string op)
        {
            return Messages.Count(message => (string?)message["op"] == op);
        }

        /// <summary>Answers <paramref name="request"/> with ok:true and the given extra fields (JSON members without braces).</summary>
        public void Ok(JObject request, string fields = "")
        {
            Receive("{\"id\":" + (long)request["id"]! + ",\"ok\":true" + (fields.Length > 0 ? "," + fields : string.Empty) + "}");
        }

        public void Fail(JObject request, string code, string message)
        {
            Receive("{\"id\":" + (long)request["id"]! + ",\"ok\":false,\"error\":\"" + code + "\",\"message\":\"" + message + "\"}");
        }
    }

    /// <summary>A bridge back end over an emulated bike: advertisements are pushed by the test, connections are the bike's FakeGattClients.</summary>
    public sealed class FakeBridgeBackend : IBridgeBackend
    {
        private readonly FakeBike? bike;
        private Action<BridgeAdvertisement>? onAdvertisement;
        private Action<string>? onStopped;

        public FakeBridgeBackend(FakeBike? bike)
        {
            this.bike = bike;
        }

        public BridgeRadioState Radio { get; set; } = BridgeRadioState.On;

        public int ActiveScans { get; private set; }

        public int ScanStarts { get; private set; }

        public List<string> ConnectAttempts { get; } = new List<string>();

        /// <summary>The next connect never completes unless cancelled.</summary>
        public bool HangNextConnect { get; set; }

        /// <summary>The next connect fails with this error.</summary>
        public BridgeException? FailNextConnect { get; set; }

        public bool ReportPaired { get; set; }

        public List<FakeBridgeDevice> Devices { get; } = new List<FakeBridgeDevice>();

        public Task<BridgeRadioState> GetRadioStateAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(Radio);
        }

        public IDisposable StartScan(Action<BridgeAdvertisement> onAdvertisement, Action<string> onStopped)
        {
            this.onAdvertisement = onAdvertisement;
            this.onStopped = onStopped;
            ActiveScans++;
            ScanStarts++;
            return new Stopper(this, onAdvertisement);
        }

        public void Advertise(BridgeAdvertisement advertisement)
        {
            onAdvertisement?.Invoke(advertisement);
        }

        /// <summary>The platform ends the scan by itself (radio switched off).</summary>
        public void StopScanFromPlatform(string reason)
        {
            onStopped?.Invoke(reason);
        }

        public Task<IBridgeDevice> ConnectAsync(string address, TimeSpan timeout, CancellationToken cancellationToken)
        {
            ConnectAttempts.Add(address);
            if (FailNextConnect != null)
            {
                BridgeException error = FailNextConnect;
                FailNextConnect = null;
                return Task.FromException<IBridgeDevice>(error);
            }

            if (HangNextConnect)
            {
                HangNextConnect = false;
                var pending = new TaskCompletionSource<IBridgeDevice>();
                cancellationToken.Register(() => pending.TrySetCanceled());
                return pending.Task;
            }

            if (bike == null)
            {
                return Task.FromException<IBridgeDevice>(new BridgeException(BridgeProtocol.Errors.NotFound, "No device " + address + "."));
            }

            var device = new FakeBridgeDevice(bike.Connect(address), bike.Profile.AdvertisedName, ReportPaired);
            Devices.Add(device);
            return Task.FromResult<IBridgeDevice>(device);
        }

        private sealed class Stopper : IDisposable
        {
            private FakeBridgeBackend? owner;
            private readonly Action<BridgeAdvertisement> callback;

            public Stopper(FakeBridgeBackend owner, Action<BridgeAdvertisement> callback)
            {
                this.owner = owner;
                this.callback = callback;
            }

            public void Dispose()
            {
                if (owner != null)
                {
                    owner.ActiveScans--;
                    if (owner.onAdvertisement == callback)
                    {
                        owner.onAdvertisement = null;
                        owner.onStopped = null;
                    }

                    owner = null;
                }
            }
        }
    }

    /// <summary>A FakeGattClient seen as a bridge device.</summary>
    public sealed class FakeBridgeDevice : IBridgeDevice
    {
        private int mtu = BridgeProtocol.DefaultAttMtu;

        public FakeBridgeDevice(FakeGattClient gatt, string? name, bool paired)
        {
            Gatt = gatt;
            Name = name;
            IsPaired = paired;
        }

        public event Action<BleDisconnectReason>? Disconnected
        {
            add { Gatt.Disconnected += value; }
            remove { Gatt.Disconnected -= value; }
        }

        public FakeGattClient Gatt { get; }

        public string PlatformId
        {
            get { return Gatt.PlatformId; }
        }

        public string? Name { get; }

        public bool IsPaired { get; }

        public bool IsConnected
        {
            get { return Gatt.IsConnected; }
        }

        public int Mtu
        {
            get { return mtu; }
        }

        public async Task<int> RequestMtuAsync(int requested, CancellationToken cancellationToken)
        {
            mtu = await Gatt.RequestMtuAsync(requested, cancellationToken).ConfigureAwait(false);
            return mtu;
        }

        public Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken)
        {
            return Gatt.DiscoverAsync(cancellationToken);
        }

        public Task<byte[]> ReadAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            return Gatt.ReadAsync(characteristic, cancellationToken);
        }

        public Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken)
        {
            return Gatt.WriteAsync(characteristic, value, withResponse, cancellationToken);
        }

        public Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[]> onValue, CancellationToken cancellationToken)
        {
            return Gatt.SubscribeAsync(characteristic, indicate, onValue, cancellationToken);
        }

        public Task UnsubscribeAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            return Gatt.UnsubscribeAsync(characteristic, cancellationToken);
        }

        public Task DisconnectAsync()
        {
            return Gatt.DisconnectAsync();
        }
    }

    /// <summary>
    /// An in-memory bridge process: a <see cref="BridgeServer"/> over a <see cref="FakeBridgeBackend"/>, every line passed
    /// synchronously both ways and recorded. <see cref="Kill"/> ends the process (its links die with it); <see cref="Open"/>
    /// starts a fresh one.
    /// </summary>
    public sealed class LoopbackBridgeLink : IBridgeLink
    {
        private readonly FakeBridgeBackend backend;
        private readonly IClock clock;
        private BridgeServer? server;

        public LoopbackBridgeLink(FakeBridgeBackend backend, IClock clock)
        {
            this.backend = backend;
            this.clock = clock;
        }

        public event Action? Opened;

        public event Action<string>? LineReceived;

        public event Action<string>? Closed;

        public bool IsOpen
        {
            get { return server != null; }
        }

        public BridgeServer Server
        {
            get { return server ?? throw new InvalidOperationException("No bridge process."); }
        }

        /// <summary>Every line, prefixed "&gt; " (to the bridge) or "&lt; " (from it).</summary>
        public List<string> Transcript { get; } = new List<string>();

        public List<BridgeTraceEntry> Trace { get; } = new List<BridgeTraceEntry>();

        public void Open()
        {
            BridgeServer? created = null;
            created = new BridgeServer(
                backend,
                line =>
                {
                    if (ReferenceEquals(server, created))
                    {
                        Transcript.Add("< " + line);
                        LineReceived?.Invoke(line);
                    }
                },
                new BridgeServerOptions { BridgeVersion = "9.9.9-test", OsDescription = "test", Timestamp = () => (long)(clock.Now.Ticks / 10) });
            created.Traced += entry => Trace.Add(entry);
            server = created;
            Opened?.Invoke();
        }

        public void Kill(string reason = "exit code -1")
        {
            BridgeServer? dying = server;
            server = null;
            if (dying != null)
            {
                // The process is gone: its connections close without anyone hearing about it.
                dying.ShutdownAsync().GetAwaiter().GetResult();
                Closed?.Invoke(reason);
            }
        }

        public bool Send(string line)
        {
            BridgeServer? current = server;
            if (current == null)
            {
                return false;
            }

            Transcript.Add("> " + line);
            Task handled = current.HandleLineAsync(line);
            Assert.That(handled.IsCompleted, Is.True, "the in-memory bridge handles every request synchronously");
            if (current.IsQuitRequested)
            {
                server = null;
                Closed?.Invoke("quit");
            }

            return true;
        }
    }
}
