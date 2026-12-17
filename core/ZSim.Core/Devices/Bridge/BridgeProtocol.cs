#nullable enable
using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// Names, codes and value formats of the BLE bridge protocol, version <see cref="Version"/> (tools/ble-bridge/PROTOCOL.md):
    /// newline-delimited JSON over the stdin and stdout of ZSim.BleBridge.exe, requests answered by id, unsolicited events.
    /// Shared by <see cref="BridgeClient"/> (the core side) and <see cref="BridgeServer"/> (the bridge side).
    /// </summary>
    public static class BridgeProtocol
    {
        /// <summary>Protocol version exchanged by <c>hello</c>; both sides must agree.</summary>
        public const int Version = 1;

        /// <summary>The ATT MTU before any exchange (Bluetooth Core, Vol 3 Part F, 3.2.8).</summary>
        public const int DefaultAttMtu = 23;

        /// <summary>Request operation names (the <c>op</c> field).</summary>
        public static class Ops
        {
            public const string Hello = "hello";
            public const string ScanStart = "scan.start";
            public const string ScanStop = "scan.stop";
            public const string Connect = "connect";
            public const string Disconnect = "disconnect";
            public const string MtuRequest = "mtu.request";
            public const string Discover = "discover";
            public const string Subscribe = "subscribe";
            public const string Unsubscribe = "unsubscribe";
            public const string Read = "read";
            public const string Write = "write";
            public const string Cancel = "cancel";
            public const string Quit = "quit";
        }

        /// <summary>Unsolicited event names (the <c>event</c> field).</summary>
        public static class Events
        {
            public const string Advertisement = "advertisement";
            public const string Connected = "connected";
            public const string Disconnected = "disconnected";
            public const string Notification = "notification";
            public const string Log = "log";
            public const string ScanStopped = "scan.stopped";
        }

        /// <summary>Error codes (the <c>error</c> field of a failed response).</summary>
        public static class Errors
        {
            public const string BadRequest = "badRequest";
            public const string UnknownOp = "unknownOp";
            public const string NotReady = "notReady";
            public const string ProtocolMismatch = "protocolMismatch";
            public const string RadioOff = "radioOff";
            public const string RadioUnavailable = "radioUnavailable";
            public const string NotFound = "notFound";
            public const string Timeout = "timeout";
            public const string Cancelled = "cancelled";
            public const string NotConnected = "notConnected";
            public const string AccessDenied = "accessDenied";
            public const string Unreachable = "unreachable";
            public const string ProtocolError = "protocolError";
            public const string NotSupported = "notSupported";
            public const string Internal = "internal";

            /// <summary>Client side only: no bridge process is running.</summary>
            public const string BridgeUnavailable = "bridgeUnavailable";

            /// <summary>Client side only: the bridge process ended while the request was pending.</summary>
            public const string BridgeExited = "bridgeExited";
        }

        /// <summary>Disconnection reasons (the <c>reason</c> field of <c>disconnected</c>).</summary>
        public static class Reasons
        {
            public const string Local = "local";
            public const string Remote = "remote";
            public const string LinkLoss = "linkLoss";
            public const string Error = "error";
            public const string Unknown = "unknown";
        }

        /// <summary>Log levels (the <c>level</c> field of <c>log</c>).</summary>
        public static class Levels
        {
            public const string Debug = "debug";
            public const string Info = "info";
            public const string Warning = "warning";
            public const string Error = "error";
        }

        /// <summary>
        /// The protocol clock: <see cref="Stopwatch.GetTimestamp"/> in microseconds. On Windows that is
        /// QueryPerformanceCounter, the same counter in every process, so a <c>ts</c> from the bridge compares directly
        /// with this value read in Unity.
        /// </summary>
        public static long TimestampNow()
        {
            long ticks = Stopwatch.GetTimestamp();
            long frequency = Stopwatch.Frequency;
            long seconds = ticks / frequency;
            long remainder = ticks % frequency;
            return (seconds * 1_000_000L) + (remainder * 1_000_000L / frequency);
        }

        /// <summary>Lower-case hex without separators ("7408a8"); empty for no octets.</summary>
        public static string ToHex(ReadOnlySpan<byte> data)
        {
            if (data.IsEmpty)
            {
                return string.Empty;
            }

            var text = new StringBuilder(data.Length * 2);
            for (int i = 0; i < data.Length; i++)
            {
                text.Append(HexDigit(data[i] >> 4));
                text.Append(HexDigit(data[i] & 0x0F));
            }

            return text.ToString();
        }

        /// <summary>Lower-case hex pairs separated by spaces ("74 08 a8"), the BLE trace format.</summary>
        public static string ToSpacedHex(ReadOnlySpan<byte> data)
        {
            if (data.IsEmpty)
            {
                return string.Empty;
            }

            var text = new StringBuilder((data.Length * 3) - 1);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0)
                {
                    text.Append(' ');
                }

                text.Append(HexDigit(data[i] >> 4));
                text.Append(HexDigit(data[i] & 0x0F));
            }

            return text.ToString();
        }

        /// <summary>Parses an even number of hex digits, either case, no separators; the empty string is zero octets.</summary>
        public static bool TryParseHex(string? text, out byte[] data)
        {
            data = Array.Empty<byte>();
            if (text == null || (text.Length % 2) != 0)
            {
                return false;
            }

            var result = new byte[text.Length / 2];
            for (int i = 0; i < result.Length; i++)
            {
                int high = HexValue(text[2 * i]);
                int low = HexValue(text[(2 * i) + 1]);
                if (high < 0 || low < 0)
                {
                    return false;
                }

                result[i] = (byte)((high << 4) | low);
            }

            data = result;
            return true;
        }

        /// <summary>A 48-bit Bluetooth address as "C8:10:2E:00:00:01" (most significant octet first, upper case).</summary>
        public static string FormatAddress(ulong address)
        {
            var text = new StringBuilder(17);
            for (int shift = 40; shift >= 0; shift -= 8)
            {
                int octet = (int)((address >> shift) & 0xFF);
                text.Append(char.ToUpperInvariant(HexDigit(octet >> 4)));
                text.Append(char.ToUpperInvariant(HexDigit(octet & 0x0F)));
                if (shift > 0)
                {
                    text.Append(':');
                }
            }

            return text.ToString();
        }

        /// <summary>Parses "C8:10:2E:00:00:01" (or with '-' separators, either case) into a 48-bit address.</summary>
        public static bool TryParseAddress(string? text, out ulong address)
        {
            address = 0;
            if (text == null || text.Length != 17)
            {
                return false;
            }

            ulong value = 0;
            for (int octet = 0; octet < 6; octet++)
            {
                int offset = octet * 3;
                if (octet > 0 && text[offset - 1] != ':' && text[offset - 1] != '-')
                {
                    return false;
                }

                int high = HexValue(text[offset]);
                int low = HexValue(text[offset + 1]);
                if (high < 0 || low < 0)
                {
                    return false;
                }

                value = (value << 8) | (uint)((high << 4) | low);
            }

            address = value;
            return true;
        }

        /// <summary>The wire form of a UUID: always the 128-bit lower-case form.</summary>
        public static string FormatUuid(BleUuid uuid)
        {
            return uuid.ToString();
        }

        public static string FormatReason(BleDisconnectReason reason)
        {
            switch (reason)
            {
                case BleDisconnectReason.LocalRequest:
                    return Reasons.Local;
                case BleDisconnectReason.RemoteRequest:
                    return Reasons.Remote;
                case BleDisconnectReason.LinkLoss:
                    return Reasons.LinkLoss;
                case BleDisconnectReason.Error:
                    return Reasons.Error;
                default:
                    return Reasons.Unknown;
            }
        }

        public static BleDisconnectReason ParseReason(string? reason)
        {
            switch (reason)
            {
                case Reasons.Local:
                    return BleDisconnectReason.LocalRequest;
                case Reasons.Remote:
                    return BleDisconnectReason.RemoteRequest;
                case Reasons.LinkLoss:
                    return BleDisconnectReason.LinkLoss;
                case Reasons.Error:
                    return BleDisconnectReason.Error;
                default:
                    return BleDisconnectReason.Unknown;
            }
        }

        public static string FormatRadio(BridgeRadioState state)
        {
            switch (state)
            {
                case BridgeRadioState.On:
                    return "on";
                case BridgeRadioState.Off:
                    return "off";
                case BridgeRadioState.Unavailable:
                    return "unavailable";
                default:
                    return "unknown";
            }
        }

        public static BridgeRadioState ParseRadio(string? state)
        {
            switch (state)
            {
                case "on":
                    return BridgeRadioState.On;
                case "off":
                    return BridgeRadioState.Off;
                case "unavailable":
                    return BridgeRadioState.Unavailable;
                default:
                    return BridgeRadioState.Unknown;
            }
        }

        /// <summary>Milliseconds for a timeout field, at least 1, clamped to int.</summary>
        internal static long ToMilliseconds(TimeSpan timeout)
        {
            double milliseconds = Math.Ceiling(timeout.TotalMilliseconds);
            if (milliseconds < 1)
            {
                return 1;
            }

            return milliseconds > int.MaxValue ? int.MaxValue : (long)milliseconds;
        }

        internal static string Shorten(string text, int max = 160)
        {
            return text.Length <= max ? text : text.Substring(0, max) + "...";
        }

        internal static string Invariant(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static char HexDigit(int value)
        {
            return (char)(value < 10 ? '0' + value : 'a' + (value - 10));
        }

        private static int HexValue(char digit)
        {
            if (digit >= '0' && digit <= '9')
            {
                return digit - '0';
            }

            if (digit >= 'a' && digit <= 'f')
            {
                return digit - 'a' + 10;
            }

            if (digit >= 'A' && digit <= 'F')
            {
                return digit - 'A' + 10;
            }

            return -1;
        }
    }

    /// <summary>State of the Bluetooth radio as the bridge reports it.</summary>
    public enum BridgeRadioState
    {
        Unknown = 0,
        On = 1,
        Off = 2,

        /// <summary>No adapter, or one without Bluetooth LE central support.</summary>
        Unavailable = 3,
    }
}
