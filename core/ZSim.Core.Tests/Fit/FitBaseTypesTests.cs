#nullable enable
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    [TestFixture]
    public class FitBaseTypesTests
    {
        [TestCase(FitBaseType.Enum, 1, (byte)0x00)]
        [TestCase(FitBaseType.SInt8, 1, (byte)0x01)]
        [TestCase(FitBaseType.UInt8, 1, (byte)0x02)]
        [TestCase(FitBaseType.SInt16, 2, (byte)0x83)]
        [TestCase(FitBaseType.UInt16, 2, (byte)0x84)]
        [TestCase(FitBaseType.SInt32, 4, (byte)0x85)]
        [TestCase(FitBaseType.UInt32, 4, (byte)0x86)]
        [TestCase(FitBaseType.String, 1, (byte)0x07)]
        [TestCase(FitBaseType.Float32, 4, (byte)0x88)]
        [TestCase(FitBaseType.Float64, 8, (byte)0x89)]
        [TestCase(FitBaseType.UInt8Z, 1, (byte)0x0A)]
        [TestCase(FitBaseType.UInt16Z, 2, (byte)0x8B)]
        [TestCase(FitBaseType.UInt32Z, 4, (byte)0x8C)]
        [TestCase(FitBaseType.Byte, 1, (byte)0x0D)]
        [TestCase(FitBaseType.SInt64, 8, (byte)0x8E)]
        [TestCase(FitBaseType.UInt64, 8, (byte)0x8F)]
        [TestCase(FitBaseType.UInt64Z, 8, (byte)0x90)]
        public void EachTypeHasTheSpecifiedCodeAndSize(FitBaseType type, int size, byte code)
        {
            Assert.Multiple(() =>
            {
                Assert.That((byte)type, Is.EqualTo(code), "code");
                Assert.That(FitBaseTypes.SizeOf(type), Is.EqualTo(size), "size");
                Assert.That(FitBaseTypes.TryFromCode(code, out FitBaseType parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(type));
            });
        }

        [Test]
        public void ADefinitionByteIsMappedByItsTypeNumberAlone()
        {
            // 0x04 (uint16 without the endian-ability bit) and 0x84 (with it) are the same base type.
            Assert.That(FitBaseTypes.TryFromCode(0x04, out FitBaseType withoutBit), Is.True);
            Assert.That(FitBaseTypes.TryFromCode(0x84, out FitBaseType withBit), Is.True);
            Assert.That(withoutBit, Is.EqualTo(FitBaseType.UInt16));
            Assert.That(withBit, Is.EqualTo(FitBaseType.UInt16));
        }

        [TestCase((byte)0x11)]
        [TestCase((byte)0x1F)]
        [TestCase((byte)0x91)]
        public void UnknownTypeNumbersAreRejected(byte code)
        {
            Assert.That(FitBaseTypes.TryFromCode(code, out _), Is.False);
        }

        [TestCase(FitBaseType.Enum, 0xFFUL)]
        [TestCase(FitBaseType.UInt8, 0xFFUL)]
        [TestCase(FitBaseType.Byte, 0xFFUL)]
        [TestCase(FitBaseType.SInt8, 0x7FUL)]
        [TestCase(FitBaseType.SInt16, 0x7FFFUL)]
        [TestCase(FitBaseType.UInt16, 0xFFFFUL)]
        [TestCase(FitBaseType.SInt32, 0x7FFFFFFFUL)]
        [TestCase(FitBaseType.UInt32, 0xFFFFFFFFUL)]
        [TestCase(FitBaseType.Float32, 0xFFFFFFFFUL)]
        [TestCase(FitBaseType.SInt64, 0x7FFFFFFFFFFFFFFFUL)]
        [TestCase(FitBaseType.UInt64, 0xFFFFFFFFFFFFFFFFUL)]
        [TestCase(FitBaseType.Float64, 0xFFFFFFFFFFFFFFFFUL)]
        [TestCase(FitBaseType.String, 0UL)]
        [TestCase(FitBaseType.UInt8Z, 0UL)]
        [TestCase(FitBaseType.UInt16Z, 0UL)]
        [TestCase(FitBaseType.UInt32Z, 0UL)]
        [TestCase(FitBaseType.UInt64Z, 0UL)]
        public void InvalidPatternsFollowTheSpecification(FitBaseType type, ulong expected)
        {
            Assert.That(FitBaseTypes.InvalidPattern(type), Is.EqualTo(expected));
        }

        [Test]
        public void SignednessAndFloatClassification()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitBaseTypes.IsSigned(FitBaseType.SInt16), Is.True);
                Assert.That(FitBaseTypes.IsSigned(FitBaseType.UInt16), Is.False);
                Assert.That(FitBaseTypes.IsFloat(FitBaseType.Float32), Is.True);
                Assert.That(FitBaseTypes.IsFloat(FitBaseType.SInt32), Is.False);
            });
        }
    }
}
