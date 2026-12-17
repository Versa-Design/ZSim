#nullable enable
using System;
using System.Buffers.Binary;
using System.Text;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Compact binary form of a <see cref="RiderSnapshot"/>, little-endian, with a versioned header. It stands in
    /// for the protobuf schema (no packages in the core) with the same fields and order.
    /// </summary>
    /// <remarks>
    /// Frame, version 1 (36 octets plus the two identifiers):
    /// <code>
    /// off  size  field
    ///   0     1  magic 0x5A ('Z')
    ///   1     1  version (1)
    ///   2     2  frame length in octets, header included (u16)
    ///   4     1  rider id length n (1-255), then n octets of UTF-8
    ///   .     1  route id length m (0-255), then m octets of UTF-8
    ///   .     4  s, distance along the route, m (IEEE-754 float32)
    ///   .     4  lane offset, m (float32)
    ///   .     4  speed, m/s (float32)
    ///   .     2  power, W (u16)
    ///   .     1  cadence, rpm (u8)
    ///   .     1  heart rate, bpm (u8)
    ///   .     1  gear index (u8)
    ///   .     1  pose (u8)
    ///   .     8  t_ms (u64, at most 2^63-1)
    ///   .     4  flags (u32)
    /// </code>
    /// Compatibility: a reader accepts any version from 1 up and ignores octets past the version-1 fields up to the
    /// frame length, so later versions may only append fields. The frame length lets several frames share one
    /// datagram (<see cref="TryDecode(ReadOnlySpan{byte}, out RiderSnapshot, out int)"/> reports what it consumed).
    /// </remarks>
    public static class RiderSnapshotCodec
    {
        public const byte Magic = 0x5A;

        public const byte CurrentVersion = 1;

        public const int HeaderLength = 4;

        /// <summary>Octets of a version-1 frame besides the identifier text: header, two length octets, numbers.</summary>
        public const int MinFrameLength = HeaderLength + 2 + NumericLength;

        /// <summary>Longest identifier, in UTF-8 octets.</summary>
        public const int MaxIdOctets = 255;

        private const int NumericLength = 4 + 4 + 4 + 2 + 1 + 1 + 1 + 1 + 8 + 4;

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, false);

        /// <summary>
        /// Encoded size of <paramref name="snapshot"/>. Throws <see cref="ArgumentException"/> when the rider id is empty
        /// or an identifier is longer than 255 UTF-8 octets, and <see cref="ArgumentOutOfRangeException"/> for a negative time.
        /// </summary>
        public static int GetEncodedLength(in RiderSnapshot snapshot)
        {
            int riderOctets = Utf8.GetByteCount(snapshot.RiderId);
            int routeOctets = Utf8.GetByteCount(snapshot.RouteId);
            Validate(snapshot, riderOctets, routeOctets);
            return MinFrameLength + riderOctets + routeOctets;
        }

        /// <summary>Encodes into a new array.</summary>
        public static byte[] Encode(in RiderSnapshot snapshot)
        {
            byte[] frame = new byte[GetEncodedLength(snapshot)];
            Encode(snapshot, frame);
            return frame;
        }

        /// <summary>Encodes into <paramref name="destination"/> and returns the octets written.</summary>
        public static int Encode(in RiderSnapshot snapshot, Span<byte> destination)
        {
            string riderId = snapshot.RiderId;
            string routeId = snapshot.RouteId;
            int riderOctets = Utf8.GetByteCount(riderId);
            int routeOctets = Utf8.GetByteCount(routeId);
            Validate(snapshot, riderOctets, routeOctets);
            int length = MinFrameLength + riderOctets + routeOctets;
            if (destination.Length < length)
            {
                throw new ArgumentException("The destination must hold at least " + length + " octets.", nameof(destination));
            }

            destination[0] = Magic;
            destination[1] = CurrentVersion;
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(2), (ushort)length);
            int offset = HeaderLength;
            destination[offset++] = (byte)riderOctets;
            offset += Utf8.GetBytes(riderId.AsSpan(), destination.Slice(offset, riderOctets));
            destination[offset++] = (byte)routeOctets;
            offset += Utf8.GetBytes(routeId.AsSpan(), destination.Slice(offset, routeOctets));
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(offset), BitConverter.SingleToInt32Bits(snapshot.DistanceM));
            offset += 4;
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(offset), BitConverter.SingleToInt32Bits(snapshot.LaneM));
            offset += 4;
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(offset), BitConverter.SingleToInt32Bits(snapshot.SpeedMps));
            offset += 4;
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(offset), snapshot.PowerW);
            offset += 2;
            destination[offset++] = snapshot.CadenceRpm;
            destination[offset++] = snapshot.HeartRateBpm;
            destination[offset++] = snapshot.GearIndex;
            destination[offset++] = (byte)snapshot.Pose;
            BinaryPrimitives.WriteUInt64LittleEndian(destination.Slice(offset), (ulong)snapshot.TimeMs);
            offset += 8;
            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(offset), (uint)snapshot.Flags);
            offset += 4;
            return offset;
        }

        /// <summary>Decodes one frame or throws <see cref="FormatException"/> naming what is wrong with it.</summary>
        public static RiderSnapshot Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out RiderSnapshot snapshot, out _, out string? error))
            {
                throw new FormatException("RiderSnapshot: " + error);
            }

            return snapshot;
        }

        /// <summary>Decodes one frame; false when it is malformed. Never throws.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out RiderSnapshot snapshot)
        {
            return TryDecode(data, out snapshot, out _, out _);
        }

        /// <summary>
        /// Decodes the frame at the start of <paramref name="data"/>; <paramref name="frameLength"/> is the number of
        /// octets it occupies (the next frame, if any, starts there). False when it is malformed. Never throws.
        /// </summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out RiderSnapshot snapshot, out int frameLength)
        {
            return TryDecode(data, out snapshot, out frameLength, out _);
        }

        private static bool TryDecode(ReadOnlySpan<byte> data, out RiderSnapshot snapshot, out int frameLength, out string? error)
        {
            snapshot = default;
            frameLength = 0;
            if (data.Length < HeaderLength)
            {
                error = "shorter than the " + HeaderLength + "-octet header.";
                return false;
            }

            if (data[0] != Magic)
            {
                error = "bad magic 0x" + data[0].ToString("X2", System.Globalization.CultureInfo.InvariantCulture) + ".";
                return false;
            }

            if (data[1] < 1)
            {
                error = "version 0 does not exist.";
                return false;
            }

            int length = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2));
            if (length < MinFrameLength || length > data.Length)
            {
                error = "frame length " + length + " is outside " + MinFrameLength + ".." + data.Length + ".";
                return false;
            }

            ReadOnlySpan<byte> frame = data.Slice(0, length);
            int offset = HeaderLength;
            int riderOctets = frame[offset++];
            if (riderOctets == 0 || offset + riderOctets + 1 > length)
            {
                error = "bad rider id length " + riderOctets + ".";
                return false;
            }

            string riderId = Utf8.GetString(frame.Slice(offset, riderOctets));
            offset += riderOctets;
            int routeOctets = frame[offset++];
            if (offset + routeOctets + NumericLength > length)
            {
                error = "route id length " + routeOctets + " overruns the frame.";
                return false;
            }

            string routeId = Utf8.GetString(frame.Slice(offset, routeOctets));
            offset += routeOctets;
            float distance = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(frame.Slice(offset)));
            offset += 4;
            float lane = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(frame.Slice(offset)));
            offset += 4;
            float speed = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(frame.Slice(offset)));
            offset += 4;
            ushort power = BinaryPrimitives.ReadUInt16LittleEndian(frame.Slice(offset));
            offset += 2;
            byte cadence = frame[offset++];
            byte heartRate = frame[offset++];
            byte gear = frame[offset++];
            var pose = (RiderPose)frame[offset++];
            ulong time = BinaryPrimitives.ReadUInt64LittleEndian(frame.Slice(offset));
            offset += 8;
            if (time > long.MaxValue)
            {
                error = "t_ms " + time + " exceeds 2^63-1.";
                return false;
            }

            var flags = (RiderSnapshotFlags)BinaryPrimitives.ReadUInt32LittleEndian(frame.Slice(offset));
            snapshot = new RiderSnapshot(riderId, routeId, distance, lane, speed, power, cadence, heartRate, gear, pose, (long)time, flags);
            frameLength = length;
            error = null;
            return true;
        }

        private static void Validate(in RiderSnapshot snapshot, int riderOctets, int routeOctets)
        {
            if (riderOctets == 0)
            {
                throw new ArgumentException("A snapshot needs a rider id.", nameof(snapshot));
            }

            if (riderOctets > MaxIdOctets || routeOctets > MaxIdOctets)
            {
                throw new ArgumentException("Rider and route ids are limited to " + MaxIdOctets + " UTF-8 octets.", nameof(snapshot));
            }

            if (snapshot.TimeMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(snapshot), snapshot.TimeMs, "The snapshot time cannot be negative.");
            }
        }
    }
}
