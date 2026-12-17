#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol.Btp;
using ZSim.Core.Protocol.CyclingPower;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Protocol
{
    /// <summary>
    /// The device-layer rule: TryDecode never allocates. Measured on the current thread
    /// after a warm-up, so the JIT and the first-use caches are out of the count.
    /// </summary>
    [TestFixture]
    public class TryDecodeAllocationTests
    {
        private const int Iterations = 5000;

        [Test]
        public void DecodingTheFitnessMachineFeature()
        {
            byte[] data = ProtocolVector.ParseHex("86 50 00 00 0C 20 00 00");

            AssertDoesNotAllocate(() => FtmsFeatureCodec.TryDecode(data, out _));
        }

        [Test]
        public void DecodingTheCyclingPowerFeature()
        {
            byte[] data = ProtocolVector.ParseHex("0C 00 00 00");

            AssertDoesNotAllocate(() => CyclingPowerFeatureCodec.TryDecode(data, out _));
        }

        [Test]
        public void DecodingACyclingPowerMeasurementAndTheCadenceFromTwo()
        {
            byte[] first = ProtocolVector.ParseHex("30 00 FA 00 DB 60 00 00 00 68 C3 0A 00 B4");
            byte[] second = ProtocolVector.ParseHex("30 00 FA 00 F6 60 00 00 00 78 C6 0A 00 BC");
            CyclingPowerMeasurementCodec.TryDecode(first, out CyclingPowerMeasurement a);
            CyclingPowerMeasurementCodec.TryDecode(second, out CyclingPowerMeasurement b);
            double sink = 0;

            AssertDoesNotAllocate(() =>
            {
                CyclingPowerMeasurementCodec.TryDecode(first, out CyclingPowerMeasurement m);
                sink += CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(a, b).GetValueOrDefault() + m.InstantaneousPowerW;
            });

            Assert.That(sink, Is.GreaterThan(0.0));
        }

        [Test]
        public void DecodingZycleCommandAnswers()
        {
            byte[] version = Answer("01 29");
            byte[] cogs = Answer("34 00 55 49 3D 34 2C 26 21 1D 1A 17 15 13 11 0F 0E 0D 0C 0B 0A 09");
            byte[] invalid = Answer("CA");
            var destination = new byte[ZycleCommandCodec.CogsLength];
            int sink = 0;

            AssertDoesNotAllocate(() =>
            {
                ZycleCommandCodec.TryDecode(ZycleCommand.Version, version, out ZycleCommandResponse v);
                ZycleCommandCodec.TryDecode(ZycleCommand.GetCogs, cogs, out ZycleCommandResponse c);
                ZycleCommandCodec.TryDecode(ZycleCommand.GetRaceMode, invalid, out ZycleCommandResponse i);
                c.CopyCogsTo(destination);
                sink += v.FirmwareMinor.GetValueOrDefault() + destination[0] + (i.IsInvalidCommand ? 1 : 0);
            });

            Assert.That(sink, Is.GreaterThan(0));
        }

        [Test]
        public void DecodingAZyclePowerDiagram()
        {
            byte[] frame = new byte[ZyclePowerDiagramCodec.WireLength];
            for (int bin = 0; bin < ZyclePowerDiagram.BinCount; bin++)
            {
                int angle = bin * ZyclePowerDiagram.AngleStepDegrees;
                frame[bin * 4] = (byte)(angle >> 8);
                frame[(bin * 4) + 1] = (byte)angle;
                frame[(bin * 4) + 3] = (byte)(100 + bin);
            }

            long sink = 0;

            AssertDoesNotAllocate(() =>
            {
                ZyclePowerDiagramCodec.TryDecode(frame, out ZyclePowerDiagram diagram);
                sink += diagram.PowerDeciW(5) + (long)diagram.PowerW(23);
            });

            Assert.That(sink, Is.GreaterThan(0));
        }

        [Test]
        public void DecodingBtpCommands()
        {
            byte[] userConfiguration = ProtocolVector.ParseHex("37 4C 1D FF 8F 0C 46 2E");
            byte[] targetPower = ProtocolVector.ParseHex("31 FF FF FF FF FF E8 03");
            byte[] basicResistance = ProtocolVector.ParseHex("30 FF FF FF FF FF FF FA");

            AssertDoesNotAllocate(() =>
            {
                BtpCommandCodec.TryDecode(userConfiguration, out _);
                BtpCommandCodec.TryDecode(targetPower, out _);
                BtpCommandCodec.TryDecode(basicResistance, out _);
            });
        }

        private static byte[] Answer(string payload)
        {
            var answer = new byte[ZycleCommandCodec.ResponseLength];
            ProtocolVector.ParseHex(payload).CopyTo(answer, 0);
            return answer;
        }

        private static void AssertDoesNotAllocate(Action action)
        {
            for (int i = 0; i < 50; i++)
            {
                action();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Iterations; i++)
            {
                action();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.EqualTo(0), "bytes allocated over " + Iterations + " calls");
        }
    }
}
