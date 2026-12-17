#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Protocol
{
    /// <summary>The Button Event characteristic.</summary>
    [TestFixture]
    public class ZycleButtonEventTests
    {
        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.ZycleButtonEventVectors))]
        public void DecodesAndReEncodesTheFixtureFrame(ProtocolVector v)
        {
            ZycleButtonEvent frame = ZycleButtonEventCodec.Decode(v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(frame.Sequence, Is.EqualTo(v.Int("sequence")), "sequence");
                Assert.That(frame.Button, Is.EqualTo(v.Int("button")), "button");
                Assert.That((byte)frame.Press, Is.EqualTo(v.Int("press")), "press");
                Assert.That(frame.Function, Is.EqualTo(v.HexInt("function")), "function");
                Assert.That((byte)frame.Source, Is.EqualTo(v.Int("source")), "source");
                if (!v.Has("legacy_v114"))
                {
                    Assert.That(ZycleButtonEventCodec.Encode(frame), Is.EqualTo(v.Bytes), "round trip");
                }
            });
        }

        [Test]
        public void TheFrameIsSequenceButtonPressFunctionSource()
        {
            ZycleButtonEvent frame = ZycleButtonEventCodec.Decode(new byte[] { 0x2A, 0x04, 0x01, 0x55, 0x00 });
            ZycleButtonEvent virtualPress = ZycleButtonEventCodec.Decode(new byte[] { 0x2B, 0x08, 0x00, 0x30, 0x01 });

            Assert.Multiple(() =>
            {
                Assert.That(ZycleButtonEventCodec.CharacteristicUuid, Is.EqualTo("db6d0007-a18d-44ae-90f1-38d01dec8f51"), "0x0006 is Factory");
                Assert.That(ZycleButtonEventCodec.WireLength, Is.EqualTo(5));
                Assert.That(ZycleButtonEventCodec.MinimumLength, Is.EqualTo(4));
                Assert.That(frame.Source, Is.EqualTo(ZycleButtonSource.Button));
                Assert.That(virtualPress.Source, Is.EqualTo(ZycleButtonSource.Virtual));
                Assert.That(virtualPress.ToString(), Is.EqualTo("#43 button 8 Short (0x30) virtual"));
                Assert.That(virtualPress, Is.Not.EqualTo(new ZycleButtonEvent(43, 8, ZycleButtonPress.Short, 0x30)), "the source is part of the event");
                Assert.That(frame.Sequence, Is.EqualTo(42));
                Assert.That(frame.Button, Is.EqualTo(4));
                Assert.That(frame.Press, Is.EqualTo(ZycleButtonPress.Long));
                Assert.That(frame.Function, Is.EqualTo(0x55));
                Assert.That(frame.ToString(), Is.EqualTo("#42 button 4 Long (0x55)"));
                Assert.That(frame, Is.EqualTo(new ZycleButtonEvent(42, 4, ZycleButtonPress.Long, 0x55)));
            });
        }

        [TestCase(1, true, false)]
        [TestCase(2, true, false)]
        [TestCase(3, true, true)]
        [TestCase(4, true, true)]
        [TestCase(5, false, true)]
        [TestCase(6, false, true)]
        [TestCase(7, false, false)]
        [TestCase(8, false, false)]
        public void ButtonsOneToFourAreTheLeftShifterAndThreeToSixTheInnerOnes(int button, bool left, bool inner)
        {
            var frame = new ZycleButtonEvent(0, (byte)button, ZycleButtonPress.Short, 0x01);

            Assert.Multiple(() =>
            {
                Assert.That(frame.IsLeftShifter, Is.EqualTo(left));
                Assert.That(frame.IsInnerButton, Is.EqualTo(inner));
            });
        }

        [TestCase(new byte[0])]
        [TestCase(new byte[] { 0x01, 0x03, 0x00 })]
        [TestCase(new byte[] { 0x01, 0x00, 0x00, 0x50 })]
        [TestCase(new byte[] { 0x01, 0x09, 0x00, 0x50 })]
        [TestCase(new byte[] { 0x01, 0x03, 0x02, 0x50 })]
        [TestCase(new byte[] { 0x01, 0x03, 0x00, 0x50, 0x02 })]
        public void AFrameThatIsNotAButtonPressIsRefused(byte[] data)
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZycleButtonEventCodec.TryDecode(data, out _), Is.False);
                Assert.That(() => ZycleButtonEventCodec.Decode(data), Throws.TypeOf<ProtocolFormatException>());
            });
        }

        [Test]
        public void OctetsAfterTheFifthAreIgnoredAndAFourOctetFrameIsARealPress()
        {
            Assert.That(ZycleButtonEventCodec.TryDecode(new byte[] { 0x07, 0x05, 0x00, 0x52, 0x01, 0xAA, 0xBB }, out ZycleButtonEvent frame), Is.True);
            Assert.That(frame, Is.EqualTo(new ZycleButtonEvent(7, 5, ZycleButtonPress.Short, 0x52, ZycleButtonSource.Virtual)));
            Assert.That(ZycleButtonEventCodec.TryDecode(new byte[] { 0x07, 0x05, 0x00, 0x52 }, out frame), Is.True);
            Assert.That(frame.Source, Is.EqualTo(ZycleButtonSource.Button));
            Assert.That(ZycleButtonEventCodec.Encode(frame), Is.EqualTo(new byte[] { 0x07, 0x05, 0x00, 0x52, 0x00 }), "Encode always writes V1.15");
        }

        [Test]
        public void TryDecodeAllocatesNothing()
        {
            byte[] data = { 0x01, 0x03, 0x00, 0x50, 0x00 };
            ZycleButtonEventCodec.TryDecode(data, out _);
            long before = GC.GetAllocatedBytesForCurrentThread();
            int decoded = 0;
            for (int i = 0; i < 1000; i++)
            {
                if (ZycleButtonEventCodec.TryDecode(data, out ZycleButtonEvent frame) && frame.IsInnerButton)
                {
                    decoded++;
                }
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Multiple(() =>
            {
                Assert.That(decoded, Is.EqualTo(1000));
                Assert.That(allocated, Is.EqualTo(0));
            });
        }
    }
}
