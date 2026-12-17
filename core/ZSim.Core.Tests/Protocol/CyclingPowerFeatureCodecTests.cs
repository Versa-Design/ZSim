#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.CyclingPower;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class CyclingPowerFeatureCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.CyclingPowerFeatureVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            CyclingPowerFeature feature = CyclingPowerFeatureCodec.Decode(v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(feature.Raw, Is.EqualTo(unchecked((uint)v.HexInt("features"))), "features");
                Assert.That(BitsOf(feature.Raw), Is.EqualTo(v.IntList("feature_bits")), "feature bits");
            });
        }

        [Test]
        public void TheInfinityDeclaresWheelAndCrankRevolutionDataOnly()
        {
            CyclingPowerFeature feature = CyclingPowerFeatureCodec.Decode(ProtocolVector.ParseHex("0C 00 00 00"));

            Assert.Multiple(() =>
            {
                Assert.That(feature.Flags, Is.EqualTo(CyclingPowerFeatureFlags.WheelRevolutionData | CyclingPowerFeatureFlags.CrankRevolutionData));
                Assert.That(feature.Supports(CyclingPowerFeatureFlags.CrankRevolutionData), Is.True);
                Assert.That(feature.Supports(CyclingPowerFeatureFlags.PedalPowerBalance), Is.False);
                Assert.That(feature.Supports(CyclingPowerFeatureFlags.FactoryCalibrationDate), Is.False);
                Assert.That(feature.DistributedSystemSupport, Is.EqualTo(CyclingPowerDistributedSystemSupport.Unspecified));
            });
        }

        [Test]
        public void TheZBike20AlsoSetsTheFactoryCalibrationDateBit()
        {
            CyclingPowerFeature feature = CyclingPowerFeatureCodec.Decode(ProtocolVector.ParseHex("0C 00 04 00"));

            Assert.That(
                feature.Flags,
                Is.EqualTo(CyclingPowerFeatureFlags.WheelRevolutionData | CyclingPowerFeatureFlags.CrankRevolutionData | CyclingPowerFeatureFlags.FactoryCalibrationDate));
        }

        [Test]
        public void EveryDefinedBitHasItsSpecificationPosition()
        {
            // Cycling Power Service v1.1 section 3.1.
            var expected = new[]
            {
                (CyclingPowerFeatureFlags.PedalPowerBalance, 0), (CyclingPowerFeatureFlags.AccumulatedTorque, 1),
                (CyclingPowerFeatureFlags.WheelRevolutionData, 2), (CyclingPowerFeatureFlags.CrankRevolutionData, 3),
                (CyclingPowerFeatureFlags.ExtremeMagnitudes, 4), (CyclingPowerFeatureFlags.ExtremeAngles, 5),
                (CyclingPowerFeatureFlags.TopAndBottomDeadSpotAngles, 6), (CyclingPowerFeatureFlags.AccumulatedEnergy, 7),
                (CyclingPowerFeatureFlags.OffsetCompensationIndicator, 8), (CyclingPowerFeatureFlags.OffsetCompensation, 9),
                (CyclingPowerFeatureFlags.MeasurementContentMasking, 10), (CyclingPowerFeatureFlags.MultipleSensorLocations, 11),
                (CyclingPowerFeatureFlags.CrankLengthAdjustment, 12), (CyclingPowerFeatureFlags.ChainLengthAdjustment, 13),
                (CyclingPowerFeatureFlags.ChainWeightAdjustment, 14), (CyclingPowerFeatureFlags.SpanLengthAdjustment, 15),
                (CyclingPowerFeatureFlags.TorqueBasedSensor, 16), (CyclingPowerFeatureFlags.InstantaneousMeasurementDirection, 17),
                (CyclingPowerFeatureFlags.FactoryCalibrationDate, 18), (CyclingPowerFeatureFlags.EnhancedOffsetCompensation, 19),
            };

            Assert.Multiple(() =>
            {
                foreach ((CyclingPowerFeatureFlags flag, int bit) in expected)
                {
                    Assert.That((uint)flag, Is.EqualTo(1u << bit), flag.ToString());
                }
            });
        }

        [TestCase("00 00 00 00", CyclingPowerDistributedSystemSupport.Unspecified)]
        [TestCase("00 00 10 00", CyclingPowerDistributedSystemSupport.NotInDistributedSystem)]
        [TestCase("00 00 20 00", CyclingPowerDistributedSystemSupport.CanBeUsedInDistributedSystem)]
        [TestCase("00 00 30 00", CyclingPowerDistributedSystemSupport.Reserved)]
        public void BitsTwentyAndTwentyOneAreTheDistributedSystemSupport(string octets, CyclingPowerDistributedSystemSupport expected)
        {
            CyclingPowerFeature feature = CyclingPowerFeatureCodec.Decode(ProtocolVector.ParseHex(octets));

            Assert.Multiple(() =>
            {
                Assert.That(feature.DistributedSystemSupport, Is.EqualTo(expected));
                Assert.That(feature.Flags, Is.EqualTo(CyclingPowerFeatureFlags.None), "bits 20 and 21 are not feature flags");
            });
        }

        [Test]
        public void KeepsTheRawFieldWhole()
        {
            CyclingPowerFeature feature = CyclingPowerFeatureCodec.Decode(ProtocolVector.ParseHex("0C 00 F4 FF"));

            Assert.That(feature.Raw, Is.EqualTo(0xFFF4000Cu));
        }

        [TestCase(0)]
        [TestCase(3)]
        [TestCase(5)]
        public void RejectsAValueThatIsNotFourOctets(int length)
        {
            byte[] data = new byte[length];

            Assert.That(CyclingPowerFeatureCodec.TryDecode(data, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => CyclingPowerFeatureCodec.Decode(data));
        }

        private static int[] BitsOf(uint word)
        {
            return Enumerable.Range(0, 32).Where(bit => ((word >> bit) & 1) != 0).ToArray();
        }
    }
}
