#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>The file header of a FIT file (FIT Protocol, "File Header"): 12 bytes, or 14 with a header CRC.</summary>
    public readonly struct FitFileHeader
    {
        internal FitFileHeader(int size, byte protocolVersion, ushort profileVersion, uint dataSize, ushort? headerCrc)
        {
            Size = size;
            ProtocolVersion = protocolVersion;
            ProfileVersion = profileVersion;
            DataSize = dataSize;
            HeaderCrc = headerCrc;
        }

        /// <summary>Size of the header in bytes (12 or 14).</summary>
        public int Size { get; }

        /// <summary>The protocol version byte: major in the high nibble, minor in the low nibble (0x20 is 2.0).</summary>
        public byte ProtocolVersion { get; }

        public int ProtocolMajor
        {
            get { return ProtocolVersion >> 4; }
        }

        public int ProtocolMinor
        {
            get { return ProtocolVersion & 0x0F; }
        }

        /// <summary>The profile version as stored (<c>major * 1000 + minor</c> for current SDKs).</summary>
        public ushort ProfileVersion { get; }

        /// <summary>Number of bytes of messages between the header and the file CRC.</summary>
        public uint DataSize { get; }

        /// <summary>The header CRC as stored; null for a 12-byte header. Zero means "not computed".</summary>
        public ushort? HeaderCrc { get; }
    }
}
