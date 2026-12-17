#nullable enable
using System;
using System.Globalization;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    /// <summary>Byte-level helpers for the FIT tests; they deliberately do not use the encoder under test.</summary>
    internal static class FitTestBytes
    {
        /// <summary>Parses "AA BB 0C" style hex (spaces optional).</summary>
        public static byte[] Hex(string hex)
        {
            string compact = hex.Replace(" ", string.Empty).Replace("\n", string.Empty).Replace("\r", string.Empty);
            var bytes = new byte[compact.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = byte.Parse(compact.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }

            return bytes;
        }

        /// <summary>Wraps already-assembled records in a header (12 or 14 bytes, ".FIT", sizes, CRCs) and the file CRC.</summary>
        public static byte[] File(byte[] records, bool header14 = true, byte protocol = 0x20, ushort profile = 21158, bool zeroHeaderCrc = false)
        {
            int headerSize = header14 ? 14 : 12;
            var file = new byte[headerSize + records.Length + 2];
            file[0] = (byte)headerSize;
            file[1] = protocol;
            file[2] = (byte)(profile & 0xFF);
            file[3] = (byte)(profile >> 8);
            uint size = (uint)records.Length;
            file[4] = (byte)(size & 0xFF);
            file[5] = (byte)((size >> 8) & 0xFF);
            file[6] = (byte)((size >> 16) & 0xFF);
            file[7] = (byte)(size >> 24);
            file[8] = (byte)'.';
            file[9] = (byte)'F';
            file[10] = (byte)'I';
            file[11] = (byte)'T';
            if (header14 && !zeroHeaderCrc)
            {
                ushort headerCrc = FitCrc.Compute(new ReadOnlySpan<byte>(file, 0, 12));
                file[12] = (byte)(headerCrc & 0xFF);
                file[13] = (byte)(headerCrc >> 8);
            }

            Buffer.BlockCopy(records, 0, file, headerSize, records.Length);
            Seal(file);
            return file;
        }

        /// <summary>Recomputes the file CRC (the last two bytes) after a test edited the file.</summary>
        public static void Seal(byte[] file)
        {
            ushort crc = FitCrc.Compute(new ReadOnlySpan<byte>(file, 0, file.Length - 2));
            file[file.Length - 2] = (byte)(crc & 0xFF);
            file[file.Length - 1] = (byte)(crc >> 8);
        }

        public static byte[] Concat(params byte[][] parts)
        {
            int total = 0;
            foreach (byte[] part in parts)
            {
                total += part.Length;
            }

            var all = new byte[total];
            int at = 0;
            foreach (byte[] part in parts)
            {
                Buffer.BlockCopy(part, 0, all, at, part.Length);
                at += part.Length;
            }

            return all;
        }

        public static int IndexOf(byte[] haystack, byte[] needle)
        {
            for (int i = 0; i + needle.Length <= haystack.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
