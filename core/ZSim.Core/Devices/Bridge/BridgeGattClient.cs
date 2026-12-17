#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// One connection held by the BLE bridge, as the device controllers see it. Every operation is a request on the
    /// connection's number; values arrive as <c>notification</c> events. Callbacks and completions run inside the
    /// <see cref="BridgeClient"/>'s dispatcher. Characteristics are addressed by service and characteristic UUID (the
    /// bridge takes the first match of its last discovery).
    /// </summary>
    public sealed class BridgeGattClient : IGattClient
    {
        private readonly object gate = new object();
        private readonly BridgeClient owner;
        private readonly Dictionary<CharacteristicKey, Action<byte[]>> subscriptions = new Dictionary<CharacteristicKey, Action<byte[]>>();
        private bool linkDown;
        private bool closing;

        internal BridgeGattClient(BridgeClient owner, int handle, string platformId, string? name, int? mtu, bool pairedInWindows)
        {
            this.owner = owner;
            Handle = handle;
            PlatformId = platformId;
            Name = name;
            Mtu = mtu;
            IsPairedInWindows = pairedInWindows;
        }

        public event Action<BleDisconnectReason>? Disconnected;

        /// <summary>The bridge's connection number (<c>conn</c>).</summary>
        public int Handle { get; }

        public string PlatformId { get; }

        /// <summary>The name Windows holds for the device, if any.</summary>
        public string? Name { get; }

        /// <summary>
        /// The device is paired in Windows Settings. The ZBikes refuse pairing, and Windows may then deny GATT access
        /// (<see cref="BridgeException.IsAccessDenied"/>); the app asks the rider to remove it there.
        /// </summary>
        public bool IsPairedInWindows { get; }

        /// <summary>The ATT MTU last reported by the bridge (at connect, then by <see cref="RequestMtuAsync"/>).</summary>
        public int? Mtu { get; private set; }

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

        /// <summary>
        /// Windows has no MTU request: the bridge reports GattSession.MaxPduSize, waiting briefly for the exchange that
        /// opening the session starts. The result may be smaller or larger than <paramref name="mtu"/>.
        /// </summary>
        public async Task<int> RequestMtuAsync(int mtu, CancellationToken cancellationToken)
        {
            ThrowIfClosed();
            JObject response = await owner.SendRequestAsync(
                BridgeProtocol.Ops.MtuRequest,
                Handle,
                owner.Options.RequestTimeout,
                cancellationToken,
                line => line.Number("mtu", mtu)).ConfigureAwait(false);
            if (!BridgeJson.TryGetInt(response, "mtu", out int granted))
            {
                throw Malformed(BridgeProtocol.Ops.MtuRequest);
            }

            Mtu = granted;
            return granted;
        }

        public async Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken)
        {
            ThrowIfClosed();
            JObject response = await owner.SendRequestAsync(
                BridgeProtocol.Ops.Discover,
                Handle,
                owner.Options.DiscoveryTimeout,
                cancellationToken,
                null).ConfigureAwait(false);
            JArray services = BridgeJson.GetArray(response, "services") ?? throw Malformed(BridgeProtocol.Ops.Discover);
            var result = new List<GattService>(services.Count);
            foreach (JToken serviceToken in services)
            {
                if (!(serviceToken is JObject service) || !BridgeJson.TryGetUuid(service, "uuid", out BleUuid serviceUuid))
                {
                    throw Malformed(BridgeProtocol.Ops.Discover);
                }

                var characteristics = new List<GattCharacteristic>();
                JArray? characteristicArray = BridgeJson.GetArray(service, "characteristics");
                if (characteristicArray != null)
                {
                    foreach (JToken characteristicToken in characteristicArray)
                    {
                        if (!(characteristicToken is JObject characteristic)
                            || !BridgeJson.TryGetUuid(characteristic, "uuid", out BleUuid characteristicUuid)
                            || !BridgeJson.TryGetInt(characteristic, "properties", out int properties))
                        {
                            throw Malformed(BridgeProtocol.Ops.Discover);
                        }

                        characteristics.Add(new GattCharacteristic(serviceUuid, characteristicUuid, (GattCharacteristicProperties)(properties & 0xFF)));
                    }
                }

                result.Add(new GattService(serviceUuid, characteristics));
            }

            return new GattServiceCollection(result);
        }

        public async Task<byte[]> ReadAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            Require(characteristic);
            ThrowIfClosed();
            JObject response = await owner.SendRequestAsync(
                BridgeProtocol.Ops.Read,
                Handle,
                owner.Options.RequestTimeout,
                cancellationToken,
                line => Address(line, characteristic)).ConfigureAwait(false);
            if (!BridgeJson.TryGetHex(response, "hex", out byte[] value))
            {
                throw Malformed(BridgeProtocol.Ops.Read);
            }

            return value;
        }

        public async Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken)
        {
            Require(characteristic);
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            ThrowIfClosed();
            await owner.SendRequestAsync(
                BridgeProtocol.Ops.Write,
                Handle,
                owner.Options.RequestTimeout,
                cancellationToken,
                line => Address(line, characteristic).Hex("hex", value).Bool("withResponse", withResponse)).ConfigureAwait(false);
        }

        /// <summary>
        /// Registers <paramref name="onValue"/> before asking the bridge to write the CCCD, so a value the peripheral sends
        /// right after the descriptor write (before the answer) is not lost.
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
                await owner.SendRequestAsync(
                    BridgeProtocol.Ops.Subscribe,
                    Handle,
                    owner.Options.RequestTimeout,
                    cancellationToken,
                    line => Address(line, characteristic).Bool("indicate", indicate)).ConfigureAwait(false);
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

        /// <summary>Stops passing values at once, then asks the bridge to write the CCCD back to 0. Completes at once when not subscribed.</summary>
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

            await owner.SendRequestAsync(
                BridgeProtocol.Ops.Unsubscribe,
                Handle,
                owner.Options.RequestTimeout,
                cancellationToken,
                line => Address(line, characteristic)).ConfigureAwait(false);
        }

        /// <summary>Asks the bridge to close the link and waits for it; never throws. <see cref="Disconnected"/> follows (LocalRequest).</summary>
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
                await owner.SendRequestAsync(
                    BridgeProtocol.Ops.Disconnect,
                    Handle,
                    owner.Options.RequestTimeout,
                    CancellationToken.None,
                    null).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The link is gone either way: the bridge closed it, or the bridge itself is gone.
            }

            owner.Forget(this);
            OnLinkDown(BleDisconnectReason.LocalRequest);
        }

        public override string ToString()
        {
            return (Name ?? PlatformId) + " (bridge connection " + Handle + ")";
        }

        internal void OnNotification(BleUuid service, BleUuid characteristic, byte[] value)
        {
            Action<byte[]>? callback;
            lock (gate)
            {
                if (linkDown || !subscriptions.TryGetValue(new CharacteristicKey(service, characteristic), out callback))
                {
                    return;
                }
            }

            callback(value);
        }

        /// <summary>The link is down (event from the bridge, local disconnect, bridge exit): raises <see cref="Disconnected"/> once.</summary>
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

        private static BridgeLineWriter Address(BridgeLineWriter line, GattCharacteristic characteristic)
        {
            return line.Uuid("service", characteristic.ServiceUuid).Uuid("characteristic", characteristic.Uuid);
        }

        private static void Require(GattCharacteristic characteristic)
        {
            if (characteristic == null)
            {
                throw new ArgumentNullException(nameof(characteristic));
            }
        }

        private static BridgeException Malformed(string op)
        {
            return new BridgeException(BridgeProtocol.Errors.Internal, "Malformed answer from the BLE bridge to " + op + ".");
        }

        private BridgeException Closed()
        {
            return new BridgeException(BridgeProtocol.Errors.NotConnected, "The link to " + PlatformId + " is closed.");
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
            private readonly BleUuid service;
            private readonly BleUuid characteristic;

            public CharacteristicKey(BleUuid service, BleUuid characteristic)
            {
                this.service = service;
                this.characteristic = characteristic;
            }

            public bool Equals(CharacteristicKey other)
            {
                return service == other.service && characteristic == other.characteristic;
            }

            public override bool Equals(object? obj)
            {
                return obj is CharacteristicKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                return (service.GetHashCode() * 397) ^ characteristic.GetHashCode();
            }
        }
    }
}
