#nullable enable
using System;
using System.Buffers.Binary;
using System.Globalization;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// Value of Supported Resistance Level Range (0x2AD6) or Supported Power Range (0x2AD8): minimum,
    /// maximum and minimum increment. The device layer takes the bike's limits from here instead of
    /// hard-coding a scale: the Infinity reports resistance 0-20 and power 0-2000 W since firmware 1.40,
    /// and 0-200 / 0-4000 W on firmware 1.39; the ZBike 2.0 reports 0-200 / 0-4000 W.
    /// </summary>
    public readonly struct FtmsSupportedRange
    {
        public FtmsSupportedRange(int minimum, int maximum, int increment)
        {
            Minimum = minimum;
            Maximum = maximum;
            Increment = increment;
        }

        public int Minimum { get; }

        public int Maximum { get; }

        public int Increment { get; }

        /// <summary>True when <paramref name="value"/> lies between the minimum and the maximum, inclusive.</summary>
        public bool Contains(int value)
        {
            return value >= Minimum && value <= Maximum;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}..{1} step {2}", Minimum, Maximum, Increment);
        }
    }

    /// <summary>
    /// Decoder for the two FTMS range characteristics: three little-endian SINT16 values (FTMS v1.0
    /// sections 4.12 and 4.14). The values are plain integers: the ZBike does not apply the specification's
    /// 0.1 resolution to the resistance range (the public guide, section 4.4).
    /// </summary>
    public static class FtmsSupportedRangeCodec
    {
        public const int WireLength = 6;

        /// <summary>Decodes a range or throws <see cref="ProtocolFormatException"/> when the value is not six octets.</summary>
        public static FtmsSupportedRange Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out FtmsSupportedRange range))
            {
                throw new ProtocolFormatException("Supported range: expected " + WireLength + " octets, got " + data.Length + ".");
            }

            return range;
        }

        /// <summary>Decodes a range; false unless the value is exactly six octets.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out FtmsSupportedRange range)
        {
            if (data.Length != WireLength)
            {
                range = default;
                return false;
            }

            range = new FtmsSupportedRange(
                BinaryPrimitives.ReadInt16LittleEndian(data),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(4)));
            return true;
        }
    }
}
