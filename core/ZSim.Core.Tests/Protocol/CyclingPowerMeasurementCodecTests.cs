#nullable enable
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.CyclingPower;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class CyclingPowerMeasurementCodecTests
    {
        private const string OfficialFixture = "zbike-infinity-test-vectors";

        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.CyclingPowerMeasurementVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            CyclingPowerMeasurement m = CyclingPowerMeasurementCodec.Decode(v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(m.Flags, Is.EqualTo((CyclingPowerMeasurementFlags)v.HexInt("flags")), "flags");
                Assert.That(m.InstantaneousPowerW, Is.EqualTo(v.Int("power_w")), "power");
                Assert.That(m.CumulativeWheelRevolutions, Is.EqualTo(v.Int("cumulative_wheel_revolutions")), "wheel revolutions");
                Assert.That(m.LastWheelEventTime, Is.EqualTo(v.Int("last_wheel_event_time")), "last wheel event time");
                Assert.That(m.CumulativeCrankRevolutions, Is.EqualTo(v.Int("cumulative_crank_revolutions")), "crank revolutions");
                Assert.That(m.LastCrankEventTime, Is.EqualTo(v.Int("last_crank_event_time")), "last crank event time");
                Assert.That(m.HasWheelRevolutionData, Is.True);
                Assert.That(m.HasCrankRevolutionData, Is.True);

                // Fields the ZBike never sends (flags 0x0030).
                Assert.That(m.PedalPowerBalancePercent, Is.Null, "pedal power balance");
                Assert.That(m.AccumulatedTorqueNm, Is.Null, "accumulated torque");
                Assert.That(m.MaximumForceN, Is.Null, "extreme force");
                Assert.That(m.MaximumTorqueNm, Is.Null, "extreme torque");
                Assert.That(m.TopDeadSpotAngleDegrees, Is.Null, "top dead spot");
                Assert.That(m.BottomDeadSpotAngleDegrees, Is.Null, "bottom dead spot");
                Assert.That(m.AccumulatedEnergyKj, Is.Null, "accumulated energy");
            });
        }

        [Test]
        public void TheTwoPublishedFramesGiveNinetyRpm()
        {
            // cps_measurement_2 is two seconds after cps_measurement_1: 3 crank revolutions in 2048/1024 s.
            CyclingPowerMeasurement first = CyclingPowerMeasurementCodec.Decode(ProtocolVectors.Get(OfficialFixture, "cps_measurement_1").Bytes);
            CyclingPowerMeasurement second = CyclingPowerMeasurementCodec.Decode(ProtocolVectors.Get(OfficialFixture, "cps_measurement_2").Bytes);

            double? cadence = CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(first, second);

            Assert.That(cadence, Is.EqualTo(90.0).Within(1e-9));
        }

        [Test]
        public void TheWheelRevolutionsAreFlywheelRevolutionsNineTimesTheCrankRevolutionsOnTheInfinity()
        {
            CyclingPowerMeasurement first = CyclingPowerMeasurementCodec.Decode(ProtocolVectors.Get(OfficialFixture, "cps_measurement_1").Bytes);
            CyclingPowerMeasurement second = CyclingPowerMeasurementCodec.Decode(ProtocolVectors.Get(OfficialFixture, "cps_measurement_2").Bytes);

            uint flywheelRevolutions = second.CumulativeWheelRevolutions.GetValueOrDefault() - first.CumulativeWheelRevolutions.GetValueOrDefault();
            int crankRevolutions = second.CumulativeCrankRevolutions.GetValueOrDefault() - first.CumulativeCrankRevolutions.GetValueOrDefault();
            double flywheelSeconds = (ushort)(second.LastWheelEventTime.GetValueOrDefault() - first.LastWheelEventTime.GetValueOrDefault())
                / CyclingPowerMeasurementCodec.WheelEventTimeUnitsPerSecond;

            Assert.Multiple(() =>
            {
                Assert.That(flywheelRevolutions / (double)crankRevolutions, Is.EqualTo(CyclingPowerMeasurementCodec.InfinityFlywheelRevolutionsPerCrankRevolution), "27 flywheel revolutions for 3 crank revolutions");
                Assert.That(flywheelSeconds, Is.EqualTo(2.0).Within(1e-9), "the wheel event time is the crank event time in 1/2048 s");
                Assert.That(flywheelRevolutions / flywheelSeconds * 60.0, Is.EqualTo(810.0).Within(1e-9), "90 rpm x 9 = 810 flywheel rpm");
            });
        }

        [Test]
        public void TheTwoFlywheelRatiosAreTheFirmwareConstants()
        {
            Assert.Multiple(() =>
            {
                Assert.That(CyclingPowerMeasurementCodec.InfinityFlywheelRevolutionsPerCrankRevolution, Is.EqualTo(9.0));
                Assert.That(CyclingPowerMeasurementCodec.ZBike20FlywheelRevolutionsPerCrankRevolution, Is.EqualTo(7.5));
            });
        }

        [Test]
        public void DecodesEveryFieldInOrderAndStepsOverTheExtremeAngles()
        {
            // Flags 0x1FFF: every field present, in the order of Cycling Power Service v1.1 section 3.2 (the Extreme Angles
            // are skipped: the fields after them prove the cursor moved by three octets).
            CyclingPowerMeasurement m = CyclingPowerMeasurementCodec.Decode(ProtocolVector.ParseHex(
                "FF 1F" +           // flags
                " D2 00" +          // instantaneous power 210 W
                " 65" +             // pedal power balance 101 -> 50.5 %
                " 40 01" +          // accumulated torque 320 -> 10.0 N.m
                " 45 23 01 00" +    // cumulative wheel revolutions 0x00012345 = 74565
                " 34 12" +          // last wheel event time 0x1234
                " BC 0A" +          // cumulative crank revolutions 0x0ABC = 2748
                " 21 43" +          // last crank event time 0x4321
                " F4 01 EC FF" +    // maximum force +500 N, minimum force -20 N
                " A0 00 E0 FF" +    // maximum torque +160 -> 5.0 N.m, minimum torque -32 -> -1.0 N.m
                " 2C C1 03" +       // extreme angles (three octets, not interpreted)
                " 63 01" +          // top dead spot angle 355 degrees
                " AF 00" +          // bottom dead spot angle 175 degrees
                " D2 04"));         // accumulated energy 1234 kJ

            Assert.Multiple(() =>
            {
                Assert.That(m.Flags, Is.EqualTo((CyclingPowerMeasurementFlags)0x1FFF));
                Assert.That(m.InstantaneousPowerW, Is.EqualTo(210));
                Assert.That(m.PedalPowerBalancePercent, Is.EqualTo(50.5).Within(1e-9));
                Assert.That(m.AccumulatedTorqueNm, Is.EqualTo(10.0).Within(1e-9));
                Assert.That(m.CumulativeWheelRevolutions, Is.EqualTo(74565));
                Assert.That(m.LastWheelEventTime, Is.EqualTo(0x1234));
                Assert.That(m.CumulativeCrankRevolutions, Is.EqualTo(2748));
                Assert.That(m.LastCrankEventTime, Is.EqualTo(0x4321));
                Assert.That(m.MaximumForceN, Is.EqualTo(500));
                Assert.That(m.MinimumForceN, Is.EqualTo(-20));
                Assert.That(m.MaximumTorqueNm, Is.EqualTo(5.0).Within(1e-9));
                Assert.That(m.MinimumTorqueNm, Is.EqualTo(-1.0).Within(1e-9));
                Assert.That(m.TopDeadSpotAngleDegrees, Is.EqualTo(355));
                Assert.That(m.BottomDeadSpotAngleDegrees, Is.EqualTo(175));
                Assert.That(m.AccumulatedEnergyKj, Is.EqualTo(1234));
            });
        }

        [Test]
        public void SkipsTheFieldsTheFlagsLeaveOutWithoutShiftingTheOthers()
        {
            // Accumulated torque and crank data only (flags 0x0024), then the energy (0x0800 -> 0x0824).
            CyclingPowerMeasurement m = CyclingPowerMeasurementCodec.Decode(ProtocolVector.ParseHex("24 08  F4 01  80 00  0A 00 00 04  64 00"));

            Assert.Multiple(() =>
            {
                Assert.That(m.InstantaneousPowerW, Is.EqualTo(500));
                Assert.That(m.PedalPowerBalancePercent, Is.Null);
                Assert.That(m.AccumulatedTorqueNm, Is.EqualTo(4.0).Within(1e-9));
                Assert.That(m.HasWheelRevolutionData, Is.False);
                Assert.That(m.CumulativeCrankRevolutions, Is.EqualTo(10));
                Assert.That(m.LastCrankEventTime, Is.EqualTo(1024));
                Assert.That(m.MaximumForceN, Is.Null);
                Assert.That(m.AccumulatedEnergyKj, Is.EqualTo(100));
            });
        }

        [Test]
        public void PowerIsASignedField()
        {
            CyclingPowerMeasurement m = CyclingPowerMeasurementCodec.Decode(ProtocolVector.ParseHex("00 00 CE FF"));

            Assert.That(m.InstantaneousPowerW, Is.EqualTo(-50));
        }

        [Test]
        public void TheDirectionFlagsQualifyTheirFieldsWithoutAddingOctets()
        {
            // Balance reference left (bit 1), torque crank based (bit 3), offset compensation indicator (bit 12).
            CyclingPowerMeasurement m = CyclingPowerMeasurementCodec.Decode(ProtocolVector.ParseHex("0F 10  64 00  50  00 02"));

            Assert.Multiple(() =>
            {
                Assert.That(m.Flags.HasFlag(CyclingPowerMeasurementFlags.PedalPowerBalanceReferenceLeft), Is.True);
                Assert.That(m.Flags.HasFlag(CyclingPowerMeasurementFlags.AccumulatedTorqueCrankBased), Is.True);
                Assert.That(m.Flags.HasFlag(CyclingPowerMeasurementFlags.OffsetCompensationIndicator), Is.True);
                Assert.That(m.PedalPowerBalancePercent, Is.EqualTo(40.0).Within(1e-9));
                Assert.That(m.AccumulatedTorqueNm, Is.EqualTo(16.0).Within(1e-9));
            });
        }

        [Test]
        public void IgnoresTrailingOctets()
        {
            byte[] frame = ProtocolVectors.Get(OfficialFixture, "cps_measurement_1").Bytes;
            byte[] longer = new byte[frame.Length + 3];
            frame.CopyTo(longer, 0);

            CyclingPowerMeasurement m = CyclingPowerMeasurementCodec.Decode(longer);

            Assert.That(m.LastCrankEventTime, Is.EqualTo(46080));
        }

        [TestCase("")]
        [TestCase("30")]
        [TestCase("30 00 FA")]
        [TestCase("30 00 FA 00 DB 60 00 00 00 68 C3 0A 00")]
        [TestCase("00 08 FA 00 01")]
        [TestCase("24 00 FA 00 01 00")]
        public void RejectsAFrameShorterThanItsFlagsRequire(string octets)
        {
            byte[] frame = ProtocolVector.ParseHex(octets);

            Assert.That(CyclingPowerMeasurementCodec.TryDecode(frame, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => CyclingPowerMeasurementCodec.Decode(frame));
        }

        // ---------------------------------------------------------------- cadence from the crank revolution data

        [Test]
        public void CadenceIsTheRevolutionsOverTheEventTimeInRpm()
        {
            // 2 revolutions in 1 s (1024 units) = 120 rpm; 1 revolution in 2 s = 30 rpm.
            Assert.Multiple(() =>
            {
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(100, 5000, 102, 6024), Is.EqualTo(120.0).Within(1e-9));
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(100, 5000, 101, 7048), Is.EqualTo(30.0).Within(1e-9));
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(0, 0, 3, 2048), Is.EqualTo(90.0).Within(1e-9));
            });
        }

        [Test]
        public void TheRevolutionCounterWrapsAtSixtyFiveThousandFiveHundredThirtySix()
        {
            // 65534 -> 1 is 3 revolutions; 2048 units apart: 90 rpm.
            Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(65534, 1000, 1, 3048), Is.EqualTo(90.0).Within(1e-9));
        }

        [Test]
        public void TheEventTimeWrapsEverySixtyFourSeconds()
        {
            // 65472 -> 960 is 1024 units (1 s) across the wrap: 1 revolution in 1 s = 60 rpm.
            Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(10, 65472, 11, 960), Is.EqualTo(60.0).Within(1e-9));
        }

        [Test]
        public void BothCountersMayWrapInTheSamePair()
        {
            // 65535 -> 2 is 3 revolutions; 65000 -> 1000 is 1536 units (1.5 s): 120 rpm.
            Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(65535, 65000, 2, 1000), Is.EqualTo(120.0).Within(1e-9));
        }

        [Test]
        public void ANewEventTimeWithoutANewRevolutionIsZeroRpm()
        {
            Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(500, 1000, 500, 3000), Is.EqualTo(0.0));
        }

        [Test]
        public void IgnoresAPairWhoseCrankEventTimeDidNotChange()
        {
            // The sensor repeats its last crank event when the rider has stopped (or the frame is a repeat): no cadence.
            Assert.Multiple(() =>
            {
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(500, 46080, 500, 46080), Is.Null, "identical");
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(500, 46080, 501, 46080), Is.Null, "revolutions moved but the time did not");
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(0, 0, 0, 0), Is.Null, "all zero");
            });
        }

        [Test]
        public void CadenceFromTwoFramesIsNullWhenEitherLacksCrankData()
        {
            CyclingPowerMeasurement withCrank = CyclingPowerMeasurementCodec.Decode(ProtocolVectors.Get(OfficialFixture, "cps_measurement_1").Bytes);
            CyclingPowerMeasurement powerOnly = CyclingPowerMeasurementCodec.Decode(ProtocolVector.ParseHex("00 00 FA 00"));
            CyclingPowerMeasurement wheelOnly = CyclingPowerMeasurementCodec.Decode(ProtocolVector.ParseHex("10 00 FA 00 DB 60 00 00 00 68"));

            Assert.Multiple(() =>
            {
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(powerOnly, withCrank), Is.Null);
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(withCrank, powerOnly), Is.Null);
                Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(withCrank, wheelOnly), Is.Null);
            });
        }

        [Test]
        public void CadenceFromTheSameFrameTwiceIsNull()
        {
            CyclingPowerMeasurement frame = CyclingPowerMeasurementCodec.Decode(ProtocolVectors.Get(OfficialFixture, "cps_measurement_2").Bytes);

            Assert.That(CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(frame, frame), Is.Null);
        }
    }
}
