#nullable enable
using System;

namespace ZSim.Core.Fit
{
    /// <summary>
    /// Thrown by <see cref="FitDecoder.Decode"/> when the bytes are not a well-formed FIT file: a bad header or signature,
    /// a CRC mismatch, a truncated file or a message that does not follow its definition.
    /// </summary>
    public sealed class FitFormatException : Exception
    {
        public FitFormatException(string message)
            : base(message)
        {
        }
    }
}
