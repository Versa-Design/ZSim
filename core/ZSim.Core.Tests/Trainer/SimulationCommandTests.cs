#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Trainer
{
    [TestFixture]
    public class SimulationCommandTests
    {
        [TestCase(BikeGeneration.Infinity, 1.225, 0.320, 39, TestName = "Infinity, 0.32 m2 at sea level: Cw 39")]
        [TestCase(BikeGeneration.ZBike20, 1.225, 0.320, 20, TestName = "ZBike 2.0, 0.32 m2 at sea level: half, 20")]
        [TestCase(BikeGeneration.Infinity, 1.0890, 0.300, 33, TestName = "Infinity, 0.30 m2 at 1000 m: 33")]
        [TestCase(BikeGeneration.ZBike20, 1.0890, 0.300, 16, TestName = "ZBike 2.0, 0.30 m2 at 1000 m: 16")]
        [TestCase(BikeGeneration.Infinity, 1.225, 0.208, 25, TestName = "Infinity, supertuck 0.208 m2: 25")]
        public void CwBytePerGeneration(BikeGeneration generation, double rho, double cda, int expected)
        {
            Assert.That(SimulationCommand.CwRawFor(generation, rho, cda), Is.EqualTo(expected));
        }

        [Test]
        public void BothGenerationsEndUpWithTheAppsAeroConstant()
        {
            // Infinity firmware: K = 0.5 x Cw x 0.01; ZBike 2.0 firmware: K = Cw x 0.01. The app wants K = 0.5 rho CdA.
            for (double cda = 0.20; cda <= 0.45; cda += 0.01)
            {
                double wanted = 0.5 * 1.225 * cda;
                double infinityK = 0.5 * SimulationCommand.CwRawFor(BikeGeneration.Infinity, 1.225, cda) * 0.01;
                double zbike20K = SimulationCommand.CwRawFor(BikeGeneration.ZBike20, 1.225, cda) * 0.01;

                Assert.That(infinityK, Is.EqualTo(wanted).Within(0.0025 + 1e-12), "Infinity, CdA " + cda);
                Assert.That(zbike20K, Is.EqualTo(wanted).Within(0.005 + 1e-12), "ZBike 2.0, CdA " + cda);
            }
        }

        [TestCase(0.004, 40)]
        [TestCase(0.0051, 51)]
        [TestCase(0.0025, 25)]
        [TestCase(0.022, 220)]
        [TestCase(0.03, 255)]
        [TestCase(-0.001, 0)]
        [TestCase(double.NaN, 0)]
        public void CrrIsSentInTenThousandths(double crr, int expected)
        {
            Assert.That(SimulationCommand.CrrRawFor(crr), Is.EqualTo(expected));
        }

        [Test]
        public void CreateQuantisesToTheWireResolution()
        {
            SimulationCommand c = SimulationCommand.Create(5.004, -2.0625, 0.00514, 0.32, 1.225, BikeGeneration.Infinity);

            Assert.Multiple(() =>
            {
                Assert.That(c.GradeRaw, Is.EqualTo(500));
                Assert.That(c.WindRaw, Is.EqualTo(-2063), "midpoints round away from zero, like the codec");
                Assert.That(c.CrrRaw, Is.EqualTo(51));
                Assert.That(c.CwRaw, Is.EqualTo(39));
                Assert.That(c.GradePercent, Is.EqualTo(5.0));
                Assert.That(c.WindMps, Is.EqualTo(-2.063));
                Assert.That(c.Crr, Is.EqualTo(0.0051));
                Assert.That(c.CwKgPerM, Is.EqualTo(0.39));
            });
        }

        [Test]
        public void ValuesBeyondTheFieldsAreClamped()
        {
            SimulationCommand c = SimulationCommand.Create(400.0, -50.0, 0.5, 5.0, 1.225, BikeGeneration.Infinity);
            SimulationCommand nan = SimulationCommand.Create(double.NaN, double.PositiveInfinity, double.NaN, double.NaN, 1.225, BikeGeneration.ZBike20);

            Assert.Multiple(() =>
            {
                Assert.That(c.GradeRaw, Is.EqualTo(short.MaxValue));
                Assert.That(c.WindRaw, Is.EqualTo(short.MinValue));
                Assert.That(c.CrrRaw, Is.EqualTo(255));
                Assert.That(c.CwRaw, Is.EqualTo(255));
                Assert.That(nan, Is.EqualTo(new SimulationCommand(0, 0, 0, 0)));
            });
        }

        [Test]
        public void EncodesTheWorkedExampleOfTheProtocolReference()
        {
            // Wind 0, grade +5.00 %, Crr 0.0051, Cw 0.51 kg/m.
            TrainerCommand command = TrainerCommand.ForSimulation(new SimulationCommand(500, 0, 51, 51));

            Assert.That(command.ToControlPointWrite(), Is.EqualTo(new byte[] { 0x11, 0x00, 0x00, 0xF4, 0x01, 0x33, 0x33 }));
        }

        [Test]
        public void TheOperandsRoundTripThroughTheCodecExactly()
        {
            var original = new SimulationCommand(-737, -1633, 44, 39);
            byte[] frame = TrainerCommand.ForSimulation(original).ToControlPointWrite();

            Assert.That(IndoorBikeSimulationParameters.TryReadFrom(frame.AsSpan(1), out IndoorBikeSimulationParameters decoded), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(decoded.GradePercent, Is.EqualTo(-7.37).Within(1e-12));
                Assert.That(decoded.WindSpeedMps, Is.EqualTo(-1.633).Within(1e-12));
                Assert.That(decoded.Crr, Is.EqualTo(0.0044).Within(1e-12));
                Assert.That(decoded.CwKgPerM, Is.EqualTo(0.39).Within(1e-12));
            });
        }

        [Test]
        public void TheOtherCommandsEncodeThroughTheCodec()
        {
            Assert.Multiple(() =>
            {
                Assert.That(TrainerCommand.ForTargetPower(250).ToControlPointWrite(), Is.EqualTo(new byte[] { 0x05, 0xFA, 0x00 }));
                Assert.That(TrainerCommand.ForResistanceLevel(12).ToControlPointWrite(), Is.EqualTo(new byte[] { 0x04, 0x0C }));
                Assert.Throws<InvalidOperationException>(() => TrainerCommand.None.ToControlPointWrite());
            });
        }

        [Test]
        public void AccessorsOfTheWrongKindThrow()
        {
            TrainerCommand power = TrainerCommand.ForTargetPower(200);

            Assert.Multiple(() =>
            {
                Assert.That(power.TargetPowerW, Is.EqualTo(200));
                Assert.Throws<InvalidOperationException>(() => _ = power.Simulation);
                Assert.Throws<InvalidOperationException>(() => _ = power.ResistanceLevel);
                Assert.That(TrainerCommand.None.IsNone, Is.True);
                Assert.That(default(TrainerCommand), Is.EqualTo(TrainerCommand.None));
            });
        }
    }
}
