#nullable enable
using System;
using System.Buffers.Binary;

namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// Decoder for the Zycle Power Diagram characteristic (db6d0004-..., Read + Notify): 25 pairs of (angle, power),
    /// both UINT16 big-endian, 100 octets. Pairs 0 to 23 are the data points at 0, 15, ..., 345 degrees with the power
    /// in units of 0.1 W; pair 24 is padding (angle 0, power equal to pair 0) so that a client drawing the pairs in
    /// order closes the curve. The frame needs an
    /// ATT MTU of at least 103: request the MTU before enabling the notification, or the frames never arrive.
    /// </summary>
    public static class ZyclePowerDiagramCodec
    {
        public const string CharacteristicUuid = ZycleUuids.Rose;

        public const int WireLength = 100;

        /// <summary>Decodes a frame or throws <see cref="ProtocolFormatException"/>.</summary>
        public static ZyclePowerDiagram Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out ZyclePowerDiagram diagram))
            {
                throw new ProtocolFormatException(
                    "Power Diagram: expected " + WireLength + " octets with the data points at 0, 15, ..., 345 degrees, got " + data.Length + " octets that do not fit.");
            }

            return diagram;
        }

        /// <summary>
        /// Decodes a frame; false when it is shorter than 100 octets or when the angle of a data point is not
        /// 15 x its position (a garbled or foreign frame). The padding pair is read but not checked: see
        /// <see cref="ZyclePowerDiagram.IsPaddingCanonical"/>. Trailing octets are ignored.
        /// </summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out ZyclePowerDiagram diagram)
        {
            if (data.Length < WireLength)
            {
                diagram = default;
                return false;
            }

            for (int bin = 0; bin < ZyclePowerDiagram.BinCount; bin++)
            {
                int angle = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(bin * ZyclePowerDiagram.PairLength));
                if (angle != ZyclePowerDiagram.AngleDegrees(bin))
                {
                    diagram = default;
                    return false;
                }
            }

            diagram = new ZyclePowerDiagram(data);
            return true;
        }
    }
}
