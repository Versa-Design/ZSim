#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Protocol.Btp;
using ZSim.Core.Protocol.CyclingPower;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Protocol
{
    /// <summary>Sanity checks on the fixture files themselves and on which vectors the codecs cover.</summary>
    [TestFixture]
    public class ProtocolFixtureTests
    {
        /// <summary>Vectors the firmware 1.40+ fixture adds because 1.40 introduced the 0x03 Invalid Parameter result.</summary>
        private static readonly string[] Fw140Additions =
        {
            "cp_set_resistance_out_of_range_write",
            "cp_set_resistance_invalid_parameter_indication",
            "cp_set_power_out_of_range_write",
            "cp_set_power_invalid_parameter_indication",
        };

        [Test]
        public void BothFixtureFilesAreLoaded()
        {
            IEnumerable<string> fixtures = ProtocolVectors.All.Select(v => v.Fixture).Distinct();
            Assert.That(fixtures, Is.SupersetOf(ProtocolVectors.ExpectedFixtures), "missing fixture in " + ProtocolVectors.FixtureDirectory);
            foreach (string fixture in ProtocolVectors.ExpectedFixtures)
            {
                Assert.That(ProtocolVectors.All.Count(v => v.Fixture == fixture), Is.GreaterThan(0), fixture);
            }
        }

        [Test]
        public void EveryVectorHexMatchesItsDeclaredLength()
        {
            foreach (ProtocolVector v in ProtocolVectors.All)
            {
                Assert.That(v.Bytes, Has.Length.EqualTo(v.DeclaredLength), v.ToString());
            }
        }

        [Test]
        public void VectorIdsAreUniqueWithinAFixture()
        {
            foreach (IGrouping<string, ProtocolVector> fixture in ProtocolVectors.All.GroupBy(v => v.Fixture))
            {
                IEnumerable<string> duplicates = fixture.GroupBy(v => v.Id).Where(g => g.Count() > 1).Select(g => g.Key);
                Assert.That(duplicates, Is.Empty, fixture.Key);
            }
        }

        [Test]
        public void EveryVectorHasACodec()
        {
            IEnumerable<string> uncovered = ProtocolVectors.All.Where(v => !HasCodec(v)).Select(v => v.ToString());
            Assert.That(
                uncovered,
                Is.Empty,
                "A vector for a characteristic without a codec appeared: write the codec and its tests, then list the characteristic in HasCodec.");
        }

        [Test]
        public void TheExtraFixtureOnlyHoldsVectorsNoOtherFixtureHas()
        {
            IEnumerable<string> others = ProtocolVectors.All.Where(v => v.Fixture != "zbike-extra-vectors").Select(v => v.Id);
            IEnumerable<string> extra = ProtocolVectors.All.Where(v => v.Fixture == "zbike-extra-vectors").Select(v => v.Id);
            Assert.That(extra.Intersect(others), Is.Empty);
        }

        [Test]
        public void TheFirmware140FixtureRestatesOnlyWhatFirmware140Changed()
        {
            IEnumerable<string> official = ProtocolVectors.All.Where(v => v.Fixture == "zbike-infinity-test-vectors").Select(v => v.Id);
            IEnumerable<string> fw140 = ProtocolVectors.All.Where(v => v.Fixture == "zbike-infinity-fw140-vectors").Select(v => v.Id);
            Assert.That(fw140.Except(official), Is.EquivalentTo(Fw140Additions));
        }

        private static bool HasCodec(ProtocolVector v)
        {
            return v.IsCharacteristic(FtmsUuids.IndoorBikeData)
                || v.IsCharacteristic(FtmsUuids.SupportedResistanceLevelRange)
                || v.IsCharacteristic(FtmsUuids.SupportedPowerRange)
                || v.IsCharacteristic(FtmsUuids.FitnessMachineControlPoint)
                || v.IsCharacteristic(FtmsUuids.FitnessMachineStatus)
                || v.IsCharacteristic(FtmsUuids.FitnessMachineFeature)
                || v.IsCharacteristic(CyclingPowerUuids.Feature)
                || v.IsCharacteristic(CyclingPowerUuids.Measurement)
                || v.IsCharacteristic(ZycleUuids.Information)
                || v.IsCharacteristic(ZycleUuids.Rose)
                || v.IsCharacteristic(ZycleUuids.Command)
                || v.IsCharacteristic(ZycleUuids.ButtonEvent)
                || v.IsCharacteristic(BtpUuids.Command);
        }
    }
}
