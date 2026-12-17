#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace ZSim.Core.Devices.Ble
{
    /// <summary>Characteristic properties octet (Bluetooth Core, Vol 3 Part G, 3.3.1.1).</summary>
    [Flags]
    public enum GattCharacteristicProperties : byte
    {
        None = 0,
        Broadcast = 0x01,
        Read = 0x02,
        WriteWithoutResponse = 0x04,
        Write = 0x08,
        Notify = 0x10,
        Indicate = 0x20,
        AuthenticatedSignedWrites = 0x40,
        ExtendedProperties = 0x80,
    }

    /// <summary>
    /// A discovered characteristic. <see cref="PlatformHandle"/> is opaque to the core: the platform layer may keep its
    /// native object there to find it again when the core reads, writes or subscribes.
    /// </summary>
    public sealed class GattCharacteristic
    {
        public GattCharacteristic(BleUuid serviceUuid, BleUuid uuid, GattCharacteristicProperties properties, object? platformHandle = null)
        {
            ServiceUuid = serviceUuid;
            Uuid = uuid;
            Properties = properties;
            PlatformHandle = platformHandle;
        }

        public BleUuid ServiceUuid { get; }

        public BleUuid Uuid { get; }

        public GattCharacteristicProperties Properties { get; }

        public object? PlatformHandle { get; }

        public bool CanRead
        {
            get { return (Properties & GattCharacteristicProperties.Read) != 0; }
        }

        public bool CanNotify
        {
            get { return (Properties & GattCharacteristicProperties.Notify) != 0; }
        }

        public bool CanIndicate
        {
            get { return (Properties & GattCharacteristicProperties.Indicate) != 0; }
        }

        public override string ToString()
        {
            return Uuid.ToShortString();
        }
    }

    /// <summary>A discovered primary service and its characteristics.</summary>
    public sealed class GattService
    {
        public GattService(BleUuid uuid, IEnumerable<GattCharacteristic> characteristics)
        {
            Uuid = uuid;
            Characteristics = (characteristics ?? throw new ArgumentNullException(nameof(characteristics))).ToArray();
        }

        public BleUuid Uuid { get; }

        public IReadOnlyList<GattCharacteristic> Characteristics { get; }

        /// <summary>The first characteristic with that UUID, or null.</summary>
        public GattCharacteristic? Find(BleUuid characteristicUuid)
        {
            for (int i = 0; i < Characteristics.Count; i++)
            {
                if (Characteristics[i].Uuid == characteristicUuid)
                {
                    return Characteristics[i];
                }
            }

            return null;
        }

        public override string ToString()
        {
            return Uuid.ToShortString() + " (" + Characteristics.Count + " characteristics)";
        }
    }

    /// <summary>What service discovery returned, searchable by UUID.</summary>
    public sealed class GattServiceCollection : IReadOnlyList<GattService>
    {
        public static readonly GattServiceCollection Empty = new GattServiceCollection(Array.Empty<GattService>());

        private readonly GattService[] services;

        public GattServiceCollection(IEnumerable<GattService> services)
        {
            this.services = (services ?? throw new ArgumentNullException(nameof(services))).ToArray();
        }

        public int Count
        {
            get { return services.Length; }
        }

        public GattService this[int index]
        {
            get { return services[index]; }
        }

        public bool Contains(BleUuid serviceUuid)
        {
            return Find(serviceUuid) != null;
        }

        /// <summary>The first service with that UUID, or null.</summary>
        public GattService? Find(BleUuid serviceUuid)
        {
            for (int i = 0; i < services.Length; i++)
            {
                if (services[i].Uuid == serviceUuid)
                {
                    return services[i];
                }
            }

            return null;
        }

        /// <summary>The characteristic <paramref name="characteristicUuid"/> of service <paramref name="serviceUuid"/>, or null.</summary>
        public GattCharacteristic? FindCharacteristic(BleUuid serviceUuid, BleUuid characteristicUuid)
        {
            return Find(serviceUuid)?.Find(characteristicUuid);
        }

        public IEnumerator<GattService> GetEnumerator()
        {
            return ((IEnumerable<GattService>)services).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
