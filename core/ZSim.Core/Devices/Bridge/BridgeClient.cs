#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>Where the session with the bridge process stands.</summary>
    public enum BridgeClientState
    {
        /// <summary>No bridge process (not started yet, exited, or restarting).</summary>
        Stopped = 0,

        /// <summary>A bridge process is up and <c>hello</c> is on its way.</summary>
        Starting = 1,

        /// <summary>Handshake done: scans and connections work.</summary>
        Ready = 2,

        /// <summary>The handshake failed (protocol mismatch or no answer); requests fail until the bridge restarts.</summary>
        Failed = 3,

        Disposed = 4,
    }

    /// <summary>What the bridge said about itself in its <c>hello</c> answer.</summary>
    public sealed class BridgeInfo
    {
        public BridgeInfo(int protocol, string bridgeVersion, string? osDescription, BridgeRadioState radio, long timestampUs)
        {
            Protocol = protocol;
            BridgeVersion = bridgeVersion;
            OsDescription = osDescription;
            Radio = radio;
            TimestampUs = timestampUs;
        }

        public int Protocol { get; }

        public string BridgeVersion { get; }

        public string? OsDescription { get; }

        /// <summary>The radio state at the handshake.</summary>
        public BridgeRadioState Radio { get; }

        /// <summary>The bridge's protocol clock when it answered (<see cref="BridgeProtocol.TimestampNow"/>).</summary>
        public long TimestampUs { get; }
    }

    /// <summary>A <c>log</c> event from the bridge.</summary>
    public readonly struct BridgeLogMessage
    {
        public BridgeLogMessage(string level, string message, int connection, long timestampUs)
        {
            Level = level;
            Message = message;
            Connection = connection;
            TimestampUs = timestampUs;
        }

        /// <summary>One of <see cref="BridgeProtocol.Levels"/>.</summary>
        public string Level { get; }

        public string Message { get; }

        /// <summary>The connection it concerns, 0 for none.</summary>
        public int Connection { get; }

        public long TimestampUs { get; }

        public override string ToString()
        {
            return Level + ": " + Message;
        }
    }

    /// <summary>Settings of a <see cref="BridgeClient"/>.</summary>
    public sealed class BridgeClientOptions
    {
        /// <summary>Sent with <c>hello</c>, for the bridge's logs.</summary>
        public string ClientName { get; set; } = "ZSim.Core";

        public TimeSpan HelloTimeout { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Wait for the answer to a scan or GATT request. Longer than the bridge's own operation timeout (10 s), so the
        /// bridge's answer normally comes first; this only catches a bridge that stopped answering.
        /// </summary>
        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(15);

        /// <summary>Wait for the answer to <c>discover</c> (the bridge allows itself 30 s).</summary>
        public TimeSpan DiscoveryTimeout { get; set; } = TimeSpan.FromSeconds(35);

        /// <summary>Connect timeout sent to the bridge (<c>timeoutMs</c>); the device controllers guard it too.</summary>
        public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Extra wait beyond <see cref="ConnectTimeout"/> for the bridge's answer to <c>connect</c>.</summary>
        public TimeSpan ResponseMargin { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>Delay before the scan is started again after the bridge reported it stopped or refused it.</summary>
        public TimeSpan ScanRetryDelay { get; set; } = TimeSpan.FromSeconds(2);
    }

    /// <summary>
    /// The core side of the BLE bridge protocol (tools/ble-bridge/PROTOCOL.md) over an <see cref="IBridgeLink"/>:
    /// the <c>hello</c> handshake after every (re)start of the bridge, request correlation by id with timeouts, and the
    /// routing of events. <see cref="Scanner"/> and <see cref="Connector"/> are the platform interfaces the device
    /// controllers take; they survive bridge restarts (a restart drops every connection and resumes the scans).
    /// </summary>
    /// <remarks>
    /// Dispatcher rule: lines are parsed on the link's thread, then every piece of handling, every callback
    /// (advertisements, notifications, <see cref="IGattClient.Disconnected"/>, the events of this class) and every task
    /// completion runs inside <see cref="IDispatcher.Post"/>. Members may be called from any thread; call <see cref="Tick"/>
    /// regularly (every frame) from the thread that pumps the dispatcher, so request timeouts and scan retries run.
    /// </remarks>
    public sealed class BridgeClient : IDisposable
    {
        private readonly object gate = new object();
        private readonly IBridgeLink link;
        private readonly IDispatcher dispatcher;
        private readonly IClock clock;
        private readonly Dictionary<long, Pending> pending = new Dictionary<long, Pending>();

        // Requests given up on (timeout, cancellation) or sent without waiting, until their answer arrives: true when a
        // late successful connect must be undone.
        private readonly Dictionary<long, bool> abandoned = new Dictionary<long, bool>();
        private readonly Dictionary<int, BridgeGattClient> connections = new Dictionary<int, BridgeGattClient>();
        private readonly List<ScanSubscription> scans = new List<ScanSubscription>();
        private long nextId;
        private int linkGeneration;
        private bool linkOpen;
        private bool disposed;
        private string? failure;
        private string? scanSentKey;
        private bool scanActive;
        private TimeSpan? scanRetryAt;
        private BridgeClientState state = BridgeClientState.Stopped;
        private BridgeInfo? info;

        public BridgeClient(IBridgeLink link, IDispatcher dispatcher, IClock clock, BridgeClientOptions? options = null)
        {
            this.link = link ?? throw new ArgumentNullException(nameof(link));
            this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Options = options ?? new BridgeClientOptions();
            Scanner = new BridgeBleScanner(this);
            Connector = new BridgeBleConnector(this);
            link.Opened += OnLinkOpened;
            link.LineReceived += OnLinkLine;
            link.Closed += OnLinkClosed;
            if (link.IsOpen)
            {
                OnLinkOpened();
            }
        }

        /// <summary>Raised on every state change (through the dispatcher).</summary>
        public event Action<BridgeClientState>? StateChanged;

        /// <summary>Notes for the BLE trace: malformed lines, unknown events, bridge restarts, scan retries, bridge log events.</summary>
        public event Action<string>? Diagnostic;

        /// <summary>Every <c>log</c> event of the bridge.</summary>
        public event Action<BridgeLogMessage>? LogReceived;

        /// <summary>Every advertisement the bridge reports, with the fields <see cref="BleAdvertisement"/> does not carry.</summary>
        public event Action<BridgeAdvertisement>? AdvertisementReceived;

        public IBleScanner Scanner { get; }

        public IBleConnector Connector { get; }

        public BridgeClientOptions Options { get; }

        public BridgeClientState State
        {
            get
            {
                lock (gate)
                {
                    return state;
                }
            }
        }

        /// <summary>The bridge's <c>hello</c> answer while <see cref="State"/> is Ready; null otherwise.</summary>
        public BridgeInfo? Info
        {
            get
            {
                lock (gate)
                {
                    return info;
                }
            }
        }

        public int PendingRequestCount
        {
            get
            {
                lock (gate)
                {
                    return pending.Count;
                }
            }
        }

        public int ConnectionCount
        {
            get
            {
                lock (gate)
                {
                    return connections.Count;
                }
            }
        }

        /// <summary>Fails requests whose answer is overdue (the bridge is asked to cancel them) and retries a stopped scan.</summary>
        public void Tick()
        {
            List<Pending>? expired = null;
            bool retryScan = false;
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                TimeSpan now = clock.Now;
                foreach (Pending request in pending.Values)
                {
                    if (now >= request.Deadline)
                    {
                        (expired ??= new List<Pending>()).Add(request);
                    }
                }

                if (expired != null)
                {
                    foreach (Pending request in expired)
                    {
                        pending.Remove(request.Id);
                        abandoned[request.Id] = request.UndoLateConnect;
                    }
                }

                if (scanRetryAt.HasValue && now >= scanRetryAt.Value)
                {
                    scanRetryAt = null;
                    scanSentKey = null;
                    retryScan = true;
                }
            }

            if (expired != null)
            {
                foreach (Pending request in expired)
                {
                    request.Registration.Dispose();
                    SendCancel(request.Id);
                    Pending timedOut = request;
                    dispatcher.Post(() => timedOut.Completion.TrySetException(new TimeoutException(
                        "The BLE bridge did not answer " + timedOut.Op + " within " + BridgeProtocol.ToMilliseconds(timedOut.Timeout) + " ms.")));
                }
            }

            if (retryScan)
            {
                UpdateScan();
            }
        }

        /// <summary>
        /// Detaches from the link, asks the bridge to close this client's connections, fails pending requests and raises
        /// Disconnected on open connections before returning; nothing is delivered afterwards. Stopping the bridge
        /// process is the link's business.
        /// </summary>
        public void Dispose()
        {
            List<Pending> failed;
            List<BridgeGattClient> open;
            bool canSend;
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                state = BridgeClientState.Disposed;
                failed = pending.Values.ToList();
                pending.Clear();
                abandoned.Clear();
                open = connections.Values.ToList();
                connections.Clear();
                scans.Clear();
                canSend = linkOpen;
            }

            link.Opened -= OnLinkOpened;
            link.LineReceived -= OnLinkLine;
            link.Closed -= OnLinkClosed;
            foreach (BridgeGattClient connection in open)
            {
                if (canSend)
                {
                    link.Send(BridgeLineWriter.Request(Interlocked.Increment(ref nextId), BridgeProtocol.Ops.Disconnect).Number("conn", connection.Handle).Finish());
                }

                connection.OnLinkDown(BleDisconnectReason.LocalRequest);
            }

            foreach (Pending request in failed)
            {
                request.Registration.Dispose();
                request.Completion.TrySetException(new ObjectDisposedException(nameof(BridgeClient)));
            }
        }

        internal Task<JObject> SendRequestAsync(
            string op,
            int connection,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            Action<BridgeLineWriter>? arguments,
            Action<JObject>? onSuccess = null,
            bool undoLateConnect = false)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<JObject>(cancellationToken);
            }

            Pending request;
            string line;
            lock (gate)
            {
                if (disposed)
                {
                    return Task.FromException<JObject>(new ObjectDisposedException(nameof(BridgeClient)));
                }

                if (!linkOpen)
                {
                    return Task.FromException<JObject>(new BridgeException(BridgeProtocol.Errors.BridgeUnavailable, "The BLE bridge is not running."));
                }

                if (state == BridgeClientState.Failed && op != BridgeProtocol.Ops.Hello)
                {
                    return Task.FromException<JObject>(new BridgeException(BridgeProtocol.Errors.ProtocolMismatch, failure ?? "The BLE bridge handshake failed."));
                }

                long id = Interlocked.Increment(ref nextId);
                request = new Pending(id, op, connection, clock.Now + timeout, timeout, onSuccess, undoLateConnect);
                BridgeLineWriter writer = BridgeLineWriter.Request(id, op);
                if (connection > 0)
                {
                    writer.Number("conn", connection);
                }

                arguments?.Invoke(writer);
                line = writer.Finish();
                pending[id] = request;
            }

            if (!link.Send(line))
            {
                lock (gate)
                {
                    pending.Remove(request.Id);
                }

                return Task.FromException<JObject>(new BridgeException(BridgeProtocol.Errors.BridgeUnavailable, "The BLE bridge is not running."));
            }

            if (cancellationToken.CanBeCanceled)
            {
                long id = request.Id;
                CancellationTokenRegistration registration = cancellationToken.Register(() => OnRequestCancelled(id));
                bool keep;
                lock (gate)
                {
                    keep = pending.ContainsKey(id);
                    if (keep)
                    {
                        request.Registration = registration;
                    }
                }

                if (!keep)
                {
                    registration.Dispose();
                }
            }

            return request.Completion.Task;
        }

        internal IDisposable StartScan(BleScanFilter filter, Action<BleAdvertisement> onAdvertisement)
        {
            if (filter == null)
            {
                throw new ArgumentNullException(nameof(filter));
            }

            if (onAdvertisement == null)
            {
                throw new ArgumentNullException(nameof(onAdvertisement));
            }

            var subscription = new ScanSubscription(this, filter, onAdvertisement);
            lock (gate)
            {
                if (disposed)
                {
                    throw new ObjectDisposedException(nameof(BridgeClient));
                }

                scans.Add(subscription);
            }

            UpdateScan();
            return subscription;
        }

        internal async Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken)
        {
            if (!BridgeProtocol.TryParseAddress(platformId, out ulong address))
            {
                throw new ArgumentException("'" + platformId + "' is not a Bluetooth address (C8:10:2E:00:00:01).", nameof(platformId));
            }

            string normalized = BridgeProtocol.FormatAddress(address);
            BridgeGattClient? created = null;
            await SendRequestAsync(
                BridgeProtocol.Ops.Connect,
                0,
                Options.ConnectTimeout + Options.ResponseMargin,
                cancellationToken,
                line => line.String("address", normalized).Number("timeoutMs", BridgeProtocol.ToMilliseconds(Options.ConnectTimeout)),
                response => created = RegisterConnection(platformId, response),
                undoLateConnect: true).ConfigureAwait(false);
            if (created == null)
            {
                throw new BridgeException(BridgeProtocol.Errors.Internal, "The bridge answered connect without a usable connection number.");
            }

            if (created.IsPairedInWindows)
            {
                Report(platformId + " is paired in Windows Settings; if GATT access fails, remove it in Settings > Bluetooth & devices (the ZBikes refuse pairing).");
            }

            return created;
        }

        internal void Forget(BridgeGattClient connection)
        {
            lock (gate)
            {
                if (connections.TryGetValue(connection.Handle, out BridgeGattClient? current) && ReferenceEquals(current, connection))
                {
                    connections.Remove(connection.Handle);
                }
            }
        }

        internal void StopScan(ScanSubscription subscription)
        {
            lock (gate)
            {
                if (!scans.Remove(subscription))
                {
                    return;
                }
            }

            UpdateScan();
        }

        private static BridgeException ErrorOf(JObject response, string op)
        {
            string code = BridgeJson.GetString(response, "error") ?? BridgeProtocol.Errors.Internal;
            string message = BridgeJson.GetString(response, "message") ?? op + " failed (" + code + ").";
            int? attError = BridgeJson.TryGetInt(response, "att", out int att) ? att : (int?)null;
            return new BridgeException(code, message, attError);
        }

        private static void Observe(Task task)
        {
            task.ContinueWith(
                finished => _ = finished.Exception,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }

        // Runs inside HandleResponse, so the connection is known before any later event of the bridge is handled.
        private BridgeGattClient RegisterConnection(string platformId, JObject response)
        {
            if (!BridgeJson.TryGetInt(response, "conn", out int handle) || handle <= 0)
            {
                throw new BridgeException(BridgeProtocol.Errors.Internal, "The bridge answered connect without a connection number.");
            }

            int? mtu = BridgeJson.TryGetInt(response, "mtu", out int value) ? value : (int?)null;
            var connection = new BridgeGattClient(this, handle, platformId, BridgeJson.GetString(response, "name"), mtu, BridgeJson.GetBool(response, "paired") == true);
            bool undo;
            lock (gate)
            {
                undo = disposed;
                if (!undo)
                {
                    connections[handle] = connection;
                }
            }

            if (undo)
            {
                link.Send(BridgeLineWriter.Request(Interlocked.Increment(ref nextId), BridgeProtocol.Ops.Disconnect).Number("conn", handle).Finish());
                throw new ObjectDisposedException(nameof(BridgeClient));
            }

            return connection;
        }

        private void OnLinkOpened()
        {
            dispatcher.Post(HandleOpened);
        }

        private void OnLinkLine(string line)
        {
            JObject? message = BridgeJson.TryParseObject(line, out string? error);
            if (message == null)
            {
                string text = line ?? string.Empty;
                dispatcher.Post(() => Report("Malformed line from the BLE bridge ignored (" + error + "): " + BridgeProtocol.Shorten(text)));
                return;
            }

            dispatcher.Post(() => HandleMessage(message));
        }

        private void OnLinkClosed(string reason)
        {
            dispatcher.Post(() => HandleClosed(reason));
        }

        private void HandleOpened()
        {
            int generation;
            lock (gate)
            {
                if (disposed || linkOpen)
                {
                    return;
                }

                linkOpen = true;
                generation = ++linkGeneration;
                failure = null;
                scanSentKey = null;
                scanActive = false;
                scanRetryAt = null;
            }

            SetState(BridgeClientState.Starting);
            Task<JObject> hello = SendRequestAsync(
                BridgeProtocol.Ops.Hello,
                0,
                Options.HelloTimeout,
                CancellationToken.None,
                line => line.Number("protocol", BridgeProtocol.Version).String("client", Options.ClientName));
            hello.ContinueWith(
                answered => OnHelloAnswered(answered, generation),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private void OnHelloAnswered(Task<JObject> answered, int generation)
        {
            if (answered.Status == TaskStatus.RanToCompletion)
            {
                JObject response = answered.Result;
                BridgeJson.TryGetInt(response, "protocol", out int protocol);
                BridgeJson.TryGetLong(response, "ts", out long timestamp);
                var hello = new BridgeInfo(
                    protocol,
                    BridgeJson.GetString(response, "bridge") ?? "?",
                    BridgeJson.GetString(response, "os"),
                    BridgeProtocol.ParseRadio(BridgeJson.GetString(response, "radio")),
                    timestamp);
                lock (gate)
                {
                    if (disposed || generation != linkGeneration)
                    {
                        return;
                    }

                    info = hello;
                }

                SetState(BridgeClientState.Ready);
                if (hello.Radio != BridgeRadioState.On)
                {
                    Report("The BLE bridge reports the Bluetooth radio as " + BridgeProtocol.FormatRadio(hello.Radio) + ".");
                }

                UpdateScan();
                return;
            }

            Exception? error = answered.Exception?.GetBaseException();
            string reason = "BLE bridge handshake failed: " + (error?.Message ?? "cancelled");
            lock (gate)
            {
                if (disposed || generation != linkGeneration || !linkOpen)
                {
                    return;
                }

                failure = reason;
            }

            Report(reason);
            SetState(BridgeClientState.Failed);
        }

        private void HandleClosed(string reason)
        {
            List<Pending> failed;
            List<BridgeGattClient> dropped;
            lock (gate)
            {
                if (disposed || !linkOpen)
                {
                    return;
                }

                linkOpen = false;
                linkGeneration++;
                info = null;
                failed = pending.Values.ToList();
                pending.Clear();
                abandoned.Clear();
                dropped = connections.Values.ToList();
                connections.Clear();
                scanSentKey = null;
                scanActive = false;
                scanRetryAt = null;
            }

            SetState(BridgeClientState.Stopped);
            Report("The BLE bridge stopped (" + reason + ").");
            foreach (Pending request in failed)
            {
                request.Registration.Dispose();
                request.Completion.TrySetException(new BridgeException(
                    BridgeProtocol.Errors.BridgeExited,
                    "The BLE bridge stopped (" + reason + ") before answering " + request.Op + "."));
            }

            foreach (BridgeGattClient connection in dropped)
            {
                connection.OnLinkDown(BleDisconnectReason.Error);
            }
        }

        private void HandleMessage(JObject message)
        {
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }
            }

            string? name = BridgeJson.GetString(message, "event");
            if (name != null)
            {
                HandleEvent(name, message);
                return;
            }

            if (BridgeJson.TryGetLong(message, "id", out long id))
            {
                HandleResponse(id, message);
                return;
            }

            Report("Line from the BLE bridge with neither event nor id ignored: " + BridgeProtocol.Shorten(message.ToString(Formatting.None)));
        }

        private void HandleResponse(long id, JObject message)
        {
            Pending? request;
            bool known;
            bool undoConnect = false;
            lock (gate)
            {
                known = pending.TryGetValue(id, out request);
                if (known)
                {
                    pending.Remove(id);
                }
                else if (abandoned.TryGetValue(id, out undoConnect))
                {
                    abandoned.Remove(id);
                    known = true;
                }
            }

            bool ok = BridgeJson.GetBool(message, "ok") == true;
            if (request == null)
            {
                if (!known)
                {
                    Report("Answer to unknown request " + id + " ignored.");
                }
                else if (undoConnect && ok && BridgeJson.TryGetInt(message, "conn", out int handle))
                {
                    SendUnanswered(BridgeProtocol.Ops.Disconnect, handle);
                }

                return;
            }

            request.Registration.Dispose();
            if (!ok)
            {
                request.Completion.TrySetException(ErrorOf(message, request.Op));
                return;
            }

            try
            {
                request.OnSuccess?.Invoke(message);
            }
            catch (Exception exception)
            {
                request.Completion.TrySetException(exception);
                return;
            }

            request.Completion.TrySetResult(message);
        }

        private void HandleEvent(string name, JObject message)
        {
            switch (name)
            {
                case BridgeProtocol.Events.Advertisement:
                    OnAdvertisementEvent(message);
                    break;
                case BridgeProtocol.Events.Connected:
                    // The connect answer carries the same fields and comes first.
                    break;
                case BridgeProtocol.Events.Disconnected:
                    OnDisconnectedEvent(message);
                    break;
                case BridgeProtocol.Events.Notification:
                    OnNotificationEvent(message);
                    break;
                case BridgeProtocol.Events.Log:
                    OnLogEvent(message);
                    break;
                case BridgeProtocol.Events.ScanStopped:
                    OnScanStoppedEvent(message);
                    break;
                default:
                    Report("Unknown BLE bridge event '" + name + "' ignored.");
                    break;
            }
        }

        private void OnAdvertisementEvent(JObject message)
        {
            BridgeAdvertisement? advertisement = BridgeAdvertisement.FromEvent(message, out string? error);
            if (advertisement == null)
            {
                Report("Malformed advertisement from the BLE bridge ignored: " + error + ".");
                return;
            }

            AdvertisementReceived?.Invoke(advertisement);
            ScanSubscription[] subscribers;
            lock (gate)
            {
                if (scans.Count == 0)
                {
                    return;
                }

                subscribers = scans.ToArray();
            }

            BleAdvertisement converted = advertisement.ToBleAdvertisement();
            for (int i = 0; i < subscribers.Length; i++)
            {
                if (subscribers[i].IsActive && subscribers[i].Filter.Matches(converted))
                {
                    subscribers[i].Callback(converted);
                }
            }
        }

        private void OnDisconnectedEvent(JObject message)
        {
            if (!BridgeJson.TryGetInt(message, "conn", out int handle))
            {
                Report("disconnected event without conn ignored.");
                return;
            }

            BridgeGattClient? connection;
            List<Pending> failing = new List<Pending>();
            lock (gate)
            {
                connections.TryGetValue(handle, out connection);
                connections.Remove(handle);
                foreach (Pending request in pending.Values)
                {
                    if (request.Connection == handle && request.Op != BridgeProtocol.Ops.Disconnect)
                    {
                        failing.Add(request);
                    }
                }

                foreach (Pending request in failing)
                {
                    pending.Remove(request.Id);
                    abandoned[request.Id] = false;
                }
            }

            foreach (Pending request in failing)
            {
                request.Registration.Dispose();
                request.Completion.TrySetException(new BridgeException(BridgeProtocol.Errors.NotConnected, "The link closed before " + request.Op + " completed."));
            }

            connection?.OnLinkDown(BridgeProtocol.ParseReason(BridgeJson.GetString(message, "reason")));
        }

        private void OnNotificationEvent(JObject message)
        {
            if (!BridgeJson.TryGetInt(message, "conn", out int handle)
                || !BridgeJson.TryGetUuid(message, "service", out BleUuid service)
                || !BridgeJson.TryGetUuid(message, "characteristic", out BleUuid characteristic)
                || !BridgeJson.TryGetHex(message, "hex", out byte[] value))
            {
                Report("Malformed notification from the BLE bridge ignored: " + BridgeProtocol.Shorten(message.ToString(Formatting.None)));
                return;
            }

            BridgeGattClient? connection;
            lock (gate)
            {
                connections.TryGetValue(handle, out connection);
            }

            // A notification of a connection this client does not hold (closed, or abandoned while connecting) is dropped.
            connection?.OnNotification(service, characteristic, value);
        }

        private void OnLogEvent(JObject message)
        {
            string level = BridgeJson.GetString(message, "level") ?? BridgeProtocol.Levels.Info;
            string text = BridgeJson.GetString(message, "message") ?? string.Empty;
            BridgeJson.TryGetInt(message, "conn", out int connection);
            BridgeJson.TryGetLong(message, "ts", out long timestamp);
            LogReceived?.Invoke(new BridgeLogMessage(level, text, connection, timestamp));
            Report("BLE bridge " + level + ": " + text);
        }

        private void OnScanStoppedEvent(JObject message)
        {
            string reason = BridgeJson.GetString(message, "reason") ?? "unknown";
            bool retry;
            lock (gate)
            {
                scanActive = false;
                scanSentKey = null;
                retry = scans.Count > 0;
                scanRetryAt = retry ? clock.Now + Options.ScanRetryDelay : (TimeSpan?)null;
            }

            Report("The BLE bridge's scan stopped (" + reason + ")" + (retry ? "; retrying in " + Options.ScanRetryDelay.TotalSeconds + " s." : "."));
        }

        private void OnRequestCancelled(long id)
        {
            Pending? request;
            lock (gate)
            {
                if (!pending.TryGetValue(id, out request))
                {
                    return;
                }

                pending.Remove(id);
                abandoned[id] = request.UndoLateConnect;
            }

            SendCancel(id);
            Pending cancelled = request;
            dispatcher.Post(() => cancelled.Completion.TrySetCanceled());
        }

        private void SendCancel(long target)
        {
            SendUnanswered(BridgeProtocol.Ops.Cancel, 0, line => line.Number("request", target));
        }

        // A request whose answer is not awaited (its answer is dropped silently when it arrives).
        private void SendUnanswered(string op, int connection, Action<BridgeLineWriter>? arguments = null)
        {
            string line;
            lock (gate)
            {
                if (disposed || !linkOpen)
                {
                    return;
                }

                long id = Interlocked.Increment(ref nextId);
                BridgeLineWriter writer = BridgeLineWriter.Request(id, op);
                if (connection > 0)
                {
                    writer.Number("conn", connection);
                }

                arguments?.Invoke(writer);
                line = writer.Finish();
                abandoned[id] = false;
            }

            link.Send(line);
        }

        private void UpdateScan()
        {
            BridgeScanFilter? filter = null;
            string? key = null;
            bool stop = false;
            int generation;
            lock (gate)
            {
                if (disposed || !linkOpen || state != BridgeClientState.Ready)
                {
                    return;
                }

                generation = linkGeneration;
                if (scans.Count == 0)
                {
                    scanRetryAt = null;
                    if (scanSentKey != null || scanActive)
                    {
                        stop = true;
                        scanSentKey = null;
                        scanActive = false;
                    }
                }
                else
                {
                    filter = MergedFilter();
                    key = filter.Key;
                    if (key == scanSentKey)
                    {
                        return;
                    }

                    scanSentKey = key;
                    scanRetryAt = null;
                }
            }

            if (stop)
            {
                SendUnanswered(BridgeProtocol.Ops.ScanStop, 0);
                return;
            }

            if (filter == null || key == null)
            {
                return;
            }

            BridgeScanFilter requested = filter;
            Task<JObject> started = SendRequestAsync(
                BridgeProtocol.Ops.ScanStart,
                0,
                Options.RequestTimeout,
                CancellationToken.None,
                line => line.UuidArray("services", requested.ServiceUuids).StringArray("namePrefixes", requested.NamePrefixes));
            started.ContinueWith(
                answered => OnScanStartAnswered(answered, key, generation),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private void OnScanStartAnswered(Task<JObject> answered, string key, int generation)
        {
            if (answered.Status == TaskStatus.RanToCompletion)
            {
                lock (gate)
                {
                    if (scanSentKey == key && generation == linkGeneration)
                    {
                        scanActive = true;
                    }
                }

                return;
            }

            Exception? error = answered.Exception?.GetBaseException();
            bool retry;
            lock (gate)
            {
                if (disposed || generation != linkGeneration || scanSentKey != key)
                {
                    return;
                }

                scanSentKey = null;
                scanActive = false;
                retry = scans.Count > 0;
                scanRetryAt = retry ? clock.Now + Options.ScanRetryDelay : (TimeSpan?)null;
            }

            Report("The BLE bridge refused the scan (" + (error?.Message ?? "cancelled") + ")" + (retry ? "; retrying in " + Options.ScanRetryDelay.TotalSeconds + " s." : "."));
        }

        // Union of the subscribers' filters; one without criteria means everything. Names travel as prefixes: the
        // bridge filters loosely and each subscriber's own filter is applied on delivery.
        private BridgeScanFilter MergedFilter()
        {
            var services = new List<BleUuid>();
            var names = new List<string>();
            foreach (ScanSubscription subscription in scans)
            {
                BleScanFilter filter = subscription.Filter;
                if (filter.ServiceUuids.Count == 0 && filter.Names.Count == 0)
                {
                    return BridgeScanFilter.All;
                }

                services.AddRange(filter.ServiceUuids);
                names.AddRange(filter.Names);
            }

            return new BridgeScanFilter(services, names);
        }

        private void SetState(BridgeClientState next)
        {
            lock (gate)
            {
                if (state == next || disposed)
                {
                    return;
                }

                state = next;
            }

            StateChanged?.Invoke(next);
        }

        private void Report(string message)
        {
            Diagnostic?.Invoke(message);
        }

        internal sealed class ScanSubscription : IDisposable
        {
            private BridgeClient? owner;

            public ScanSubscription(BridgeClient owner, BleScanFilter filter, Action<BleAdvertisement> callback)
            {
                this.owner = owner;
                Filter = filter;
                Callback = callback;
            }

            public BleScanFilter Filter { get; }

            public Action<BleAdvertisement> Callback { get; }

            public bool IsActive
            {
                get { return Volatile.Read(ref owner) != null; }
            }

            public void Dispose()
            {
                BridgeClient? current = Interlocked.Exchange(ref owner, null);
                current?.StopScan(this);
            }
        }

        private sealed class Pending
        {
            public Pending(long id, string op, int connection, TimeSpan deadline, TimeSpan timeout, Action<JObject>? onSuccess, bool undoLateConnect)
            {
                Id = id;
                Op = op;
                Connection = connection;
                Deadline = deadline;
                Timeout = timeout;
                OnSuccess = onSuccess;
                UndoLateConnect = undoLateConnect;
            }

            public long Id { get; }

            public string Op { get; }

            public int Connection { get; }

            public TimeSpan Deadline { get; }

            public TimeSpan Timeout { get; }

            /// <summary>Runs inside the dispatcher, before the task completes (registers a new connection before any later event).</summary>
            public Action<JObject>? OnSuccess { get; }

            public bool UndoLateConnect { get; }

            public TaskCompletionSource<JObject> Completion { get; } = new TaskCompletionSource<JObject>();

            public CancellationTokenRegistration Registration { get; set; }
        }
    }
}
