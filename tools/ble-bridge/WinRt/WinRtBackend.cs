using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Radios;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;

namespace ZSim.BleBridge.WinRt
{
    /// <summary>
    /// The Windows Runtime behind <see cref="BridgeServer"/>: the default Bluetooth adapter and its radio,
    /// <see cref="BluetoothLEAdvertisementWatcher"/> in active mode (advertisement and scan response merged per address),
    /// and <see cref="BluetoothLEDevice.FromBluetoothAddressAsync(ulong, BluetoothAddressType)"/> for connecting. Works
    /// unpackaged and without admin rights; nothing here opens a socket.
    /// </summary>
    internal sealed class WinRtBackend : IBridgeBackend
    {
        private readonly Func<long> timestamp;
        private readonly Action<string, string, int> log;
        private readonly ConcurrentDictionary<ulong, BluetoothAddressType> addressTypes = new ConcurrentDictionary<ulong, BluetoothAddressType>();
        private readonly object radioGate = new object();
        private Radio? watchedRadio;

        public WinRtBackend(Func<long> timestamp, Action<string, string, int> log)
        {
            this.timestamp = timestamp;
            this.log = log;
        }

        public async Task<BridgeRadioState> GetRadioStateAsync(CancellationToken cancellationToken)
        {
            BluetoothAdapter? adapter = await BluetoothAdapter.GetDefaultAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (adapter == null || !adapter.IsLowEnergySupported || !adapter.IsCentralRoleSupported)
            {
                return BridgeRadioState.Unavailable;
            }

            Radio? radio = await adapter.GetRadioAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (radio == null)
            {
                return BridgeRadioState.Unknown;
            }

            WatchRadio(radio);
            return ToState(radio.State);
        }

        public IDisposable StartScan(Action<BridgeAdvertisement> onAdvertisement, Action<string> onStopped)
        {
            var scan = new AdvertisementScan(this, onAdvertisement, onStopped);
            scan.Start();
            return scan;
        }

        public async Task<IBridgeDevice> ConnectAsync(string address, TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (!BridgeProtocol.TryParseAddress(address, out ulong value))
            {
                throw new BridgeException(BridgeProtocol.Errors.BadRequest, "'" + address + "' is not a Bluetooth address.");
            }

            BluetoothLEDevice? device = await OpenDeviceAsync(value, cancellationToken).ConfigureAwait(false);
            if (device == null)
            {
                // Windows resolves an address it has seen advertising; wait for the bike to advertise, then try again.
                log(BridgeProtocol.Levels.Info, address + " is not known to Windows yet; waiting for it to advertise.", 0);
                await WaitForAdvertisementAsync(value, cancellationToken).ConfigureAwait(false);
                device = await OpenDeviceAsync(value, cancellationToken).ConfigureAwait(false)
                    ?? throw new BridgeException(BridgeProtocol.Errors.NotFound, "Windows cannot open " + address + " although it advertises.");
            }

            var connection = new WinRtDevice(device, address, timestamp, log);
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                await connection.DisconnectAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static BridgeRadioState ToState(RadioState state)
        {
            switch (state)
            {
                case RadioState.On:
                    return BridgeRadioState.On;
                case RadioState.Off:
                case RadioState.Disabled:
                    return BridgeRadioState.Off;
                default:
                    return BridgeRadioState.Unknown;
            }
        }

        private static string? AddressTypeName(BluetoothAddressType type)
        {
            switch (type)
            {
                case BluetoothAddressType.Public:
                    return "public";
                case BluetoothAddressType.Random:
                    return "random";
                default:
                    return null;
            }
        }

        private void WatchRadio(Radio radio)
        {
            lock (radioGate)
            {
                if (watchedRadio != null)
                {
                    return;
                }

                watchedRadio = radio;
            }

            radio.StateChanged += (sender, args) =>
                log(sender.State == RadioState.On ? BridgeProtocol.Levels.Info : BridgeProtocol.Levels.Warning, "The Bluetooth radio is now " + sender.State + ".", 0);
        }

        private async Task<BluetoothLEDevice?> OpenDeviceAsync(ulong address, CancellationToken cancellationToken)
        {
            if (addressTypes.TryGetValue(address, out BluetoothAddressType type) && type != BluetoothAddressType.Unspecified)
            {
                return await BluetoothLEDevice.FromBluetoothAddressAsync(address, type).AsTask(cancellationToken).ConfigureAwait(false);
            }

            return await BluetoothLEDevice.FromBluetoothAddressAsync(address).AsTask(cancellationToken).ConfigureAwait(false);
        }

        private async Task WaitForAdvertisementAsync(ulong address, CancellationToken cancellationToken)
        {
            var seen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
            watcher.Received += (sender, args) =>
            {
                if (args.BluetoothAddress == address)
                {
                    addressTypes[address] = args.BluetoothAddressType;
                    seen.TrySetResult(true);
                }
            };
            watcher.Stopped += (sender, args) =>
            {
                if (args.Error != BluetoothError.Success)
                {
                    seen.TrySetException(new BridgeException(BridgeProtocol.Errors.RadioOff, "The scan for the device stopped: " + args.Error + "."));
                }
            };
            using (cancellationToken.Register(() => seen.TrySetCanceled(cancellationToken)))
            {
                watcher.Start();
                try
                {
                    await seen.Task.ConfigureAwait(false);
                }
                finally
                {
                    watcher.Stop();
                }
            }
        }

        /// <summary>One OS scan; disposing it stops the watcher.</summary>
        private sealed class AdvertisementScan : IDisposable
        {
            private const int PruneEvery = 2048;
            private static readonly long ForgetAfterUs = 120L * 1_000_000;

            private readonly WinRtBackend owner;
            private readonly Action<BridgeAdvertisement> onAdvertisement;
            private readonly Action<string> onStopped;
            private readonly BluetoothLEAdvertisementWatcher watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            private readonly Dictionary<ulong, Merged> merged = new Dictionary<ulong, Merged>();
            private int received;
            private int stopped;

            public AdvertisementScan(WinRtBackend owner, Action<BridgeAdvertisement> onAdvertisement, Action<string> onStopped)
            {
                this.owner = owner;
                this.onAdvertisement = onAdvertisement;
                this.onStopped = onStopped;
            }

            public void Start()
            {
                watcher.Received += OnReceived;
                watcher.Stopped += OnStopped;
                watcher.Start();
                if (watcher.Status == BluetoothLEAdvertisementWatcherStatus.Aborted)
                {
                    Dispose();
                    throw new BridgeException(BridgeProtocol.Errors.RadioOff, "Windows aborted the scan at once (is Bluetooth switched on?).");
                }
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref stopped, 1) != 0)
                {
                    return;
                }

                watcher.Received -= OnReceived;
                watcher.Stopped -= OnStopped;
                try
                {
                    watcher.Stop();
                }
                catch (Exception)
                {
                    // Already stopped or aborted by the stack.
                }
            }

            private static bool TryReadServiceData(BluetoothLEAdvertisementDataSection section, out BleServiceData serviceData)
            {
                serviceData = default;
                byte[] data = section.Data.ToArray();
                switch (section.DataType)
                {
                    case 0x16 when data.Length >= 2:
                        serviceData = new BleServiceData(BleUuid.FromUInt16(BinaryPrimitives.ReadUInt16LittleEndian(data)), data.AsSpan(2).ToArray());
                        return true;
                    case 0x20 when data.Length >= 4:
                        serviceData = new BleServiceData(BleUuid.FromUInt32(BinaryPrimitives.ReadUInt32LittleEndian(data)), data.AsSpan(4).ToArray());
                        return true;
                    case 0x21 when data.Length >= 16:
                        byte[] bigEndian = data.AsSpan(0, 16).ToArray();
                        Array.Reverse(bigEndian);
                        serviceData = new BleServiceData(new BleUuid(new Guid(bigEndian, bigEndian: true)), data.AsSpan(16).ToArray());
                        return true;
                    default:
                        return false;
                }
            }

            private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
            {
                long now = owner.timestamp();
                if (Volatile.Read(ref stopped) != 0 || args.IsAnonymous || args.BluetoothAddress == 0)
                {
                    // An anonymous advertisement carries no address (Windows reports 00:00:00:00:00:00): nothing to connect to.
                    return;
                }

                BridgeAdvertisement advertisement;
                try
                {
                    lock (merged)
                    {
                        advertisement = Merge(args, now);
                        if (++received % PruneEvery == 0)
                        {
                            Prune(now);
                        }
                    }
                }
                catch (Exception exception)
                {
                    owner.log(BridgeProtocol.Levels.Debug, "Advertisement ignored: " + exception.Message, 0);
                    return;
                }

                if (args.BluetoothAddressType != BluetoothAddressType.Unspecified)
                {
                    owner.addressTypes[args.BluetoothAddress] = args.BluetoothAddressType;
                }

                onAdvertisement(advertisement);
            }

            private void OnStopped(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
            {
                if (Interlocked.Exchange(ref stopped, 1) != 0)
                {
                    return;
                }

                watcher.Received -= OnReceived;
                watcher.Stopped -= OnStopped;
                onStopped(GattErrors.CamelCase(args.Error.ToString()));
            }

            private BridgeAdvertisement Merge(BluetoothLEAdvertisementReceivedEventArgs args, long now)
            {
                if (!merged.TryGetValue(args.BluetoothAddress, out Merged? entry))
                {
                    entry = new Merged();
                    merged[args.BluetoothAddress] = entry;
                }

                entry.LastSeenUs = now;
                BluetoothLEAdvertisement content = args.Advertisement;
                if (!string.IsNullOrEmpty(content.LocalName))
                {
                    entry.Name = content.LocalName;
                }

                foreach (Guid uuid in content.ServiceUuids)
                {
                    var service = new BleUuid(uuid);
                    if (!entry.Services.Contains(service))
                    {
                        entry.Services.Add(service);
                    }
                }

                foreach (BluetoothLEAdvertisementDataSection section in content.DataSections)
                {
                    if (section.DataType == 0x19 && section.Data.Length >= 2)
                    {
                        entry.Appearance = BinaryPrimitives.ReadUInt16LittleEndian(section.Data.ToArray());
                    }
                    else if (TryReadServiceData(section, out BleServiceData serviceData))
                    {
                        entry.ServiceData[serviceData.Uuid] = serviceData;
                    }
                }

                foreach (BluetoothLEManufacturerData manufacturer in content.ManufacturerData)
                {
                    entry.Manufacturer[manufacturer.CompanyId] = new BridgeManufacturerData(manufacturer.CompanyId, manufacturer.Data.ToArray());
                }

                if (args.AdvertisementType != BluetoothLEAdvertisementType.ScanResponse)
                {
                    entry.Connectable = args.IsConnectable;
                }

                string? type = AddressTypeName(args.BluetoothAddressType);
                if (type != null)
                {
                    entry.AddressType = type;
                }

                return new BridgeAdvertisement(
                    BridgeProtocol.FormatAddress(args.BluetoothAddress),
                    entry.AddressType,
                    entry.Name,
                    args.RawSignalStrengthInDBm,
                    entry.Services,
                    entry.ServiceData.Values,
                    entry.Manufacturer.Values,
                    entry.Appearance,
                    entry.Connectable,
                    now);
            }

            private void Prune(long now)
            {
                foreach (ulong stale in merged.Where(pair => now - pair.Value.LastSeenUs > ForgetAfterUs).Select(pair => pair.Key).ToList())
                {
                    merged.Remove(stale);
                }
            }

            private sealed class Merged
            {
                public string? Name { get; set; }

                public string? AddressType { get; set; }

                public List<BleUuid> Services { get; } = new List<BleUuid>();

                public Dictionary<BleUuid, BleServiceData> ServiceData { get; } = new Dictionary<BleUuid, BleServiceData>();

                public SortedDictionary<ushort, BridgeManufacturerData> Manufacturer { get; } = new SortedDictionary<ushort, BridgeManufacturerData>();

                public int? Appearance { get; set; }

                public bool? Connectable { get; set; }

                public long LastSeenUs { get; set; }
            }
        }
    }
}
