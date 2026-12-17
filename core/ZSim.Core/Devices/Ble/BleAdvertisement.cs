#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ZSim.Core.Devices.Ble
{
    /// <summary>Service data of one service in an advertisement (AD type 0x16 and its 32/128-bit variants).</summary>
    public readonly struct BleServiceData
    {
        public BleServiceData(BleUuid uuid, byte[] data)
        {
            Uuid = uuid;
            Data = (data ?? throw new ArgumentNullException(nameof(data))).ToArray();
        }

        public BleUuid Uuid { get; }

        public ReadOnlyMemory<byte> Data { get; }
    }

    /// <summary>
    /// One advertisement (merged with its scan response) as the platform layer reports it. <see cref="PlatformId"/>
    /// is what the platform connects by: the Bluetooth address on Android and Windows, the peripheral identifier on iOS
    /// (iOS and Web Bluetooth do not expose the address; public guide section 9).
    /// </summary>
    public sealed class BleAdvertisement
    {
        public BleAdvertisement(
            string platformId,
            string? localName,
            IEnumerable<BleUuid>? serviceUuids,
            IEnumerable<BleServiceData>? serviceData,
            int rssi)
        {
            if (string.IsNullOrEmpty(platformId))
            {
                throw new ArgumentException("A platform identifier is required.", nameof(platformId));
            }

            PlatformId = platformId;
            LocalName = localName;
            ServiceUuids = serviceUuids == null ? Array.Empty<BleUuid>() : serviceUuids.ToArray();
            ServiceData = serviceData == null ? Array.Empty<BleServiceData>() : serviceData.ToArray();
            Rssi = rssi;
        }

        public string PlatformId { get; }

        /// <summary>Complete (or shortened) local name; null when the advertisement has none.</summary>
        public string? LocalName { get; }

        public IReadOnlyList<BleUuid> ServiceUuids { get; }

        public IReadOnlyList<BleServiceData> ServiceData { get; }

        /// <summary>Received signal strength in dBm.</summary>
        public int Rssi { get; }

        public bool HasService(BleUuid uuid)
        {
            for (int i = 0; i < ServiceUuids.Count; i++)
            {
                if (ServiceUuids[i] == uuid)
                {
                    return true;
                }
            }

            return false;
        }

        public bool TryGetServiceData(BleUuid uuid, out ReadOnlyMemory<byte> data)
        {
            for (int i = 0; i < ServiceData.Count; i++)
            {
                if (ServiceData[i].Uuid == uuid)
                {
                    data = ServiceData[i].Data;
                    return true;
                }
            }

            data = ReadOnlyMemory<byte>.Empty;
            return false;
        }

        public override string ToString()
        {
            return (LocalName ?? "(no name)") + " [" + PlatformId + "] " + Rssi + " dBm";
        }
    }

    /// <summary>
    /// What to scan for. An advertisement matches when it lists any of <see cref="ServiceUuids"/> or carries any of
    /// <see cref="Names"/> (an empty filter matches everything). Platforms may filter more loosely; the core
    /// re-checks every advertisement with <see cref="Matches"/>.
    /// </summary>
    public sealed class BleScanFilter
    {
        public BleScanFilter(IEnumerable<BleUuid>? serviceUuids, IEnumerable<string>? names)
        {
            ServiceUuids = serviceUuids == null ? Array.Empty<BleUuid>() : serviceUuids.ToArray();
            Names = names == null ? Array.Empty<string>() : names.ToArray();
        }

        public IReadOnlyList<BleUuid> ServiceUuids { get; }

        public IReadOnlyList<string> Names { get; }

        public bool Matches(BleAdvertisement advertisement)
        {
            if (advertisement == null)
            {
                throw new ArgumentNullException(nameof(advertisement));
            }

            if (ServiceUuids.Count == 0 && Names.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < ServiceUuids.Count; i++)
            {
                if (advertisement.HasService(ServiceUuids[i]))
                {
                    return true;
                }
            }

            for (int i = 0; i < Names.Count; i++)
            {
                if (string.Equals(advertisement.LocalName, Names[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
