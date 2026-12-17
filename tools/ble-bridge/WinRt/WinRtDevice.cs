using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using CoreCharacteristic = ZSim.Core.Devices.Ble.GattCharacteristic;
using CoreCharacteristicProperties = ZSim.Core.Devices.Ble.GattCharacteristicProperties;
using CoreService = ZSim.Core.Devices.Ble.GattService;
using WinCharacteristic = Windows.Devices.Bluetooth.GenericAttributeProfile.GattCharacteristic;

namespace ZSim.BleBridge.WinRt
{
    /// <summary>
    /// One connected peripheral: <see cref="BluetoothLEDevice"/> plus a <see cref="GattSession"/> with
    /// MaintainConnection = true. Opening runs an uncached primary-service discovery, which makes Windows bring the link
    /// up (no pairing); <see cref="DiscoverAsync"/> then reads every service's characteristics uncached, so a stale GATT
    /// cache cannot hide the Zycle service after a firmware update. Windows negotiates the ATT MTU itself:
    /// <see cref="Mtu"/> is <see cref="GattSession.MaxPduSize"/>. A drop is <see cref="BluetoothLEDevice.ConnectionStatusChanged"/>
    /// to Disconnected; everything is released then, so Windows does not keep reconnecting a link nobody uses.
    /// </summary>
    internal sealed class WinRtDevice : IBridgeDevice
    {
        private static readonly TimeSpan MtuWait = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(1);

        private readonly object gate = new object();
        private readonly BluetoothLEDevice device;
        private readonly Func<long> timestamp;
        private readonly Action<string, string, int> log;
        private readonly List<GattDeviceService> services = new List<GattDeviceService>();
        private readonly Dictionary<WinCharacteristic, Subscription> subscriptions = new Dictionary<WinCharacteristic, Subscription>();
        private GattSession? session;
        private IReadOnlyList<GattDeviceService>? primaryServices;
        private TaskCompletionSource<bool>? connectedSignal;
        private TaskCompletionSource<bool>? mtuSignal;
        private bool open;
        private bool closed;

        public WinRtDevice(BluetoothLEDevice device, string address, Func<long> timestamp, Action<string, string, int> log)
        {
            this.device = device;
            PlatformId = address;
            this.timestamp = timestamp;
            this.log = log;
        }

        public event Action<BleDisconnectReason>? Disconnected;

        public string PlatformId { get; }

        public string? Name
        {
            get
            {
                try
                {
                    string name = device.Name;
                    return string.IsNullOrEmpty(name) ? null : name;
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        public bool IsPaired
        {
            get
            {
                try
                {
                    return device.DeviceInformation?.Pairing?.IsPaired == true;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public bool IsConnected
        {
            get
            {
                lock (gate)
                {
                    return open && !closed;
                }
            }
        }

        public int Mtu
        {
            get
            {
                try
                {
                    GattSession? current = session;
                    return current == null ? BridgeProtocol.DefaultAttMtu : current.MaxPduSize;
                }
                catch (Exception)
                {
                    return BridgeProtocol.DefaultAttMtu;
                }
            }
        }

        private string Label
        {
            get { return (Name ?? "the device") + " [" + PlatformId + "]"; }
        }

        /// <summary>Creates the session, keeps the link and waits until Windows can list the primary services.</summary>
        public async Task OpenAsync(CancellationToken cancellationToken)
        {
            GattSession created = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId).AsTask(cancellationToken).ConfigureAwait(false);
            lock (gate)
            {
                session = created;
            }

            created.MaxPduSizeChanged += OnMaxPduSizeChanged;
            created.SessionStatusChanged += OnSessionStatusChanged;
            device.ConnectionStatusChanged += OnConnectionStatusChanged;
            created.MaintainConnection = true;
            while (true)
            {
                GattDeviceServicesResult result;
                try
                {
                    result = await device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    throw GattErrors.Translate(exception, "connect", Label, false, IsPaired);
                }

                // Every peripheral has services (GAP and GATT at least): an empty success is a link not fully up yet.
                if (result.Status == GattCommunicationStatus.Success && result.Services != null && result.Services.Count > 0)
                {
                    lock (gate)
                    {
                        services.AddRange(result.Services);
                        primaryServices = result.Services;
                        open = !closed;
                    }

                    return;
                }

                if (result.Status != GattCommunicationStatus.Unreachable && result.Status != GattCommunicationStatus.Success)
                {
                    GattErrors.Check(result.Status, result.ProtocolError, "connect", Label, IsPaired);
                }

                // Not up yet: MaintainConnection keeps Windows trying; ask again once it reports the link (or after a second).
                await WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<int> RequestMtuAsync(int mtu, CancellationToken cancellationToken)
        {
            ThrowIfClosed("mtu.request");
            if (Mtu <= BridgeProtocol.DefaultAttMtu)
            {
                // Opening the session starts the exchange; give it a moment to finish.
                Task changed;
                lock (gate)
                {
                    mtuSignal ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    changed = mtuSignal.Task;
                }

                await Task.WhenAny(changed, Task.Delay(MtuWait, cancellationToken)).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            return Mtu;
        }

        public async Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken)
        {
            ThrowIfClosed("discover");
            IReadOnlyList<GattDeviceService>? primary;
            lock (gate)
            {
                primary = primaryServices;
                primaryServices = null;
            }

            if (primary == null)
            {
                GattDeviceServicesResult result = await Guard("discover", () => device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken)).ConfigureAwait(false);
                GattErrors.Check(result.Status, result.ProtocolError, "discover", Label, IsPaired);
                primary = result.Services;
                lock (gate)
                {
                    services.AddRange(primary);
                }
            }

            var discovered = new List<CoreService>(primary.Count);
            int denied = 0;
            foreach (GattDeviceService service in primary)
            {
                var serviceUuid = new BleUuid(service.Uuid);
                GattCharacteristicsResult result = await Guard("discover " + serviceUuid.ToShortString(), () => service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken)).ConfigureAwait(false);
                if (result.Status == GattCommunicationStatus.AccessDenied)
                {
                    // Windows reserves some services (HID among them); listed without characteristics.
                    denied++;
                    log(BridgeProtocol.Levels.Info, "Windows denies access to service " + serviceUuid.ToShortString() + " of " + Label + "; listed without characteristics.", 0);
                    discovered.Add(new CoreService(serviceUuid, Array.Empty<CoreCharacteristic>()));
                    continue;
                }

                GattErrors.Check(result.Status, result.ProtocolError, "discover " + serviceUuid.ToShortString(), Label, IsPaired);
                var characteristics = new List<CoreCharacteristic>(result.Characteristics.Count);
                foreach (WinCharacteristic characteristic in result.Characteristics)
                {
                    var properties = (CoreCharacteristicProperties)((uint)characteristic.CharacteristicProperties & 0xFF);
                    characteristics.Add(new CoreCharacteristic(serviceUuid, new BleUuid(characteristic.Uuid), properties, characteristic));
                }

                discovered.Add(new CoreService(serviceUuid, characteristics));
            }

            if (primary.Count > 0 && denied == primary.Count)
            {
                throw new BridgeException(BridgeProtocol.Errors.AccessDenied, GattErrors.AccessDeniedMessage("discover", Label, IsPaired));
            }

            return new GattServiceCollection(discovered);
        }

        public async Task<byte[]> ReadAsync(CoreCharacteristic characteristic, CancellationToken cancellationToken)
        {
            WinCharacteristic native = Native(characteristic);
            string operation = "read " + characteristic.Uuid.ToShortString();
            GattReadResult result = await Guard(operation, () => native.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken)).ConfigureAwait(false);
            GattErrors.Check(result.Status, result.ProtocolError, operation, Label, IsPaired);
            return result.Value == null ? Array.Empty<byte>() : result.Value.ToArray();
        }

        public async Task WriteAsync(CoreCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken)
        {
            WinCharacteristic native = Native(characteristic);
            string operation = "write " + characteristic.Uuid.ToShortString();
            GattWriteOption option = withResponse ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse;
            GattWriteResult result = await Guard(operation, () => native.WriteValueWithResultAsync(value.AsBuffer(), option).AsTask(cancellationToken)).ConfigureAwait(false);
            GattErrors.Check(result.Status, result.ProtocolError, operation, Label, IsPaired);
        }

        /// <summary>Registers the ValueChanged handler first, then writes the CCCD (notifications 01 00, indications 02 00).</summary>
        public async Task SubscribeAsync(CoreCharacteristic characteristic, bool indicate, Action<byte[]> onValue, CancellationToken cancellationToken)
        {
            WinCharacteristic native = Native(characteristic);
            var subscription = new Subscription(native, onValue);
            Subscription? previous;
            lock (gate)
            {
                ThrowIfClosedLocked("subscribe");
                subscriptions.TryGetValue(native, out previous);
                subscriptions[native] = subscription;
            }

            previous?.Detach();
            subscription.Attach();
            string operation = (indicate ? "enable indications on " : "enable notifications on ") + characteristic.Uuid.ToShortString();
            GattClientCharacteristicConfigurationDescriptorValue value = indicate
                ? GattClientCharacteristicConfigurationDescriptorValue.Indicate
                : GattClientCharacteristicConfigurationDescriptorValue.Notify;
            try
            {
                GattWriteResult result = await Guard(operation, () => native.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(value).AsTask(cancellationToken)).ConfigureAwait(false);
                GattErrors.Check(result.Status, result.ProtocolError, operation, Label, IsPaired);
            }
            catch
            {
                Remove(native, subscription);
                throw;
            }
        }

        public async Task UnsubscribeAsync(CoreCharacteristic characteristic, CancellationToken cancellationToken)
        {
            WinCharacteristic native = Native(characteristic);
            Subscription? subscription;
            lock (gate)
            {
                subscriptions.TryGetValue(native, out subscription);
            }

            if (subscription != null)
            {
                Remove(native, subscription);
            }

            string operation = "disable notifications on " + characteristic.Uuid.ToShortString();
            GattWriteResult result = await Guard(operation, () => native.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(GattClientCharacteristicConfigurationDescriptorValue.None).AsTask(cancellationToken)).ConfigureAwait(false);
            GattErrors.Check(result.Status, result.ProtocolError, operation, Label, IsPaired);
        }

        /// <summary>Releases the session, the services and the device; Windows then closes the link. Raises Disconnected (LocalRequest).</summary>
        public Task DisconnectAsync()
        {
            Close(BleDisconnectReason.LocalRequest);
            return Task.CompletedTask;
        }

        private static WinCharacteristic Native(CoreCharacteristic characteristic)
        {
            return characteristic?.PlatformHandle as WinCharacteristic
                ?? throw new BridgeException(BridgeProtocol.Errors.NotFound, "Characteristic " + characteristic?.Uuid.ToShortString() + " is not from this connection's discovery.");
        }

        private async Task<T> Guard<T>(string operation, Func<Task<T>> call)
        {
            ThrowIfClosed(operation);
            try
            {
                return await call().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                bool isClosed;
                lock (gate)
                {
                    isClosed = closed;
                }

                Exception translated = GattErrors.Translate(exception, operation, Label, isClosed, IsPaired);
                if (ReferenceEquals(translated, exception))
                {
                    throw;
                }

                throw translated;
            }
        }

        private void ThrowIfClosed(string operation)
        {
            lock (gate)
            {
                ThrowIfClosedLocked(operation);
            }
        }

        private void ThrowIfClosedLocked(string operation)
        {
            if (closed)
            {
                throw new BridgeException(BridgeProtocol.Errors.NotConnected, "The link to " + PlatformId + " is closed (" + operation + ").");
            }
        }

        private void Remove(WinCharacteristic native, Subscription subscription)
        {
            lock (gate)
            {
                if (subscriptions.TryGetValue(native, out Subscription? current) && ReferenceEquals(current, subscription))
                {
                    subscriptions.Remove(native);
                }
            }

            subscription.Detach();
        }

        private async Task WaitForConnectionAsync(CancellationToken cancellationToken)
        {
            Task signal;
            lock (gate)
            {
                connectedSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                signal = connectedSignal.Task;
            }

            await Task.WhenAny(signal, Task.Delay(RetryWait, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
        {
            BluetoothConnectionStatus status;
            try
            {
                status = sender.ConnectionStatus;
            }
            catch (Exception)
            {
                return;
            }

            if (status == BluetoothConnectionStatus.Connected)
            {
                TaskCompletionSource<bool>? signal;
                lock (gate)
                {
                    signal = connectedSignal;
                }

                signal?.TrySetResult(true);
                return;
            }

            bool drop;
            lock (gate)
            {
                drop = open && !closed;
            }

            if (drop)
            {
                // Windows does not say why; the bike off or out of range (supervision timeout) is the usual cause.
                log(BridgeProtocol.Levels.Info, "Windows reports " + Label + " disconnected.", 0);
                Close(BleDisconnectReason.LinkLoss);
            }
        }

        private void OnMaxPduSizeChanged(GattSession sender, object args)
        {
            TaskCompletionSource<bool>? signal;
            lock (gate)
            {
                signal = mtuSignal;
                mtuSignal = null;
            }

            signal?.TrySetResult(true);
            log(BridgeProtocol.Levels.Debug, "ATT MTU of " + Label + " is now " + Mtu + ".", 0);
        }

        private void OnSessionStatusChanged(GattSession sender, GattSessionStatusChangedEventArgs args)
        {
            log(BridgeProtocol.Levels.Debug, "GATT session of " + Label + ": " + args.Status + (args.Error == BluetoothError.Success ? string.Empty : " (" + args.Error + ")") + ".", 0);
        }

        private void Close(BleDisconnectReason reason)
        {
            List<Subscription> active;
            List<GattDeviceService> held;
            GattSession? current;
            lock (gate)
            {
                if (closed)
                {
                    return;
                }

                closed = true;
                active = new List<Subscription>(subscriptions.Values);
                subscriptions.Clear();
                held = new List<GattDeviceService>(services);
                services.Clear();
                primaryServices = null;
                current = session;
                session = null;
                connectedSignal?.TrySetCanceled();
                mtuSignal?.TrySetCanceled();
            }

            foreach (Subscription subscription in active)
            {
                subscription.Detach();
            }

            Quietly(() => device.ConnectionStatusChanged -= OnConnectionStatusChanged);
            if (current != null)
            {
                Quietly(() => current.MaxPduSizeChanged -= OnMaxPduSizeChanged);
                Quietly(() => current.SessionStatusChanged -= OnSessionStatusChanged);
                Quietly(() => current.MaintainConnection = false);
                Quietly(current.Dispose);
            }

            foreach (GattDeviceService service in held)
            {
                Quietly(service.Dispose);
            }

            Quietly(device.Dispose);
            Disconnected?.Invoke(reason);
        }

        private static void Quietly(Action action)
        {
            try
            {
                action();
            }
            catch (Exception)
            {
                // Releasing a Windows Runtime object of a dead link may throw; the link is gone either way.
            }
        }

        /// <summary>A ValueChanged handler; values are copied out of the Windows buffer at once.</summary>
        private sealed class Subscription
        {
            private readonly WinCharacteristic characteristic;
            private readonly Action<byte[]> onValue;
            private int detached;

            public Subscription(WinCharacteristic characteristic, Action<byte[]> onValue)
            {
                this.characteristic = characteristic;
                this.onValue = onValue;
            }

            public void Attach()
            {
                characteristic.ValueChanged += OnValueChanged;
            }

            public void Detach()
            {
                if (Interlocked.Exchange(ref detached, 1) == 0)
                {
                    Quietly(() => characteristic.ValueChanged -= OnValueChanged);
                }
            }

            private void OnValueChanged(WinCharacteristic sender, GattValueChangedEventArgs args)
            {
                if (Volatile.Read(ref detached) != 0)
                {
                    return;
                }

                onValue(args.CharacteristicValue.ToArray());
            }
        }
    }
}
