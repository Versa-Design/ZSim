#nullable enable
using System;
using System.Buffers.Binary;
using NUnit.Framework;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Session
{
    [TestFixture]
    public class RiderSnapshotCodecTests
    {
        private static readonly RiderSnapshot Typical = new RiderSnapshot(
            "pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting);

        [Test]
        public void ATypicalSnapshotRoundTrips()
        {
            byte[] frame = RiderSnapshotCodec.Encode(Typical);
            RiderSnapshot decoded = RiderSnapshotCodec.Decode(frame);

            Assert.Multiple(() =>
            {
                Assert.That(decoded, Is.EqualTo(Typical));
                Assert.That(decoded == Typical, Is.True);
                Assert.That(decoded.GetHashCode(), Is.EqualTo(Typical.GetHashCode()));
                Assert.That(frame.Length, Is.EqualTo(RiderSnapshotCodec.MinFrameLength + "pacer_carmen".Length + "w1_coast_loop".Length));
                Assert.That(RiderSnapshotCodec.GetEncodedLength(Typical), Is.EqualTo(frame.Length));
            });
        }

        [Test]
        public void ExtremeValuesRoundTripBitForBit()
        {
            string longId = new string('x', 255);
            var extreme = new RiderSnapshot(
                longId,
                string.Empty,
                float.MaxValue,
                -0.0f,
                float.NaN,
                ushort.MaxValue,
                byte.MaxValue,
                byte.MaxValue,
                byte.MaxValue,
                (RiderPose)200,
                long.MaxValue,
                (RiderSnapshotFlags)0xFFFFFFFFu);
            var unicode = new RiderSnapshot("ciclista_ñandú_🚴", "ruta_ç", 0f, 2.5f, 0f, 0, 0, 0, 0, RiderPose.Supertuck, 0, RiderSnapshotFlags.None);

            RiderSnapshot decodedExtreme = RiderSnapshotCodec.Decode(RiderSnapshotCodec.Encode(extreme));
            RiderSnapshot decodedUnicode = RiderSnapshotCodec.Decode(RiderSnapshotCodec.Encode(unicode));

            Assert.Multiple(() =>
            {
                Assert.That(decodedExtreme, Is.EqualTo(extreme));
                Assert.That(BitConverter.SingleToInt32Bits(decodedExtreme.LaneM), Is.EqualTo(BitConverter.SingleToInt32Bits(-0.0f)));
                Assert.That(float.IsNaN(decodedExtreme.SpeedMps), Is.True);
                Assert.That((byte)decodedExtreme.Pose, Is.EqualTo(200), "unknown poses from newer senders are kept");
                Assert.That(decodedUnicode, Is.EqualTo(unicode));
            });
        }

        [Test]
        public void TheLayoutIsLittleEndianWithAVersionedHeader()
        {
            var snapshot = new RiderSnapshot("ab", "r", 1.0f, 0f, 0f, 0x0102, 3, 4, 5, RiderPose.Standing, 0x0807060504030201, (RiderSnapshotFlags)0x0A0B0C0D);
            byte[] frame = RiderSnapshotCodec.Encode(snapshot);

            Assert.Multiple(() =>
            {
                Assert.That(frame[0], Is.EqualTo(0x5A), "magic");
                Assert.That(frame[1], Is.EqualTo(1), "version");
                Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(2)), Is.EqualTo(frame.Length), "frame length");
                Assert.That(frame[4], Is.EqualTo(2), "rider id length");
                Assert.That(frame[5], Is.EqualTo((byte)'a'));
                Assert.That(frame[7], Is.EqualTo(1), "route id length");
                Assert.That(BinaryPrimitives.ReadInt32LittleEndian(frame.AsSpan(9)), Is.EqualTo(BitConverter.SingleToInt32Bits(1.0f)), "s");
                Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(21)), Is.EqualTo(0x0102), "power");
                Assert.That(frame[23], Is.EqualTo(3), "cadence");
                Assert.That(frame[24], Is.EqualTo(4), "heart rate");
                Assert.That(frame[25], Is.EqualTo(5), "gear");
                Assert.That(frame[26], Is.EqualTo((byte)RiderPose.Standing), "pose");
                Assert.That(frame[27], Is.EqualTo(0x01), "t_ms low octet first");
                Assert.That(frame[34], Is.EqualTo(0x08), "t_ms high octet last");
                Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(35)), Is.EqualTo(0x0A0B0C0Du), "flags");
                Assert.That(frame.Length, Is.EqualTo(39));
            });
        }

        [Test]
        public void ALaterVersionWithAppendedFieldsStillDecodes()
        {
            byte[] v1 = RiderSnapshotCodec.Encode(Typical);
            byte[] v2 = new byte[v1.Length + 4 + 3];
            v1.CopyTo(v2, 0);
            v2[1] = 2;
            BinaryPrimitives.WriteUInt16LittleEndian(v2.AsSpan(2), (ushort)(v1.Length + 4));
            v2[v1.Length] = 0xEE; // a field version 1 does not know

            bool ok = RiderSnapshotCodec.TryDecode(v2, out RiderSnapshot decoded, out int consumed);

            Assert.That(ok, Is.True);
            Assert.That(decoded, Is.EqualTo(Typical));
            Assert.That(consumed, Is.EqualTo(v1.Length + 4), "the trailing 3 octets belong to the next frame");
        }

        [Test]
        public void ConcatenatedFramesDecodeOneAfterAnother()
        {
            RiderSnapshot second = Typical.WithTime(999).WithFlags(RiderSnapshotFlags.Remote);
            byte[] a = RiderSnapshotCodec.Encode(Typical);
            byte[] b = RiderSnapshotCodec.Encode(second);
            byte[] both = new byte[a.Length + b.Length];
            a.CopyTo(both, 0);
            b.CopyTo(both, a.Length);

            Assert.That(RiderSnapshotCodec.TryDecode(both, out RiderSnapshot first, out int length), Is.True);
            Assert.That(RiderSnapshotCodec.TryDecode(both.AsSpan(length), out RiderSnapshot next, out _), Is.True);
            Assert.That(first, Is.EqualTo(Typical));
            Assert.That(next, Is.EqualTo(second));
        }

        [Test]
        public void MalformedFramesAreRejectedWithoutThrowing()
        {
            byte[] good = RiderSnapshotCodec.Encode(Typical);

            byte[] badMagic = (byte[])good.Clone();
            badMagic[0] = 0x00;
            byte[] versionZero = (byte[])good.Clone();
            versionZero[1] = 0;
            byte[] tooLong = (byte[])good.Clone();
            BinaryPrimitives.WriteUInt16LittleEndian(tooLong.AsSpan(2), (ushort)(good.Length + 1));
            byte[] tooShortLength = (byte[])good.Clone();
            BinaryPrimitives.WriteUInt16LittleEndian(tooShortLength.AsSpan(2), RiderSnapshotCodec.MinFrameLength - 1);
            byte[] emptyRider = (byte[])good.Clone();
            emptyRider[4] = 0;
            byte[] overrun = (byte[])good.Clone();
            overrun[4] = 250;
            byte[] hugeTime = (byte[])good.Clone();
            BinaryPrimitives.WriteUInt64LittleEndian(hugeTime.AsSpan(good.Length - 12), ulong.MaxValue);

            Assert.Multiple(() =>
            {
                Assert.That(RiderSnapshotCodec.TryDecode(ReadOnlySpan<byte>.Empty, out _), Is.False, "empty");
                Assert.That(RiderSnapshotCodec.TryDecode(good.AsSpan(0, 3), out _), Is.False, "header cut");
                Assert.That(RiderSnapshotCodec.TryDecode(good.AsSpan(0, good.Length - 1), out _), Is.False, "body cut");
                Assert.That(RiderSnapshotCodec.TryDecode(badMagic, out _), Is.False, "magic");
                Assert.That(RiderSnapshotCodec.TryDecode(versionZero, out _), Is.False, "version 0");
                Assert.That(RiderSnapshotCodec.TryDecode(tooLong, out _), Is.False, "length beyond the data");
                Assert.That(RiderSnapshotCodec.TryDecode(tooShortLength, out _), Is.False, "length below the minimum");
                Assert.That(RiderSnapshotCodec.TryDecode(emptyRider, out _), Is.False, "no rider id");
                Assert.That(RiderSnapshotCodec.TryDecode(overrun, out _), Is.False, "id overruns the frame");
                Assert.That(RiderSnapshotCodec.TryDecode(hugeTime, out _), Is.False, "t_ms beyond 2^63-1");
                Assert.Throws<FormatException>(() => RiderSnapshotCodec.Decode(badMagic));
            });
        }

        [Test]
        public void EncodingRejectsWhatTheWireCannotCarry()
        {
            var noRider = new RiderSnapshot(string.Empty, "r", 0f, 0f, 0f, 0, 0, 0, 0, RiderPose.Hoods, 0, RiderSnapshotFlags.None);
            var longRoute = new RiderSnapshot("a", new string('é', 128), 0f, 0f, 0f, 0, 0, 0, 0, RiderPose.Hoods, 0, RiderSnapshotFlags.None);
            RiderSnapshot negativeTime = Typical.WithTime(-1);

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => RiderSnapshotCodec.Encode(noRider));
                Assert.Throws<ArgumentException>(() => RiderSnapshotCodec.Encode(longRoute), "256 UTF-8 octets");
                Assert.Throws<ArgumentOutOfRangeException>(() => RiderSnapshotCodec.Encode(negativeTime));
                Assert.Throws<ArgumentException>(() => RiderSnapshotCodec.Encode(Typical, new byte[10]));
                Assert.Throws<ArgumentException>(() => RiderSnapshotCodec.Encode(default(RiderSnapshot)));
            });
        }

        [Test]
        public void EqualityCoversEveryField()
        {
            RiderSnapshot[] variants =
            {
                new RiderSnapshot("other", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "other", 2345.67f, -0.75f, 9.12f, 145, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.68f, -0.75f, 9.12f, 145, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.70f, 9.12f, 145, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.13f, 145, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 146, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 89, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 88, 142, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 88, 141, 8, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 88, 141, 7, RiderPose.Drops, 123456, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 88, 141, 7, RiderPose.Hoods, 123457, RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting),
                new RiderSnapshot("pacer_carmen", "w1_coast_loop", 2345.67f, -0.75f, 9.12f, 145, 88, 141, 7, RiderPose.Hoods, 123456, RiderSnapshotFlags.Npc),
            };

            foreach (RiderSnapshot variant in variants)
            {
                Assert.That(variant, Is.Not.EqualTo(Typical), variant.ToString());
                Assert.That(variant != Typical, Is.True);
            }
        }
    }
}
