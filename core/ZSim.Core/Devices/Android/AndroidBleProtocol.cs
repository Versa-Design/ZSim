#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Android
{
    /// <summary>State of the Bluetooth adapter as the plugin reports it (ZsimBle.ADAPTER_*).</summary>
    public enum AndroidAdapterState
    {
        /// <summary>No adapter, or no Bluetooth LE on this device (or the plugin did not start).</summary>
        Unsupported = 0,
        Off = 1,
        TurningOn = 2,
        On = 3,
        TurningOff = 4,
    }

    /// <summary>
    /// The contract between the Java plugin (UnityProject/Assets/Plugins/Android/zsim-ble, eu.zycle.zsim.ble.ZsimBle) and
    /// the C# side: codes and the text form of every payload (hex, Bluetooth addresses, UUID lists, service data, the
    /// service list of a discovery). Both directions are written here so that tests and fakes produce exactly what the
    /// plugin produces; the Java side is the other implementation and must stay in step. The event lines themselves are <see
    /// cref="AndroidBleEvent"/>.
    /// </summary>
    public static class AndroidBleProtocol
    {
        /// <summary>Field separator of the event lines (ZsimBle.SEP, U+001F unit separator).</summary>
        public const char FieldSeparator = '\u001f';

        /// <summary>The ATT MTU before any exchange (Bluetooth Core, Vol 3 Part F, 3.2.8).</summary>
        public const int DefaultAttMtu = 23;

        /// <summary>Largest ATT MTU Android accepts in requestMtu.</summary>
        public const int MaxAttMtu = 517;

        /// <summary>ScanSettings.SCAN_MODE_LOW_POWER.</summary>
        public const int ScanModeLowPower = 0;

        /// <summary>ScanSettings.SCAN_MODE_BALANCED.</summary>
        public const int ScanModeBalanced = 1;

        /// <summary>ScanSettings.SCAN_MODE_LOW_LATENCY: what ZSim scans with (the Devices screen is in the foreground).</summary>
        public const int ScanModeLowLatency = 2;

        /// <summary>CCCD 00 00 (ZsimBle.NOTIFY_OFF).</summary>
        public const int NotifyOff = 0;

        /// <summary>CCCD 01 00 (ZsimBle.NOTIFY_NOTIFICATIONS).</summary>
        public const int NotifyNotifications = 1;

        /// <summary>CCCD 02 00 (ZsimBle.NOTIFY_INDICATIONS).</summary>
        public const int NotifyIndications = 2;

        /// <summary>BluetoothDevice.BOND_NONE.</summary>
        public const int BondNone = 10;

        /// <summary>BluetoothDevice.BOND_BONDING.</summary>
        public const int BondBonding = 11;

        /// <summary>BluetoothDevice.BOND_BONDED: paired in Android settings (ZSim never bonds; the ZBikes refuse it).</summary>
        public const int BondBonded = 12;

        /// <summary>BluetoothGatt.GATT_SUCCESS.</summary>
        public const int GattSuccess = 0;

        /// <summary>GATT_ERROR (0x85), Android's catch-all; on connect usually a stale client slot or a busy controller.</summary>
        public const int GattError = 133;

        private const string HexDigits = "0123456789abcdef";

        /// <summary>Text form of a byte array: lower-case hex without separators ("7408a8"); empty for no octets.</summary>
        public static string ToHex(ReadOnlySpan<byte> data)
        {
            if (data.IsEmpty)
            {
                return string.Empty;
            }

            var text = new StringBuilder(data.Length * 2);
            for (int i = 0; i < data.Length; i++)
            {
                text.Append(HexDigits[data[i] >> 4]);
                text.Append(HexDigits[data[i] & 0x0F]);
            }

            return text.ToString();
        }

        /// <summary>Parses an even number of hex digits, either case, no separators; null or empty is zero octets.</summary>
        public static bool TryParseHex(string? text, out byte[] data)
        {
            data = Array.Empty<byte>();
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            if ((text!.Length % 2) != 0)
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

        /// <summary>
        /// Normalises a Bluetooth address to Android's form, "C8:10:2E:00:00:01" (upper case, colons); '-' separators and
        /// lower case are accepted. The platform id on Android is this address.
        /// </summary>
        public static bool TryNormalizeAddress(string? text, out string address)
        {
            address = string.Empty;
            if (text == null)
            {
                return false;
            }

            string trimmed = text.Trim();
            if (trimmed.Length != 17)
            {
                return false;
            }

            var normalized = new StringBuilder(17);
            for (int octet = 0; octet < 6; octet++)
            {
                int offset = octet * 3;
                if (octet > 0)
                {
                    char separator = trimmed[offset - 1];
                    if (separator != ':' && separator != '-')
                    {
                        return false;
                    }

                    normalized.Append(':');
                }

                char high = trimmed[offset];
                char low = trimmed[offset + 1];
                if (HexValue(high) < 0 || HexValue(low) < 0)
                {
                    return false;
                }

                normalized.Append(char.ToUpperInvariant(high));
                normalized.Append(char.ToUpperInvariant(low));
            }

            address = normalized.ToString();
            return true;
        }

        /// <summary>The wire form of a UUID: the 36-character lower-case form (Java's UUID.toString()).</summary>
        public static string FormatUuid(BleUuid uuid)
        {
            return uuid.ToString();
        }

        /// <summary>Comma-separated UUIDs, as the "scan" event lists the advertised services.</summary>
        public static string FormatUuidList(IEnumerable<BleUuid>? uuids)
        {
            if (uuids == null)
            {
                return string.Empty;
            }

            var text = new StringBuilder();
            foreach (BleUuid uuid in uuids)
            {
                if (text.Length > 0)
                {
                    text.Append(',');
                }

                text.Append(FormatUuid(uuid));
            }

            return text.ToString();
        }

        /// <summary>Parses a comma-separated UUID list (16-bit aliases accepted too); null or empty is no UUIDs.</summary>
        public static bool TryParseUuidList(string? text, out List<BleUuid> uuids)
        {
            uuids = new List<BleUuid>();
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            foreach (string item in text!.Split(','))
            {
                if (!BleUuid.TryParse(item, out BleUuid uuid))
                {
                    uuids.Clear();
                    return false;
                }

                uuids.Add(uuid);
            }

            return true;
        }

        /// <summary>Comma-separated <c>uuid=hex</c> entries, as the "scan" event carries the advertised service data.</summary>
        public static string FormatServiceData(IEnumerable<BleServiceData>? data)
        {
            if (data == null)
            {
                return string.Empty;
            }

            var text = new StringBuilder();
            foreach (BleServiceData entry in data)
            {
                if (text.Length > 0)
                {
                    text.Append(',');
                }

                text.Append(FormatUuid(entry.Uuid)).Append('=').Append(ToHex(entry.Data.Span));
            }

            return text.ToString();
        }

        /// <summary>Parses comma-separated <c>uuid=hex</c> entries; null or empty is no service data.</summary>
        public static bool TryParseServiceData(string? text, out List<BleServiceData> data)
        {
            data = new List<BleServiceData>();
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            foreach (string item in text!.Split(','))
            {
                int equals = item.IndexOf('=');
                if (equals <= 0
                    || !BleUuid.TryParse(item.Substring(0, equals), out BleUuid uuid)
                    || !TryParseHex(item.Substring(equals + 1), out byte[] value))
                {
                    data.Clear();
                    return false;
                }

                data.Add(new BleServiceData(uuid, value));
            }

            return true;
        }

        /// <summary>
        /// The service list of a discovery, as the plugin writes it in the "done" event:
        /// <c>service=characteristic/properties,characteristic/properties;service=...</c>, properties as the decimal
        /// characteristic properties octet (Core Vol 3 Part G 3.3.1.1). A service without characteristics is <c>service=</c>.
        /// </summary>
        public static string FormatServices(IEnumerable<GattService> services)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            var text = new StringBuilder();
            bool firstService = true;
            foreach (GattService service in services)
            {
                if (!firstService)
                {
                    text.Append(';');
                }

                firstService = false;
                text.Append(FormatUuid(service.Uuid)).Append('=');
                for (int i = 0; i < service.Characteristics.Count; i++)
                {
                    if (i > 0)
                    {
                        text.Append(',');
                    }

                    GattCharacteristic characteristic = service.Characteristics[i];
                    text.Append(FormatUuid(characteristic.Uuid)).Append('/')
                        .Append(((int)characteristic.Properties).ToString(CultureInfo.InvariantCulture));
                }
            }

            return text.ToString();
        }

        /// <summary>Parses the service list of a discovery (<see cref="FormatServices"/>); null or empty is no services.</summary>
        public static bool TryParseServices(string? text, out GattServiceCollection services, out string? error)
        {
            services = GattServiceCollection.Empty;
            error = null;
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            var result = new List<GattService>();
            foreach (string serviceText in text!.Split(';'))
            {
                int equals = serviceText.IndexOf('=');
                string uuidText = equals < 0 ? serviceText : serviceText.Substring(0, equals);
                if (!BleUuid.TryParse(uuidText, out BleUuid serviceUuid))
                {
                    error = "malformed service UUID '" + Shorten(uuidText, 40) + "'";
                    return false;
                }

                var characteristics = new List<GattCharacteristic>();
                string list = equals < 0 ? string.Empty : serviceText.Substring(equals + 1);
                if (list.Length > 0)
                {
                    foreach (string characteristicText in list.Split(','))
                    {
                        int slash = characteristicText.IndexOf('/');
                        if (slash <= 0
                            || !BleUuid.TryParse(characteristicText.Substring(0, slash), out BleUuid characteristicUuid)
                            || !int.TryParse(characteristicText.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int properties))
                        {
                            error = "malformed characteristic '" + Shorten(characteristicText, 60) + "' in service " + serviceUuid.ToShortString();
                            return false;
                        }

                        characteristics.Add(new GattCharacteristic(serviceUuid, characteristicUuid, (GattCharacteristicProperties)(properties & 0xFF)));
                    }
                }

                result.Add(new GattService(serviceUuid, characteristics));
            }

            services = new GattServiceCollection(result);
            return true;
        }

        /// <summary>A status for logs: "GATT_ERROR (133)", "timeout (plugin -10)", "GATT_SUCCESS (0)".</summary>
        public static string DescribeStatus(int status)
        {
            string name = StatusName(status);
            return status < 0
                ? name + " (plugin " + status.ToString(CultureInfo.InvariantCulture) + ")"
                : name + " (" + status.ToString(CultureInfo.InvariantCulture) + ")";
        }

        /// <summary>The name of a GATT or HCI status reported by the Android stack, or of a plugin code (negative).</summary>
        public static string StatusName(int status)
        {
            switch (status)
            {
                case AndroidBlePluginCodes.NotInitialized: return "plugin not initialised";
                case AndroidBlePluginCodes.AdapterOff: return "Bluetooth off";
                case AndroidBlePluginCodes.Unsupported: return "no Bluetooth LE";
                case AndroidBlePluginCodes.BadArgument: return "bad argument";
                case AndroidBlePluginCodes.NotConnected: return "not connected";
                case AndroidBlePluginCodes.Permission: return "permission missing";
                case AndroidBlePluginCodes.NotFound: return "not found";
                case AndroidBlePluginCodes.NotPermitted: return "property missing";
                case AndroidBlePluginCodes.Busy: return "stack busy";
                case AndroidBlePluginCodes.Timeout: return "timeout";
                case AndroidBlePluginCodes.Disconnected: return "link closed";
                case AndroidBlePluginCodes.Internal: return "internal error";
                case AndroidBlePluginCodes.Duplicate: return "duplicate connection number";
                case AndroidBlePluginCodes.Closed: return "plugin closed";
                case 0x00: return "GATT_SUCCESS";
                case 0x01: return "GATT_INVALID_HANDLE";
                case 0x02: return "GATT_READ_NOT_PERMITTED";
                case 0x03: return "GATT_WRITE_NOT_PERMITTED";
                case 0x04: return "GATT_INVALID_PDU";
                case 0x05: return "GATT_INSUFFICIENT_AUTHENTICATION";
                case 0x06: return "GATT_REQUEST_NOT_SUPPORTED";
                case 0x07: return "GATT_INVALID_OFFSET";
                case 0x08: return "GATT_CONN_TIMEOUT";
                case 0x0D: return "GATT_INVALID_ATTRIBUTE_LENGTH";
                case 0x0F: return "GATT_INSUFFICIENT_ENCRYPTION";
                case 0x13: return "GATT_CONN_TERMINATE_PEER_USER";
                case 0x16: return "GATT_CONN_TERMINATE_LOCAL_HOST";
                case 0x22: return "GATT_CONN_LMP_TIMEOUT";
                case 0x3E: return "GATT_CONN_FAIL_ESTABLISH";
                case 0x80: return "GATT_NO_RESOURCES";
                case 0x81: return "GATT_INTERNAL_ERROR";
                case 0x82: return "GATT_WRONG_STATE";
                case 0x83: return "GATT_DB_FULL";
                case 0x84: return "GATT_BUSY";
                case 0x85: return "GATT_ERROR";
                case 0x87: return "GATT_ILLEGAL_PARAMETER";
                case 0x89: return "GATT_AUTH_FAIL";
                case 0x8F: return "GATT_CONNECTION_CONGESTED";
                case 0x93: return "GATT_CONNECTION_TIMEOUT";
                case 0x101: return "GATT_FAILURE";
                default: return "status";
            }
        }

        /// <summary>A ScanCallback error code (or a plugin code) for logs.</summary>
        public static string DescribeScanError(int code)
        {
            switch (code)
            {
                case 1: return "SCAN_FAILED_ALREADY_STARTED (1)";
                case 2: return "SCAN_FAILED_APPLICATION_REGISTRATION_FAILED (2)";
                case 3: return "SCAN_FAILED_INTERNAL_ERROR (3)";
                case 4: return "SCAN_FAILED_FEATURE_UNSUPPORTED (4)";
                case 5: return "SCAN_FAILED_OUT_OF_HARDWARE_RESOURCES (5)";
                case 6: return "SCAN_FAILED_SCANNING_TOO_FREQUENTLY (6)";
                default: return DescribeStatus(code);
            }
        }

        /// <summary>A BluetoothDevice.BOND_* code for logs.</summary>
        public static string DescribeBondState(int bondState)
        {
            switch (bondState)
            {
                case BondNone: return "not bonded";
                case BondBonding: return "bonding";
                case BondBonded: return "bonded";
                default: return "bond state " + bondState.ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>
        /// Why a link went down, from the status of the "disconnected" event: this side asked for it; 8 (supervision timeout)
        /// and 0x22 (LMP timeout) are a link loss; 19 is the peripheral closing; 0 without a request is unknown; anything else
        /// (133, 22 without a request, the adapter going off) is an error.
        /// </summary>
        public static BleDisconnectReason ToDisconnectReason(int status, bool requested)
        {
            if (requested)
            {
                return BleDisconnectReason.LocalRequest;
            }

            switch (status)
            {
                case 0x08:
                case 0x22:
                    return BleDisconnectReason.LinkLoss;
                case 0x13:
                    return BleDisconnectReason.RemoteRequest;
                case 0x00:
                    return BleDisconnectReason.Unknown;
                default:
                    return BleDisconnectReason.Error;
            }
        }

        /// <summary>The error a failed status stands for: a plugin code maps to its own error, a GATT status to <paramref name="gattError"/>.</summary>
        public static AndroidBleError ToError(int status, AndroidBleError gattError)
        {
            switch (status)
            {
                case AndroidBlePluginCodes.NotInitialized: return AndroidBleError.NotInitialized;
                case AndroidBlePluginCodes.AdapterOff: return AndroidBleError.AdapterOff;
                case AndroidBlePluginCodes.Unsupported: return AndroidBleError.Unsupported;
                case AndroidBlePluginCodes.BadArgument: return AndroidBleError.BadArgument;
                case AndroidBlePluginCodes.NotConnected: return AndroidBleError.NotConnected;
                case AndroidBlePluginCodes.Permission: return AndroidBleError.PermissionDenied;
                case AndroidBlePluginCodes.NotFound: return AndroidBleError.NotFound;
                case AndroidBlePluginCodes.NotPermitted: return AndroidBleError.NotPermitted;
                case AndroidBlePluginCodes.Busy: return AndroidBleError.Busy;
                case AndroidBlePluginCodes.Timeout: return AndroidBleError.Timeout;
                case AndroidBlePluginCodes.Disconnected: return AndroidBleError.Disconnected;
                case AndroidBlePluginCodes.Closed: return AndroidBleError.Closed;
                case AndroidBlePluginCodes.Internal:
                case AndroidBlePluginCodes.Duplicate:
                    return AndroidBleError.Internal;
                default:
                    return status < 0 ? AndroidBleError.Internal : gattError;
            }
        }

        internal static string Shorten(string text, int max = 160)
        {
            return text.Length <= max ? text : text.Substring(0, max) + "...";
        }

        internal static string Invariant(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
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

    /// <summary>
    /// Results of the plugin calls and plugin statuses in events (ZsimBle.E_*). Negative, so they never collide with the
    /// GATT statuses of the stack, which are 0 or more.
    /// </summary>
    public static class AndroidBlePluginCodes
    {
        public const int Ok = 0;
        public const int NotInitialized = -1;
        public const int AdapterOff = -2;
        public const int Unsupported = -3;
        public const int BadArgument = -4;
        public const int NotConnected = -5;

        /// <summary>A SecurityException: BLUETOOTH_SCAN or BLUETOOTH_CONNECT is not granted.</summary>
        public const int Permission = -6;

        /// <summary>The service, characteristic or CCCD is not in the discovered database.</summary>
        public const int NotFound = -7;

        /// <summary>The characteristic lacks the property the operation needs (read, write, notify, indicate).</summary>
        public const int NotPermitted = -8;

        /// <summary>The stack refused to start the operation (another one under way, or no resources).</summary>
        public const int Busy = -9;

        /// <summary>No callback within the plugin's timeout (connect, operation).</summary>
        public const int Timeout = -10;

        /// <summary>The link went down before the operation completed.</summary>
        public const int Disconnected = -11;

        public const int Internal = -12;

        /// <summary>The connection number is already in use in this session.</summary>
        public const int Duplicate = -13;

        /// <summary>The plugin was shut down or re-initialised.</summary>
        public const int Closed = -14;
    }
}
