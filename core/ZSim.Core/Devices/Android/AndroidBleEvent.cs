#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Android
{
    /// <summary>The kinds of event line the plugin writes (the first field).</summary>
    public enum AndroidBleEventKind
    {
        /// <summary><c>adapter state</c></summary>
        Adapter = 0,

        /// <summary><c>scan address rssi connectable name serviceUuids serviceData</c></summary>
        Scan = 1,

        /// <summary><c>scanFailed code</c></summary>
        ScanFailed = 2,

        /// <summary><c>connected connection bondState attempts</c></summary>
        Connected = 3,

        /// <summary><c>disconnected connection status requested wasConnected</c></summary>
        Disconnected = 4,

        /// <summary><c>done connection operation status value data</c></summary>
        Done = 5,

        /// <summary><c>notify connection service characteristic hex</c></summary>
        Notify = 6,

        /// <summary><c>mtu connection mtu</c></summary>
        Mtu = 7,

        /// <summary><c>bond address state previous</c></summary>
        Bond = 8,

        /// <summary><c>log level message</c></summary>
        Log = 9,
    }

    /// <summary>
    /// One event of the Java plugin, parsed from its line: the kind, then fields separated by
    /// <see cref="AndroidBleProtocol.FieldSeparator"/> (the format is documented on eu.zycle.zsim.ble.ZsimBle). Only the
    /// properties of its kind are set. The <c>Format*</c> methods
    /// write the same lines as the plugin, for fakes and tests.
    /// </summary>
    public sealed class AndroidBleEvent
    {
        private const char Separator = AndroidBleProtocol.FieldSeparator;

        private AndroidBleEvent(AndroidBleEventKind kind)
        {
            Kind = kind;
        }

        public AndroidBleEventKind Kind { get; }

        /// <summary>adapter.</summary>
        public AndroidAdapterState AdapterState { get; private set; }

        /// <summary>scan: the advertisement, with the address as platform id; null for other kinds.</summary>
        public BleAdvertisement? Advertisement { get; private set; }

        /// <summary>scan: the advertising PDU was connectable.</summary>
        public bool Connectable { get; private set; }

        /// <summary>
        /// scanFailed: the ScanCallback error code or a plugin code; disconnected and done: the GATT status (0 or more) or a
        /// plugin code (<see cref="AndroidBlePluginCodes"/>, negative).
        /// </summary>
        public int Status { get; private set; }

        /// <summary>connected, disconnected, done, notify, mtu: the connection number chosen by the C# side.</summary>
        public int Connection { get; private set; }

        /// <summary>done: the operation number chosen by the C# side.</summary>
        public int Operation { get; private set; }

        /// <summary>done: the MTU after an MTU request (0 for other operations); mtu: the new MTU.</summary>
        public int Value { get; private set; }

        /// <summary>done: the hex value of a read or the service list of a discovery (empty when none); log: the message.</summary>
        public string Text { get; private set; } = string.Empty;

        /// <summary>connected: the bond state at connection; bond: the new bond state (BluetoothDevice.BOND_*).</summary>
        public int BondState { get; private set; }

        /// <summary>bond: the previous bond state.</summary>
        public int PreviousBondState { get; private set; }

        /// <summary>connected: connection attempts made, more than 1 after a GATT 133 retry.</summary>
        public int Attempts { get; private set; }

        /// <summary>disconnected: this side asked for it (disconnect, cancelled or abandoned attempt).</summary>
        public bool Requested { get; private set; }

        /// <summary>disconnected: the link had been up (false: the connection attempt failed).</summary>
        public bool WasConnected { get; private set; }

        /// <summary>bond: the device address.</summary>
        public string? Address { get; private set; }

        /// <summary>notify: the service of the characteristic; null when the stack did not say.</summary>
        public BleUuid? Service { get; private set; }

        /// <summary>notify.</summary>
        public BleUuid Characteristic { get; private set; }

        /// <summary>notify: the value, a fresh array.</summary>
        public byte[] Payload { get; private set; } = Array.Empty<byte>();

        /// <summary>log: 0 debug, 1 info, 2 warning, 3 error.</summary>
        public int LogLevel { get; private set; }

        /// <summary>Parses one plugin line; false with a reason when the kind is unknown or a field is missing or malformed.</summary>
        public static bool TryParse(string? line, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            error = null;
            if (string.IsNullOrEmpty(line))
            {
                error = "empty line";
                return false;
            }

            string[] fields = line!.Split(Separator);
            switch (fields[0])
            {
                case "adapter":
                    return ParseAdapter(fields, out parsed, out error);
                case "scan":
                    return ParseScan(fields, out parsed, out error);
                case "scanFailed":
                    return ParseScanFailed(fields, out parsed, out error);
                case "connected":
                    return ParseConnected(fields, out parsed, out error);
                case "disconnected":
                    return ParseDisconnected(fields, out parsed, out error);
                case "done":
                    return ParseDone(fields, out parsed, out error);
                case "notify":
                    return ParseNotify(fields, out parsed, out error);
                case "mtu":
                    return ParseMtu(fields, out parsed, out error);
                case "bond":
                    return ParseBond(fields, out parsed, out error);
                case "log":
                    return ParseLog(fields, out parsed, out error);
                default:
                    error = "unknown event '" + AndroidBleProtocol.Shorten(fields[0], 24) + "'";
                    return false;
            }
        }

        public static string FormatAdapter(AndroidAdapterState state)
        {
            return Line("adapter", Number((int)state));
        }

        /// <summary>A "scan" line; the name has its control characters replaced as the plugin does.</summary>
        public static string FormatScan(string address, int rssi, bool connectable, string? name, IEnumerable<BleUuid>? serviceUuids, IEnumerable<BleServiceData>? serviceData)
        {
            return Line(
                "scan",
                address,
                Number(rssi),
                connectable ? "1" : "0",
                Clean(name),
                AndroidBleProtocol.FormatUuidList(serviceUuids),
                AndroidBleProtocol.FormatServiceData(serviceData));
        }

        public static string FormatScanFailed(int code)
        {
            return Line("scanFailed", Number(code));
        }

        public static string FormatConnected(int connection, int bondState, int attempts)
        {
            return Line("connected", Number(connection), Number(bondState), Number(attempts));
        }

        public static string FormatDisconnected(int connection, int status, bool requested, bool wasConnected)
        {
            return Line("disconnected", Number(connection), Number(status), requested ? "1" : "0", wasConnected ? "1" : "0");
        }

        public static string FormatDone(int connection, int operation, int status, int value, string? text)
        {
            return Line("done", Number(connection), Number(operation), Number(status), Number(value), text ?? string.Empty);
        }

        public static string FormatNotify(int connection, BleUuid service, BleUuid characteristic, ReadOnlySpan<byte> value)
        {
            return Line("notify", Number(connection), AndroidBleProtocol.FormatUuid(service), AndroidBleProtocol.FormatUuid(characteristic), AndroidBleProtocol.ToHex(value));
        }

        public static string FormatMtu(int connection, int mtu)
        {
            return Line("mtu", Number(connection), Number(mtu));
        }

        public static string FormatBond(string address, int bondState, int previousBondState)
        {
            return Line("bond", address, Number(bondState), Number(previousBondState));
        }

        public static string FormatLog(int level, string message)
        {
            return Line("log", Number(level), Clean(message));
        }

        public override string ToString()
        {
            return Kind + (Connection > 0 ? " connection " + Connection : string.Empty);
        }

        private static bool ParseAdapter(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 2, out error) || !TryInt(fields[1], "state", out int state, out error))
            {
                return false;
            }

            if (state < (int)AndroidAdapterState.Unsupported || state > (int)AndroidAdapterState.TurningOff)
            {
                error = "adapter state " + state + " out of range";
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.Adapter) { AdapterState = (AndroidAdapterState)state };
            return true;
        }

        private static bool ParseScan(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 7, out error)
                || !TryInt(fields[2], "rssi", out int rssi, out error)
                || !TryFlag(fields[3], "connectable", out bool connectable, out error))
            {
                return false;
            }

            if (!AndroidBleProtocol.TryNormalizeAddress(fields[1], out string address))
            {
                error = "scan with a malformed address '" + AndroidBleProtocol.Shorten(fields[1], 24) + "'";
                return false;
            }

            if (!AndroidBleProtocol.TryParseUuidList(fields[5], out List<BleUuid> uuids))
            {
                error = "scan with a malformed service UUID list";
                return false;
            }

            if (!AndroidBleProtocol.TryParseServiceData(fields[6], out List<BleServiceData> serviceData))
            {
                error = "scan with malformed service data";
                return false;
            }

            string? name = fields[4].Length == 0 ? null : fields[4];
            parsed = new AndroidBleEvent(AndroidBleEventKind.Scan)
            {
                Advertisement = new BleAdvertisement(address, name, uuids, serviceData, rssi),
                Connectable = connectable,
            };
            return true;
        }

        private static bool ParseScanFailed(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 2, out error) || !TryInt(fields[1], "code", out int code, out error))
            {
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.ScanFailed) { Status = code };
            return true;
        }

        private static bool ParseConnected(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 4, out error)
                || !TryConnection(fields[1], out int connection, out error)
                || !TryInt(fields[2], "bond state", out int bondState, out error)
                || !TryInt(fields[3], "attempts", out int attempts, out error))
            {
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.Connected) { Connection = connection, BondState = bondState, Attempts = attempts };
            return true;
        }

        private static bool ParseDisconnected(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 5, out error)
                || !TryConnection(fields[1], out int connection, out error)
                || !TryInt(fields[2], "status", out int status, out error)
                || !TryFlag(fields[3], "requested", out bool requested, out error)
                || !TryFlag(fields[4], "wasConnected", out bool wasConnected, out error))
            {
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.Disconnected)
            {
                Connection = connection,
                Status = status,
                Requested = requested,
                WasConnected = wasConnected,
            };
            return true;
        }

        private static bool ParseDone(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 6, out error)
                || !TryConnection(fields[1], out int connection, out error)
                || !TryInt(fields[2], "operation", out int operation, out error)
                || !TryInt(fields[3], "status", out int status, out error)
                || !TryInt(fields[4], "value", out int value, out error))
            {
                return false;
            }

            if (operation <= 0)
            {
                error = "done with operation " + operation;
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.Done)
            {
                Connection = connection,
                Operation = operation,
                Status = status,
                Value = value,
                Text = fields[5],
            };
            return true;
        }

        private static bool ParseNotify(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 5, out error) || !TryConnection(fields[1], out int connection, out error))
            {
                return false;
            }

            BleUuid? service = null;
            if (fields[2].Length > 0)
            {
                if (!BleUuid.TryParse(fields[2], out BleUuid parsedService))
                {
                    error = "notify with a malformed service UUID";
                    return false;
                }

                service = parsedService;
            }

            if (!BleUuid.TryParse(fields[3], out BleUuid characteristic))
            {
                error = "notify with a malformed characteristic UUID";
                return false;
            }

            if (!AndroidBleProtocol.TryParseHex(fields[4], out byte[] payload))
            {
                error = "notify with a malformed value";
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.Notify)
            {
                Connection = connection,
                Service = service,
                Characteristic = characteristic,
                Payload = payload,
            };
            return true;
        }

        private static bool ParseMtu(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 3, out error)
                || !TryConnection(fields[1], out int connection, out error)
                || !TryInt(fields[2], "mtu", out int mtu, out error))
            {
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.Mtu) { Connection = connection, Value = mtu };
            return true;
        }

        private static bool ParseBond(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            if (!Expect(fields, 4, out error)
                || !TryInt(fields[2], "bond state", out int bondState, out error)
                || !TryInt(fields[3], "previous bond state", out int previous, out error))
            {
                return false;
            }

            if (!AndroidBleProtocol.TryNormalizeAddress(fields[1], out string address))
            {
                error = "bond with a malformed address";
                return false;
            }

            parsed = new AndroidBleEvent(AndroidBleEventKind.Bond) { Address = address, BondState = bondState, PreviousBondState = previous };
            return true;
        }

        private static bool ParseLog(string[] fields, out AndroidBleEvent? parsed, out string? error)
        {
            parsed = null;
            error = null;
            if (fields.Length < 3)
            {
                error = "log with " + fields.Length + " fields (3 expected)";
                return false;
            }

            if (!TryInt(fields[1], "level", out int level, out error))
            {
                return false;
            }

            // A stray separator inside a message only splits it: put it back together.
            string message = fields.Length == 3 ? fields[2] : string.Join(" ", fields, 2, fields.Length - 2);
            parsed = new AndroidBleEvent(AndroidBleEventKind.Log) { LogLevel = level, Text = message };
            return true;
        }

        private static bool Expect(string[] fields, int count, out string? error)
        {
            if (fields.Length == count)
            {
                error = null;
                return true;
            }

            error = fields[0] + " with " + fields.Length + " fields (" + count + " expected)";
            return false;
        }

        private static bool TryInt(string text, string what, out int value, out string? error)
        {
            if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value))
            {
                error = null;
                return true;
            }

            error = "malformed " + what + " '" + AndroidBleProtocol.Shorten(text, 16) + "'";
            return false;
        }

        private static bool TryConnection(string text, out int connection, out string? error)
        {
            if (!TryInt(text, "connection", out connection, out error))
            {
                return false;
            }

            if (connection <= 0)
            {
                error = "connection number " + connection;
                return false;
            }

            return true;
        }

        private static bool TryFlag(string text, string what, out bool value, out string? error)
        {
            error = null;
            if (text == "1")
            {
                value = true;
                return true;
            }

            value = false;
            if (text == "0")
            {
                return true;
            }

            error = "malformed " + what + " flag '" + AndroidBleProtocol.Shorten(text, 8) + "'";
            return false;
        }

        private static string Number(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string Clean(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var cleaned = new StringBuilder(text!.Length);
            foreach (char c in text)
            {
                cleaned.Append(c < ' ' || c == '\u007f' ? ' ' : c);
            }

            return cleaned.ToString();
        }

        private static string Line(string kind, params string[] fields)
        {
            var line = new StringBuilder(kind, 64);
            foreach (string field in fields)
            {
                line.Append(Separator).Append(field);
            }

            return line.ToString();
        }
    }
}
