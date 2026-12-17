#nullable enable
using System;
using System.Globalization;
using System.Text;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>Direction of a <see cref="BridgeTraceEntry"/>.</summary>
    public enum BridgeTraceKind
    {
        /// <summary>A write to the peripheral.</summary>
        Tx = 0,

        /// <summary>A notification, an indication or a value read from the peripheral.</summary>
        Rx = 1,

        /// <summary>Anything else: scan, connect, MTU, discovery, subscriptions, disconnection.</summary>
        Event = 2,
    }

    /// <summary>
    /// One line of the BLE trace:
    /// <c>&lt;microseconds&gt; &lt;conn&gt; &lt;TX|RX|EV&gt; &lt;characteristic or event&gt; &lt;hex or text&gt;</c>, for example
    /// <c>1234567890 1 RX 2ad2 74 08 a8 0c b4 00 95 40 00 05 00 fa 00 2d 07</c>. The stamp is the protocol clock
    /// (<see cref="BridgeProtocol.TimestampNow"/>); connection 0 is the adapter (scan).
    /// </summary>
    public readonly struct BridgeTraceEntry
    {
        public BridgeTraceEntry(long timestampUs, int connection, BridgeTraceKind kind, string subject, byte[]? data, string? text)
        {
            TimestampUs = timestampUs;
            Connection = connection;
            Kind = kind;
            Subject = subject ?? string.Empty;
            Data = data;
            Text = text;
        }

        public long TimestampUs { get; }

        public int Connection { get; }

        public BridgeTraceKind Kind { get; }

        /// <summary>Short characteristic UUID ("2ad2", or the 128-bit form) for TX and RX; the event name for EV.</summary>
        public string Subject { get; }

        public byte[]? Data { get; }

        public string? Text { get; }

        public string Format()
        {
            var line = new StringBuilder(64);
            line.Append(TimestampUs.ToString(CultureInfo.InvariantCulture));
            line.Append(' ');
            line.Append(Connection.ToString(CultureInfo.InvariantCulture));
            line.Append(' ');
            line.Append(Kind == BridgeTraceKind.Tx ? "TX" : Kind == BridgeTraceKind.Rx ? "RX" : "EV");
            line.Append(' ');
            line.Append(Subject);
            if (Data != null && Data.Length > 0)
            {
                line.Append(' ');
                line.Append(BridgeProtocol.ToSpacedHex(Data));
            }

            if (!string.IsNullOrEmpty(Text))
            {
                line.Append(' ');
                line.Append(Text!.Replace('\n', ' ').Replace('\r', ' '));
            }

            return line.ToString();
        }

        public override string ToString()
        {
            return Format();
        }
    }
}
