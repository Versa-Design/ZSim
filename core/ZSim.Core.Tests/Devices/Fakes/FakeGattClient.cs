#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Tests.Devices.Fakes
{
    /// <summary>Monotonic clock the test moves by hand.</summary>
    public sealed class ManualClock : IClock
    {
        public TimeSpan Now { get; private set; }

        public void Advance(TimeSpan delta)
        {
            Now += delta;
        }
    }

    /// <summary>
    /// Scripted GATT client: a fixed database, values to read, a write hook through which an emulator answers, a log of
    /// every operation ("read 2ad6", "write 2ad9 05 FA 00", "subscribe db6d0005 notify", ...) and holds that keep a chosen
    /// operation pending until the test releases or fails it. Tasks complete synchronously unless held.
    /// </summary>
    public sealed class FakeGattClient : IGattClient
    {
        private readonly Dictionary<BleUuid, Subscription> subscriptions = new Dictionary<BleUuid, Subscription>();
        private readonly List<Hold> holds = new List<Hold>();

        public FakeGattClient(string platformId, IEnumerable<GattService> services, int maxMtu = 185)
        {
            PlatformId = platformId;
            Services = new GattServiceCollection(services);
            MaxMtu = maxMtu;
        }

        public event Action<BleDisconnectReason>? Disconnected;

        public string PlatformId { get; }

        public GattServiceCollection Services { get; }

        public int MaxMtu { get; }

        public List<string> Log { get; } = new List<string>();

        /// <summary>Every characteristic the client read, wrote or subscribed to.</summary>
        public HashSet<BleUuid> Touched { get; } = new HashSet<BleUuid>();

        public bool IsConnected { get; private set; } = true;

        public Dictionary<BleUuid, byte[]> ReadValues { get; } = new Dictionary<BleUuid, byte[]>();

        public HashSet<BleUuid> FailingReads { get; } = new HashSet<BleUuid>();

        /// <summary>Called on every write before its task completes; an emulator answers through <see cref="Notify"/>.</summary>
        public Action<GattCharacteristic, byte[], bool>? OnWrite { get; set; }

        public static string Short(BleUuid uuid)
        {
            return uuid.TryGetUInt16(out ushort alias) ? alias.ToString("x4") : uuid.ToString().Substring(0, 8);
        }

        public static string Hex(byte[] value)
        {
            return string.Join(" ", value.Select(b => b.ToString("X2")));
        }

        /// <summary>The next operation whose log line starts with <paramref name="prefix"/> stays pending until released.</summary>
        public Hold HoldNext(string prefix)
        {
            var hold = new Hold(prefix);
            holds.Add(hold);
            return hold;
        }

        public bool IsSubscribed(BleUuid characteristic)
        {
            return subscriptions.ContainsKey(characteristic);
        }

        public bool IsIndicating(BleUuid characteristic)
        {
            return subscriptions.TryGetValue(characteristic, out Subscription? subscription) && subscription.Indicate;
        }

        /// <summary>Delivers a notification or indication to the subscriber, if the link is up and the CCCD enabled.</summary>
        public void Notify(BleUuid characteristic, byte[] value)
        {
            if (IsConnected && subscriptions.TryGetValue(characteristic, out Subscription? subscription))
            {
                subscription.Callback((byte[])value.Clone());
            }
        }

        /// <summary>The peripheral vanished (supervision timeout).</summary>
        public void DropLink(BleDisconnectReason reason = BleDisconnectReason.LinkLoss)
        {
            if (!IsConnected)
            {
                return;
            }

            IsConnected = false;
            subscriptions.Clear();
            Log.Add("link down " + reason);
            Disconnected?.Invoke(reason);
        }

        public Task<int> RequestMtuAsync(int mtu, CancellationToken cancellationToken)
        {
            return Run("mtu " + mtu, () => Math.Min(mtu, MaxMtu));
        }

        public Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken)
        {
            return Run("discover", () => Services);
        }

        public Task<byte[]> ReadAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            Touched.Add(characteristic.Uuid);
            return Run("read " + Short(characteristic.Uuid), () =>
            {
                if (FailingReads.Contains(characteristic.Uuid))
                {
                    throw new InvalidOperationException("GATT read error.");
                }

                if (!ReadValues.TryGetValue(characteristic.Uuid, out byte[]? value))
                {
                    throw new InvalidOperationException("Read not permitted.");
                }

                return (byte[])value.Clone();
            });
        }

        public Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken)
        {
            Touched.Add(characteristic.Uuid);
            byte[] copy = (byte[])value.Clone();
            return Run("write " + Short(characteristic.Uuid) + " " + Hex(copy) + (withResponse ? string.Empty : " (no rsp)"), () =>
            {
                OnWrite?.Invoke(characteristic, copy, withResponse);
                return true;
            });
        }

        public Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[]> onValue, CancellationToken cancellationToken)
        {
            Touched.Add(characteristic.Uuid);
            return Run("subscribe " + Short(characteristic.Uuid) + (indicate ? " indicate" : " notify"), () =>
            {
                subscriptions[characteristic.Uuid] = new Subscription(indicate, onValue);
                return true;
            });
        }

        public Task UnsubscribeAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            Touched.Add(characteristic.Uuid);
            return Run("unsubscribe " + Short(characteristic.Uuid), () => subscriptions.Remove(characteristic.Uuid));
        }

        public Task DisconnectAsync()
        {
            Log.Add("disconnect");
            if (IsConnected)
            {
                IsConnected = false;
                subscriptions.Clear();
                Disconnected?.Invoke(BleDisconnectReason.LocalRequest);
            }

            return Task.CompletedTask;
        }

        private Task<T> Run<T>(string line, Func<T> action)
        {
            Log.Add(line);
            if (!IsConnected)
            {
                return Task.FromException<T>(new InvalidOperationException("Not connected."));
            }

            Hold? hold = holds.FirstOrDefault(candidate => line.StartsWith(candidate.Prefix, StringComparison.Ordinal));
            if (hold != null)
            {
                holds.Remove(hold);
                return hold.Arm(action);
            }

            try
            {
                return Task.FromResult(action());
            }
            catch (Exception exception)
            {
                return Task.FromException<T>(exception);
            }
        }

        /// <summary>An operation held pending by the test.</summary>
        public sealed class Hold
        {
            private Action? release;
            private Action<Exception>? fail;

            public Hold(string prefix)
            {
                Prefix = prefix;
            }

            public string Prefix { get; }

            /// <summary>True once the held operation was issued.</summary>
            public bool Reached { get; private set; }

            public void Release()
            {
                release?.Invoke();
            }

            public void Fail(Exception exception)
            {
                fail?.Invoke(exception);
            }

            internal Task<T> Arm<T>(Func<T> action)
            {
                Reached = true;
                var completion = new TaskCompletionSource<T>();
                release = () =>
                {
                    try
                    {
                        completion.TrySetResult(action());
                    }
                    catch (Exception exception)
                    {
                        completion.TrySetException(exception);
                    }
                };
                fail = exception => completion.TrySetException(exception);
                return completion.Task;
            }
        }

        private sealed class Subscription
        {
            public Subscription(bool indicate, Action<byte[]> callback)
            {
                Indicate = indicate;
                Callback = callback;
            }

            public bool Indicate { get; }

            public Action<byte[]> Callback { get; }
        }
    }

    /// <summary>Connector that hands out clients from a factory, records attempt times, and can fail or hang attempts.</summary>
    public sealed class FakeBleConnector : IBleConnector
    {
        private readonly IClock clock;
        private readonly Func<string, IGattClient> factory;

        public FakeBleConnector(IClock clock, Func<string, IGattClient> factory)
        {
            this.clock = clock;
            this.factory = factory;
        }

        public List<TimeSpan> AttemptTimes { get; } = new List<TimeSpan>();

        public int Attempts
        {
            get { return AttemptTimes.Count; }
        }

        /// <summary>While true every attempt fails at once ("peripheral not found").</summary>
        public bool FailAll { get; set; }

        /// <summary>The next attempt never completes unless cancelled.</summary>
        public bool HangNext { get; set; }

        public Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken)
        {
            AttemptTimes.Add(clock.Now);
            if (FailAll)
            {
                return Task.FromException<IGattClient>(new InvalidOperationException("Peripheral not found."));
            }

            if (HangNext)
            {
                HangNext = false;
                var pending = new TaskCompletionSource<IGattClient>();
                cancellationToken.Register(() => pending.TrySetCanceled());
                return pending.Task;
            }

            return Task.FromResult(factory(platformId));
        }
    }

    /// <summary>Scanner the test feeds advertisements into.</summary>
    public sealed class FakeBleScanner : IBleScanner
    {
        private Action<BleAdvertisement>? callback;

        public BleScanFilter? Filter { get; private set; }

        public int ActiveScans { get; private set; }

        public IDisposable StartScan(BleScanFilter filter, Action<BleAdvertisement> onAdvertisement)
        {
            Filter = filter;
            callback = onAdvertisement;
            ActiveScans++;
            return new Stopper(this);
        }

        public void Advertise(BleAdvertisement advertisement)
        {
            callback?.Invoke(advertisement);
        }

        private sealed class Stopper : IDisposable
        {
            private FakeBleScanner? owner;

            public Stopper(FakeBleScanner owner)
            {
                this.owner = owner;
            }

            public void Dispose()
            {
                if (owner != null)
                {
                    owner.ActiveScans--;
                    owner.callback = null;
                    owner = null;
                }
            }
        }
    }
}
