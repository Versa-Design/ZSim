#nullable enable
using System;

namespace ZSim.Core.Protocol
{
    /// <summary>
    /// Thrown by the <c>Decode</c> methods of the protocol codecs when a frame cannot be decoded
    /// (too short for its flags, wrong response code, wrong length). The <c>TryDecode</c> methods
    /// return <c>false</c> instead and never throw; the device layer uses those on the hot path.
    /// </summary>
    public sealed class ProtocolFormatException : Exception
    {
        public ProtocolFormatException(string message)
            : base(message)
        {
        }
    }
}
