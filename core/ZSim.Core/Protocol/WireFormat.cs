#nullable enable
using System;
using System.Buffers.Binary;

namespace ZSim.Core.Protocol
{
    /// <summary>
    /// Bounds-checked cursor reads over a BLE attribute value. FTMS and Cycling Power are little-endian;
    /// the Zycle service is big-endian.
    /// </summary>
    internal static class WireFormat
    {
        public static bool TryReadUInt8(ReadOnlySpan<byte> data, ref int offset, out byte value)
        {
            if (data.Length - offset < 1)
            {
                value = 0;
                return false;
            }

            value = data[offset];
            offset += 1;
            return true;
        }

        public static bool TryReadUInt16Le(ReadOnlySpan<byte> data, ref int offset, out ushort value)
        {
            if (data.Length - offset < 2)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset));
            offset += 2;
            return true;
        }

        public static bool TryReadInt16Le(ReadOnlySpan<byte> data, ref int offset, out short value)
        {
            if (data.Length - offset < 2)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(offset));
            offset += 2;
            return true;
        }

        public static bool TryReadUInt24Le(ReadOnlySpan<byte> data, ref int offset, out int value)
        {
            if (data.Length - offset < 3)
            {
                value = 0;
                return false;
            }

            value = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
            offset += 3;
            return true;
        }

        public static bool TryReadUInt32Le(ReadOnlySpan<byte> data, ref int offset, out uint value)
        {
            if (data.Length - offset < 4)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset));
            offset += 4;
            return true;
        }
    }
}
