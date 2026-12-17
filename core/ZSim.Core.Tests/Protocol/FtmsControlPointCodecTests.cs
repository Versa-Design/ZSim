#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class FtmsControlPointCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.ControlPointWriteVectors))]
        public void EncodesTheFixtureWrite(ProtocolVector v)
        {
            byte[] encoded = EncodeFromDecodedFields(v);

            Assert.That(encoded, Is.EqualTo(v.Bytes), v.Note ?? string.Empty);
        }

        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.ControlPointIndicationVectors))]
        public void DecodesTheFixtureIndication(ProtocolVector v)
        {
            FtmsControlPointResponse response = FtmsControlPointCodec.DecodeResponse(v.Bytes);
            int expectedResult = v.HexInt("result");

            Assert.Multiple(() =>
            {
                Assert.That(response.RequestOpCode, Is.EqualTo((FtmsOpCode)v.HexInt("request_op_code")), "request op code");
                Assert.That(response.Result, Is.EqualTo((FtmsResultCode)expectedResult), "result");
                Assert.That(response.IsSuccess, Is.EqualTo(expectedResult == 0x01), "IsSuccess");
            });
        }

        [TestCase(0x01, FtmsResultCode.Success, true)]
        [TestCase(0x02, FtmsResultCode.OpCodeNotSupported, false)]
        [TestCase(0x03, FtmsResultCode.InvalidParameter, false)]
        [TestCase(0x04, FtmsResultCode.OperationFailed, false)]
        [TestCase(0x05, FtmsResultCode.ControlNotPermitted, false)]
        public void DecodesEveryResultCode(int raw, FtmsResultCode expected, bool success)
        {
            FtmsControlPointResponse response = FtmsControlPointCodec.DecodeResponse(new[] { (byte)0x80, (byte)0x05, (byte)raw });

            Assert.Multiple(() =>
            {
                Assert.That(response.RequestOpCode, Is.EqualTo(FtmsOpCode.SetTargetPower));
                Assert.That(response.Result, Is.EqualTo(expected));
                Assert.That(response.IsSuccess, Is.EqualTo(success));
            });
        }

        [Test]
        public void PreservesAResultCodeTheEnumDoesNotName()
        {
            FtmsControlPointResponse response = FtmsControlPointCodec.DecodeResponse(new byte[] { 0x80, 0x04, 0x09 });

            Assert.That((byte)response.Result, Is.EqualTo(0x09));
            Assert.That(response.IsSuccess, Is.False);
        }

        [Test]
        public void RejectsAnIndicationThatDoesNotStartWithTheResponseCode()
        {
            byte[] frame = { 0x00, 0x04, 0x01 };

            Assert.That(FtmsControlPointCodec.TryDecodeResponse(frame, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => FtmsControlPointCodec.DecodeResponse(frame));
        }

        [Test]
        public void RejectsAShortIndication()
        {
            Assert.That(FtmsControlPointCodec.TryDecodeResponse(new byte[] { 0x80, 0x04 }, out _), Is.False);
            Assert.That(FtmsControlPointCodec.TryDecodeResponse(Array.Empty<byte>(), out _), Is.False);
        }

        [Test]
        public void SetTargetPowerIsLittleEndianAndSigned()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FtmsControlPointCodec.EncodeSetTargetPower(2000), Is.EqualTo(new byte[] { 0x05, 0xD0, 0x07 }));
                Assert.That(FtmsControlPointCodec.EncodeSetTargetPower(0), Is.EqualTo(new byte[] { 0x05, 0x00, 0x00 }));
                Assert.That(FtmsControlPointCodec.EncodeSetTargetPower(-1), Is.EqualTo(new byte[] { 0x05, 0xFF, 0xFF }));
            });
        }

        [Test]
        public void SetTargetResistanceLevelIsOneOctet()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FtmsControlPointCodec.EncodeSetTargetResistanceLevel(0), Is.EqualTo(new byte[] { 0x04, 0x00 }));
                Assert.That(FtmsControlPointCodec.EncodeSetTargetResistanceLevel(20), Is.EqualTo(new byte[] { 0x04, 0x14 }));
                Assert.That(FtmsControlPointCodec.EncodeSetTargetResistanceLevel(200), Is.EqualTo(new byte[] { 0x04, 0xC8 }));
            });
        }

        [Test]
        public void OperandsThatDoNotFitTheirFieldThrow()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => FtmsControlPointCodec.EncodeSetTargetResistanceLevel(256));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtmsControlPointCodec.EncodeSetTargetResistanceLevel(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtmsControlPointCodec.EncodeSetTargetPower(32768));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtmsControlPointCodec.EncodeSetTargetPower(-32769));
                Assert.Throws<ArgumentOutOfRangeException>(() => Encode(0.0, 400.0, 0.0051, 0.51), "grade above 327.67 %");
                Assert.Throws<ArgumentOutOfRangeException>(() => Encode(40.0, 0.0, 0.0051, 0.51), "wind above 32.767 m/s");
                Assert.Throws<ArgumentOutOfRangeException>(() => Encode(0.0, 0.0, 0.03, 0.51), "Crr above 0.0255");
                Assert.Throws<ArgumentOutOfRangeException>(() => Encode(0.0, 0.0, 0.0051, 2.56), "Cw above 2.55 kg/m");
                Assert.Throws<ArgumentOutOfRangeException>(() => Encode(0.0, -0.01, -0.0001, 0.51), "negative Crr");
            });
        }

        [Test]
        public void SimulationOperandsRoundToTheWireResolution()
        {
            byte[] frame = Encode(0.0004, 1.004, 0.00514, 0.514);

            Assert.That(frame, Is.EqualTo(new byte[] { 0x11, 0x00, 0x00, 0x64, 0x00, 0x33, 0x33 }));
        }

        [Test]
        public void SimulationOperandsRoundTrip()
        {
            var original = new IndoorBikeSimulationParameters(-2.5, -7.25, 0.004, 0.32);
            byte[] frame = FtmsControlPointCodec.EncodeSetIndoorBikeSimulation(original);

            Assert.That(IndoorBikeSimulationParameters.TryReadFrom(frame.AsSpan(1), out IndoorBikeSimulationParameters decoded), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(decoded.WindSpeedMps, Is.EqualTo(original.WindSpeedMps).Within(1e-9));
                Assert.That(decoded.GradePercent, Is.EqualTo(original.GradePercent).Within(1e-9));
                Assert.That(decoded.Crr, Is.EqualTo(original.Crr).Within(1e-9));
                Assert.That(decoded.CwKgPerM, Is.EqualTo(original.CwKgPerM).Within(1e-9));
            });
        }

        private static byte[] Encode(double windMps, double gradePercent, double crr, double cwKgPerM)
        {
            return FtmsControlPointCodec.EncodeSetIndoorBikeSimulation(new IndoorBikeSimulationParameters(windMps, gradePercent, crr, cwKgPerM));
        }

        private static byte[] EncodeFromDecodedFields(ProtocolVector v)
        {
            var opCode = (FtmsOpCode)v.HexInt("op_code");
            switch (opCode)
            {
                case FtmsOpCode.RequestControl:
                    return FtmsControlPointCodec.EncodeRequestControl();
                case FtmsOpCode.SetTargetResistanceLevel:
                    return FtmsControlPointCodec.EncodeSetTargetResistanceLevel(v.Int("resistance_level"));
                case FtmsOpCode.SetTargetPower:
                    return FtmsControlPointCodec.EncodeSetTargetPower(v.Int("target_power_w"));
                case FtmsOpCode.SetIndoorBikeSimulationParameters:
                    return Encode(v.Double("wind_speed_mps"), v.Double("grade_percent"), v.Double("crr"), v.Double("cw_kg_per_m"));
                default:
                    // Procedures the bike does not implement appear in the fixtures as op-code-only probes.
                    Assert.That(v.Bytes, Has.Length.EqualTo(1), v + ": no encoder for op code " + opCode + " with operands");
                    return FtmsControlPointCodec.EncodeOpCodeOnly(opCode);
            }
        }
    }
}
