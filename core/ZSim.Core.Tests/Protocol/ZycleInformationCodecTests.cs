#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class ZycleInformationCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.ZycleInformationVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            ZycleInformation info = ZycleInformationCodec.Decode(v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(info.PowerW, Is.EqualTo(v.Int("power_w")), "power");
                Assert.That(info.CadenceRpm, Is.EqualTo(v.Int("cadence_rpm")), "cadence");
                Assert.That(info.OdometerM, Is.EqualTo((uint)v.Int("odometer_m")), "odometer");
                Assert.That(info.Mode, Is.EqualTo((ZycleBikeMode)v.Int("bike_mode")), "mode");
                Assert.That(info.Parameter1, Is.EqualTo(v.Int("parameter1")), "parameter 1");
                Assert.That(info.Parameter2, Is.EqualTo(v.Int("parameter2")), "parameter 2");
                Assert.That(info.BalanceLeftPercent, Is.EqualTo(v.Double("balance_left_percent")).Within(1e-9), "balance");
                Assert.That(info.SmoothnessPercent, Is.EqualTo(v.Double("smoothness_percent")).Within(1e-9), "smoothness");
                Assert.That(info.IsRidable, Is.True, "ridable");

                if (v.Has("chainring_index"))
                {
                    Assert.That(info.ChainringIndex, Is.EqualTo(v.Int("chainring_index")), "chainring");
                }

                if (v.Has("sprocket_index"))
                {
                    Assert.That(info.SprocketIndex, Is.EqualTo(v.Int("sprocket_index")), "sprocket");
                }

                if (v.Has("target_power_w"))
                {
                    Assert.That(info.TargetPowerW, Is.EqualTo(v.Int("target_power_w")), "ERG target");
                }

                if (v.Has("resistance_level"))
                {
                    Assert.That(info.BasicResistance, Is.EqualTo(v.Int("resistance_level")), "basic resistance");
                }
            });
        }

        [Test]
        public void DecodesTheReferenceWorkedExample()
        {
            // Simulation mode, ring 1, sprocket 7, 250 W, 90 rpm.
            ZycleInformation info = ZycleInformationCodec.Decode(Hex("00 FA 00 5A 00 12 D6 87 04 01 07 02 00 02 DE"));

            Assert.Multiple(() =>
            {
                Assert.That(info.PowerW, Is.EqualTo(250));
                Assert.That(info.CadenceRpm, Is.EqualTo(90));
                Assert.That(info.OdometerM, Is.EqualTo(1234567u));
                Assert.That(info.Mode, Is.EqualTo(ZycleBikeMode.Simulation));
                Assert.That(info.ChainringIndex, Is.EqualTo(1));
                Assert.That(info.SprocketIndex, Is.EqualTo(7));
                Assert.That(info.BalanceLeftPercent, Is.EqualTo(51.2).Within(1e-9));
                Assert.That(info.SmoothnessPercent, Is.EqualTo(73.4).Within(1e-9));
            });
        }

        [Test]
        public void ModeDependentAccessorsAreNullOutsideTheirMode()
        {
            ZycleInformation sim = ZycleInformationCodec.Decode(Hex("00 FA 00 5A 00 12 D6 87 04 01 08 02 00 02 DE"));
            ZycleInformation erg = ZycleInformationCodec.Decode(Hex("00 FA 00 5A 00 12 D6 87 02 2C 01 02 00 02 DE"));
            ZycleInformation basic = ZycleInformationCodec.Decode(Hex("00 FA 00 5A 00 12 D6 87 01 54 00 02 00 02 DE"));

            Assert.Multiple(() =>
            {
                Assert.That(sim.TargetPowerW, Is.Null);
                Assert.That(sim.BasicResistance, Is.Null);
                Assert.That(erg.ChainringIndex, Is.Null);
                Assert.That(erg.SprocketIndex, Is.Null);
                Assert.That(erg.BasicResistance, Is.Null);
                Assert.That(basic.ChainringIndex, Is.Null);
                Assert.That(basic.TargetPowerW, Is.Null);
            });
        }

        [Test]
        public void ErgTargetIsLittleEndianAcrossTheTwoParameters()
        {
            // 400 W = 0x0190: parameter 1 = 0x90 (low), parameter 2 = 0x01 (high).
            ZycleInformation erg = ZycleInformationCodec.Decode(Hex("00 FA 00 5A 00 12 D6 87 02 90 01 02 00 02 DE"));

            Assert.That(erg.TargetPowerW, Is.EqualTo(400));
        }

        [Test]
        public void NonRidableModesDecodeButAreFlagged()
        {
            ZycleInformation calibrating = ZycleInformationCodec.Decode(Hex("00 00 00 00 00 12 D6 87 FA 01 00 01 F4 00 00"));
            ZycleInformation unknown = ZycleInformationCodec.Decode(Hex("00 00 00 00 00 12 D6 87 33 07 07 01 F4 00 00"));

            Assert.Multiple(() =>
            {
                Assert.That(calibrating.Mode, Is.EqualTo(ZycleBikeMode.RemoteCalibration));
                Assert.That(calibrating.IsRidable, Is.False);
                Assert.That(calibrating.ChainringIndex, Is.Null);
                Assert.That(calibrating.TargetPowerW, Is.Null);
                Assert.That(calibrating.BasicResistance, Is.Null);
                Assert.That(calibrating.BalanceLeftPercent, Is.EqualTo(50.0).Within(1e-9));
                Assert.That((byte)unknown.Mode, Is.EqualTo(0x33));
                Assert.That(unknown.IsRidable, Is.False);
                Assert.That(unknown.ChainringIndex, Is.Null);
            });
        }

        [Test]
        public void RejectsAShortFrame()
        {
            byte[] fourteen = Hex("00 FA 00 5A 00 12 D6 87 04 01 08 02 00 02");

            Assert.That(ZycleInformationCodec.TryDecode(fourteen, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => ZycleInformationCodec.Decode(fourteen));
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
