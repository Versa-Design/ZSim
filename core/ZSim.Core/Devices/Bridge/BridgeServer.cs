#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>Settings of a <see cref="BridgeServer"/>.</summary>
    public sealed class BridgeServerOptions
    {
        /// <summary>Reported by <c>hello</c> as <c>bridge</c>.</summary>
        public string BridgeVersion { get; set; } = "0.0.0";

        /// <summary>Reported by <c>hello</c> as <c>os</c>.</summary>
        public string? OsDescription { get; set; }

        /// <summary>The <c>ts</c> clock, microseconds; <see cref="BridgeProtocol.TimestampNow"/> unless a test injects one.</summary>
        public Func<long> Timestamp { get; set; } = BridgeProtocol.TimestampNow;

        /// <summary>Longest wait for one GATT operation, scan start or radio query before it answers <c>timeout</c>.</summary>
        public TimeSpan OperationTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Longest wait for <c>discover</c> (characteristics of every service, uncached).</summary>
        public TimeSpan DiscoveryTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Connect timeout when the request has no <c>timeoutMs</c>.</summary>
        public TimeSpan DefaultConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Upper bound on a requested <c>timeoutMs</c>.</summary>
        public TimeSpan MaximumConnectTimeout { get; set; } = TimeSpan.FromSeconds(60);

        /// <summary>Longest wait for a link to close on <c>disconnect</c>, <c>quit</c> or end of input.</summary>
        public TimeSpan DisconnectTimeout { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>
        /// On shutdown, how long operations already under way may finish before they are cancelled: a brake release
        /// written just before the host quits still reaches the bike.
        /// </summary>
        public TimeSpan ShutdownDrain { get; set; } = TimeSpan.FromSeconds(1);
    }

    /// <summary>
    /// The bridge side of the protocol (tools/ble-bridge/PROTOCOL.md), independent of the platform: reads request lines,
    /// runs them against an <see cref="IBridgeBackend"/> and writes responses and events through the send delegate.
    /// ZSim.BleBridge.exe runs it over stdin/stdout with the Windows Runtime back end; the tests run it in memory with an
    /// emulated bike.
    /// </summary>
    /// <remarks>
    /// Feed lines with <see cref="HandleLineAsync"/>, in order, one call at a time; <c>hello</c> and <c>quit</c> are
    /// answered before it returns, every other request runs in the background and answers when done. GATT operations of
    /// one connection run one at a time, in arrival order; <c>disconnect</c> does not queue behind them. The send delegate
    /// is called from any thread and must be thread-safe and keep the order of its calls (one writer queue). On a
    /// connection, nothing is sent after its <c>disconnected</c> event.
    /// </remarks>
    public sealed class BridgeServer
    {
        private const int MinimumMtu = BridgeProtocol.DefaultAttMtu;
        private const int MaximumMtu = 517;

        private readonly object gate = new object();
        private readonly IBridgeBackend backend;
        private readonly Action<string> send;
        private readonly BridgeServerOptions options;
        private readonly Dictionary<int, Connection> connections = new Dictionary<int, Connection>();
        private readonly Dictionary<long, Operation> running = new Dictionary<long, Operation>();
        private IDisposable? scan;
        private int scanGeneration;
        private int lastConnection;
        private volatile bool helloDone;
        private Task? shutdown;

        public BridgeServer(IBridgeBackend backend, Action<string> sendLine, BridgeServerOptions? options = null)
        {
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            send = sendLine ?? throw new ArgumentNullException(nameof(sendLine));
            this.options = options ?? new BridgeServerOptions();
        }

        /// <summary>Every frame and link event, for <c>--trace</c>. Any thread.</summary>
        public event Action<BridgeTraceEntry>? Traced;

        /// <summary>True once <c>quit</c> has been answered: the host stops reading and exits.</summary>
        public bool IsQuitRequested { get; private set; }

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

        /// <summary>Handles one request line (see the remarks on ordering).</summary>
        public Task HandleLineAsync(string line)
        {
            JObject? request = BridgeJson.TryParseObject(line, out string? error);
            if (request == null)
            {
                Log(BridgeProtocol.Levels.Warning, "Malformed request ignored (" + error + "): " + BridgeProtocol.Shorten(line ?? string.Empty));
                return Task.CompletedTask;
            }

            if (!BridgeJson.TryGetLong(request, "id", out long id))
            {
                Log(BridgeProtocol.Levels.Warning, "Request without a numeric id ignored: " + BridgeProtocol.Shorten(line));
                return Task.CompletedTask;
            }

            string? op = BridgeJson.GetString(request, "op");
            if (op == null)
            {
                SendError(id, BridgeProtocol.Errors.BadRequest, "The request has no op.");
                return Task.CompletedTask;
            }

            if (IsShuttingDown && op != BridgeProtocol.Ops.Quit)
            {
                SendError(id, BridgeProtocol.Errors.NotReady, "The bridge is shutting down.");
                return Task.CompletedTask;
            }

            switch (op)
            {
                case BridgeProtocol.Ops.Hello:
                    return HelloAsync(id, request);
                case BridgeProtocol.Ops.Quit:
                    return QuitAsync(id);
                case BridgeProtocol.Ops.Cancel:
                    Cancel(id, request);
                    return Task.CompletedTask;
            }

            if (!helloDone)
            {
                SendError(id, BridgeProtocol.Errors.NotReady, "Send hello first.");
                return Task.CompletedTask;
            }

            switch (op)
            {
                case BridgeProtocol.Ops.ScanStart:
                    Run(id, op, options.OperationTimeout, token => ScanStartAsync(request, token));
                    break;
                case BridgeProtocol.Ops.ScanStop:
                    Run(id, op, options.OperationTimeout, token => ScanStop());
                    break;
                case BridgeProtocol.Ops.Connect:
                    Connect(id, request);
                    break;
                case BridgeProtocol.Ops.Disconnect:
                    Run(id, op, options.DisconnectTimeout + options.OperationTimeout, token => DisconnectAsync(request));
                    break;
                case BridgeProtocol.Ops.MtuRequest:
                    Run(id, op, options.OperationTimeout, token => OnConnectionAsync(request, token, connection => RequestMtuAsync(connection, request, token)));
                    break;
                case BridgeProtocol.Ops.Discover:
                    Run(id, op, options.DiscoveryTimeout, token => OnConnectionAsync(request, token, connection => DiscoverAsync(connection, token)));
                    break;
                case BridgeProtocol.Ops.Subscribe:
                    Run(id, op, options.OperationTimeout, token => OnConnectionAsync(request, token, connection => SubscribeAsync(connection, request, token)));
                    break;
                case BridgeProtocol.Ops.Unsubscribe:
                    Run(id, op, options.OperationTimeout, token => OnConnectionAsync(request, token, connection => UnsubscribeAsync(connection, request, token)));
                    break;
                case BridgeProtocol.Ops.Read:
                    Run(id, op, options.OperationTimeout, token => OnConnectionAsync(request, token, connection => ReadAsync(connection, request, token)));
                    break;
                case BridgeProtocol.Ops.Write:
                    Run(id, op, options.OperationTimeout, token => OnConnectionAsync(request, token, connection => WriteAsync(connection, request, token)));
                    break;
                default:
                    SendError(id, BridgeProtocol.Errors.UnknownOp, "Unknown op '" + op + "'.");
                    break;
            }

            return Task.CompletedTask;
        }

        /// <summary>Closes every connection and stops the scan (end of input, <c>quit</c>, host shutdown). Idempotent.</summary>
        public Task ShutdownAsync()
        {
            lock (gate)
            {
                if (shutdown == null)
                {
                    shutdown = ShutdownCoreAsync();
                }

                return shutdown;
            }
        }

        /// <summary>Sends a <c>log</c> event (back-end diagnostics); warnings and errors also go to the trace.</summary>
        public void Log(string level, string message, int connection = 0)
        {
            long timestamp = options.Timestamp();
            BridgeLineWriter line = BridgeLineWriter.Event(BridgeProtocol.Events.Log).String("level", level).String("message", message);
            if (connection > 0)
            {
                line.Number("conn", connection);
            }

            send(line.Number("ts", timestamp).Finish());
            if (level == BridgeProtocol.Levels.Warning || level == BridgeProtocol.Levels.Error)
            {
                Trace(new BridgeTraceEntry(timestamp, connection, BridgeTraceKind.Event, "log", null, level + ": " + message));
            }
        }

        private bool IsShuttingDown
        {
            get
            {
                lock (gate)
                {
                    return shutdown != null;
                }
            }
        }

        private static string ErrorLine(long id, string code, string message, int? attError = null)
        {
            BridgeLineWriter line = BridgeLineWriter.Response(id, false).String("error", code).String("message", message);
            if (attError.HasValue)
            {
                line.Number("att", attError.Value);
            }

            return line.Finish();
        }

        private static BridgeException BadRequest(string message)
        {
            return new BridgeException(BridgeProtocol.Errors.BadRequest, message);
        }

        private static Task InvokeSafely(Func<Task> call)
        {
            try
            {
                return call() ?? Task.CompletedTask;
            }
            catch (Exception exception)
            {
                return Task.FromException(exception);
            }
        }

        private static void WriteServices(BridgeLineWriter line, GattServiceCollection services)
        {
            line.Json.WritePropertyName("services");
            line.Json.WriteStartArray();
            foreach (GattService service in services)
            {
                line.Json.WriteStartObject();
                line.Json.WritePropertyName("uuid");
                line.Json.WriteValue(BridgeProtocol.FormatUuid(service.Uuid));
                line.Json.WritePropertyName("characteristics");
                line.Json.WriteStartArray();
                for (int i = 0; i < service.Characteristics.Count; i++)
                {
                    GattCharacteristic characteristic = service.Characteristics[i];
                    line.Json.WriteStartObject();
                    line.Json.WritePropertyName("uuid");
                    line.Json.WriteValue(BridgeProtocol.FormatUuid(characteristic.Uuid));
                    line.Json.WritePropertyName("properties");
                    line.Json.WriteValue((int)characteristic.Properties);
                    line.Json.WriteEndObject();
                }

                line.Json.WriteEndArray();
                line.Json.WriteEndObject();
            }

            line.Json.WriteEndArray();
        }

        private static GattCharacteristic Resolve(Connection connection, JObject request)
        {
            if (!BridgeJson.TryGetUuid(request, "service", out BleUuid serviceUuid))
            {
                throw BadRequest("service must be a UUID.");
            }

            if (!BridgeJson.TryGetUuid(request, "characteristic", out BleUuid characteristicUuid))
            {
                throw BadRequest("characteristic must be a UUID.");
            }

            GattServiceCollection services = connection.Services
                ?? throw new BridgeException(BridgeProtocol.Errors.NotFound, "No service list yet on connection " + connection.Handle + ": send discover first.");
            GattService service = services.Find(serviceUuid)
                ?? throw new BridgeException(BridgeProtocol.Errors.NotFound, "Service " + serviceUuid.ToShortString() + " was not discovered on connection " + connection.Handle + ".");
            return service.Find(characteristicUuid)
                ?? throw new BridgeException(BridgeProtocol.Errors.NotFound, "Characteristic " + characteristicUuid.ToShortString() + " was not discovered in service " + serviceUuid.ToShortString() + ".");
        }

        private void SendError(long id, string code, string message)
        {
            send(ErrorLine(id, code, message));
        }

        private void Trace(BridgeTraceEntry entry)
        {
            Traced?.Invoke(entry);
        }

        private void TraceEvent(int connection, string subject, string? text)
        {
            Trace(new BridgeTraceEntry(options.Timestamp(), connection, BridgeTraceKind.Event, subject, null, text));
        }

        private void Run(long id, string op, TimeSpan timeout, Func<CancellationToken, Task<Action<BridgeLineWriter>?>> body)
        {
            Operation? operation = Register(id, op, timeout);
            if (operation != null)
            {
                _ = ExecuteAsync(operation, body);
            }
        }

        private Operation? Register(long id, string op, TimeSpan timeout)
        {
            var operation = new Operation(id, op, timeout);
            lock (gate)
            {
                if (!running.ContainsKey(id))
                {
                    running[id] = operation;
                    return operation;
                }
            }

            operation.Dispose();
            SendError(id, BridgeProtocol.Errors.BadRequest, "Request " + id + " is already in progress.");
            return null;
        }

        private void Complete(Operation operation)
        {
            lock (gate)
            {
                if (running.TryGetValue(operation.Id, out Operation? current) && ReferenceEquals(current, operation))
                {
                    running.Remove(operation.Id);
                }
            }

            operation.Dispose();
        }

        private async Task ExecuteAsync(Operation operation, Func<CancellationToken, Task<Action<BridgeLineWriter>?>> body)
        {
            string line;
            try
            {
                Action<BridgeLineWriter>? result = await body(operation.Token).ConfigureAwait(false);
                BridgeLineWriter response = BridgeLineWriter.Response(operation.Id, true);
                result?.Invoke(response);
                line = response.Finish();
            }
            catch (Exception exception)
            {
                line = ErrorFor(operation, exception);
            }

            Complete(operation);
            send(line);
        }

        private string ErrorFor(Operation operation, Exception exception)
        {
            while (exception is AggregateException aggregate && aggregate.InnerExceptions.Count == 1)
            {
                exception = aggregate.InnerExceptions[0];
            }

            switch (exception)
            {
                case BridgeException bridge:
                    return ErrorLine(operation.Id, bridge.Code, bridge.Message, bridge.AttError);
                case OperationCanceledException _ when operation.TimedOut:
                    return ErrorLine(operation.Id, BridgeProtocol.Errors.Timeout, operation.Op + " did not complete within " + BridgeProtocol.ToMilliseconds(operation.Timeout) + " ms.");
                case OperationCanceledException _:
                    return ErrorLine(operation.Id, BridgeProtocol.Errors.Cancelled, "Cancelled.");
                case TimeoutException timeout:
                    return ErrorLine(operation.Id, BridgeProtocol.Errors.Timeout, timeout.Message);
                default:
                    return ErrorLine(operation.Id, BridgeProtocol.Errors.Internal, exception.GetType().Name + ": " + exception.Message);
            }
        }

        private async Task HelloAsync(long id, JObject request)
        {
            if (!BridgeJson.TryGetInt(request, "protocol", out int protocol))
            {
                SendError(id, BridgeProtocol.Errors.BadRequest, "hello needs the protocol version.");
                return;
            }

            if (protocol != BridgeProtocol.Version)
            {
                send(BridgeLineWriter.Response(id, false)
                    .String("error", BridgeProtocol.Errors.ProtocolMismatch)
                    .String("message", "This bridge speaks protocol " + BridgeProtocol.Version + ", the client " + protocol + ".")
                    .Number("protocol", BridgeProtocol.Version)
                    .String("bridge", options.BridgeVersion)
                    .Finish());
                return;
            }

            BridgeRadioState radio = await QueryRadioAsync().ConfigureAwait(false);
            helloDone = true;
            BridgeLineWriter response = BridgeLineWriter.Response(id, true)
                .Number("protocol", BridgeProtocol.Version)
                .String("bridge", options.BridgeVersion);
            if (options.OsDescription != null)
            {
                response.String("os", options.OsDescription);
            }

            send(response.String("radio", BridgeProtocol.FormatRadio(radio)).Number("ts", options.Timestamp()).Finish());
            TraceEvent(0, "hello", "client " + (BridgeJson.GetString(request, "client") ?? "?") + ", radio " + BridgeProtocol.FormatRadio(radio));
        }

        private async Task<BridgeRadioState> QueryRadioAsync()
        {
            using (var timeout = new CancellationTokenSource(options.OperationTimeout))
            {
                try
                {
                    return await backend.GetRadioStateAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    Log(BridgeProtocol.Levels.Warning, "The radio state could not be read: " + exception.Message);
                    return BridgeRadioState.Unknown;
                }
            }
        }

        private async Task CheckRadioAsync(CancellationToken cancellationToken)
        {
            BridgeRadioState radio = await backend.GetRadioStateAsync(cancellationToken).ConfigureAwait(false);
            if (radio == BridgeRadioState.Off)
            {
                throw new BridgeException(BridgeProtocol.Errors.RadioOff, "Bluetooth is switched off (Windows Settings > Bluetooth & devices).");
            }

            if (radio == BridgeRadioState.Unavailable)
            {
                throw new BridgeException(BridgeProtocol.Errors.RadioUnavailable, "No Bluetooth LE adapter with central role is available.");
            }
        }

        private async Task QuitAsync(long id)
        {
            await ShutdownAsync().ConfigureAwait(false);
            send(BridgeLineWriter.Response(id, true).Finish());
            IsQuitRequested = true;
        }

        private async Task ShutdownCoreAsync()
        {
            IDisposable? scanHandle;
            lock (gate)
            {
                scanHandle = scan;
                scan = null;
                scanGeneration++;
            }

            scanHandle?.Dispose();
            await DrainAsync().ConfigureAwait(false);
            List<Connection> open;
            List<Operation> operations;
            lock (gate)
            {
                open = connections.Values.ToList();
                operations = running.Values.ToList();
            }

            foreach (Operation operation in operations)
            {
                operation.Cancel();
            }

            foreach (Connection connection in open)
            {
                lock (connection.Sync)
                {
                    connection.LocalClose = true;
                }
            }

            await Task.WhenAll(open.Select(CloseDeviceAsync)).ConfigureAwait(false);
            foreach (Connection connection in open)
            {
                OnDeviceDisconnected(connection, BleDisconnectReason.LocalRequest);
            }

            TraceEvent(0, "shutdown", open.Count + " connection(s) closed");
        }

        // Gives running operations up to ShutdownDrain to finish; returns at once when none runs.
        private async Task DrainAsync()
        {
            DateTime giveUp = DateTime.UtcNow + options.ShutdownDrain;
            while (true)
            {
                lock (gate)
                {
                    if (running.Count == 0)
                    {
                        return;
                    }
                }

                if (DateTime.UtcNow >= giveUp)
                {
                    return;
                }

                await Task.Delay(10).ConfigureAwait(false);
            }
        }

        private void Cancel(long id, JObject request)
        {
            if (!BridgeJson.TryGetLong(request, "request", out long target))
            {
                SendError(id, BridgeProtocol.Errors.BadRequest, "cancel needs the id of the request to cancel.");
                return;
            }

            Operation? operation;
            lock (gate)
            {
                running.TryGetValue(target, out operation);
            }

            operation?.Cancel();
            send(BridgeLineWriter.Response(id, true).Bool("found", operation != null).Finish());
        }

        private async Task<Action<BridgeLineWriter>?> ScanStartAsync(JObject request, CancellationToken cancellationToken)
        {
            if (!BridgeScanFilter.TryFromRequest(request, out BridgeScanFilter filter, out string? error))
            {
                throw BadRequest(error ?? "Malformed scan filter.");
            }

            await CheckRadioAsync(cancellationToken).ConfigureAwait(false);
            IDisposable? previous;
            int generation;
            lock (gate)
            {
                previous = scan;
                scan = null;
                generation = ++scanGeneration;
            }

            previous?.Dispose();
            IDisposable? started = backend.StartScan(
                advertisement => OnAdvertisement(generation, filter, advertisement),
                reason => OnScanStopped(generation, reason));
            lock (gate)
            {
                if (generation == scanGeneration && shutdown == null)
                {
                    scan = started;
                    started = null;
                }
            }

            // Superseded by a newer scan.start or a shutdown while starting.
            started?.Dispose();
            TraceEvent(0, "scan.start", filter.IsEmpty ? "all" : string.Join(",", filter.ServiceUuids.Select(uuid => uuid.ToShortString()).Concat(filter.NamePrefixes)));
            return null;
        }

        private Task<Action<BridgeLineWriter>?> ScanStop()
        {
            IDisposable? previous;
            lock (gate)
            {
                previous = scan;
                scan = null;
                scanGeneration++;
            }

            previous?.Dispose();
            TraceEvent(0, "scan.stop", null);
            return Task.FromResult<Action<BridgeLineWriter>?>(null);
        }

        private void OnAdvertisement(int generation, BridgeScanFilter filter, BridgeAdvertisement advertisement)
        {
            if (generation != Volatile.Read(ref scanGeneration) || advertisement == null || !filter.Matches(advertisement))
            {
                return;
            }

            send(advertisement.ToEventLine());
            if (Traced != null)
            {
                Trace(new BridgeTraceEntry(advertisement.TimestampUs, 0, BridgeTraceKind.Event, "adv", null, advertisement.ToTraceText()));
            }
        }

        private void OnScanStopped(int generation, string reason)
        {
            IDisposable? dead;
            lock (gate)
            {
                if (generation != scanGeneration)
                {
                    return;
                }

                dead = scan;
                scan = null;
                scanGeneration++;
            }

            dead?.Dispose();
            long timestamp = options.Timestamp();
            send(BridgeLineWriter.Event(BridgeProtocol.Events.ScanStopped).String("reason", reason).Number("ts", timestamp).Finish());
            Trace(new BridgeTraceEntry(timestamp, 0, BridgeTraceKind.Event, "scan.stopped", null, reason));
        }

        private void Connect(long id, JObject request)
        {
            string? address = BridgeJson.GetString(request, "address");
            if (!BridgeProtocol.TryParseAddress(address, out ulong value))
            {
                SendError(id, BridgeProtocol.Errors.BadRequest, "address must be a Bluetooth address such as C8:10:2E:00:00:01.");
                return;
            }

            TimeSpan timeout = options.DefaultConnectTimeout;
            if (BridgeJson.TryGetLong(request, "timeoutMs", out long milliseconds))
            {
                if (milliseconds <= 0)
                {
                    SendError(id, BridgeProtocol.Errors.BadRequest, "timeoutMs must be positive.");
                    return;
                }

                timeout = TimeSpan.FromMilliseconds(Math.Min(milliseconds, options.MaximumConnectTimeout.TotalMilliseconds));
            }

            Operation? operation = Register(id, BridgeProtocol.Ops.Connect, timeout);
            if (operation != null)
            {
                _ = ConnectAsync(operation, BridgeProtocol.FormatAddress(value), timeout);
            }
        }

        private async Task ConnectAsync(Operation operation, string address, TimeSpan timeout)
        {
            IBridgeDevice? device = null;
            try
            {
                await CheckRadioAsync(operation.Token).ConfigureAwait(false);
                TraceEvent(0, "connect", address + " timeout " + BridgeProtocol.ToMilliseconds(timeout) + " ms");
                device = await backend.ConnectAsync(address, timeout, operation.Token).ConfigureAwait(false);
                if (device == null)
                {
                    throw new BridgeException(BridgeProtocol.Errors.Internal, "The back end returned no device.");
                }

                operation.Token.ThrowIfCancellationRequested();
            }
            catch (Exception exception)
            {
                if (device != null)
                {
                    IBridgeDevice abandoned = device;
                    _ = InvokeSafely(() => abandoned.DisconnectAsync());
                }

                string error = ErrorFor(operation, exception);
                Complete(operation);
                send(error);
                return;
            }

            Connection connection;
            lock (gate)
            {
                connection = new Connection(++lastConnection, address, device);
                if (shutdown == null)
                {
                    connections[connection.Handle] = connection;
                }
                else
                {
                    connection.Closed = true;
                }
            }

            if (connection.Closed)
            {
                _ = InvokeSafely(() => device.DisconnectAsync());
                Complete(operation);
                SendError(operation.Id, BridgeProtocol.Errors.NotReady, "The bridge is shutting down.");
                return;
            }

            device.Disconnected += reason => OnDeviceDisconnected(connection, reason);
            long timestamp = options.Timestamp();
            bool announced = false;
            lock (connection.Sync)
            {
                Complete(operation);
                if (!connection.Closed)
                {
                    send(WithLinkFields(BridgeLineWriter.Response(operation.Id, true), connection).Finish());
                    send(WithLinkFields(BridgeLineWriter.Event(BridgeProtocol.Events.Connected), connection).Number("ts", timestamp).Finish());
                    connection.Announced = true;
                    announced = true;
                }
                else
                {
                    SendError(operation.Id, BridgeProtocol.Errors.NotConnected, "The link to " + address + " dropped while connecting.");
                }
            }

            if (!announced)
            {
                return;
            }

            Trace(new BridgeTraceEntry(timestamp, connection.Handle, BridgeTraceKind.Event, "connected", null, address + " mtu " + device.Mtu + (device.IsPaired ? " paired" : string.Empty)));
            if (device.IsPaired)
            {
                Log(
                    BridgeProtocol.Levels.Warning,
                    (device.Name ?? address) + " is paired in Windows Settings. The ZBikes refuse pairing; if GATT access fails, remove the device in Settings > Bluetooth & devices.",
                    connection.Handle);
            }

            if (!device.IsConnected)
            {
                OnDeviceDisconnected(connection, BleDisconnectReason.LinkLoss);
            }
        }

        private BridgeLineWriter WithLinkFields(BridgeLineWriter line, Connection connection)
        {
            line.Number("conn", connection.Handle).String("address", connection.Address);
            if (connection.Device.Name != null)
            {
                line.String("name", connection.Device.Name);
            }

            return line.Number("mtu", connection.Device.Mtu).Bool("paired", connection.Device.IsPaired);
        }

        private void OnDeviceDisconnected(Connection connection, BleDisconnectReason reason)
        {
            long timestamp = options.Timestamp();
            string wire;
            lock (connection.Sync)
            {
                if (connection.Closed)
                {
                    return;
                }

                connection.Closed = true;
                wire = connection.LocalClose ? BridgeProtocol.Reasons.Local : BridgeProtocol.FormatReason(reason);
                if (connection.Announced)
                {
                    send(BridgeLineWriter.Event(BridgeProtocol.Events.Disconnected)
                        .Number("conn", connection.Handle)
                        .String("address", connection.Address)
                        .String("reason", wire)
                        .Number("ts", timestamp)
                        .Finish());
                }
            }

            lock (gate)
            {
                if (connections.TryGetValue(connection.Handle, out Connection? current) && ReferenceEquals(current, connection))
                {
                    connections.Remove(connection.Handle);
                }
            }

            Trace(new BridgeTraceEntry(timestamp, connection.Handle, BridgeTraceKind.Event, "disconnected", null, wire));
        }

        private async Task CloseDeviceAsync(Connection connection)
        {
            Task closing = InvokeSafely(() => connection.Device.DisconnectAsync());
            Task finished = await Task.WhenAny(closing, Task.Delay(options.DisconnectTimeout)).ConfigureAwait(false);
            if (finished != closing)
            {
                Log(BridgeProtocol.Levels.Warning, "The link to " + connection.Address + " did not close within " + BridgeProtocol.ToMilliseconds(options.DisconnectTimeout) + " ms.", connection.Handle);
            }

            _ = closing.ContinueWith(task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }

        private Connection GetConnection(JObject request)
        {
            if (!BridgeJson.TryGetInt(request, "conn", out int handle))
            {
                throw BadRequest("conn must be the connection number from connect.");
            }

            lock (gate)
            {
                if (connections.TryGetValue(handle, out Connection? connection) && !connection.Closed)
                {
                    return connection;
                }
            }

            throw new BridgeException(BridgeProtocol.Errors.NotConnected, "No open connection " + handle + ".");
        }

        private async Task<Action<BridgeLineWriter>?> OnConnectionAsync(
            JObject request,
            CancellationToken cancellationToken,
            Func<Connection, Task<Action<BridgeLineWriter>?>> body)
        {
            Connection connection = GetConnection(request);
            await connection.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (connection.Closed)
                {
                    throw new BridgeException(BridgeProtocol.Errors.NotConnected, "Connection " + connection.Handle + " closed.");
                }

                return await body(connection).ConfigureAwait(false);
            }
            finally
            {
                connection.Gate.Release();
            }
        }

        private async Task<Action<BridgeLineWriter>?> DisconnectAsync(JObject request)
        {
            Connection connection = GetConnection(request);
            lock (connection.Sync)
            {
                connection.LocalClose = true;
            }

            TraceEvent(connection.Handle, "disconnect", "requested");
            await CloseDeviceAsync(connection).ConfigureAwait(false);
            OnDeviceDisconnected(connection, BleDisconnectReason.LocalRequest);
            return null;
        }

        private async Task<Action<BridgeLineWriter>?> RequestMtuAsync(Connection connection, JObject request, CancellationToken cancellationToken)
        {
            if (!BridgeJson.TryGetInt(request, "mtu", out int requested) || requested < MinimumMtu || requested > MaximumMtu)
            {
                throw BadRequest("mtu must be an ATT MTU between " + MinimumMtu + " and " + MaximumMtu + ".");
            }

            int granted = await connection.Device.RequestMtuAsync(requested, cancellationToken).ConfigureAwait(false);
            TraceEvent(connection.Handle, "mtu", "requested " + requested + ", granted " + granted);
            return line => line.Number("mtu", granted);
        }

        private async Task<Action<BridgeLineWriter>?> DiscoverAsync(Connection connection, CancellationToken cancellationToken)
        {
            GattServiceCollection services = await connection.Device.DiscoverAsync(cancellationToken).ConfigureAwait(false)
                ?? GattServiceCollection.Empty;
            connection.Services = services;
            TraceEvent(connection.Handle, "discover", services.Count + " services: " + string.Join(" ", services.Select(service => service.Uuid.ToShortString())));
            return line => WriteServices(line, services);
        }

        private async Task<Action<BridgeLineWriter>?> SubscribeAsync(Connection connection, JObject request, CancellationToken cancellationToken)
        {
            GattCharacteristic characteristic = Resolve(connection, request);
            bool indicate = BridgeJson.GetBool(request, "indicate") ?? false;
            if (indicate ? !characteristic.CanIndicate : !characteristic.CanNotify)
            {
                throw new BridgeException(
                    BridgeProtocol.Errors.NotSupported,
                    "Characteristic " + characteristic.Uuid.ToShortString() + " does not support " + (indicate ? "indications." : "notifications."));
            }

            await connection.Device.SubscribeAsync(characteristic, indicate, value => OnNotification(connection, characteristic, value), cancellationToken).ConfigureAwait(false);
            TraceEvent(connection.Handle, "subscribe", characteristic.Uuid.ToShortString() + (indicate ? " indicate" : " notify"));
            return null;
        }

        private async Task<Action<BridgeLineWriter>?> UnsubscribeAsync(Connection connection, JObject request, CancellationToken cancellationToken)
        {
            GattCharacteristic characteristic = Resolve(connection, request);
            await connection.Device.UnsubscribeAsync(characteristic, cancellationToken).ConfigureAwait(false);
            TraceEvent(connection.Handle, "unsubscribe", characteristic.Uuid.ToShortString());
            return null;
        }

        private async Task<Action<BridgeLineWriter>?> ReadAsync(Connection connection, JObject request, CancellationToken cancellationToken)
        {
            GattCharacteristic characteristic = Resolve(connection, request);
            byte[] value = await connection.Device.ReadAsync(characteristic, cancellationToken).ConfigureAwait(false) ?? Array.Empty<byte>();
            Trace(new BridgeTraceEntry(options.Timestamp(), connection.Handle, BridgeTraceKind.Rx, characteristic.Uuid.ToShortString(), value, "(read)"));
            return line => line.Hex("hex", value);
        }

        private async Task<Action<BridgeLineWriter>?> WriteAsync(Connection connection, JObject request, CancellationToken cancellationToken)
        {
            GattCharacteristic characteristic = Resolve(connection, request);
            if (!BridgeJson.TryGetHex(request, "hex", out byte[] value))
            {
                throw BadRequest("hex must be an even number of hex digits.");
            }

            bool withResponse = BridgeJson.GetBool(request, "withResponse") ?? true;
            Trace(new BridgeTraceEntry(options.Timestamp(), connection.Handle, BridgeTraceKind.Tx, characteristic.Uuid.ToShortString(), value, withResponse ? null : "(no rsp)"));
            await connection.Device.WriteAsync(characteristic, value, withResponse, cancellationToken).ConfigureAwait(false);
            return null;
        }

        private void OnNotification(Connection connection, GattCharacteristic characteristic, byte[] value)
        {
            // Stamped first: the back end calls this from the platform callback.
            long timestamp = options.Timestamp();
            if (value == null)
            {
                return;
            }

            lock (connection.Sync)
            {
                if (connection.Closed || !connection.Announced)
                {
                    return;
                }

                send(BridgeLineWriter.Event(BridgeProtocol.Events.Notification)
                    .Number("conn", connection.Handle)
                    .Uuid("service", characteristic.ServiceUuid)
                    .Uuid("characteristic", characteristic.Uuid)
                    .Hex("hex", value)
                    .Number("ts", timestamp)
                    .Finish());
            }

            Trace(new BridgeTraceEntry(timestamp, connection.Handle, BridgeTraceKind.Rx, characteristic.Uuid.ToShortString(), value, null));
        }

        private sealed class Connection
        {
            public Connection(int handle, string address, IBridgeDevice device)
            {
                Handle = handle;
                Address = address;
                Device = device;
            }

            public int Handle { get; }

            public string Address { get; }

            public IBridgeDevice Device { get; }

            /// <summary>One GATT operation at a time.</summary>
            public SemaphoreSlim Gate { get; } = new SemaphoreSlim(1, 1);

            /// <summary>Orders the connect response, notifications and the disconnected event of this connection.</summary>
            public object Sync { get; } = new object();

            public GattServiceCollection? Services { get; set; }

            public bool Announced { get; set; }

            public bool Closed { get; set; }

            public bool LocalClose { get; set; }
        }

        private sealed class Operation : IDisposable
        {
            private readonly CancellationTokenSource cancel = new CancellationTokenSource();
            private readonly CancellationTokenSource timeout;
            private readonly CancellationTokenSource linked;

            public Operation(long id, string op, TimeSpan limit)
            {
                Id = id;
                Op = op;
                Timeout = limit;
                timeout = new CancellationTokenSource(limit);
                linked = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token, timeout.Token);
                Token = linked.Token;
            }

            public long Id { get; }

            public string Op { get; }

            public TimeSpan Timeout { get; }

            public CancellationToken Token { get; }

            public bool TimedOut
            {
                get { return timeout.IsCancellationRequested && !cancel.IsCancellationRequested; }
            }

            public void Cancel()
            {
                try
                {
                    cancel.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            public void Dispose()
            {
                linked.Dispose();
                timeout.Dispose();
                cancel.Dispose();
            }
        }
    }
}
