#nullable enable
using System;

namespace ZSim.Core.Fit
{
    /// <summary>
    /// The CRC-16 of the FIT file format (FIT Protocol specification, "CRC"): polynomial 0x8005 (0xA001 reflected),
    /// initial value 0, no final XOR, i.e. CRC-16/ARC, computed one nibble at a time with the 16-entry table of the
    /// specification. A CRC taken over data followed by its own CRC (little-endian) is therefore 0.
    /// </summary>
    public static class FitCrc
    {
        private static readonly ushort[] Table =
        {
            0x0000, 0xCC01, 0xD801, 0x1400, 0xF001, 0x3C00, 0x2800, 0xE401,
            0xA001, 0x6C00, 0x7800, 0xB401, 0x5000, 0x9C01, 0x8801, 0x4400,
        };

        /// <summary>Folds one byte into a running CRC (the specification's FitCRC_Get16).</summary>
        public static ushort Update(ushort crc, byte value)
        {
            // Lower four bits of the byte first, then the upper four bits.
            int tmp = Table[crc & 0xF];
            int next = (crc >> 4) & 0x0FFF;
            next = next ^ tmp ^ Table[value & 0xF];

            tmp = Table[next & 0xF];
            next = (next >> 4) & 0x0FFF;
            next = next ^ tmp ^ Table[(value >> 4) & 0xF];
            return (ushort)next;
        }

        /// <summary>CRC of a block of bytes, starting from 0.</summary>
        public static ushort Compute(ReadOnlySpan<byte> data)
        {
            return Compute(data, 0);
        }

        /// <summary>CRC of a block of bytes, continuing from the running value <paramref name="crc"/>.</summary>
        public static ushort Compute(ReadOnlySpan<byte> data, ushort crc)
        {
            for (int i = 0; i < data.Length; i++)
            {
                crc = Update(crc, data[i]);
            }

            return crc;
        }
    }
}
