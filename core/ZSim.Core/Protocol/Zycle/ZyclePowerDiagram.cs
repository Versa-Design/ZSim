#nullable enable
using System;
using System.Buffers.Binary;
using System.Globalization;

namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// One decoded Zycle Power Diagram ("power rose", characteristic db6d0004-..., 100 octets): the rider's power at
    /// 24 crank angles of one revolution, 0 to 345 degrees in steps of 15, and the padding pair the firmware appends
    /// so that a client drawing the pairs in order closes the curve. Power is stored as sent, in units of 0.1 W.
    /// </summary>
    /// <remarks>
    /// The 24 values are kept inline (six 64-bit words) so that <see cref="ZyclePowerDiagramCodec.TryDecode"/> never
    /// allocates. The firmware builds the curve from one load-cell channel, so it shows the magnitude of the pedal
    /// force over the stroke, not a signed torque, and sends it once per pedal revolution, only while the motor is
    /// still.
    /// </remarks>
    public readonly struct ZyclePowerDiagram
    {
        /// <summary>Number of data points in the diagram (the wire frame carries one more pair, the padding).</summary>
        public const int BinCount = 24;

        /// <summary>Crank angle between two data points, in degrees.</summary>
        public const int AngleStepDegrees = 15;

        /// <summary>Wire units per watt (resolution 0.1 W).</summary>
        public const double UnitsPerWatt = 10.0;

        internal const int PairLength = 4;

        private readonly ulong _bins0to3;
        private readonly ulong _bins4to7;
        private readonly ulong _bins8to11;
        private readonly ulong _bins12to15;
        private readonly ulong _bins16to19;
        private readonly ulong _bins20to23;

        /// <summary>Reads a validated 100-octet frame: 25 pairs of (angle, power), both UINT16 big-endian.</summary>
        internal ZyclePowerDiagram(ReadOnlySpan<byte> frame)
        {
            _bins0to3 = Pack(frame, 0);
            _bins4to7 = Pack(frame, 4);
            _bins8to11 = Pack(frame, 8);
            _bins12to15 = Pack(frame, 12);
            _bins16to19 = Pack(frame, 16);
            _bins20to23 = Pack(frame, 20);
            PaddingAngleDegrees = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(BinCount * PairLength));
            PaddingPowerDeciW = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice((BinCount * PairLength) + 2));
        }

        /// <summary>Angle of the padding pair as sent: 0 on every firmware to date.</summary>
        public int PaddingAngleDegrees { get; }

        /// <summary>Power of the padding pair as sent, in 0.1 W: the first data point's value on every firmware to date.</summary>
        public ushort PaddingPowerDeciW { get; }

        /// <summary>True when the padding pair is what the published format promises: angle 0, power equal to data point 0.</summary>
        public bool IsPaddingCanonical
        {
            get { return PaddingAngleDegrees == 0 && PaddingPowerDeciW == PowerDeciW(0); }
        }

        /// <summary>Crank angle of data point <paramref name="bin"/> (0 to 23) in degrees: 15 x bin.</summary>
        public static int AngleDegrees(int bin)
        {
            RequireBin(bin);
            return bin * AngleStepDegrees;
        }

        /// <summary>Power of data point <paramref name="bin"/> (0 to 23) in units of 0.1 W, as sent.</summary>
        public ushort PowerDeciW(int bin)
        {
            RequireBin(bin);
            ulong word;
            switch (bin >> 2)
            {
                case 0:
                    word = _bins0to3;
                    break;
                case 1:
                    word = _bins4to7;
                    break;
                case 2:
                    word = _bins8to11;
                    break;
                case 3:
                    word = _bins12to15;
                    break;
                case 4:
                    word = _bins16to19;
                    break;
                default:
                    word = _bins20to23;
                    break;
            }

            return (ushort)(word >> ((bin & 3) * 16));
        }

        /// <summary>Power of data point <paramref name="bin"/> (0 to 23) in watts.</summary>
        public double PowerW(int bin)
        {
            return PowerDeciW(bin) / UnitsPerWatt;
        }

        /// <summary>Copies the 24 powers, in watts, into <paramref name="destination"/> (at least 24 entries).</summary>
        public void CopyPowersWTo(Span<double> destination)
        {
            if (destination.Length < BinCount)
            {
                throw new ArgumentException("The destination must hold at least " + BinCount + " values.", nameof(destination));
            }

            for (int bin = 0; bin < BinCount; bin++)
            {
                destination[bin] = PowerW(bin);
            }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} points, {1:0.0} W at 0 degrees, {2:0.0} W at 180 degrees",
                BinCount,
                PowerW(0),
                PowerW(BinCount / 2));
        }

        private static void RequireBin(int bin)
        {
            if (bin < 0 || bin >= BinCount)
            {
                throw new ArgumentOutOfRangeException(nameof(bin), bin, "A power diagram has " + BinCount + " data points (0 to " + (BinCount - 1) + ").");
            }
        }

        private static ulong Pack(ReadOnlySpan<byte> frame, int firstBin)
        {
            ulong word = 0;
            for (int i = 0; i < 4; i++)
            {
                ushort power = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(((firstBin + i) * PairLength) + 2));
                word |= (ulong)power << (16 * i);
            }

            return word;
        }
    }
}
