#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class FtmsSupportedRangeCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.SupportedRangeVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            FtmsSupportedRange range = FtmsSupportedRangeCodec.Decode(v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(range.Minimum, Is.EqualTo(v.Int("minimum")), "minimum");
                Assert.That(range.Maximum, Is.EqualTo(v.Int("maximum")), "maximum");
                Assert.That(range.Increment, Is.EqualTo(v.Int("increment")), "increment");
            });
        }

        [Test]
        public void TheTwoFirmwareGenerationsReportDifferentMaxima()
        {
            // Firmware 1.40 changed both ranges; the device layer must read them, never assume them.
            FtmsSupportedRange resistance139 = Decode("zbike-infinity-test-vectors", "ftms_resistance_range");
            FtmsSupportedRange resistance140 = Decode("zbike-infinity-fw140-vectors", "ftms_resistance_range");
            FtmsSupportedRange power139 = Decode("zbike-infinity-test-vectors", "ftms_power_range");
            FtmsSupportedRange power140 = Decode("zbike-infinity-fw140-vectors", "ftms_power_range");

            Assert.Multiple(() =>
            {
                Assert.That(resistance139.Maximum, Is.EqualTo(200));
                Assert.That(resistance140.Maximum, Is.EqualTo(20));
                Assert.That(power139.Maximum, Is.EqualTo(4000));
                Assert.That(power140.Maximum, Is.EqualTo(2000));
                Assert.That(resistance140.Contains(150), Is.False, "150 is a valid 1.39 level but not a 1.40 one");
                Assert.That(resistance139.Contains(150), Is.True);
            });
        }

        [Test]
        public void ValuesAreSigned()
        {
            FtmsSupportedRange range = FtmsSupportedRangeCodec.Decode(new byte[] { 0xF6, 0xFF, 0x0A, 0x00, 0x01, 0x00 });

            Assert.Multiple(() =>
            {
                Assert.That(range.Minimum, Is.EqualTo(-10));
                Assert.That(range.Maximum, Is.EqualTo(10));
                Assert.That(range.Increment, Is.EqualTo(1));
            });
        }

        [Test]
        public void ContainsIsInclusive()
        {
            var range = new FtmsSupportedRange(0, 20, 1);

            Assert.Multiple(() =>
            {
                Assert.That(range.Contains(0), Is.True);
                Assert.That(range.Contains(20), Is.True);
                Assert.That(range.Contains(21), Is.False);
                Assert.That(range.Contains(-1), Is.False);
            });
        }

        [Test]
        public void RejectsAnyLengthOtherThanSix()
        {
            byte[] tooShort = { 0x00, 0x00, 0x14, 0x00, 0x01 };
            byte[] tooLong = { 0x00, 0x00, 0x14, 0x00, 0x01, 0x00, 0x00 };

            Assert.That(FtmsSupportedRangeCodec.TryDecode(tooShort, out _), Is.False);
            Assert.That(FtmsSupportedRangeCodec.TryDecode(tooLong, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => FtmsSupportedRangeCodec.Decode(tooShort));
        }

        private static FtmsSupportedRange Decode(string fixture, string id)
        {
            ProtocolVector v = ProtocolVectors.All.Single(x => x.Fixture == fixture && x.Id == id);
            return FtmsSupportedRangeCodec.Decode(v.Bytes);
        }
    }
}
