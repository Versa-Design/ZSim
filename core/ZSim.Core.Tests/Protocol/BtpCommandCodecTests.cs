#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Btp;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class BtpCommandCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.BtpCommandWriteVectors))]
        public void EncodesTheFixtureWrite(ProtocolVector v)
        {
            byte[] encoded = BtpCommandCodec.EncodeUserConfiguration(
                v.Double("user_weight_kg"),
                v.Double("bike_weight_kg"),
                v.Double("wheel_diameter_m"),
                v.Double("gear_ratio"));

            Assert.That(encoded, Is.EqualTo(v.Bytes), v.Note ?? string.Empty);
        }

        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.BtpCommandWriteVectors))]
        public void DecodesTheFixtureWriteBackToItsFields(ProtocolVector v)
        {
            AssertUserConfiguration(BtpCommandCodec.Decode(v.Bytes), v);
        }

        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.BtpCommandNotificationVectors))]
        public void DecodesTheFixtureNotification(ProtocolVector v)
        {
            BtpCommand command = BtpCommandCodec.Decode(v.Bytes);

            Assert.That((byte)command.Page, Is.EqualTo(v.HexInt("page")), "page");
            switch (command.Page)
            {
                case BtpPage.UserConfiguration:
                    AssertUserConfiguration(command, v);
                    Assert.Multiple(() =>
                    {
                        Assert.That(command.TargetPowerW, Is.Null);
                        Assert.That(command.BasicResistanceOctet, Is.Null);
                    });
                    break;

                case BtpPage.TargetPower:
                    Assert.Multiple(() =>
                    {
                        Assert.That(command.TargetPowerW, Is.EqualTo(v.Double("target_power_w")).Within(1e-9));
                        AssertNoUserConfiguration(command);
                        Assert.That(command.BasicResistanceOctet, Is.Null);
                    });
                    break;

                case BtpPage.BasicResistance:
                    Assert.Multiple(() =>
                    {
                        Assert.That(command.BasicResistanceOctet, Is.EqualTo(v.Int("basic_resistance_octet")));
                        AssertNoUserConfiguration(command);
                        Assert.That(command.TargetPowerW, Is.Null);
                    });
                    break;

                default:
                    Assert.Fail(v + ": no expectation for page " + command.Page);
                    break;
            }
        }

        [Test]
        public void EncodesTheWorkedExampleOfTheReference()
        {
            // 75 kg rider, 10 kg bike, 0.70 m wheel, ratio 1.38 then 1.59.
            Assert.Multiple(() =>
            {
                Assert.That(
                    BtpCommandCodec.EncodeUserConfiguration(75.0, 10.0, 0.70, 1.38),
                    Is.EqualTo(new byte[] { 0x37, 0x4C, 0x1D, 0xFF, 0x8F, 0x0C, 0x46, 0x2E }));
                Assert.That(
                    BtpCommandCodec.EncodeUserConfiguration(75.0, 10.0, 0.70, 1.59),
                    Is.EqualTo(new byte[] { 0x37, 0x4C, 0x1D, 0xFF, 0x8F, 0x0C, 0x46, 0x35 }));
            });
        }

        [Test]
        public void TheLayoutIsTheFirmwaresPage37()
        {
            // 300.01 kg = 30001 = 0x7531 little-endian; bike 12.3 kg = 246 steps of 0.05 kg = 0x0F6: low nibble 6 in the
            // HIGH nibble of byte 4 (low nibble F), 0x0F in byte 5; wheel 0.65 m = 65; ratio byte given directly.
            byte[] frame = BtpCommandCodec.EncodeUserConfigurationWithRatioByte(300.01, 12.3, 0.65, 0x99);

            Assert.That(frame, Is.EqualTo(new byte[] { 0x37, 0x31, 0x75, 0xFF, 0x6F, 0x0F, 0x41, 0x99 }));
        }

        [Test]
        public void TheBikeMassIsTwelveBitsSplitAcrossBytes4And5()
        {
            // The bike reads ((cmd[4] & 0xF0) >> 4) | (cmd[5] << 4), in steps of 0.05 kg.
            Assert.Multiple(() =>
            {
                Assert.That(BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75, 0.0, 0.7, 1)[4], Is.EqualTo(0x0F));
                Assert.That(BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75, 0.0, 0.7, 1)[5], Is.EqualTo(0x00));
                Assert.That(BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75, 0.05, 0.7, 1).AsSpan(4, 2).ToArray(), Is.EqualTo(new byte[] { 0x1F, 0x00 }));
                Assert.That(BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75, 0.8, 0.7, 1).AsSpan(4, 2).ToArray(), Is.EqualTo(new byte[] { 0x0F, 0x01 }), "16 steps carry into byte 5");
                Assert.That(BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75, 204.75, 0.7, 1).AsSpan(4, 2).ToArray(), Is.EqualTo(new byte[] { 0xFF, 0xFF }), "4095 steps, the largest bike");
            });
        }

        [Test]
        public void ValuesAreRoundedToTheResolutionOfTheirField()
        {
            byte[] below = BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75.004, 10.012, 0.7049, 5);
            byte[] above = BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75.006, 10.03, 0.7051, 5);

            Assert.Multiple(() =>
            {
                Assert.That(below.AsSpan(1, 2).ToArray(), Is.EqualTo(new byte[] { 0x4C, 0x1D }), "7500 steps of 0.01 kg");
                Assert.That(below[6], Is.EqualTo(70), "70 cm");
                Assert.That(above.AsSpan(1, 2).ToArray(), Is.EqualTo(new byte[] { 0x4D, 0x1D }), "7501 steps");
                Assert.That(above[6], Is.EqualTo(71), "71 cm");
                Assert.That(above.AsSpan(4, 2).ToArray(), Is.EqualTo(new byte[] { 0x9F, 0x0C }), "10.03 kg = 201 steps of 0.05 kg");
            });
        }

        [Test]
        public void TheGearRatioIsRoundedToTheNearestStepOfThreeHundredths()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BtpCommandCodec.GearRatioToByte(1.38), Is.EqualTo(46));
                Assert.That(BtpCommandCodec.GearRatioToByte(1.59), Is.EqualTo(53));
                Assert.That(BtpCommandCodec.GearRatioToByte(1.37), Is.EqualTo(46), "45.67 rounds up");
                Assert.That(BtpCommandCodec.GearRatioToByte(1.36), Is.EqualTo(45), "45.33 rounds down");
                Assert.That(BtpCommandCodec.GearRatioToByte(0.03), Is.EqualTo(1));
                Assert.That(BtpCommandCodec.GearRatioToByte(7.65), Is.EqualTo(255));
                Assert.That(BtpCommandCodec.GearRatioToByte(0.61), Is.EqualTo(20));
                Assert.That(BtpCommandCodec.GearRatioToByte(5.78), Is.EqualTo(193));
            });
        }

        [Test]
        public void EveryRatioOctetFromOneToTwoFiftyFiveRoundTrips()
        {
            for (int octet = 1; octet <= 255; octet++)
            {
                double ratio = BtpCommandCodec.GearRatioFromByte((byte)octet);

                Assert.That(ratio, Is.EqualTo(octet * 0.03).Within(1e-12), "ratio of octet " + octet);
                Assert.That(BtpCommandCodec.GearRatioToByte(ratio), Is.EqualTo(octet), "octet of ratio " + ratio);
            }
        }

        [Test]
        public void TheRatioOctetGivenDirectlyIsWrittenAsItIs()
        {
            for (int octet = 0; octet <= 255; octet++)
            {
                Assert.That(BtpCommandCodec.EncodeUserConfigurationWithRatioByte(75, 10, 0.7, (byte)octet)[7], Is.EqualTo(octet));
            }
        }

        [Test]
        public void ARatioThatRoundsToOctetZeroIsRefusedBecauseTheFirmwareWouldSubstituteOnePointZero()
        {
            // A ratio that is not greater than 0 is replaced by 1.0.
            Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.GearRatioToByte(0.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.GearRatioToByte(0.0149));
            Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.GearRatioToByte(-1.0));
        }

        [Test]
        public void ValuesThatDoNotFitTheirFieldThrow()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(-0.01, 10, 0.7, 1.0), "negative rider mass");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(655.36, 10, 0.7, 1.0), "rider mass above 655.35 kg");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(double.NaN, 10, 0.7, 1.0), "NaN rider mass");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(75, -0.05, 0.7, 1.0), "negative bike mass");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(75, 204.8, 0.7, 1.0), "bike mass above 204.75 kg");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(75, double.NaN, 0.7, 1.0), "NaN bike mass");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(75, 10, 2.56, 1.0), "wheel above 2.55 m");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(75, 10, -0.01, 1.0), "negative wheel");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(75, 10, 0.7, 7.7), "ratio above 7.65");
                Assert.Throws<ArgumentOutOfRangeException>(() => BtpCommandCodec.EncodeUserConfiguration(75, 10, 0.7, double.NaN), "NaN ratio");
            });
        }

        [Test]
        public void TheLargestValuesOfEachFieldAreAccepted()
        {
            byte[] frame = BtpCommandCodec.EncodeUserConfiguration(655.35, 204.75, 2.55, 7.65);

            Assert.That(frame, Is.EqualTo(new byte[] { 0x37, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }));
        }

        [Test]
        public void DecodesTheMassesInTheirOwnUnits()
        {
            BtpCommand command = BtpCommandCodec.Decode(ProtocolVector.ParseHex("37 FF FF FF FF FF FF FF"));

            Assert.Multiple(() =>
            {
                Assert.That(command.UserWeightKg, Is.EqualTo(655.35).Within(1e-9));
                Assert.That(command.BikeWeightKg, Is.EqualTo(204.75).Within(1e-9));
                Assert.That(command.WheelDiameterM, Is.EqualTo(2.55).Within(1e-9));
                Assert.That(command.GearRatioByte, Is.EqualTo((byte)255));
                Assert.That(command.GearRatio, Is.EqualTo(7.65).Within(1e-9));
            });
        }

        [Test]
        public void TheTargetPowerIsQuartersOfAWattLittleEndian()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BtpCommandCodec.Decode(ProtocolVector.ParseHex("31 FF FF FF FF FF E8 03")).TargetPowerW, Is.EqualTo(250.0).Within(1e-9));
                Assert.That(BtpCommandCodec.Decode(ProtocolVector.ParseHex("31 FF FF FF FF FF 01 00")).TargetPowerW, Is.EqualTo(0.25).Within(1e-9));
                Assert.That(BtpCommandCodec.Decode(ProtocolVector.ParseHex("31 FF FF FF FF FF 00 01")).TargetPowerW, Is.EqualTo(64.0).Within(1e-9), "high byte is the second one");
                Assert.That(BtpCommandCodec.Decode(ProtocolVector.ParseHex("31 FF FF FF FF FF FF FF")).TargetPowerW, Is.EqualTo(16383.75).Within(1e-9));
            });
        }

        [Test]
        public void TheBasicResistanceOctetIsByteSevenAsSent()
        {
            BtpCommand command = BtpCommandCodec.Decode(ProtocolVector.ParseHex("30 FF FF FF FF FF FF 2A"));

            Assert.Multiple(() =>
            {
                Assert.That(command.Page, Is.EqualTo(BtpPage.BasicResistance));
                Assert.That(command.BasicResistanceOctet, Is.EqualTo((byte)0x2A));
            });
        }

        [Test]
        public void APageTheBikeDoesNotNotifyCarriesItsPageAlone()
        {
            // 0x32 wind resistance and 0x33 track resistance exist as writes only; 0x36 capabilities is never sent either.
            foreach (byte page in new byte[] { 0x32, 0x33, 0x36, 0x00, 0xF4 })
            {
                bool ok = BtpCommandCodec.TryDecode(new byte[] { page, 1, 2, 3, 4, 5, 6, 7 }, out BtpCommand command);

                Assert.Multiple(() =>
                {
                    Assert.That(ok, Is.True, "page " + page);
                    Assert.That((byte)command.Page, Is.EqualTo(page));
                    AssertNoUserConfiguration(command);
                    Assert.That(command.TargetPowerW, Is.Null);
                    Assert.That(command.BasicResistanceOctet, Is.Null);
                });
            }
        }

        [Test]
        public void TheGearRatioOfADecodedFrameIsTheOctetTimesThreeHundredths()
        {
            BtpCommand command = BtpCommandCodec.Decode(ProtocolVector.ParseHex("37 4C 1D FF 8F 0C 46 2E"));

            Assert.That(command.GearRatio, Is.EqualTo(1.38).Within(1e-12));
        }

        [Test]
        public void EncodedFramesDecodeBackToTheirValues()
        {
            foreach (double userKg in new[] { 0.0, 54.5, 75.0, 120.25, 200.0 })
            {
                foreach (double bikeKg in new[] { 0.0, 7.85, 10.0, 15.5 })
                {
                    BtpCommand command = BtpCommandCodec.Decode(BtpCommandCodec.EncodeUserConfiguration(userKg, bikeKg, 0.7, 2.01));

                    Assert.Multiple(() =>
                    {
                        Assert.That(command.UserWeightKg, Is.EqualTo(userKg).Within(1e-9));
                        Assert.That(command.BikeWeightKg, Is.EqualTo(bikeKg).Within(1e-9));
                        Assert.That(command.WheelDiameterM, Is.EqualTo(0.7).Within(1e-9));
                        Assert.That(command.GearRatioByte, Is.EqualTo((byte)67));
                    });
                }
            }
        }

        [Test]
        public void IgnoresTrailingOctets()
        {
            BtpCommand command = BtpCommandCodec.Decode(ProtocolVector.ParseHex("37 4C 1D FF 8F 0C 46 2E 99 99"));

            Assert.That(command.GearRatioByte, Is.EqualTo((byte)46));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(7)]
        public void RejectsAFrameShorterThanEightOctets(int length)
        {
            byte[] frame = new byte[length];

            Assert.That(BtpCommandCodec.TryDecode(frame, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => BtpCommandCodec.Decode(frame));
        }

        private static void AssertUserConfiguration(BtpCommand command, ProtocolVector v)
        {
            Assert.Multiple(() =>
            {
                Assert.That(command.Page, Is.EqualTo(BtpPage.UserConfiguration), "page");
                Assert.That(command.UserWeightKg, Is.EqualTo(v.Double("user_weight_kg")).Within(1e-9), "rider mass");
                Assert.That(command.BikeWeightKg, Is.EqualTo(v.Double("bike_weight_kg")).Within(1e-9), "bike mass");
                Assert.That(command.WheelDiameterM, Is.EqualTo(v.Double("wheel_diameter_m")).Within(1e-9), "wheel diameter");
                Assert.That(command.GearRatioByte, Is.EqualTo(v.Int("gear_ratio_byte")), "ratio octet");
                Assert.That(command.GearRatio, Is.EqualTo(v.Double("gear_ratio")).Within(1e-9), "ratio");
            });
        }

        private static void AssertNoUserConfiguration(BtpCommand command)
        {
            Assert.Multiple(() =>
            {
                Assert.That(command.UserWeightKg, Is.Null);
                Assert.That(command.BikeWeightKg, Is.Null);
                Assert.That(command.WheelDiameterM, Is.Null);
                Assert.That(command.GearRatioByte, Is.Null);
                Assert.That(command.GearRatio, Is.Null);
            });
        }
    }
}
