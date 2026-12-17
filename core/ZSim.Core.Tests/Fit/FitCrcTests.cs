#nullable enable
using System;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    [TestFixture]
    public class FitCrcTests
    {
        /// <summary>
        /// Bit-by-bit CRC-16/ARC (reflected polynomial 0xA001, initial value 0, no final XOR): the definition the
        /// specification's nibble table is derived from, used as an independent oracle.
        /// </summary>
        private static ushort Bitwise(byte[] data)
        {
            int crc = 0;
            foreach (byte b in data)
            {
                crc ^= b;
                for (int i = 0; i < 8; i++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xA001 : crc >> 1;
                }
            }

            return (ushort)crc;
        }

        private static byte[] Pseudorandom(int length, uint seed)
        {
            // A fixed linear congruential generator, so the data does not depend on the runtime's Random.
            var bytes = new byte[length];
            uint x = seed;
            for (int i = 0; i < length; i++)
            {
                x = unchecked((x * 1664525u) + 1013904223u);
                bytes[i] = (byte)(x >> 24);
            }

            return bytes;
        }

        [Test]
        public void MatchesTheCatalogueCheckValueOfCrc16Arc()
        {
            // CRC-16/ARC "check" value: the CRC of the ASCII string "123456789" is 0xBB3D. The FIT CRC is CRC-16/ARC.
            Assert.That(FitCrc.Compute(Encoding.ASCII.GetBytes("123456789")), Is.EqualTo((ushort)0xBB3D));
        }

        [Test]
        public void TheCrcOfNothingIsZero()
        {
            Assert.That(FitCrc.Compute(ReadOnlySpan<byte>.Empty), Is.EqualTo((ushort)0));
        }

        [TestCase((byte)0x00, (ushort)0x0000)]
        [TestCase((byte)0x01, (ushort)0xC0C1)]
        [TestCase((byte)0x02, (ushort)0xC181)]
        [TestCase((byte)0x03, (ushort)0x0140)]
        [TestCase((byte)0x80, (ushort)0xA001)]
        [TestCase((byte)0xFF, (ushort)0x4040)]
        public void SingleBytesMatchTheStandardCrc16Table(byte value, ushort expected)
        {
            // With an initial value of 0 the CRC of one byte is the entry of the usual 256-entry CRC-16 table.
            Assert.That(FitCrc.Compute(new[] { value }), Is.EqualTo(expected));
        }

        [Test]
        public void TheNibbleTableAgreesWithTheBitwiseDefinitionForEveryByte()
        {
            for (int value = 0; value < 256; value++)
            {
                byte[] one = { (byte)value };
                Assert.That(FitCrc.Compute(one), Is.EqualTo(Bitwise(one)), "byte " + value);
            }
        }

        [TestCase(1, 1u)]
        [TestCase(2, 2u)]
        [TestCase(13, 3u)]
        [TestCase(100, 4u)]
        [TestCase(4096, 5u)]
        [TestCase(65537, 6u)]
        public void TheNibbleTableAgreesWithTheBitwiseDefinitionOnPseudorandomData(int length, uint seed)
        {
            byte[] data = Pseudorandom(length, seed);
            Assert.That(FitCrc.Compute(data), Is.EqualTo(Bitwise(data)));
        }

        [Test]
        public void ContinuingFromARunningValueEqualsComputingInOnePass()
        {
            byte[] data = Pseudorandom(1000, 99);
            ushort first = FitCrc.Compute(new ReadOnlySpan<byte>(data, 0, 417));
            ushort both = FitCrc.Compute(new ReadOnlySpan<byte>(data, 417, 583), first);

            Assert.That(both, Is.EqualTo(FitCrc.Compute(data)));
        }

        [Test]
        public void UpdateFoldsOneByteAtATime()
        {
            byte[] data = Pseudorandom(257, 7);
            ushort crc = 0;
            foreach (byte b in data)
            {
                crc = FitCrc.Update(crc, b);
            }

            Assert.That(crc, Is.EqualTo(FitCrc.Compute(data)));
        }

        [Test]
        public void TheCrcOfDataFollowedByItsOwnCrcInLittleEndianIsZero()
        {
            byte[] data = Pseudorandom(333, 11);
            ushort crc = FitCrc.Compute(data);
            byte[] withCrc = new byte[data.Length + 2];
            Buffer.BlockCopy(data, 0, withCrc, 0, data.Length);
            withCrc[data.Length] = (byte)(crc & 0xFF);
            withCrc[data.Length + 1] = (byte)(crc >> 8);

            Assert.That(FitCrc.Compute(withCrc), Is.EqualTo((ushort)0));
        }
    }
}
