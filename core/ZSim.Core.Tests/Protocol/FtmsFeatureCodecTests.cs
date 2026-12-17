#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class FtmsFeatureCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.FitnessMachineFeatureVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            FtmsFeatures features = FtmsFeatureCodec.Decode(v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That((uint)features.Fitness, Is.EqualTo(unchecked((uint)v.HexInt("fitness_machine_features"))), "fitness machine features");
                Assert.That((uint)features.Target, Is.EqualTo(unchecked((uint)v.HexInt("target_setting_features"))), "target setting features");
                Assert.That(BitsOf((uint)features.Fitness), Is.EqualTo(v.IntList("fitness_machine_feature_bits")), "fitness machine feature bits");
                Assert.That(BitsOf((uint)features.Target), Is.EqualTo(v.IntList("target_setting_feature_bits")), "target setting feature bits");
            });
        }

        [Test]
        public void DecodesThePublishedZBikeInfinityVector()
        {
            // zbike-infinity-test-vectors:ftms_feature, with the names of the bits.
            FtmsFeatures features = FtmsFeatureCodec.Decode(ProtocolVector.ParseHex("86 50 00 00 0C 20 00 00"));

            Assert.Multiple(() =>
            {
                Assert.That(
                    features.Fitness,
                    Is.EqualTo(
                        FitnessMachineFeatureFlags.Cadence
                        | FitnessMachineFeatureFlags.TotalDistance
                        | FitnessMachineFeatureFlags.ResistanceLevel
                        | FitnessMachineFeatureFlags.ElapsedTime
                        | FitnessMachineFeatureFlags.PowerMeasurement));
                Assert.That(
                    features.Target,
                    Is.EqualTo(
                        TargetSettingFeatureFlags.ResistanceTarget
                        | TargetSettingFeatureFlags.PowerTarget
                        | TargetSettingFeatureFlags.IndoorBikeSimulationParameters));
                Assert.That(features.Supports(FitnessMachineFeatureFlags.PowerMeasurement | FitnessMachineFeatureFlags.Cadence), Is.True);
                Assert.That(features.Supports(FitnessMachineFeatureFlags.HeartRateMeasurement), Is.False, "the bike relays no heart rate");
                Assert.That(features.Supports(TargetSettingFeatureFlags.IndoorBikeSimulationParameters), Is.True);
                Assert.That(features.Supports(TargetSettingFeatureFlags.SpinDownControl), Is.False);
            });
        }

        [Test]
        public void EveryDefinedBitHasItsSpecificationPosition()
        {
            // FTMS v1.0 tables 4.2 and 4.3: bit n of each field, and no two names share a bit.
            var fitness = new[]
            {
                (FitnessMachineFeatureFlags.AverageSpeed, 0), (FitnessMachineFeatureFlags.Cadence, 1), (FitnessMachineFeatureFlags.TotalDistance, 2),
                (FitnessMachineFeatureFlags.Inclination, 3), (FitnessMachineFeatureFlags.ElevationGain, 4), (FitnessMachineFeatureFlags.Pace, 5),
                (FitnessMachineFeatureFlags.StepCount, 6), (FitnessMachineFeatureFlags.ResistanceLevel, 7), (FitnessMachineFeatureFlags.StrideCount, 8),
                (FitnessMachineFeatureFlags.ExpendedEnergy, 9), (FitnessMachineFeatureFlags.HeartRateMeasurement, 10),
                (FitnessMachineFeatureFlags.MetabolicEquivalent, 11), (FitnessMachineFeatureFlags.ElapsedTime, 12),
                (FitnessMachineFeatureFlags.RemainingTime, 13), (FitnessMachineFeatureFlags.PowerMeasurement, 14),
                (FitnessMachineFeatureFlags.ForceOnBeltAndPowerOutput, 15), (FitnessMachineFeatureFlags.UserDataRetention, 16),
            };
            var target = new[]
            {
                (TargetSettingFeatureFlags.SpeedTarget, 0), (TargetSettingFeatureFlags.InclinationTarget, 1), (TargetSettingFeatureFlags.ResistanceTarget, 2),
                (TargetSettingFeatureFlags.PowerTarget, 3), (TargetSettingFeatureFlags.HeartRateTarget, 4), (TargetSettingFeatureFlags.TargetedExpendedEnergy, 5),
                (TargetSettingFeatureFlags.TargetedStepNumber, 6), (TargetSettingFeatureFlags.TargetedStrideNumber, 7),
                (TargetSettingFeatureFlags.TargetedDistance, 8), (TargetSettingFeatureFlags.TargetedTrainingTime, 9),
                (TargetSettingFeatureFlags.TargetedTimeInTwoHeartRateZones, 10), (TargetSettingFeatureFlags.TargetedTimeInThreeHeartRateZones, 11),
                (TargetSettingFeatureFlags.TargetedTimeInFiveHeartRateZones, 12), (TargetSettingFeatureFlags.IndoorBikeSimulationParameters, 13),
                (TargetSettingFeatureFlags.WheelCircumferenceConfiguration, 14), (TargetSettingFeatureFlags.SpinDownControl, 15),
                (TargetSettingFeatureFlags.TargetedCadenceConfiguration, 16),
            };

            Assert.Multiple(() =>
            {
                foreach ((FitnessMachineFeatureFlags flag, int bit) in fitness)
                {
                    Assert.That((uint)flag, Is.EqualTo(1u << bit), flag.ToString());
                }

                foreach ((TargetSettingFeatureFlags flag, int bit) in target)
                {
                    Assert.That((uint)flag, Is.EqualTo(1u << bit), flag.ToString());
                }
            });
        }

        [Test]
        public void UnassignedBitsSurviveTheCast()
        {
            // Bits 17-31 are reserved today; a machine that sets them must still be logged faithfully.
            FtmsFeatures features = FtmsFeatureCodec.Decode(ProtocolVector.ParseHex("00 00 02 80 00 00 01 40"));

            Assert.Multiple(() =>
            {
                Assert.That((uint)features.Fitness, Is.EqualTo(0x80020000u));
                Assert.That((uint)features.Target, Is.EqualTo(0x40010000u));
                Assert.That(features.Supports(TargetSettingFeatureFlags.TargetedCadenceConfiguration), Is.True);
            });
        }

        [Test]
        public void FeatureWordsAreLittleEndianWithTheFitnessWordFirst()
        {
            FtmsFeatures features = FtmsFeatureCodec.Decode(ProtocolVector.ParseHex("01 02 03 04 05 06 07 08"));

            Assert.Multiple(() =>
            {
                Assert.That((uint)features.Fitness, Is.EqualTo(0x04030201u));
                Assert.That((uint)features.Target, Is.EqualTo(0x08070605u));
            });
        }

        [TestCase(0)]
        [TestCase(4)]
        [TestCase(7)]
        [TestCase(9)]
        public void RejectsAValueThatIsNotEightOctets(int length)
        {
            byte[] data = new byte[length];

            Assert.That(FtmsFeatureCodec.TryDecode(data, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => FtmsFeatureCodec.Decode(data));
        }

        private static int[] BitsOf(uint word)
        {
            return Enumerable.Range(0, 32).Where(bit => ((word >> bit) & 1) != 0).ToArray();
        }
    }
}
