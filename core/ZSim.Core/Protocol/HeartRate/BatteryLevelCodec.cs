#nullable enable
using System;

namespace ZSim.Core.Protocol.HeartRate
{
    /// <summary>Decoder for Battery Level (0x2A19, Battery Service v1.0): one UINT8, the charge in percent, 0-100.</summary>
    public static class BatteryLevelCodec
    {
        public const ushort CharacteristicUuid = BatteryUuids.BatteryLevel;

        public const int MaximumPercent = 100;

        /// <summary>Decodes a value or throws <see cref="ProtocolFormatException"/>.</summary>
        public static int Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out int percent))
            {
                throw new ProtocolFormatException("Battery Level: expected one octet of 0-100, got " + data.Length + " octets.");
            }

            return percent;
        }

        /// <summary>Decodes a value; false when it is empty or above 100 (values 101-255 are prohibited). Trailing octets are ignored.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out int percent)
        {
            if (data.Length < 1 || data[0] > MaximumPercent)
            {
                percent = 0;
                return false;
            }

            percent = data[0];
            return true;
        }
    }
}
