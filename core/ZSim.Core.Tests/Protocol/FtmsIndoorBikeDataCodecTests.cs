#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class FtmsIndoorBikeDataCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.IndoorBikeDataVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            IndoorBikeData d = FtmsIndoorBikeDataCodec.Decode(v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(d.Flags, Is.EqualTo((IndoorBikeDataFlags)v.HexInt("flags")), "flags");
                Assert.That(d.InstantaneousSpeedKmh, Is.EqualTo(v.Double("speed_kmh")).Within(1e-9), "speed");
                Assert.That(d.InstantaneousCadenceRpm, Is.EqualTo(v.Double("cadence_rpm")).Within(1e-9), "cadence");
                Assert.That(d.TotalDistanceM, Is.EqualTo(v.Int("total_distance_m")), "total distance");
                Assert.That(d.ResistanceLevel, Is.EqualTo(v.Int("resistance_level")), "resistance level");
                Assert.That(d.InstantaneousPowerW, Is.EqualTo(v.Int("power_w")), "power");
                Assert.That(d.ElapsedTimeS, Is.EqualTo(v.Int("elapsed_time_s")), "elapsed time");

                // Fields the ZBike never sends (flags 0x0874).
                Assert.That(d.AverageSpeedKmh, Is.Null, "average speed");
                Assert.That(d.AverageCadenceRpm, Is.Null, "average cadence");
                Assert.That(d.AveragePowerW, Is.Null, "average power");
                Assert.That(d.TotalEnergyKcal, Is.Null, "energy");
                Assert.That(d.HeartRateBpm, Is.Null, "heart rate");
                Assert.That(d.MetabolicEquivalent, Is.Null, "MET");
                Assert.That(d.RemainingTimeS, Is.Null, "remaining time");
            });
        }

        [Test]
        public void TheTwoFirmwareGenerationsDifferOnlyInTheResistanceField()
        {
            // The same rider in both fixtures: 1.39 reports 84 of 200, 1.40+ reports 5 of 20.
            IndoorBikeData fw139 = FtmsIndoorBikeDataCodec.Decode(Hex("74 08 A8 0C B4 00 95 40 00 54 00 FA 00 2D 07"));
            IndoorBikeData fw140 = FtmsIndoorBikeDataCodec.Decode(Hex("74 08 A8 0C B4 00 95 40 00 05 00 FA 00 2D 07"));

            Assert.Multiple(() =>
            {
                Assert.That(fw139.ResistanceLevel, Is.EqualTo(84));
                Assert.That(fw140.ResistanceLevel, Is.EqualTo(5));
                Assert.That(fw140.InstantaneousSpeedKmh, Is.EqualTo(fw139.InstantaneousSpeedKmh));
                Assert.That(fw140.InstantaneousCadenceRpm, Is.EqualTo(fw139.InstantaneousCadenceRpm));
                Assert.That(fw140.TotalDistanceM, Is.EqualTo(fw139.TotalDistanceM));
                Assert.That(fw140.InstantaneousPowerW, Is.EqualTo(fw139.InstantaneousPowerW));
                Assert.That(fw140.ElapsedTimeS, Is.EqualTo(fw139.ElapsedTimeS));
            });
        }

        [Test]
        public void DecodesOnlyTheFieldsTheFlagsAnnounce()
        {
            // More Data set (no speed), resistance level and power present: flags 0x0061.
            IndoorBikeData d = FtmsIndoorBikeDataCodec.Decode(Hex("61 00 FF FF FA 00"));

            Assert.Multiple(() =>
            {
                Assert.That(d.InstantaneousSpeedKmh, Is.Null);
                Assert.That(d.InstantaneousCadenceRpm, Is.Null);
                Assert.That(d.TotalDistanceM, Is.Null);
                Assert.That(d.ResistanceLevel, Is.EqualTo(-1), "resistance level is a signed field");
                Assert.That(d.InstantaneousPowerW, Is.EqualTo(250));
                Assert.That(d.ElapsedTimeS, Is.Null);
            });
        }

        [Test]
        public void DecodesEveryOptionalFieldOfTheSpecification()
        {
            // Flags 0x1FFE: speed present (bit 0 clear) and every other field present.
            IndoorBikeData d = FtmsIndoorBikeDataCodec.Decode(Hex(
                "FE 1F" +          // flags
                " E8 03" +         // instantaneous speed 1000 -> 10.00 km/h
                " D0 07" +         // average speed 2000 -> 20.00 km/h
                " A0 00" +         // instantaneous cadence 160 -> 80 rpm
                " 96 00" +         // average cadence 150 -> 75 rpm
                " 00 00 01" +      // total distance 0x010000 = 65536 m (uint24)
                " 07 00" +         // resistance level 7
                " D2 00" +         // instantaneous power 210 W
                " C8 00" +         // average power 200 W
                " 7B 00 C8 01 07" + // energy: total 123 kcal, per hour 456 kcal, per minute 7 kcal
                " 96" +            // heart rate 150 bpm
                " 55" +            // MET 85 -> 8.5
                " 10 0E" +         // elapsed 3600 s
                " 3C 00"));        // remaining 60 s

            Assert.Multiple(() =>
            {
                Assert.That(d.InstantaneousSpeedKmh, Is.EqualTo(10.0).Within(1e-9));
                Assert.That(d.AverageSpeedKmh, Is.EqualTo(20.0).Within(1e-9));
                Assert.That(d.InstantaneousCadenceRpm, Is.EqualTo(80.0).Within(1e-9));
                Assert.That(d.AverageCadenceRpm, Is.EqualTo(75.0).Within(1e-9));
                Assert.That(d.TotalDistanceM, Is.EqualTo(65536));
                Assert.That(d.ResistanceLevel, Is.EqualTo(7));
                Assert.That(d.InstantaneousPowerW, Is.EqualTo(210));
                Assert.That(d.AveragePowerW, Is.EqualTo(200));
                Assert.That(d.TotalEnergyKcal, Is.EqualTo(123));
                Assert.That(d.EnergyPerHourKcal, Is.EqualTo(456));
                Assert.That(d.EnergyPerMinuteKcal, Is.EqualTo(7));
                Assert.That(d.HeartRateBpm, Is.EqualTo(150));
                Assert.That(d.MetabolicEquivalent, Is.EqualTo(8.5).Within(1e-9));
                Assert.That(d.ElapsedTimeS, Is.EqualTo(3600));
                Assert.That(d.RemainingTimeS, Is.EqualTo(60));
            });
        }

        [Test]
        public void RejectsAFrameShorterThanItsFlagsRequire()
        {
            byte[] truncated = Hex("74 08 A8 0C B4");

            Assert.That(FtmsIndoorBikeDataCodec.TryDecode(truncated, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => FtmsIndoorBikeDataCodec.Decode(truncated));
        }

        [Test]
        public void RejectsAFrameWithoutAFlagsWord()
        {
            Assert.That(FtmsIndoorBikeDataCodec.TryDecode(Array.Empty<byte>(), out _), Is.False);
            Assert.That(FtmsIndoorBikeDataCodec.TryDecode(new byte[] { 0x74 }, out _), Is.False);
        }

        [Test]
        public void IgnoresTrailingOctets()
        {
            IndoorBikeData d = FtmsIndoorBikeDataCodec.Decode(Hex("74 08 A8 0C B4 00 95 40 00 05 00 FA 00 2D 07 99 99"));

            Assert.That(d.ElapsedTimeS, Is.EqualTo(1837));
        }

        private static byte[] Hex(string octets)
        {
            string[] parts = octets.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            byte[] bytes = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                bytes[i] = Convert.ToByte(parts[i], 16);
            }

            return bytes;
        }
    }
}
