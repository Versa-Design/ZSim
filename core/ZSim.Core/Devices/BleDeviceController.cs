#nullable enable
using System;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Protocol.Dis;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// Connection life cycle shared by the device controllers: scanning, connecting, MTU request,
    /// discovery, the subclass's configuration, Ready, and on an unexpected drop Lost with automatic reconnection through
    /// the <see cref="ReconnectPolicy"/>, re-running the whole sequence. A user disconnect ends in Disconnected and never
    /// reconnects.
    /// </summary>
    /// <remarks>
    /// Single-threaded and without threads of its own: call every member from the thread that pumps the
    /// <see cref="IDispatcher"/>, and call <see cref="Tick"/> regularly (every frame) so timeouts and reconnection run.
    /// Platform callbacks are marshalled through the dispatcher before they reach any controller code.
    /// </remarks>
    public abstract class BleDeviceController
    {
        private readonly IBleConnector connector;
        private readonly IBleScanner? scanner;
        private readonly DeviceControllerOptions options;
        private readonly ReconnectPolicy reconnectPolicy;
        private DeviceSession? session;
        private ScheduledTimer? reconnectTimer;
        private IDisposable? scan;
        private bool scanning;
        private int scanGeneration;
        private int reconnectAttempts;

        private protected BleDeviceController(
            IBleConnector connector,
            IBleScanner? scanner,
            IDispatcher dispatcher,
            IClock clock,
            DeviceControllerOptions options,
            ReconnectPolicy? reconnectPolicy)
        {
            this.connector = connector ?? throw new ArgumentNullException(nameof(connector));
            this.scanner = scanner;
            Dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.reconnectPolicy = reconnectPolicy ?? new ReconnectPolicy();
            Timers = new TimerQueue(clock);
        }

        /// <summary>Raised on every state change, after the new state is in force.</summary>
        public event Action<ConnectionState>? StateChanged;

        /// <summary>Human-readable notes for the BLE trace (refused frames, skipped steps, mismatches); never shown to the rider.</summary>
        public event Action<string>? Diagnostic;

        public ConnectionState State { get; private set; } = ConnectionState.Idle;

        /// <summary>The device connected to or being reconnected (address on Android/Windows, identifier on iOS).</summary>
        public string? PlatformId { get; private set; }

        /// <summary>The advertised name passed to <see cref="Connect"/>, if any.</summary>
        public string? AdvertisedName { get; private set; }

        /// <summary>Device Information of the last configured connection; null before the first one.</summary>
        public DeviceInformation? DeviceInformation { get; private set; }

        /// <summary>ATT MTU of the current connection; null when not requested or the request failed.</summary>
        public int? NegotiatedMtu { get; private set; }

        /// <summary>Why the last attempt or connection ended, when it was not a user action.</summary>
        public string? LastError { get; private set; }

        /// <summary>Reconnection attempts scheduled since the device was last Ready.</summary>
        public int ReconnectAttempt
        {
            get { return reconnectAttempts; }
        }

        /// <summary>When the next reconnection attempt starts, while Lost.</summary>
        public TimeSpan? NextReconnectAt
        {
            get
            {
                ScheduledTimer? timer = reconnectTimer;
                return timer != null && !timer.IsCancelled && !timer.HasFired ? timer.Due : (TimeSpan?)null;
            }
        }

        /// <summary>While true, reconnection never gives up.</summary>
        public bool IsRideActive { get; set; }

        private protected IClock Clock { get; }

        /// <summary>The controller's clock now: the clock that stamps telemetry arrivals (for the age of a sample).</summary>
        public TimeSpan Now
        {
            get { return Clock.Now; }
        }

        private protected IDispatcher Dispatcher { get; }

        private protected TimerQueue Timers { get; }

        private protected abstract BleScanFilter ScanFilter { get; }

        /// <summary>Starts scanning; matching advertisements are reported by the subclass's discovery event.</summary>
        public void StartScan()
        {
            if (scanner == null)
            {
                throw new InvalidOperationException("This controller was created without a scanner.");
            }

            if (session != null || State == ConnectionState.Lost)
            {
                throw new InvalidOperationException("Disconnect before scanning (state " + State + ").");
            }

            if (scanning)
            {
                return;
            }

            BleScanFilter filter = ScanFilter;
            int generation = ++scanGeneration;
            scanning = true;
            try
            {
                scan = scanner.StartScan(filter, advertisement => Dispatcher.Post(() =>
                {
                    if (scanning && generation == scanGeneration && advertisement != null && filter.Matches(advertisement))
                    {
                        OnAdvertisement(advertisement);
                    }
                }));
            }
            catch
            {
                scanning = false;
                scanGeneration++;
                throw;
            }

            SetState(ConnectionState.Scanning);
        }

        public void StopScan()
        {
            if (!scanning)
            {
                return;
            }

            StopScanning();
            if (State == ConnectionState.Scanning)
            {
                SetState(ConnectionState.Idle);
            }
        }

        /// <summary>
        /// Connects to <paramref name="platformId"/> (from a scan, or remembered from an earlier session) and runs the
        /// configuration sequence. Failures go to Lost and are retried by the reconnect policy.
        /// </summary>
        public void Connect(string platformId, string? advertisedName = null)
        {
            if (string.IsNullOrEmpty(platformId))
            {
                throw new ArgumentException("A platform identifier is required.", nameof(platformId));
            }

            if (session != null)
            {
                throw new InvalidOperationException("A connection is open or in progress (state " + State + "); disconnect first.");
            }

            CancelReconnect();
            StopScanning();
            bool sameDevice = string.Equals(PlatformId, platformId, StringComparison.Ordinal);
            AdvertisedName = advertisedName ?? (sameDevice ? AdvertisedName : null);
            PlatformId = platformId;
            reconnectAttempts = 0;
            LastError = null;
            StartSession();
        }

        /// <summary>
        /// User-initiated disconnect: runs the subclass's pre-disconnect step when Ready (the bike releases the brake), then
        /// closes the link and goes to Disconnected without reconnecting. Completes once the link is closed or the GATT
        /// timeout has passed; <see cref="Tick"/> must keep running meanwhile.
        /// </summary>
        public async Task DisconnectAsync()
        {
            CancelReconnect();
            if (scanning)
            {
                StopScanning();
                if (State == ConnectionState.Scanning)
                {
                    SetState(ConnectionState.Idle);
                }
            }

            DeviceSession? current = session;
            if (current == null || !current.IsActive)
            {
                reconnectAttempts = 0;
                if (State != ConnectionState.Idle)
                {
                    SetState(ConnectionState.Disconnected);
                }

                return;
            }

            if (current.DisconnectRequested)
            {
                return;
            }

            current.DisconnectRequested = true;
            if (State == ConnectionState.Ready)
            {
                try
                {
                    await BeforeUserDisconnectAsync(current).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    Report("Pre-disconnect step failed: " + exception.Message);
                }
            }

            if (!current.IsActive)
            {
                return;
            }

            reconnectAttempts = 0;
            EndSession(current, unexpected: false, disconnectLink: false, error: null);
            await current.DisconnectAsync(options.GattOperationTimeout).ConfigureAwait(false);
        }

        /// <summary>Runs due timers (GATT and control timeouts, reconnection) and the subclass's periodic checks.</summary>
        public void Tick()
        {
            Timers.RunDue();
            OnTick();
        }

        private protected abstract void OnAdvertisement(BleAdvertisement advertisement);

        /// <summary>The device-specific part of the sequence, after MTU and discovery. Throw to fail the attempt.</summary>
        private protected abstract Task ConfigureAsync(DeviceSession session);

        private protected virtual Task BeforeUserDisconnectAsync(DeviceSession session)
        {
            return Task.CompletedTask;
        }

        /// <summary>Called after a session ended and the new state is in force; release that session's resources only.</summary>
        private protected virtual void OnSessionEnded(DeviceSession session)
        {
        }

        private protected virtual void OnTick()
        {
        }

        private protected void Report(string message)
        {
            Diagnostic?.Invoke(message);
        }

        /// <summary>Reads the Device Information strings that exist; a failed read leaves that field null.</summary>
        private protected async Task<DeviceInformation> ReadDeviceInformationAsync(DeviceSession session)
        {
            string? manufacturer = await ReadStringAsync(session, KnownUuids.ManufacturerName).ConfigureAwait(false);
            string? model = await ReadStringAsync(session, KnownUuids.ModelNumber).ConfigureAwait(false);
            string? firmware = await ReadStringAsync(session, KnownUuids.FirmwareRevision).ConfigureAwait(false);
            string? serial = await ReadStringAsync(session, KnownUuids.SerialNumber).ConfigureAwait(false);
            string? hardware = await ReadStringAsync(session, KnownUuids.HardwareRevision).ConfigureAwait(false);
            var information = new DeviceInformation(manufacturer, model, serial, hardware, firmware);
            DeviceInformation = information;
            return information;
        }

        /// <summary>Reads a characteristic; null (and a diagnostic) when the read fails while the session is still active.</summary>
        private protected async Task<byte[]?> TryReadAsync(DeviceSession session, GattCharacteristic characteristic)
        {
            try
            {
                return await session.ReadAsync(characteristic).ConfigureAwait(false);
            }
            catch (Exception exception) when (session.IsActive && !(exception is OperationCanceledException))
            {
                Report("Read of " + characteristic + " failed: " + exception.Message);
                return null;
            }
        }

        private async Task<string?> ReadStringAsync(DeviceSession session, BleUuid characteristicUuid)
        {
            GattCharacteristic? characteristic = session.Services.FindCharacteristic(KnownUuids.DeviceInformationService, characteristicUuid);
            if (characteristic == null)
            {
                return null;
            }

            byte[]? value = await TryReadAsync(session, characteristic).ConfigureAwait(false);
            return value == null ? null : DisStringCodec.Decode(value);
        }

        private void StartSession()
        {
            var created = new DeviceSession(Dispatcher, Clock, Timers, options.GattOperationTimeout);
            session = created;
            NegotiatedMtu = null;
            _ = RunSessionAsync(created);
        }

        private async Task RunSessionAsync(DeviceSession current)
        {
            try
            {
                SetState(ConnectionState.Connecting);
                IGattClient client = await current.ConnectAsync(connector, PlatformId!, options.ConnectTimeout).ConfigureAwait(false);
                current.ThrowIfInactive();
                current.Attach(client, OnLinkDown);
                if (options.RequestedMtu > 0)
                {
                    try
                    {
                        int mtu = await current.RequestMtuAsync(options.RequestedMtu).ConfigureAwait(false);
                        current.Mtu = mtu;
                        NegotiatedMtu = mtu;
                    }
                    catch (Exception exception) when (current.IsActive && !(exception is OperationCanceledException))
                    {
                        Report("MTU request failed, continuing with the default: " + exception.Message);
                    }
                }

                current.ThrowIfInactive();
                SetState(ConnectionState.Discovering);
                current.ThrowIfInactive();
                current.Services = await current.DiscoverAsync().ConfigureAwait(false);
                current.ThrowIfInactive();
                SetState(ConnectionState.Configuring);
                current.ThrowIfInactive();
                await ConfigureAsync(current).ConfigureAwait(false);
                current.ThrowIfInactive();
                reconnectAttempts = 0;
                LastError = null;
                SetState(ConnectionState.Ready);
            }
            catch (Exception) when (!current.IsActive)
            {
                // Ended by a link loss or by the user while it was waiting: whoever ended it set the state.
            }
            catch (UnsupportedDeviceException exception)
            {
                Report(exception.Message);
                EndSession(current, unexpected: false, disconnectLink: true, error: exception.Message);
            }
            catch (Exception exception)
            {
                string error = State + " failed: " + exception.Message;
                Report(error);
                EndSession(current, unexpected: true, disconnectLink: true, error: error);
            }
        }

        private void OnLinkDown(DeviceSession current, BleDisconnectReason reason)
        {
            if (!current.IsActive)
            {
                return;
            }

            Report("Link down (" + reason + ") in state " + State + ".");
            EndSession(current, unexpected: true, disconnectLink: false, error: "Link lost (" + reason + ").");
        }

        // Updates every field first, then announces the state, then lets the subclass complete what the session owed
        // (its continuations may call back into the controller and must find it consistent).
        private void EndSession(DeviceSession ended, bool unexpected, bool disconnectLink, string? error)
        {
            if (!ended.IsActive)
            {
                return;
            }

            ConnectionState next = ConnectionState.Disconnected;
            TimeSpan delay = TimeSpan.Zero;
            if (unexpected && !ended.DisconnectRequested)
            {
                if (reconnectPolicy.TryGetDelay(reconnectAttempts + 1, IsRideActive, out delay))
                {
                    next = ConnectionState.Lost;
                }
                else
                {
                    error = (error ?? "Connection lost") + " Reconnection abandoned after " + reconnectAttempts + " attempts.";
                }
            }

            if (error != null)
            {
                LastError = error;
            }

            if (ReferenceEquals(session, ended))
            {
                session = null;
            }

            ended.End();
            if (disconnectLink)
            {
                ended.DisconnectInBackground();
            }

            if (next == ConnectionState.Lost)
            {
                reconnectAttempts++;
                reconnectTimer = Timers.Schedule(delay, OnReconnectDue);
            }

            SetState(next);
            OnSessionEnded(ended);
        }

        private void OnReconnectDue()
        {
            reconnectTimer = null;
            if (State != ConnectionState.Lost || session != null || PlatformId == null)
            {
                return;
            }

            Report("Reconnection attempt " + reconnectAttempts + ".");
            StartSession();
        }

        private void CancelReconnect()
        {
            reconnectTimer?.Cancel();
            reconnectTimer = null;
        }

        private void StopScanning()
        {
            if (!scanning)
            {
                return;
            }

            scanning = false;
            scanGeneration++;
            IDisposable? handle = scan;
            scan = null;
            handle?.Dispose();
        }

        private void SetState(ConnectionState next)
        {
            if (State == next)
            {
                return;
            }

            State = next;
            StateChanged?.Invoke(next);
        }
    }
}
