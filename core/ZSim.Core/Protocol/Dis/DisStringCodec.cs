#nullable enable
using System;
using System.Text;

namespace ZSim.Core.Protocol.Dis
{
    /// <summary>
    /// Decoder for the UTF-8 string characteristics of the Device Information Service. The ZBikes send the bare
    /// string (<c>ble_srv_ascii_to_utf8</c> takes its length from <c>strlen</c>);
    /// other devices sometimes append a C terminator or a zero-filled buffer, so the value is cut at the first NUL
    /// and surrounding whitespace is trimmed.
    /// </summary>
    /// <remarks>Returning a string allocates; DIS is read once per connection, never on the telemetry path.</remarks>
    public static class DisStringCodec
    {
        /// <summary>Decodes a value; never throws (invalid UTF-8 sequences become U+FFFD).</summary>
        public static string Decode(ReadOnlySpan<byte> data)
        {
            int end = data.IndexOf((byte)0);
            if (end >= 0)
            {
                data = data.Slice(0, end);
            }

            return Encoding.UTF8.GetString(data).Trim();
        }
    }
}
