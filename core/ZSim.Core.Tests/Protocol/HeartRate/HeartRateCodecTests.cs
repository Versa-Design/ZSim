#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.HeartRate;

namespace ZSim.Core.Tests.Protocol.HeartRate
{
    [TestFixture]
    public class HeartRateMeasurementCodecTests
    {
        [Test]
        public void DecodesAnEightBitValueWithoutOptions()
        {
            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(new byte[] { 0x00, 0x48 });

            Assert.Multiple(() =>
            {
                Assert.That(m.HeartRateBpm, Is.EqualTo(72));
                Assert.That(m.SensorContact, Is.EqualTo(HeartRateSensorContact.NotSupported));
                Assert.That(m.EnergyExpendedKJ, Is.Null);
                Assert.That(m.RrIntervalCount, Is.EqualTo(0));
                Assert.That(m.RrIntervalsTruncated, Is.False);
            });
        }

        [Test]
        public void DecodesASixteenBitValueLittleEndian()
        {
            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(new byte[] { 0x01, 0x2C, 0x01 });

            Assert.That(m.HeartRateBpm, Is.EqualTo(300));
            Assert.That(m.Flags, Is.EqualTo(HeartRateMeasurementFlags.HeartRateValueUInt16));
        }

        [TestCase(0x00, HeartRateSensorContact.NotSupported)]
        [TestCase(0x02, HeartRateSensorContact.NotSupported)]
        [TestCase(0x04, HeartRateSensorContact.NotDetected)]
        [TestCase(0x06, HeartRateSensorContact.Detected)]
        public void SensorContactComesFromBitsOneAndTwo(int flags, HeartRateSensorContact expected)
        {
            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(new byte[] { (byte)flags, 0x50 });

            Assert.That(m.SensorContact, Is.EqualTo(expected));
        }

        [Test]
        public void DecodesEnergyExpendedAndRrIntervals()
        {
            // flags 0x19: UINT16 value, energy present, RR present; 152 bpm, 1234 kJ, RR 1024/1024 s and 410/1024 s.
            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(new byte[] { 0x19, 0x98, 0x00, 0xD2, 0x04, 0x00, 0x04, 0x9A, 0x01 });

            Assert.Multiple(() =>
            {
                Assert.That(m.HeartRateBpm, Is.EqualTo(152));
                Assert.That(m.EnergyExpendedKJ, Is.EqualTo(1234));
                Assert.That(m.RrIntervalCount, Is.EqualTo(2));
                Assert.That(m.GetRrIntervalRaw(0), Is.EqualTo(1024));
                Assert.That(m.GetRrIntervalSeconds(0), Is.EqualTo(1.0).Within(1e-12));
                Assert.That(m.GetRrIntervalRaw(1), Is.EqualTo(410));
                Assert.That(m.GetRrIntervalSeconds(1), Is.EqualTo(410 / 1024.0).Within(1e-12));
            });
        }

        [Test]
        public void KeepsNineRrIntervalsOfAFullTwentyOctetFrame()
        {
            byte[] frame = new byte[20];
            frame[0] = 0x10;
            frame[1] = 60;
            for (int i = 0; i < 9; i++)
            {
                frame[2 + (2 * i)] = (byte)(100 + i);
                frame[3 + (2 * i)] = 0x03;
            }

            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(frame);
            var seconds = new double[16];
            int copied = m.CopyRrIntervalsSeconds(seconds);

            Assert.Multiple(() =>
            {
                Assert.That(m.RrIntervalCount, Is.EqualTo(9));
                Assert.That(copied, Is.EqualTo(9));
                for (int i = 0; i < 9; i++)
                {
                    Assert.That(m.GetRrIntervalRaw(i), Is.EqualTo(0x300 + 100 + i), "interval " + i);
                    Assert.That(seconds[i], Is.EqualTo((0x300 + 100 + i) / 1024.0).Within(1e-12));
                }
            });
        }

        [Test]
        public void IntervalsBeyondTheInlineCapacityAreDroppedAndFlagged()
        {
            byte[] frame = new byte[2 + (2 * 14)];
            frame[0] = 0x10;
            frame[1] = 60;
            for (int i = 0; i < 14; i++)
            {
                frame[2 + (2 * i)] = (byte)i;
            }

            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(frame);

            Assert.That(m.RrIntervalCount, Is.EqualTo(HeartRateMeasurement.MaxRrIntervals));
            Assert.That(m.RrIntervalsTruncated, Is.True);
            Assert.That(m.GetRrIntervalRaw(11), Is.EqualTo(11));
        }

        [Test]
        public void AnOddTrailingOctetAfterTheRrIntervalsIsIgnored()
        {
            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(new byte[] { 0x10, 0x50, 0x00, 0x04, 0x07 });

            Assert.That(m.RrIntervalCount, Is.EqualTo(1));
            Assert.That(m.GetRrIntervalRaw(0), Is.EqualTo(1024));
        }

        [Test]
        public void RrIntervalIndexOutsideTheCountThrows()
        {
            HeartRateMeasurement m = HeartRateMeasurementCodec.Decode(new byte[] { 0x10, 0x50, 0x00, 0x04 });

            Assert.Throws<ArgumentOutOfRangeException>(() => m.GetRrIntervalRaw(1));
        }

        [TestCase(new byte[0])]
        [TestCase(new byte[] { 0x00 })]
        [TestCase(new byte[] { 0x01, 0x48 })]
        [TestCase(new byte[] { 0x08, 0x48, 0x01 })]
        public void RejectsFramesShorterThanTheirFlags(byte[] frame)
        {
            Assert.That(HeartRateMeasurementCodec.TryDecode(frame, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => HeartRateMeasurementCodec.Decode(frame));
        }
    }

    [TestFixture]
    public class BatteryLevelCodecTests
    {
        [TestCase(0)]
        [TestCase(57)]
        [TestCase(100)]
        public void DecodesThePercentage(int percent)
        {
            Assert.That(BatteryLevelCodec.Decode(new[] { (byte)percent }), Is.EqualTo(percent));
        }

        [Test]
        public void RejectsEmptyAndProhibitedValues()
        {
            Assert.That(BatteryLevelCodec.TryDecode(Array.Empty<byte>(), out _), Is.False);
            Assert.That(BatteryLevelCodec.TryDecode(new byte[] { 101 }, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => BatteryLevelCodec.Decode(new byte[] { 255 }));
        }
    }
}
