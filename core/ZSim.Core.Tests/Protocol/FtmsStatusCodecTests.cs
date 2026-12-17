#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class FtmsStatusCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.StatusVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            FtmsStatus status = FtmsStatusCodec.Decode(v.Bytes);

            Assert.That(status.OpCode, Is.EqualTo((FtmsStatusOpCode)v.HexInt("op_code")), "op code");
            switch (status.OpCode)
            {
                case FtmsStatusOpCode.TargetResistanceLevelChanged:
                    Assert.That(status.TargetResistanceLevel, Is.EqualTo(v.Int("resistance_level")));
                    Assert.That(status.TargetPowerW, Is.Null);
                    Assert.That(status.Simulation, Is.Null);
                    break;
                case FtmsStatusOpCode.TargetPowerChanged:
                    Assert.That(status.TargetPowerW, Is.EqualTo(v.Int("target_power_w")));
                    Assert.That(status.TargetResistanceLevel, Is.Null);
                    Assert.That(status.Simulation, Is.Null);
                    break;
                case FtmsStatusOpCode.IndoorBikeSimulationParametersChanged:
                    Assert.That(status.Simulation, Is.Not.Null);
                    IndoorBikeSimulationParameters p = status.Simulation!.Value;
                    Assert.Multiple(() =>
                    {
                        Assert.That(p.WindSpeedMps, Is.EqualTo(v.Double("wind_speed_mps")).Within(1e-9), "wind");
                        Assert.That(p.GradePercent, Is.EqualTo(v.Double("grade_percent")).Within(1e-9), "grade");
                        Assert.That(p.Crr, Is.EqualTo(v.Double("crr")).Within(1e-9), "Crr");
                        Assert.That(p.CwKgPerM, Is.EqualTo(v.Double("cw_kg_per_m")).Within(1e-9), "Cw");
                    });
                    break;
                default:
                    Assert.Fail(v + ": unexpected status op code " + status.OpCode);
                    break;
            }
        }

        [Test]
        public void TheResistanceParameterIsOneOctet()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FtmsStatusCodec.Decode(new byte[] { 0x07, 0x96 }).TargetResistanceLevel, Is.EqualTo(150), "firmware 1.39 scale");
                Assert.That(FtmsStatusCodec.Decode(new byte[] { 0x07, 0x0F }).TargetResistanceLevel, Is.EqualTo(15), "firmware 1.40+ scale");
                Assert.That(FtmsStatusCodec.Decode(new byte[] { 0x07, 0x96, 0x00 }).TargetResistanceLevel, Is.EqualTo(150), "trailing octet ignored");
            });
        }

        [Test]
        public void TargetPowerIsSigned()
        {
            Assert.That(FtmsStatusCodec.Decode(new byte[] { 0x08, 0xFF, 0xFF }).TargetPowerW, Is.EqualTo(-1));
        }

        [Test]
        public void OpCodesWithoutADecodedParameterStillDecode()
        {
            FtmsStatus started = FtmsStatusCodec.Decode(new byte[] { 0x04 });
            FtmsStatus lost = FtmsStatusCodec.Decode(new byte[] { 0xFF });

            Assert.Multiple(() =>
            {
                Assert.That(started.OpCode, Is.EqualTo(FtmsStatusOpCode.StartedOrResumedByUser));
                Assert.That(started.TargetResistanceLevel, Is.Null);
                Assert.That(started.TargetPowerW, Is.Null);
                Assert.That(started.Simulation, Is.Null);
                Assert.That(lost.OpCode, Is.EqualTo(FtmsStatusOpCode.ControlPermissionLost));
            });
        }

        [Test]
        public void RejectsEmptyAndTruncatedFrames()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FtmsStatusCodec.TryDecode(Array.Empty<byte>(), out _), Is.False, "empty");
                Assert.That(FtmsStatusCodec.TryDecode(new byte[] { 0x07 }, out _), Is.False, "0x07 without its octet");
                Assert.That(FtmsStatusCodec.TryDecode(new byte[] { 0x08, 0x2C }, out _), Is.False, "0x08 with one octet");
                Assert.That(FtmsStatusCodec.TryDecode(new byte[] { 0x12, 0x00, 0x00, 0x2C, 0x01, 0x33 }, out _), Is.False, "0x12 with five octets");
            });
            Assert.Throws<ProtocolFormatException>(() => FtmsStatusCodec.Decode(Array.Empty<byte>()));
        }
    }
}
