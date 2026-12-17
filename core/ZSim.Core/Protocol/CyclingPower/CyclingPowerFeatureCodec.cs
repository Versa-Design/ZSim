#nullable enable
using System;

namespace ZSim.Core.Protocol.CyclingPower
{
    /// <summary>
    /// Decoder for the Cycling Power Feature characteristic (0x2A65, read): one UINT32 bit set, little-endian,
    /// four octets (Cycling Power Service v1.1 section 3.1).
    /// The ZBike Infinity answers <c>0C 00 00 00</c>: wheel and crank revolution data.
    /// </summary>
    public static class CyclingPowerFeatureCodec
    {
        public const ushort CharacteristicUuid = CyclingPowerUuids.Feature;

        public const int WireLength = 4;

        /// <summary>Decodes a value or throws <see cref="ProtocolFormatException"/> when it is not four octets.</summary>
        public static CyclingPowerFeature Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out CyclingPowerFeature feature))
            {
                throw new ProtocolFormatException("Cycling Power Feature: expected " + WireLength + " octets, got " + data.Length + ".");
            }

            return feature;
        }

        /// <summary>Decodes a value; false unless it is exactly four octets.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out CyclingPowerFeature feature)
        {
            int offset = 0;
            if (data.Length != WireLength || !WireFormat.TryReadUInt32Le(data, ref offset, out uint raw))
            {
                feature = default;
                return false;
            }

            feature = new CyclingPowerFeature(raw);
            return true;
        }
    }
}
