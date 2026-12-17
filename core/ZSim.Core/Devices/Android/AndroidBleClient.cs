#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Diagnostics;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// The core side of the Android Bluetooth LE plugin (eu.zycle.zsim.ble.ZsimBle, through <see cref="IAndroidBlePlugin"/>):
    /// correlation of connections and operations by number, C#-side timeouts, error mapping, the routing of
    /// notifications, the runtime permission flow, and one OS scan shared by every <see cref="Scanner"/> subscription
    /// (union of their filters, restarts coalesced and kept under Android's five starts per 30 s). <see cref="Scanner"/>
    /// and <see cref="Connector"/> are the platform interfaces the device controllers take, as with the Windows bridge.
    /// </summary>
    /// <remarks>
    /// Dispatcher rule: the plugin's event lines arrive on its thread through <see cref="OnPluginEvent"/>, which only posts
    /// them; parsing, every callback (advertisements, notifications, <see cref="IGattClient.Disconnected"/>, the events of
    /// this class) and every task completion run inside <see cref="IDispatcher.Post"/> (Unity: MainThreadQueue). Members
    /// may be called from any thread; call <see cref="Tick"/> regularly (every frame) from the thread that pumps the
    /// dispatcher, so timeouts, scan restarts and retries run.
    /// </remarks>
    public sealed class AndroidBleClient : IDisposable
    {
        private readonly object gate = new object();
        private readonly object scanLock = new object();
        private readonly IAndroidBlePlugin plugin;
        private readonly IAndroidBlePermissions permissions;
        private readonly IDispatcher dispatcher;
        private readonly IClock clock;
        private readonly AndroidScanThrottle throttle;
        private readonly Dictionary<int, PendingOperation> operations = new Dictionary<int, PendingOperation>();
        private readonly Dictionary<int, PendingConnect> connects = new Dictionary<int, PendingConnect>();
        private readonly Dictionary<int, AndroidGattClient> connections = new Dictionary<int, AndroidGattClient>();
        private readonly Dictionary<int, PendingClose> closes = new Dictionary<int, PendingClose>();

        // Connection attempts given up on (timeout, cancellation): a "connected" that still arrives is closed again.
        private readonly HashSet<int> abandoned = new HashSet<int>();
        private readonly List<ScanSubscription> scans = new List<ScanSubscription>();
        private readonly List<Action<bool>> permissionWaiters = new List<Action<bool>>();
        private int nextConnection;
        private int nextOperation;
        private bool disposed;
        private AndroidAdapterState adapterState;
        private string? scanKey;
        private TimeSpan scanStartedAt;
        private TimeSpan? scanDueAt;
        private bool scanBlocked;
        private bool scanWaitReported;
        private string? scanFailure;
        private TimeSpan? scanDeferredUntil;
        private bool permissionRequestPending;
        private TimeSpan permissionRequestedAt;

        public AndroidBleClient(
            IAndroidBlePlugin plugin,
            IAndroidBlePermissions permissions,
            IDispatcher dispatcher,
            IClock clock,
            AndroidBleOptions? options = null,
            AndroidBleLog? log = null)
        {
            this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
            this.permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
            this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Options = options ?? new AndroidBleOptions();
            Log = log ?? new AndroidBleLog();
            throttle = new AndroidScanThrottle(Options.ScanStartsPerWindow, Options.ScanThrottleWindow);
            Scanner = new AndroidBleScanner(this);
            Connector = new AndroidBleConnector(this);

            string? failure;
            try
            {
                failure = plugin.Initialize(
                    OnPluginEvent,
                    Milliseconds(Options.OperationTimeout),
                    Milliseconds(Options.DiscoveryTimeout),
                    Milliseconds(Options.DisconnectTimeout));
            }
            catch (Exception exception)
            {
                failure = "the Bluetooth plugin did not start (" + exception.GetType().Name + ": " + exception.Message + ")";
            }

            InitializationError = string.IsNullOrEmpty(failure) ? null : failure;
            adapterState = InitializationError == null ? ReadAdapterState() : AndroidAdapterState.Unsupported;
            if (InitializationError == null)
            {
                Write(LogLevel.Info, "plugin ready, Bluetooth " + adapterState);
            }
            else
            {
                Write(LogLevel.Error, "plugin unavailable: " + InitializationError);
            }
        }

        /// <summary>Raised (through the dispatcher) when the adapter is switched on or off.</summary>
        public event Action<AndroidAdapterState>? AdapterStateChanged;

        /// <summary>Raised (through the dispatcher) when the rider refused a permission; the list holds the permissions still missing.</summary>
        public event Action<IReadOnlyList<string>>? PermissionsDenied;

        /// <summary>Every advertisement the plugin reports, before the subscriptions' filters.</summary>
        public event Action<BleAdvertisement>? AdvertisementReceived;

        /// <summary>Notes for the BLE trace and the log: everything written to <see cref="Log"/> by the transport.</summary>
        public event Action<string>? Diagnostic;

        public IBleScanner Scanner { get; }

        public IBleConnector Connector { get; }

        public AndroidBleOptions Options { get; }

        /// <summary>The last 200 plugin and transport events, for the Devices screen.</summary>
        public AndroidBleLog Log { get; }

        /// <summary>Why the plugin cannot be used (no Bluetooth LE, no adapter, failed to load); null when it runs.</summary>
        public string? InitializationError { get; }

        public AndroidAdapterState AdapterState
        {
            get
            {
                lock (gate)
                {
                    return adapterState;
                }
            }
        }

        /// <summary>An OS scan is running (some subscriptions may still wait for it: permissions, Bluetooth off, throttling).</summary>
        public bool IsScanning
        {
            get
            {
                lock (gate)
                {
                    return scanKey != null;
                }
            }
        }

        public int ScanSubscriptionCount
        {
            get
            {
                lock (gate)
                {
                    return scans.Count;
                }
            }
        }

        /// <summary>The rider refused the permissions; scanning waits for the next scan request to ask again.</summary>
        public bool IsBlockedByPermissions
        {
            get
            {
                lock (gate)
                {
                    return scanBlocked;
                }
            }
        }

        /// <summary>
        /// What the shared scan is waiting for or why it failed, at this moment, for the Devices screen's chip and status line:
        /// the permission prompt, a refusal, the last scan failure until a start succeeds, the throttle's wait.
        /// </summary>
        public AndroidScanActivity ScanActivity
        {
            get
            {
                lock (gate)
                {
                    TimeSpan now = clock.Now;
                    TimeSpan wait = scanDeferredUntil.HasValue && scanDeferredUntil.Value > now ? scanDeferredUntil.Value - now : TimeSpan.Zero;
                    return new AndroidScanActivity(scans.Count, scanKey != null, permissionRequestPending, scanBlocked, scanFailure, wait);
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

        public int PendingOperationCount
        {
            get
            {
                lock (gate)
                {
                    return operations.Count;
                }
            }
        }

        internal IAndroidBlePlugin Plugin
        {
            get { return plugin; }
        }

        /// <summary>The plugin's event sink: any thread; the line is handled inside the dispatcher.</summary>
        public void OnPluginEvent(string line)
        {
            if (line == null)
            {
                return;
            }

            dispatcher.Post(() => HandleLine(line));
        }

        /// <summary>Fails answers that are overdue, starts a due scan (debounce, throttle, retry, refresh), ends a stuck permission prompt.</summary>
        public void Tick()
        {
            List<PendingOperation>? expiredOperations = null;
            List<PendingConnect>? expiredConnects = null;
            List<PendingClose>? expiredCloses = null;
            bool scanDue;
            bool permissionTimedOut;
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                TimeSpan now = clock.Now;
                foreach (PendingOperation operation in operations.Values)
                {
                    if (now >= operation.Deadline)
                    {
                        (expiredOperations ??= new List<PendingOperation>()).Add(operation);
                    }
                }

                foreach (PendingConnect attempt in connects.Values)
                {
                    if (now >= attempt.Deadline)
                    {
                        (expiredConnects ??= new List<PendingConnect>()).Add(attempt);
                    }
                }

                foreach (PendingClose close in closes.Values)
                {
                    if (now >= close.Deadline)
                    {
                        (expiredCloses ??= new List<PendingClose>()).Add(close);
                    }
                }

                expiredOperations?.ForEach(operation => operations.Remove(operation.Id));
                expiredConnects?.ForEach(attempt =>
                {
                    connects.Remove(attempt.Connection);
                    abandoned.Add(attempt.Connection);
                });
                expiredCloses?.ForEach(close => closes.Remove(close.Connection));
                scanDue = (scanDueAt.HasValue && now >= scanDueAt.Value)
                    || (scanKey != null && now - scanStartedAt >= Options.ScanRefreshInterval);
                permissionTimedOut = permissionRequestPending && now - permissionRequestedAt >= Options.PermissionRequestTimeout;
            }

            if (expiredOperations != null)
            {
                foreach (PendingOperation operation in expiredOperations)
                {
                    PendingOperation timedOut = operation;
                    timedOut.Registration.Dispose();
                    Write(LogLevel.Warning, timedOut.What + ": no answer from the plugin within " + Seconds(timedOut.Timeout + Options.ResponseMargin) + " s");
                    dispatcher.Post(() => timedOut.Completion.TrySetException(new TimeoutException(
                        timedOut.What + ": no answer from the Bluetooth plugin within " + Seconds(timedOut.Timeout + Options.ResponseMargin) + " s.")));
                }
            }

            if (expiredConnects != null)
            {
                foreach (PendingConnect attempt in expiredConnects)
                {
                    PendingConnect timedOut = attempt;
                    timedOut.Registration.Dispose();
                    SafeDisconnect(timedOut.Connection);
                    Write(LogLevel.Warning, "connect to " + timedOut.Address + ": no answer from the plugin; attempt abandoned");
                    dispatcher.Post(() => timedOut.Completion.TrySetException(new TimeoutException(
                        "Connect to " + timedOut.Address + ": no answer from the Bluetooth plugin within "
                        + Seconds(Options.ConnectTimeout + Options.ResponseMargin) + " s.")));
                }
            }

            if (expiredCloses != null)
            {
                foreach (PendingClose close in expiredCloses)
                {
                    PendingClose late = close;
                    dispatcher.Post(() => late.Completion.TrySetResult(false));
                }
            }

            if (permissionTimedOut)
            {
                Write(LogLevel.Warning, "the permission prompt got no answer within " + Seconds(Options.PermissionRequestTimeout) + " s");
                IReadOnlyList<string> missing = MissingPermissions();
                dispatcher.Post(() => OnPermissionResult(missing, timedOut: true));
            }

            if (scanDue)
            {
                UpdateScan();
            }
        }

        /// <summary>
        /// Stops the scan, closes every connection (Disconnected raised with LocalRequest before this returns), fails what
        /// is pending with <see cref="ObjectDisposedException"/> and shuts the plugin down; nothing is delivered afterwards.
        /// </summary>
        public void Dispose()
        {
            List<PendingOperation> failedOperations;
            List<PendingConnect> failedConnects;
            List<AndroidGattClient> open;
            List<PendingClose> pendingCloses;
            List<Action<bool>> waiters;
            bool stopScan;
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                failedOperations = operations.Values.ToList();
                operations.Clear();
                failedConnects = connects.Values.ToList();
                connects.Clear();
                open = connections.Values.ToList();
                connections.Clear();
                pendingCloses = closes.Values.ToList();
                closes.Clear();
                abandoned.Clear();
                waiters = permissionWaiters.ToList();
                permissionWaiters.Clear();
                scans.Clear();
                stopScan = scanKey != null;
                scanKey = null;
                scanDueAt = null;
            }

            if (stopScan)
            {
                SafePluginCall(() => plugin.StopScan());
            }

            foreach (AndroidGattClient connection in open)
            {
                SafeDisconnect(connection.Connection);
                connection.OnLinkDown(BleDisconnectReason.LocalRequest);
            }

            foreach (PendingConnect attempt in failedConnects)
            {
                SafeDisconnect(attempt.Connection);
                attempt.Registration.Dispose();
                attempt.Completion.TrySetException(new ObjectDisposedException(nameof(AndroidBleClient)));
            }

            foreach (PendingOperation operation in failedOperations)
            {
                operation.Registration.Dispose();
                operation.Completion.TrySetException(new ObjectDisposedException(nameof(AndroidBleClient)));
            }

            foreach (PendingClose close in pendingCloses)
            {
                close.Completion.TrySetResult(true);
            }

            foreach (Action<bool> waiter in waiters)
            {
                waiter(false);
            }

            SafePluginCall(() => plugin.Shutdown());
            Log.Add(LogLevel.Info, AndroidBleLogSource.Transport, "closed");
        }

        /// <summary>
        /// The rider's RESCAN: stops the OS scan and starts it again for the current subscriptions (through the restart delay
        /// and the five-starts-per-30-s throttle), forgets a permission refusal and the last scan failure. Missing permissions
        /// are asked for again before the start. A scan that is not running is started.
        /// </summary>
        public void RestartScan()
        {
            bool stop;
            lock (scanLock)
            {
                lock (gate)
                {
                    if (disposed || InitializationError != null)
                    {
                        return;
                    }

                    stop = scanKey != null;
                    scanKey = null;
                    scanBlocked = false;
                    scanFailure = null;
                    scanDueAt = null;
                    scanWaitReported = false;
                }

                if (stop)
                {
                    SafePluginCall(() => plugin.StopScan());
                }
            }

            Write(LogLevel.Info, stop ? "scan restarted by the rider" : "scan requested again by the rider");
            UpdateScan();
        }

        /// <summary>What a scan needs right now: adapter, permissions, location services (one line for the Devices screen).</summary>
        public AndroidBluetoothState QueryState()
        {
            int api = 0;
            bool location = false;
            AndroidAdapterState adapter = AndroidAdapterState.Unsupported;
            if (InitializationError == null)
            {
                SafePluginCall(() => api = plugin.GetSdkInt());
                SafePluginCall(() => location = plugin.IsLocationEnabled());
                adapter = ReadAdapterState();
            }

            return new AndroidBluetoothState(adapter, api, MissingPermissions(), location, InitializationError);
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
                    throw new ObjectDisposedException(nameof(AndroidBleClient));
                }

                scans.Add(subscription);

                // A new scan request is a new chance to ask for the permissions the rider refused.
                scanBlocked = false;
            }

            if (InitializationError != null)
            {
                Write(LogLevel.Warning, "scan requested but the plugin is unavailable: " + InitializationError);
            }

            UpdateScan();
            return subscription;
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

        internal async Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken)
        {
            if (!AndroidBleProtocol.TryNormalizeAddress(platformId, out string address))
            {
                throw new ArgumentException("'" + platformId + "' is not a Bluetooth address (C8:10:2E:00:00:01).", nameof(platformId));
            }

            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfUnusable(address);
            if (AdapterState != AndroidAdapterState.On)
            {
                throw new AndroidBleException(AndroidBleError.AdapterOff, "Bluetooth is off: cannot connect to " + address + ".", AndroidBlePluginCodes.AdapterOff);
            }

            if (MissingPermissions().Count > 0)
            {
                var answer = new TaskCompletionSource<bool>();
                RequestPermissions(granted => answer.TrySetResult(granted));
                if (!await answer.Task.ConfigureAwait(false))
                {
                    throw new AndroidBleException(AndroidBleError.PermissionDenied, "Bluetooth permission denied: cannot connect to " + address + ".", AndroidBlePluginCodes.Permission);
                }

                cancellationToken.ThrowIfCancellationRequested();
                ThrowIfUnusable(address);
            }

            PendingConnect attempt;
            lock (gate)
            {
                if (disposed)
                {
                    throw new ObjectDisposedException(nameof(AndroidBleClient));
                }

                int connection = ++nextConnection;
                attempt = new PendingConnect(connection, address, clock.Now + Options.ConnectTimeout + Options.ResponseMargin);
                connects[connection] = attempt;
            }

            int result = AndroidBlePluginCodes.Internal;
            try
            {
                result = plugin.Connect(attempt.Connection, address, Milliseconds(Options.ConnectTimeout), Math.Max(0, Options.Connect133Retries), Milliseconds(Options.Connect133RetryDelay));
            }
            catch (Exception exception)
            {
                Write(LogLevel.Error, "connect to " + address + ": the plugin threw " + exception.GetType().Name + ": " + exception.Message);
            }

            if (result != AndroidBlePluginCodes.Ok)
            {
                lock (gate)
                {
                    connects.Remove(attempt.Connection);
                }

                AndroidBleException refused = AndroidBleException.ForConnect(result, address);
                Write(LogLevel.Warning, refused.Message);
                throw refused;
            }

            Write(LogLevel.Info, "connecting to " + address + " (connection " + attempt.Connection + ")");
            if (cancellationToken.CanBeCanceled)
            {
                int connection = attempt.Connection;
                CancellationTokenRegistration registration = cancellationToken.Register(() => OnConnectCancelled(connection));
                bool keep;
                lock (gate)
                {
                    keep = connects.ContainsKey(connection);
                    if (keep)
                    {
                        attempt.Registration = registration;
                    }
                }

                if (!keep)
                {
                    registration.Dispose();
                }
            }

            return await attempt.Completion.Task.ConfigureAwait(false);
        }

        /// <summary>Starts one GATT operation of <paramref name="client"/>: <paramref name="start"/> receives the operation number and calls the plugin.</summary>
        internal Task<AndroidOperationResult> RunOperationAsync(AndroidGattClient client, string what, TimeSpan timeout, CancellationToken cancellationToken, Func<int, int> start)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<AndroidOperationResult>(cancellationToken);
            }

            PendingOperation pending;
            lock (gate)
            {
                if (disposed)
                {
                    return Task.FromException<AndroidOperationResult>(new ObjectDisposedException(nameof(AndroidBleClient)));
                }

                if (!connections.TryGetValue(client.Connection, out AndroidGattClient? current) || !ReferenceEquals(current, client))
                {
                    return Task.FromException<AndroidOperationResult>(new AndroidBleException(
                        AndroidBleError.NotConnected, what + ": the link to " + client.PlatformId + " is closed.", AndroidBlePluginCodes.NotConnected));
                }

                int operation = ++nextOperation;
                pending = new PendingOperation(operation, client.Connection, what, clock.Now + timeout + Options.ResponseMargin, timeout);
                operations[operation] = pending;
            }

            int result = AndroidBlePluginCodes.Internal;
            try
            {
                result = start(pending.Id);
            }
            catch (Exception exception)
            {
                Write(LogLevel.Error, what + ": the plugin threw " + exception.GetType().Name + ": " + exception.Message);
            }

            if (result != AndroidBlePluginCodes.Ok)
            {
                lock (gate)
                {
                    operations.Remove(pending.Id);
                }

                AndroidBleException refused = AndroidBleException.ForOperation(result, what);
                Write(LogLevel.Warning, refused.Message);
                return Task.FromException<AndroidOperationResult>(refused);
            }

            if (cancellationToken.CanBeCanceled)
            {
                int id = pending.Id;
                CancellationTokenRegistration registration = cancellationToken.Register(() => OnOperationCancelled(id));
                bool keep;
                lock (gate)
                {
                    keep = operations.ContainsKey(id);
                    if (keep)
                    {
                        pending.Registration = registration;
                    }
                }

                if (!keep)
                {
                    registration.Dispose();
                }
            }

            return pending.Completion.Task;
        }

        /// <summary>Asks the plugin to close <paramref name="client"/>'s link; completes on "disconnected" or after the disconnect timeout. Never throws.</summary>
        internal Task CloseAsync(AndroidGattClient client)
        {
            PendingClose? close;
            lock (gate)
            {
                if (disposed || !connections.TryGetValue(client.Connection, out AndroidGattClient? current) || !ReferenceEquals(current, client))
                {
                    return Task.CompletedTask;
                }

                if (!closes.TryGetValue(client.Connection, out close))
                {
                    close = new PendingClose(client.Connection, clock.Now + Options.DisconnectTimeout + Options.ResponseMargin);
                    closes[client.Connection] = close;
                }
            }

            Write(LogLevel.Info, "disconnecting from " + client.PlatformId);
            SafeDisconnect(client.Connection);
            return close.Completion.Task;
        }

        internal void Forget(AndroidGattClient client)
        {
            lock (gate)
            {
                if (connections.TryGetValue(client.Connection, out AndroidGattClient? current) && ReferenceEquals(current, client))
                {
                    connections.Remove(client.Connection);
                }
            }
        }

        internal void Write(LogLevel level, string message)
        {
            Log.Add(level, AndroidBleLogSource.Transport, message);
            Diagnostic?.Invoke(message);
        }

        private static int Milliseconds(TimeSpan duration)
        {
            double milliseconds = Math.Ceiling(duration.TotalMilliseconds);
            if (milliseconds < 1)
            {
                return 1;
            }

            return milliseconds > int.MaxValue ? int.MaxValue : (int)milliseconds;
        }

        private static string Seconds(TimeSpan duration)
        {
            return duration.TotalSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        private void HandleLine(string line)
        {
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }
            }

            if (!AndroidBleEvent.TryParse(line, out AndroidBleEvent? parsed, out string? error) || parsed == null)
            {
                Write(LogLevel.Warning, "malformed plugin event ignored (" + error + "): " + AndroidBleProtocol.Shorten(line.Replace(AndroidBleProtocol.FieldSeparator, '|')));
                return;
            }

            switch (parsed.Kind)
            {
                case AndroidBleEventKind.Adapter:
                    OnAdapterEvent(parsed.AdapterState);
                    break;
                case AndroidBleEventKind.Scan:
                    OnScanEvent(parsed.Advertisement!);
                    break;
                case AndroidBleEventKind.ScanFailed:
                    OnScanFailedEvent(parsed.Status);
                    break;
                case AndroidBleEventKind.Connected:
                    OnConnectedEvent(parsed);
                    break;
                case AndroidBleEventKind.Disconnected:
                    OnDisconnectedEvent(parsed);
                    break;
                case AndroidBleEventKind.Done:
                    OnDoneEvent(parsed);
                    break;
                case AndroidBleEventKind.Notify:
                    OnNotifyEvent(parsed);
                    break;
                case AndroidBleEventKind.Mtu:
                    Find(parsed.Connection)?.OnMtuChanged(parsed.Value);
                    break;
                case AndroidBleEventKind.Bond:
                    OnBondEvent(parsed);
                    break;
                case AndroidBleEventKind.Log:
                    OnLogEvent(parsed.LogLevel, parsed.Text);
                    break;
            }
        }

        private void OnAdapterEvent(AndroidAdapterState state)
        {
            bool changed;
            bool restart;
            lock (gate)
            {
                changed = adapterState != state;
                adapterState = state;
                if (state != AndroidAdapterState.On)
                {
                    // The stack ends the OS scan with the radio; the subscriptions stay and resume when it comes back.
                    scanKey = null;
                }

                restart = state == AndroidAdapterState.On && scans.Count > 0;
                scanWaitReported = false;
            }

            if (changed)
            {
                Write(LogLevel.Info, "Bluetooth " + state);
                AdapterStateChanged?.Invoke(state);
            }

            if (restart)
            {
                UpdateScan();
            }
        }

        private void OnScanEvent(BleAdvertisement advertisement)
        {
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

            for (int i = 0; i < subscribers.Length; i++)
            {
                if (subscribers[i].IsActive && subscribers[i].Filter.Matches(advertisement))
                {
                    subscribers[i].Callback(advertisement);
                }
            }
        }

        private void OnScanFailedEvent(int code)
        {
            bool retry;
            lock (gate)
            {
                scanKey = null;
                retry = scans.Count > 0;
                scanDueAt = retry ? clock.Now + Options.ScanRetryDelay : (TimeSpan?)null;
                scanFailure = retry ? AndroidBleProtocol.DescribeScanError(code) : null;
            }

            Write(LogLevel.Warning, "scan failed: " + AndroidBleProtocol.DescribeScanError(code) + (retry ? "; retrying in " + Seconds(Options.ScanRetryDelay) + " s" : string.Empty));
        }

        private void OnConnectedEvent(AndroidBleEvent parsed)
        {
            PendingConnect? attempt;
            AndroidGattClient? client = null;
            lock (gate)
            {
                if (connects.TryGetValue(parsed.Connection, out attempt))
                {
                    connects.Remove(parsed.Connection);
                    client = new AndroidGattClient(this, parsed.Connection, attempt.Address, parsed.BondState, parsed.Attempts);
                    connections[parsed.Connection] = client;
                }
                else
                {
                    abandoned.Remove(parsed.Connection);
                }
            }

            if (attempt == null || client == null)
            {
                Write(LogLevel.Info, "connection " + parsed.Connection + " came up after it was abandoned; closing it");
                SafeDisconnect(parsed.Connection);
                return;
            }

            attempt.Registration.Dispose();
            Write(
                parsed.BondState == AndroidBleProtocol.BondBonded ? LogLevel.Warning : LogLevel.Info,
                "connected to " + attempt.Address + (parsed.Attempts > 1 ? " at attempt " + parsed.Attempts : string.Empty)
                    + (parsed.BondState == AndroidBleProtocol.BondBonded ? "; bonded in Android settings (ZSim never bonds; remove the pairing if the link misbehaves)" : string.Empty));
            attempt.Completion.TrySetResult(client);
        }

        private void OnDisconnectedEvent(AndroidBleEvent parsed)
        {
            int connection = parsed.Connection;
            PendingConnect? attempt;
            AndroidGattClient? client;
            PendingClose? close;
            List<PendingOperation> failing = new List<PendingOperation>();
            lock (gate)
            {
                if (connects.TryGetValue(connection, out attempt))
                {
                    connects.Remove(connection);
                }

                if (connections.TryGetValue(connection, out client))
                {
                    connections.Remove(connection);
                }

                if (closes.TryGetValue(connection, out close))
                {
                    closes.Remove(connection);
                }

                abandoned.Remove(connection);
                foreach (PendingOperation operation in operations.Values)
                {
                    if (operation.Connection == connection)
                    {
                        failing.Add(operation);
                    }
                }

                foreach (PendingOperation operation in failing)
                {
                    operations.Remove(operation.Id);
                }
            }

            foreach (PendingOperation operation in failing)
            {
                operation.Registration.Dispose();
                operation.Completion.TrySetException(new AndroidBleException(
                    AndroidBleError.Disconnected, operation.What + " failed: the link closed (" + AndroidBleProtocol.DescribeStatus(parsed.Status) + ").", parsed.Status));
            }

            if (attempt != null)
            {
                attempt.Registration.Dispose();
                if (parsed.Requested)
                {
                    attempt.Completion.TrySetCanceled();
                }
                else
                {
                    AndroidBleException failure = AndroidBleException.ForConnect(parsed.Status, attempt.Address);
                    Write(LogLevel.Warning, failure.Message);
                    attempt.Completion.TrySetException(failure);
                }
            }

            if (client != null)
            {
                BleDisconnectReason reason = AndroidBleProtocol.ToDisconnectReason(parsed.Status, parsed.Requested || client.IsClosing);
                Write(
                    reason == BleDisconnectReason.LocalRequest ? LogLevel.Info : LogLevel.Warning,
                    "link to " + client.PlatformId + " down: " + reason + ", " + AndroidBleProtocol.DescribeStatus(parsed.Status));
                client.OnLinkDown(reason);
            }

            close?.Completion.TrySetResult(true);
        }

        private void OnDoneEvent(AndroidBleEvent parsed)
        {
            PendingOperation? operation;
            lock (gate)
            {
                if (operations.TryGetValue(parsed.Operation, out operation))
                {
                    operations.Remove(parsed.Operation);
                }
            }

            if (operation == null)
            {
                Log.Add(LogLevel.Debug, AndroidBleLogSource.Transport, "late answer to operation " + parsed.Operation + " ignored (" + AndroidBleProtocol.DescribeStatus(parsed.Status) + ")");
                return;
            }

            operation.Registration.Dispose();
            if (parsed.Status == AndroidBlePluginCodes.Ok)
            {
                operation.Completion.TrySetResult(new AndroidOperationResult(parsed.Value, parsed.Text));
                return;
            }

            AndroidBleException failure = AndroidBleException.ForOperation(parsed.Status, operation.What);
            Write(LogLevel.Warning, failure.Message);
            operation.Completion.TrySetException(failure);
        }

        private void OnNotifyEvent(AndroidBleEvent parsed)
        {
            // A notification of a connection this client does not hold (closed, abandoned) is dropped.
            Find(parsed.Connection)?.OnNotification(parsed.Service, parsed.Characteristic, parsed.Payload);
        }

        private void OnBondEvent(AndroidBleEvent parsed)
        {
            List<AndroidGattClient> affected;
            lock (gate)
            {
                affected = connections.Values.Where(client => string.Equals(client.PlatformId, parsed.Address, StringComparison.Ordinal)).ToList();
            }

            foreach (AndroidGattClient client in affected)
            {
                client.BondState = parsed.BondState;
            }

            if (affected.Count > 0)
            {
                Write(LogLevel.Warning, parsed.Address + ": " + AndroidBleProtocol.DescribeBondState(parsed.PreviousBondState) + " -> "
                    + AndroidBleProtocol.DescribeBondState(parsed.BondState) + " (ZSim never bonds; the stack or another app started it)");
            }
        }

        private void OnLogEvent(int level, string message)
        {
            LogLevel mapped = level >= 3 ? LogLevel.Error : level == 2 ? LogLevel.Warning : level == 1 ? LogLevel.Info : LogLevel.Debug;
            Log.Add(mapped, AndroidBleLogSource.Plugin, message);
            if (mapped >= LogLevel.Info)
            {
                Diagnostic?.Invoke("plugin: " + message);
            }
        }

        private void OnConnectCancelled(int connection)
        {
            PendingConnect? attempt;
            lock (gate)
            {
                if (!connects.TryGetValue(connection, out attempt))
                {
                    return;
                }

                connects.Remove(connection);
                abandoned.Add(connection);
            }

            SafeDisconnect(connection);
            Write(LogLevel.Info, "connect to " + attempt.Address + " cancelled");
            PendingConnect cancelled = attempt;
            dispatcher.Post(() => cancelled.Completion.TrySetCanceled());
        }

        private void OnOperationCancelled(int id)
        {
            PendingOperation? operation;
            lock (gate)
            {
                if (!operations.TryGetValue(id, out operation))
                {
                    return;
                }

                operations.Remove(id);
            }

            PendingOperation cancelled = operation;
            dispatcher.Post(() => cancelled.Completion.TrySetCanceled());
        }

        private AndroidGattClient? Find(int connection)
        {
            lock (gate)
            {
                return connections.TryGetValue(connection, out AndroidGattClient? client) ? client : null;
            }
        }

        // Decides under the locks whether the OS scan must start, stop or wait, then talks to the plugin. scanLock keeps
        // the decision and the plugin call of one update together, so two threads cannot interleave a stop and a start.
        private void UpdateScan()
        {
            lock (scanLock)
            {
                bool stop = false;
                MergedScanFilter? start = null;
                string? waitNote = null;
                TimeSpan now = clock.Now;
                lock (gate)
                {
                    if (disposed || InitializationError != null)
                    {
                        return;
                    }

                    if (scans.Count == 0)
                    {
                        scanDueAt = null;
                        scanFailure = null;
                        scanDeferredUntil = null;
                        stop = scanKey != null;
                        scanKey = null;
                    }
                    else
                    {
                        MergedScanFilter merged = MergedScanFilter.Of(scans.Select(subscription => subscription.Filter));
                        bool refresh = scanKey != null && now - scanStartedAt >= Options.ScanRefreshInterval;
                        if (merged.Key == scanKey && !refresh)
                        {
                            scanDueAt = null;
                            return;
                        }

                        if (adapterState != AndroidAdapterState.On)
                        {
                            if (!scanWaitReported)
                            {
                                scanWaitReported = true;
                                waitNote = "scan waits for Bluetooth to be on (now " + adapterState + ")";
                            }
                        }
                        else if (scanBlocked || permissionRequestPending)
                        {
                            // Waits for the rider: the prompt is up, or the next scan request asks again.
                        }
                        else if (scanDueAt == null)
                        {
                            scanDueAt = now + Options.ScanRestartDelay;
                        }
                        else if (now >= scanDueAt.Value)
                        {
                            TimeSpan allowed = throttle.NextAllowed(now);
                            if (allowed > now)
                            {
                                scanDueAt = allowed;
                                scanDeferredUntil = allowed;
                                waitNote = "scan restart deferred " + Seconds(allowed - now) + " s: Android allows " + throttle.MaxStarts + " scan starts per 30 s";
                            }
                            else
                            {
                                start = merged;
                            }
                        }
                    }
                }

                if (waitNote != null)
                {
                    Write(LogLevel.Info, waitNote);
                }

                if (stop)
                {
                    SafePluginCall(() => plugin.StopScan());
                    Write(LogLevel.Info, "scan stopped");
                    return;
                }

                if (start == null)
                {
                    return;
                }

                IReadOnlyList<string> missing = MissingPermissions();
                if (missing.Count > 0)
                {
                    lock (gate)
                    {
                        scanDueAt = null;
                    }

                    RequestPermissions(_ => { });
                    return;
                }

                int result = AndroidBlePluginCodes.Internal;
                MergedScanFilter filter = start;
                SafePluginCall(() => result = plugin.StartScan(filter.ServiceUuids, filter.Names, Options.ScanMode));
                lock (gate)
                {
                    if (result == AndroidBlePluginCodes.Ok)
                    {
                        throttle.Record(now);
                        scanKey = filter.Key;
                        scanStartedAt = now;
                        scanDueAt = null;
                        scanFailure = null;
                        scanDeferredUntil = null;
                    }
                    else
                    {
                        scanKey = null;
                        scanDueAt = now + Options.ScanRetryDelay;
                        scanFailure = AndroidBleProtocol.DescribeStatus(result);
                    }
                }

                Write(
                    result == AndroidBlePluginCodes.Ok ? LogLevel.Info : LogLevel.Warning,
                    result == AndroidBlePluginCodes.Ok
                        ? "scan " + filter.Describe() + " (" + throttle.CountInWindow(now) + " of " + throttle.MaxStarts + " starts in the window)"
                        : "scan refused: " + AndroidBleProtocol.DescribeStatus(result) + "; retrying in " + Seconds(Options.ScanRetryDelay) + " s");
            }
        }

        private void RequestPermissions(Action<bool> onResult)
        {
            bool start;
            lock (gate)
            {
                if (disposed)
                {
                    start = false;
                }
                else
                {
                    permissionWaiters.Add(onResult);
                    start = !permissionRequestPending;
                    if (start)
                    {
                        permissionRequestPending = true;
                        permissionRequestedAt = clock.Now;
                    }
                }
            }

            if (!start)
            {
                return;
            }

            IReadOnlyList<string> missing = MissingPermissions();
            Write(LogLevel.Info, "asking for " + string.Join(", ", missing.Select(AndroidBlePermissionPlan.ShortName)));
            try
            {
                permissions.Request(stillMissing =>
                {
                    IReadOnlyList<string> copy = stillMissing?.ToArray() ?? Array.Empty<string>();
                    dispatcher.Post(() => OnPermissionResult(copy, timedOut: false));
                });
            }
            catch (Exception exception)
            {
                Write(LogLevel.Error, "permission request failed: " + exception.GetType().Name + ": " + exception.Message);
                dispatcher.Post(() => OnPermissionResult(missing, timedOut: false));
            }
        }

        private void OnPermissionResult(IReadOnlyList<string> stillMissing, bool timedOut)
        {
            List<Action<bool>> waiters;
            bool granted = stillMissing.Count == 0;
            bool late = false;
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                if (!permissionRequestPending)
                {
                    // An answer after the prompt timed out: a grant still lets the waiting scan start.
                    late = true;
                    if (granted)
                    {
                        scanBlocked = false;
                    }
                }
            }

            if (late)
            {
                if (granted)
                {
                    Write(LogLevel.Info, "Bluetooth permissions granted after the prompt timed out");
                    UpdateScan();
                }

                return;
            }

            lock (gate)
            {
                if (disposed || !permissionRequestPending)
                {
                    return;
                }

                permissionRequestPending = false;
                waiters = permissionWaiters.ToList();
                permissionWaiters.Clear();
                if (!granted)
                {
                    scanBlocked = true;
                }
            }

            if (granted)
            {
                Write(LogLevel.Info, "Bluetooth permissions granted");
            }
            else
            {
                Write(LogLevel.Warning, (timedOut ? "permission prompt abandoned; still missing: " : "permissions denied: ")
                    + string.Join(", ", stillMissing.Select(AndroidBlePermissionPlan.ShortName)));
                PermissionsDenied?.Invoke(stillMissing);
            }

            foreach (Action<bool> waiter in waiters)
            {
                waiter(granted);
            }

            if (granted)
            {
                UpdateScan();
            }
        }

        private IReadOnlyList<string> MissingPermissions()
        {
            try
            {
                return permissions.Missing ?? Array.Empty<string>();
            }
            catch (Exception exception)
            {
                // The plugin reports a missing permission itself (SecurityException): do not block on a failing check.
                Log.Add(LogLevel.Warning, AndroidBleLogSource.Transport, "permission check failed: " + exception.Message);
                return Array.Empty<string>();
            }
        }

        private AndroidAdapterState ReadAdapterState()
        {
            int state = (int)AndroidAdapterState.Unsupported;
            SafePluginCall(() => state = plugin.GetAdapterState());
            return state >= (int)AndroidAdapterState.Unsupported && state <= (int)AndroidAdapterState.TurningOff
                ? (AndroidAdapterState)state
                : AndroidAdapterState.Unsupported;
        }

        private void ThrowIfUnusable(string address)
        {
            lock (gate)
            {
                if (disposed)
                {
                    throw new ObjectDisposedException(nameof(AndroidBleClient));
                }
            }

            if (InitializationError != null)
            {
                throw new AndroidBleException(AndroidBleError.Unsupported, "Bluetooth is unavailable (" + InitializationError + "): cannot connect to " + address + ".", AndroidBlePluginCodes.Unsupported);
            }
        }

        private void SafeDisconnect(int connection)
        {
            SafePluginCall(() => plugin.Disconnect(connection));
        }

        private void SafePluginCall(Action call)
        {
            try
            {
                call();
            }
            catch (Exception exception)
            {
                Log.Add(LogLevel.Error, AndroidBleLogSource.Transport, "plugin call failed: " + exception.GetType().Name + ": " + exception.Message);
            }
        }

        internal sealed class ScanSubscription : IDisposable
        {
            private AndroidBleClient? owner;

            public ScanSubscription(AndroidBleClient owner, BleScanFilter filter, Action<BleAdvertisement> callback)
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
                AndroidBleClient? current = Interlocked.Exchange(ref owner, null);
                current?.StopScan(this);
            }
        }

        /// <summary>The union of the subscriptions' filters, as plugin arguments; a filter without criteria means everything.</summary>
        private sealed class MergedScanFilter
        {
            private MergedScanFilter(string[] serviceUuids, string[] names)
            {
                ServiceUuids = serviceUuids;
                Names = names;
                Key = string.Join(",", serviceUuids) + "|" + string.Join(",", names);
            }

            public string[] ServiceUuids { get; }

            public string[] Names { get; }

            /// <summary>Order-independent: equal filters have equal keys.</summary>
            public string Key { get; }

            public static MergedScanFilter Of(IEnumerable<BleScanFilter> filters)
            {
                var services = new SortedSet<string>(StringComparer.Ordinal);
                var names = new SortedSet<string>(StringComparer.Ordinal);
                foreach (BleScanFilter filter in filters)
                {
                    if (filter.ServiceUuids.Count == 0 && filter.Names.Count == 0)
                    {
                        return new MergedScanFilter(Array.Empty<string>(), Array.Empty<string>());
                    }

                    foreach (BleUuid uuid in filter.ServiceUuids)
                    {
                        services.Add(AndroidBleProtocol.FormatUuid(uuid));
                    }

                    foreach (string name in filter.Names)
                    {
                        if (!string.IsNullOrEmpty(name))
                        {
                            names.Add(name);
                        }
                    }
                }

                return new MergedScanFilter(services.ToArray(), names.ToArray());
            }

            public string Describe()
            {
                if (ServiceUuids.Length == 0 && Names.Length == 0)
                {
                    return "without filter";
                }

                IEnumerable<string> services = ServiceUuids.Select(text => BleUuid.TryParse(text, out BleUuid uuid) ? uuid.ToShortString() : text);
                return "for " + string.Join(", ", services.Concat(Names));
            }
        }

        private sealed class PendingOperation
        {
            public PendingOperation(int id, int connection, string what, TimeSpan deadline, TimeSpan timeout)
            {
                Id = id;
                Connection = connection;
                What = what;
                Deadline = deadline;
                Timeout = timeout;
            }

            public int Id { get; }

            public int Connection { get; }

            public string What { get; }

            public TimeSpan Deadline { get; }

            public TimeSpan Timeout { get; }

            public TaskCompletionSource<AndroidOperationResult> Completion { get; } = new TaskCompletionSource<AndroidOperationResult>();

            public CancellationTokenRegistration Registration { get; set; }
        }

        private sealed class PendingConnect
        {
            public PendingConnect(int connection, string address, TimeSpan deadline)
            {
                Connection = connection;
                Address = address;
                Deadline = deadline;
            }

            public int Connection { get; }

            public string Address { get; }

            public TimeSpan Deadline { get; }

            public TaskCompletionSource<IGattClient> Completion { get; } = new TaskCompletionSource<IGattClient>();

            public CancellationTokenRegistration Registration { get; set; }
        }

        private sealed class PendingClose
        {
            public PendingClose(int connection, TimeSpan deadline)
            {
                Connection = connection;
                Deadline = deadline;
            }

            public int Connection { get; }

            public TimeSpan Deadline { get; }

            public TaskCompletionSource<bool> Completion { get; } = new TaskCompletionSource<bool>();
        }
    }

    /// <summary>What a completed plugin operation returned: the MTU of an MTU request, the hex of a read, the service list of a discovery.</summary>
    internal readonly struct AndroidOperationResult
    {
        public AndroidOperationResult(int value, string text)
        {
            Value = value;
            Text = text ?? string.Empty;
        }

        public int Value { get; }

        public string Text { get; }
    }
}
