#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Diagnostics;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// One connection held by the Android plugin, as the device controllers see it. Every operation goes to the plugin's
    /// serialised GATT queue under a number of its own; values arrive as "notify" events. Callbacks and completions run
    /// inside the <see cref="AndroidBleClient"/>'s dispatcher. Characteristics are addressed by service and characteristic
    /// UUID (the plugin takes the first match of the last discovery), as with the Windows bridge.
    /// </summary>
    public sealed class AndroidGattClient : IGattClient
    {
        private readonly object gate = new object();
        private readonly AndroidBleClient owner;
        private readonly Dictionary<CharacteristicKey, Action<byte[]>> subscriptions = new Dictionary<CharacteristicKey, Action<byte[]>>();
        private bool linkDown;
        private bool closing;
        private int mtu = AndroidBleProtocol.DefaultAttMtu;
        private int bondState;

        internal AndroidGattClient(AndroidBleClient owner, int connection, string platformId, int bondState, int attempts)
        {
            this.owner = owner;
            Connection = connection;
            PlatformId = platformId;
            this.bondState = bondState;
            ConnectAttempts = attempts;
        }

        public event Action<BleDisconnectReason>? Disconnected;

        /// <summary>The connection number shared with the plugin.</summary>
        public int Connection { get; }

        /// <summary>The Bluetooth address, "C8:10:2E:00:00:01".</summary>
        public string PlatformId { get; }

        /// <summary>Connection attempts the plugin needed (more than 1 after a GATT 133 retry).</summary>
        public int ConnectAttempts { get; }

        /// <summary>The ATT MTU in force: 23 until <see cref="RequestMtuAsync"/> completes, or the peripheral's own exchange.</summary>
        public int Mtu
        {
            get
            {
                lock (gate)
                {
                    return mtu;
                }
            }
        }

        /// <summary>BluetoothDevice.BOND_* as of the connection or the last bond broadcast.</summary>
        public int BondState
        {
            get
            {
                lock (gate)
                {
                    return bondState;
                }
            }

            internal set
            {
                lock (gate)
                {
                    bondState = value;
                }
            }
        }

        /// <summary>
        /// The device is bonded in Android settings. ZSim never bonds and the ZBikes refuse pairing; a bond made elsewhere can
        /// make the stack try to encrypt the link, so the app may ask the rider to remove it.
        /// </summary>
        public bool IsBonded
        {
            get { return BondState == AndroidBleProtocol.BondBonded; }
        }

        public bool IsConnected
        {
            get
            {
                lock (gate)
                {
                    return !linkDown && !closing;
                }
            }
        }

        internal bool IsClosing
        {
            get
            {
                lock (gate)
                {
                    return closing;
                }
            }
        }

        /// <summary>
        /// requestMtu, completed on onMtuChanged. Android 14 and later always ask for 517 and allow one exchange per link; the
        /// result is the MTU in force, which may be smaller or larger than <paramref name="mtu"/>.
        /// </summary>
        public async Task<int> RequestMtuAsync(int mtu, CancellationToken cancellationToken)
        {
            if (mtu < AndroidBleProtocol.DefaultAttMtu || mtu > AndroidBleProtocol.MaxAttMtu)
            {
                throw new ArgumentOutOfRangeException(nameof(mtu), "The ATT MTU is 23 to 517.");
            }

            ThrowIfClosed();
            AndroidOperationResult result = await owner.RunOperationAsync(
                this,
                "MTU request " + mtu + " on " + PlatformId,
                owner.Options.OperationTimeout,
                cancellationToken,
                operation => owner.Plugin.RequestMtu(Connection, operation, mtu)).ConfigureAwait(false);
            int granted = result.Value >= AndroidBleProtocol.DefaultAttMtu ? result.Value : AndroidBleProtocol.DefaultAttMtu;
            lock (gate)
            {
                this.mtu = granted;
            }

            owner.Write(LogLevel.Info, "MTU " + granted + " on " + PlatformId);
            return granted;
        }

        public async Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken)
        {
            ThrowIfClosed();
            AndroidOperationResult result = await owner.RunOperationAsync(
                this,
                "service discovery on " + PlatformId,
                owner.Options.DiscoveryTimeout,
                cancellationToken,
                operation => owner.Plugin.Discover(Connection, operation, owner.Options.RefreshGattCacheOnDiscover)).ConfigureAwait(false);
            if (!AndroidBleProtocol.TryParseServices(result.Text, out GattServiceCollection services, out string? error))
            {
                throw new AndroidBleException(AndroidBleError.Internal, "Service discovery on " + PlatformId + ": malformed service list from the plugin (" + error + ").");
            }

            owner.Write(LogLevel.Info, "discovered " + services.Count + " services on " + PlatformId);
            return services;
        }

        public async Task<byte[]> ReadAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            Require(characteristic);
            ThrowIfClosed();
            AndroidOperationResult result = await owner.RunOperationAsync(
                this,
                "read " + characteristic,
                owner.Options.OperationTimeout,
                cancellationToken,
                operation => owner.Plugin.Read(Connection, operation, Wire(characteristic.ServiceUuid), Wire(characteristic.Uuid))).ConfigureAwait(false);
            if (!AndroidBleProtocol.TryParseHex(result.Text, out byte[] value))
            {
                throw new AndroidBleException(AndroidBleError.Internal, "Read " + characteristic + ": malformed value from the plugin.");
            }

            return value;
        }

        /// <summary>Write Request (<paramref name="withResponse"/>, completes on the ATT response) or Write Command (completes when the stack took the bytes).</summary>
        public Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken)
        {
            Require(characteristic);
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            ThrowIfClosed();
            string hex = AndroidBleProtocol.ToHex(value);
            return owner.RunOperationAsync(
                this,
                (withResponse ? "write " : "write command ") + characteristic,
                owner.Options.OperationTimeout,
                cancellationToken,
                operation => owner.Plugin.Write(Connection, operation, Wire(characteristic.ServiceUuid), Wire(characteristic.Uuid), hex, withResponse));
        }

        /// <summary>
        /// Registers <paramref name="onValue"/> before the CCCD write is queued, so a value the peripheral sends right after
        /// the descriptor write (before its callback) is not lost.
        /// </summary>
        public async Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[]> onValue, CancellationToken cancellationToken)
        {
            Require(characteristic);
            if (onValue == null)
            {
                throw new ArgumentNullException(nameof(onValue));
            }

            var key = new CharacteristicKey(characteristic.ServiceUuid, characteristic.Uuid);
            lock (gate)
            {
                if (linkDown || closing)
                {
                    throw Closed();
                }

                subscriptions[key] = onValue;
            }

            try
            {
                await owner.RunOperationAsync(
                    this,
                    (indicate ? "enable indications on " : "enable notifications on ") + characteristic,
                    owner.Options.OperationTimeout,
                    cancellationToken,
                    operation => owner.Plugin.SetNotification(
                        Connection,
                        operation,
                        Wire(characteristic.ServiceUuid),
                        Wire(characteristic.Uuid),
                        indicate ? AndroidBleProtocol.NotifyIndications : AndroidBleProtocol.NotifyNotifications)).ConfigureAwait(false);
            }
            catch
            {
                lock (gate)
                {
                    if (subscriptions.TryGetValue(key, out Action<byte[]>? current) && current == onValue)
                    {
                        subscriptions.Remove(key);
                    }
                }

                throw;
            }
        }

        /// <summary>Stops passing values at once, then writes the CCCD back to 00 00. Completes at once when not subscribed.</summary>
        public async Task UnsubscribeAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            Require(characteristic);
            bool subscribed;
            lock (gate)
            {
                subscribed = subscriptions.Remove(new CharacteristicKey(characteristic.ServiceUuid, characteristic.Uuid));
                if (linkDown || closing)
                {
                    return;
                }
            }

            if (!subscribed)
            {
                return;
            }

            await owner.RunOperationAsync(
                this,
                "disable notifications on " + characteristic,
                owner.Options.OperationTimeout,
                cancellationToken,
                operation => owner.Plugin.SetNotification(Connection, operation, Wire(characteristic.ServiceUuid), Wire(characteristic.Uuid), AndroidBleProtocol.NotifyOff)).ConfigureAwait(false);
        }

        /// <summary>Asks the plugin to close the link and waits for it (at most the disconnect timeout); never throws. <see cref="Disconnected"/> follows (LocalRequest).</summary>
        public async Task DisconnectAsync()
        {
            lock (gate)
            {
                if (linkDown || closing)
                {
                    return;
                }

                closing = true;
            }

            try
            {
                await owner.CloseAsync(this).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The link is gone either way.
            }

            owner.Forget(this);
            OnLinkDown(BleDisconnectReason.LocalRequest);
        }

        public override string ToString()
        {
            return PlatformId + " (Android connection " + Connection + ")";
        }

        /// <summary>A value from the plugin: to the subscriber of (service, characteristic), or of the characteristic alone when the stack gave no service.</summary>
        internal void OnNotification(BleUuid? service, BleUuid characteristic, byte[] value)
        {
            Action<byte[]>? callback = null;
            lock (gate)
            {
                if (linkDown)
                {
                    return;
                }

                if (service.HasValue)
                {
                    subscriptions.TryGetValue(new CharacteristicKey(service.Value, characteristic), out callback);
                }
                else
                {
                    foreach (KeyValuePair<CharacteristicKey, Action<byte[]>> subscription in subscriptions)
                    {
                        if (subscription.Key.Characteristic == characteristic)
                        {
                            callback = subscription.Value;
                            break;
                        }
                    }
                }
            }

            callback?.Invoke(value);
        }

        internal void OnMtuChanged(int value)
        {
            if (value < AndroidBleProtocol.DefaultAttMtu)
            {
                return;
            }

            lock (gate)
            {
                mtu = value;
            }
        }

        /// <summary>The link is down (event from the plugin, local disconnect, client disposed): raises <see cref="Disconnected"/> once.</summary>
        internal void OnLinkDown(BleDisconnectReason reason)
        {
            lock (gate)
            {
                if (linkDown)
                {
                    return;
                }

                linkDown = true;
                subscriptions.Clear();
            }

            Disconnected?.Invoke(reason);
        }

        private static string Wire(BleUuid uuid)
        {
            return AndroidBleProtocol.FormatUuid(uuid);
        }

        private static void Require(GattCharacteristic characteristic)
        {
            if (characteristic == null)
            {
                throw new ArgumentNullException(nameof(characteristic));
            }
        }

        private AndroidBleException Closed()
        {
            return new AndroidBleException(AndroidBleError.NotConnected, "The link to " + PlatformId + " is closed.", AndroidBlePluginCodes.NotConnected);
        }

        private void ThrowIfClosed()
        {
            lock (gate)
            {
                if (linkDown || closing)
                {
                    throw Closed();
                }
            }
        }

        private readonly struct CharacteristicKey : IEquatable<CharacteristicKey>
        {
            public CharacteristicKey(BleUuid service, BleUuid characteristic)
            {
                Service = service;
                Characteristic = characteristic;
            }

            public BleUuid Service { get; }

            public BleUuid Characteristic { get; }

            public bool Equals(CharacteristicKey other)
            {
                return Service == other.Service && Characteristic == other.Characteristic;
            }

            public override bool Equals(object? obj)
            {
                return obj is CharacteristicKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                return (Service.GetHashCode() * 397) ^ Characteristic.GetHashCode();
            }
        }
    }
}
