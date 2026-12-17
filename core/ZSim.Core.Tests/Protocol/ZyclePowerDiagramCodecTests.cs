#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class ZyclePowerDiagramCodecTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.ZyclePowerDiagramVectors))]
        public void DecodesTheFixtureVector(ProtocolVector v)
        {
            ZyclePowerDiagram diagram = ZyclePowerDiagramCodec.Decode(v.Bytes);

            IReadOnlyList<int> expectedPowers = v.IntList("power_deci_w");
            IReadOnlyList<int> expectedAngles = v.IntList("angles_degrees");
            Assert.Multiple(() =>
            {
                Assert.That(expectedPowers, Has.Count.EqualTo(ZyclePowerDiagram.BinCount));
                for (int bin = 0; bin < ZyclePowerDiagram.BinCount; bin++)
                {
                    Assert.That(diagram.PowerDeciW(bin), Is.EqualTo(expectedPowers[bin]), "power of bin " + bin);
                    Assert.That(ZyclePowerDiagram.AngleDegrees(bin), Is.EqualTo(expectedAngles[bin]), "angle of bin " + bin);
                    Assert.That(diagram.PowerW(bin), Is.EqualTo(expectedPowers[bin] / 10.0).Within(1e-9), "watts of bin " + bin);
                }

                Assert.That(diagram.PaddingAngleDegrees, Is.EqualTo(v.Int("padding_angle_degrees")), "padding angle");
                Assert.That(diagram.PaddingPowerDeciW, Is.EqualTo(v.Int("padding_power_deci_w")), "padding power");
                Assert.That(diagram.IsPaddingCanonical, Is.True, "padding repeats point 0 at angle 0");
            });
        }

        [Test]
        public void TheAnglesRunFromZeroToThreeHundredFortyFiveInStepsOfFifteen()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZyclePowerDiagram.BinCount, Is.EqualTo(24));
                Assert.That(ZyclePowerDiagram.AngleStepDegrees, Is.EqualTo(15));
                Assert.That(ZyclePowerDiagram.AngleDegrees(0), Is.EqualTo(0));
                Assert.That(ZyclePowerDiagram.AngleDegrees(1), Is.EqualTo(15));
                Assert.That(ZyclePowerDiagram.AngleDegrees(23), Is.EqualTo(345));
                Assert.That(
                    Enumerable.Range(0, ZyclePowerDiagram.BinCount).Select(ZyclePowerDiagram.AngleDegrees),
                    Is.EqualTo(Enumerable.Range(0, 24).Select(i => i * 15)));
            });
        }

        [Test]
        public void ThePowerOfEachPointIsBigEndianInTenthsOfAWatt()
        {
            // Point 3 = 0x1234 = 4660 -> 466.0 W; point 4 = 0x00FF; the angle octets are not the power.
            byte[] frame = Frame(bin => bin == 3 ? 0x1234 : bin == 4 ? 0x00FF : 0, 0);

            ZyclePowerDiagram diagram = ZyclePowerDiagramCodec.Decode(frame);

            Assert.Multiple(() =>
            {
                Assert.That(frame[3 * 4 + 2], Is.EqualTo(0x12));
                Assert.That(diagram.PowerDeciW(3), Is.EqualTo(0x1234));
                Assert.That(diagram.PowerW(3), Is.EqualTo(466.0).Within(1e-9));
                Assert.That(diagram.PowerDeciW(4), Is.EqualTo(0x00FF));
                Assert.That(diagram.PowerW(4), Is.EqualTo(25.5).Within(1e-9));
                Assert.That(diagram.PowerDeciW(2), Is.EqualTo(0));
                Assert.That(diagram.PowerDeciW(5), Is.EqualTo(0));
            });
        }

        [Test]
        public void EveryPointKeepsItsOwnPowerWhateverItsNeighboursAre()
        {
            // The values are packed four to a word: a distinct value per point catches any mix-up between points.
            byte[] frame = Frame(bin => 1000 + (bin * 37), 0);

            ZyclePowerDiagram diagram = ZyclePowerDiagramCodec.Decode(frame);

            for (int bin = 0; bin < ZyclePowerDiagram.BinCount; bin++)
            {
                Assert.That(diagram.PowerDeciW(bin), Is.EqualTo(1000 + (bin * 37)), "bin " + bin);
            }
        }

        [Test]
        public void ThePaddingPairIsReadButNotChecked()
        {
            // The published format promises angle 0 and power equal to point 0; a future firmware may use the pair for
            // something else (a "gathering" status, for one), so it must not make the frame undecodable.
            byte[] frame = Frame(bin => 2000 + bin, 0);
            frame[96] = 0x00;
            frame[97] = 0x5A;
            frame[98] = 0xBE;
            frame[99] = 0xEF;

            bool ok = ZyclePowerDiagramCodec.TryDecode(frame, out ZyclePowerDiagram diagram);

            Assert.Multiple(() =>
            {
                Assert.That(ok, Is.True);
                Assert.That(diagram.PaddingAngleDegrees, Is.EqualTo(90));
                Assert.That(diagram.PaddingPowerDeciW, Is.EqualTo(0xBEEF));
                Assert.That(diagram.IsPaddingCanonical, Is.False);
                Assert.That(diagram.PowerDeciW(0), Is.EqualTo(2000));
            });
        }

        [Test]
        public void ThePaddingWithTheRightAngleButAnotherPowerIsNotCanonical()
        {
            byte[] frame = Frame(bin => 2000, 1999);

            Assert.That(ZyclePowerDiagramCodec.Decode(frame).IsPaddingCanonical, Is.False);
        }

        [Test]
        public void CopiesThePowersInWatts()
        {
            ZyclePowerDiagram diagram = ZyclePowerDiagramCodec.Decode(Frame(bin => 100 * (bin + 1), 100));
            double[] watts = new double[ZyclePowerDiagram.BinCount];

            diagram.CopyPowersWTo(watts);

            Assert.That(watts, Is.EqualTo(Enumerable.Range(1, 24).Select(i => 10.0 * i)));
            Assert.Throws<ArgumentException>(() => diagram.CopyPowersWTo(new double[23]));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(96)]
        [TestCase(99)]
        public void RejectsAFrameShorterThanOneHundredOctets(int length)
        {
            byte[] frame = Frame(bin => 2000, 2000).Take(length).ToArray();

            Assert.That(ZyclePowerDiagramCodec.TryDecode(frame, out _), Is.False);
            Assert.Throws<ProtocolFormatException>(() => ZyclePowerDiagramCodec.Decode(frame));
        }

        [Test]
        public void RejectsAFrameWhoseDataPointAngleIsNotFifteenTimesItsPosition()
        {
            for (int bin = 0; bin < ZyclePowerDiagram.BinCount; bin++)
            {
                byte[] frame = Frame(b => 2000, 2000);
                frame[bin * 4 + 1] ^= 0x01;

                Assert.That(ZyclePowerDiagramCodec.TryDecode(frame, out _), Is.False, "angle of bin " + bin + " off by one");
            }

            byte[] swapped = Frame(b => 2000, 2000);
            (swapped[5], swapped[9]) = (swapped[9], swapped[5]);
            Assert.That(ZyclePowerDiagramCodec.TryDecode(swapped, out _), Is.False, "points 1 and 2 out of order");
        }

        [Test]
        public void RejectsAFrameInLittleEndianByteOrder()
        {
            // Angle 15 as 0F 00 instead of 00 0F: the angle check is what tells a foreign frame from a rose.
            byte[] frame = Frame(b => 2000, 2000);
            frame[4] = 0x0F;
            frame[5] = 0x00;

            Assert.That(ZyclePowerDiagramCodec.TryDecode(frame, out _), Is.False);
        }

        [Test]
        public void IgnoresTrailingOctets()
        {
            byte[] frame = Frame(bin => 2000, 2000).Concat(new byte[] { 1, 2, 3 }).ToArray();

            Assert.That(ZyclePowerDiagramCodec.Decode(frame).PowerDeciW(23), Is.EqualTo(2000));
        }

        [TestCase(-1)]
        [TestCase(24)]
        public void AskingForAPointThatDoesNotExistThrows(int bin)
        {
            ZyclePowerDiagram diagram = ZyclePowerDiagramCodec.Decode(Frame(b => 2000, 2000));

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => diagram.PowerDeciW(bin));
                Assert.Throws<ArgumentOutOfRangeException>(() => diagram.PowerW(bin));
                Assert.Throws<ArgumentOutOfRangeException>(() => ZyclePowerDiagram.AngleDegrees(bin));
            });
        }

        /// <summary>A well-formed 100-octet frame: 24 points at 15 degree steps with the given powers, then the padding pair.</summary>
        private static byte[] Frame(Func<int, int> powerOfBin, int paddingPower)
        {
            byte[] frame = new byte[100];
            for (int bin = 0; bin < 24; bin++)
            {
                int angle = 15 * bin;
                int power = powerOfBin(bin);
                frame[bin * 4] = (byte)(angle >> 8);
                frame[(bin * 4) + 1] = (byte)angle;
                frame[(bin * 4) + 2] = (byte)(power >> 8);
                frame[(bin * 4) + 3] = (byte)power;
            }

            frame[98] = (byte)(paddingPower >> 8);
            frame[99] = (byte)paddingPower;
            return frame;
        }
    }
}
