#nullable enable
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    [TestFixture]
    public class FitScalingTests
    {
        [Test]
        public void SpeedIsInThousandthsOfAMetrePerSecond()
        {
            Assert.That(FitScaling.EncodeSpeed(8.25), Is.EqualTo((ushort)8250));
            Assert.That(FitScaling.DecodeSpeed(8250), Is.EqualTo(8.25).Within(1e-12));
        }

        [Test]
        public void DistanceIsInHundredthsOfAMetre()
        {
            Assert.That(FitScaling.EncodeDistance(1234.567), Is.EqualTo(123457u));
            Assert.That(FitScaling.DecodeDistance(123457u), Is.EqualTo(1234.57).Within(1e-9));
        }

        [Test]
        public void AltitudeIsMetresPlus500TimesFive()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitScaling.EncodeAltitude(0), Is.EqualTo((ushort)2500), "sea level");
                Assert.That(FitScaling.EncodeAltitude(123.4), Is.EqualTo((ushort)3117), "123.4 m");
                Assert.That(FitScaling.EncodeAltitude(-500), Is.EqualTo((ushort)0), "lowest value");
                Assert.That(FitScaling.DecodeAltitude(3117), Is.EqualTo(123.4).Within(1e-9));
                Assert.That(FitScaling.DecodeAltitude(2500), Is.EqualTo(0.0).Within(1e-9));
            });
        }

        [Test]
        public void AltitudeBelowTheRangeClampsAndAboveTheRangeClampsBelowInvalid()
        {
            Assert.That(FitScaling.EncodeAltitude(-1000), Is.EqualTo((ushort)0));
            Assert.That(FitScaling.EncodeAltitude(20000), Is.EqualTo((ushort)65534));
        }

        [Test]
        public void GradeIsInHundredthsOfAPercentAndSigned()
        {
            Assert.That(FitScaling.EncodeGrade(-3.45), Is.EqualTo((short)-345));
            Assert.That(FitScaling.EncodeGrade(12.5), Is.EqualTo((short)1250));
            Assert.That(FitScaling.DecodeGrade(-345), Is.EqualTo(-3.45).Within(1e-12));
        }

        [Test]
        public void TimesAreInMilliseconds()
        {
            Assert.That(FitScaling.EncodeTime(3600), Is.EqualTo(3600000u));
            Assert.That(FitScaling.DecodeTime(3600000u), Is.EqualTo(3600.0));
        }

        [Test]
        public void RoundingIsToNearestWithHalvesAwayFromZero()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitScaling.ToUInt8(0.5), Is.EqualTo((byte)1));
                Assert.That(FitScaling.ToUInt8(2.5), Is.EqualTo((byte)3));
                Assert.That(FitScaling.ToUInt8(2.4999), Is.EqualTo((byte)2));
                Assert.That(FitScaling.ToSInt16(-0.5), Is.EqualTo((short)-1));
                Assert.That(FitScaling.ToSInt16(-2.5), Is.EqualTo((short)-3));
            });
        }

        [Test]
        public void ValuesClampToTheRangeBelowTheInvalidValue()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitScaling.ToUInt8(-5), Is.EqualTo((byte)0));
                Assert.That(FitScaling.ToUInt8(300), Is.EqualTo((byte)254));
                Assert.That(FitScaling.ToUInt16(-1), Is.EqualTo((ushort)0));
                Assert.That(FitScaling.ToUInt16(70000), Is.EqualTo((ushort)65534));
                Assert.That(FitScaling.ToUInt32(1e12), Is.EqualTo(4294967294u));
                Assert.That(FitScaling.ToSInt16(-40000), Is.EqualTo(short.MinValue));
                Assert.That(FitScaling.ToSInt16(40000), Is.EqualTo((short)32766));
            });
        }

        [Test]
        public void ANumberThatIsNotANumberBecomesTheInvalidValue()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitScaling.ToUInt8(double.NaN), Is.EqualTo(FitScaling.InvalidUInt8));
                Assert.That(FitScaling.ToUInt16(double.NaN), Is.EqualTo(FitScaling.InvalidUInt16));
                Assert.That(FitScaling.ToUInt32(double.NaN), Is.EqualTo(FitScaling.InvalidUInt32));
                Assert.That(FitScaling.ToSInt16(double.NaN), Is.EqualTo(FitScaling.InvalidSInt16));
                Assert.That(FitScaling.EncodeSpeed(double.NaN), Is.EqualTo(FitScaling.InvalidUInt16));
            });
        }

        [Test]
        public void InfinitiesClampLikeLargeValues()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitScaling.ToUInt16(double.PositiveInfinity), Is.EqualTo((ushort)65534));
                Assert.That(FitScaling.ToUInt16(double.NegativeInfinity), Is.EqualTo((ushort)0));
                Assert.That(FitScaling.ToSInt16(double.NegativeInfinity), Is.EqualTo(short.MinValue));
            });
        }
    }
}
