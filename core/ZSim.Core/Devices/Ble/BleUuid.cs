#nullable enable
using System;
using System.Buffers.Binary;
using System.Globalization;

namespace ZSim.Core.Devices.Ble
{
    /// <summary>
    /// A Bluetooth attribute UUID. 16- and 32-bit SIG aliases are expanded on the Bluetooth Base UUID
    /// <c>0000xxxx-0000-1000-8000-00805F9B34FB</c>, so <c>0x2AD2</c> and its 128-bit form compare equal. This is how
    /// the platform layer and the core name services and characteristics; the protocol constants stay in their
    /// codecs (<c>FtmsUuids</c>, <c>ZycleUuids</c>, ...).
    /// </summary>
    public readonly struct BleUuid : IEquatable<BleUuid>
    {
        private readonly Guid value;

        public BleUuid(Guid value)
        {
            this.value = value;
        }

        /// <summary>Expands a 16-bit SIG alias such as 0x2AD2.</summary>
        public static BleUuid FromUInt16(ushort uuid16)
        {
            return FromUInt32(uuid16);
        }

        /// <summary>Expands a 32-bit SIG alias.</summary>
        public static BleUuid FromUInt32(uint uuid32)
        {
            return new BleUuid(new Guid(unchecked((int)uuid32), 0x0000, 0x1000, 0x80, 0x00, 0x00, 0x80, 0x5F, 0x9B, 0x34, 0xFB));
        }

        /// <summary>Parses "2AD2", "0x2AD2", an 8-digit 32-bit alias or a 128-bit UUID; throws <see cref="FormatException"/> otherwise.</summary>
        public static BleUuid Parse(string text)
        {
            if (!TryParse(text, out BleUuid uuid))
            {
                throw new FormatException("'" + text + "' is not a Bluetooth UUID.");
            }

            return uuid;
        }

        /// <summary>Parses like <see cref="Parse"/>; false instead of throwing.</summary>
        public static bool TryParse(string? text, out BleUuid uuid)
        {
            uuid = default;
            if (text == null)
            {
                return false;
            }

            string trimmed = text.Trim();
            string digits = trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? trimmed.Substring(2) : trimmed;
            if ((digits.Length == 4 || digits.Length == 8)
                && uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint alias))
            {
                uuid = FromUInt32(alias);
                return true;
            }

            if (Guid.TryParse(trimmed, out Guid guid))
            {
                uuid = new BleUuid(guid);
                return true;
            }

            return false;
        }

        public static bool operator ==(BleUuid left, BleUuid right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(BleUuid left, BleUuid right)
        {
            return !left.Equals(right);
        }

        public Guid ToGuid()
        {
            return value;
        }

        /// <summary>True when this is a 16-bit SIG UUID (on the Bluetooth Base UUID); <paramref name="uuid16"/> is then its alias.</summary>
        public bool TryGetUInt16(out ushort uuid16)
        {
            Span<byte> bytes = stackalloc byte[16];
            uuid16 = 0;
            if (!value.TryWriteBytes(bytes))
            {
                return false;
            }

            // Guid layout: the first field little-endian in octets 0-3.
            uint first = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            if (first > ushort.MaxValue || FromUInt32(first).value != value)
            {
                return false;
            }

            uuid16 = (ushort)first;
            return true;
        }

        public bool Equals(BleUuid other)
        {
            return value.Equals(other.value);
        }

        public override bool Equals(object? obj)
        {
            return obj is BleUuid other && Equals(other);
        }

        public override int GetHashCode()
        {
            return value.GetHashCode();
        }

        /// <summary>The 128-bit form, lower case: "00002ad2-0000-1000-8000-00805f9b34fb".</summary>
        public override string ToString()
        {
            return value.ToString("D");
        }

        /// <summary>For logs: "2ad2" for a 16-bit SIG UUID, the 128-bit form otherwise.</summary>
        public string ToShortString()
        {
            return TryGetUInt16(out ushort alias) ? alias.ToString("x4", CultureInfo.InvariantCulture) : ToString();
        }
    }
}
