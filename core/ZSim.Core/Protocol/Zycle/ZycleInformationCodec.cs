#nullable enable
using System;
using System.Buffers.Binary;

namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// Decoder for the Zycle Information characteristic (DB6D0001-...): power u16, cadence u16, odometer u32,
    /// mode u8, parameter 1 u8, parameter 2 u8, balance u16 (0.1 %), smoothness u16 (0.1 %), all big-endian.
    /// </summary>
    public static class ZycleInformationCodec
    {
        public const string CharacteristicUuid = ZycleUuids.Information;

        public const int WireLength = 15;

        /// <summary>Wire units per percent of balance and smoothness (resolution 0.1 %).</summary>
        public const double PercentUnits = 10.0;

        /// <summary>Decodes a frame or throws <see cref="ProtocolFormatException"/> when it is shorter than 15 octets.</summary>
        public static ZycleInformation Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out ZycleInformation information))
            {
                throw new ProtocolFormatException("Zycle Information: expected " + WireLength + " octets, got " + data.Length + ".");
            }

            return information;
        }

        /// <summary>Decodes a frame; false when it is shorter than 15 octets. Trailing octets are ignored.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out ZycleInformation information)
        {
            if (data.Length < WireLength)
            {
                information = default;
                return false;
            }

            information = new ZycleInformation(
                BinaryPrimitives.ReadUInt16BigEndian(data),
                BinaryPrimitives.ReadUInt16BigEndian(data.Slice(2)),
                BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4)),
                (ZycleBikeMode)data[8],
                data[9],
                data[10],
                BinaryPrimitives.ReadUInt16BigEndian(data.Slice(11)) / PercentUnits,
                BinaryPrimitives.ReadUInt16BigEndian(data.Slice(13)) / PercentUnits);
            return true;
        }
    }
}
