#nullable enable
using System;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// Decoder for the Fitness Machine Feature characteristic (0x2ACC, read): the Fitness Machine Features and the
    /// Target Setting Features, two UINT32 bit sets, little-endian, eight octets in all (FTMS v1.0 section 4.3). Read it at
    /// connect to learn what the trainer supports
    /// instead of assuming it; the ZBike answers <c>86 50 00 00 0C 20 00 00</c>.
    /// </summary>
    public static class FtmsFeatureCodec
    {
        public const ushort CharacteristicUuid = FtmsUuids.FitnessMachineFeature;

        public const int WireLength = 8;

        /// <summary>Decodes a value or throws <see cref="ProtocolFormatException"/> when it is not eight octets.</summary>
        public static FtmsFeatures Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out FtmsFeatures features))
            {
                throw new ProtocolFormatException("Fitness Machine Feature: expected " + WireLength + " octets, got " + data.Length + ".");
            }

            return features;
        }

        /// <summary>Decodes a value; false unless it is exactly eight octets.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out FtmsFeatures features)
        {
            int offset = 0;
            if (data.Length != WireLength
                || !WireFormat.TryReadUInt32Le(data, ref offset, out uint fitness)
                || !WireFormat.TryReadUInt32Le(data, ref offset, out uint target))
            {
                features = default;
                return false;
            }

            features = new FtmsFeatures((FitnessMachineFeatureFlags)fitness, (TargetSettingFeatureFlags)target);
            return true;
        }
    }
}
