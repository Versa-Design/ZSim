#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>Manufacturer-specific data of an advertisement (AD type 0xFF): the company identifier and the rest.</summary>
    public readonly struct BridgeManufacturerData
    {
        public BridgeManufacturerData(ushort companyId, byte[] data)
        {
            CompanyId = companyId;
            Data = (data ?? throw new ArgumentNullException(nameof(data))).ToArray();
        }

        public ushort CompanyId { get; }

        public ReadOnlyMemory<byte> Data { get; }
    }

    /// <summary>
    /// One advertisement as the bridge reports it: the advertising PDU merged with the scan response of the same address
    /// (the ZBike Infinity puts its appearance in the scan response), with what the Windows stack
    /// adds. <see cref="ToBleAdvertisement"/> gives the form the device controllers use.
    /// </summary>
    public sealed class BridgeAdvertisement
    {
        public BridgeAdvertisement(
            string address,
            string? addressType,
            string? name,
            int rssi,
            IEnumerable<BleUuid>? serviceUuids,
            IEnumerable<BleServiceData>? serviceData,
            IEnumerable<BridgeManufacturerData>? manufacturerData,
            int? appearance,
            bool? connectable,
            long timestampUs)
        {
            if (string.IsNullOrEmpty(address))
            {
                throw new ArgumentException("An address is required.", nameof(address));
            }

            Address = address;
            AddressType = addressType;
            Name = string.IsNullOrEmpty(name) ? null : name;
            Rssi = rssi;
            ServiceUuids = serviceUuids == null ? Array.Empty<BleUuid>() : serviceUuids.ToArray();
            ServiceData = serviceData == null ? Array.Empty<BleServiceData>() : serviceData.ToArray();
            ManufacturerData = manufacturerData == null ? Array.Empty<BridgeManufacturerData>() : manufacturerData.ToArray();
            Appearance = appearance;
            Connectable = connectable;
            TimestampUs = timestampUs;
        }

        /// <summary>"C8:10:2E:00:00:01": what <c>connect</c> takes.</summary>
        public string Address { get; }

        /// <summary>"public" or "random" when the stack says; null otherwise.</summary>
        public string? AddressType { get; }

        public string? Name { get; }

        public int Rssi { get; }

        public IReadOnlyList<BleUuid> ServiceUuids { get; }

        public IReadOnlyList<BleServiceData> ServiceData { get; }

        public IReadOnlyList<BridgeManufacturerData> ManufacturerData { get; }

        /// <summary>GAP appearance (AD type 0x19), for example 0x0484 Cycling Power Sensor on the ZBikes.</summary>
        public int? Appearance { get; }

        public bool? Connectable { get; }

        /// <summary>Arrival time on the protocol clock (<see cref="BridgeProtocol.TimestampNow"/>), microseconds.</summary>
        public long TimestampUs { get; }

        public bool HasService(BleUuid uuid)
        {
            for (int i = 0; i < ServiceUuids.Count; i++)
            {
                if (ServiceUuids[i] == uuid)
                {
                    return true;
                }
            }

            return false;
        }

        public BleAdvertisement ToBleAdvertisement()
        {
            return new BleAdvertisement(Address, Name, ServiceUuids, ServiceData, Rssi);
        }

        public override string ToString()
        {
            return (Name ?? "(no name)") + " [" + Address + "] " + Rssi + " dBm";
        }

        /// <summary>The text of an <c>EV adv</c> trace line: "C8:10:2E:00:00:01 random -58 dBm name=ZInfinity services=1826,1818 ...".</summary>
        internal string ToTraceText()
        {
            var text = new System.Text.StringBuilder(96);
            text.Append(Address);
            if (AddressType != null)
            {
                text.Append(' ').Append(AddressType);
            }

            text.Append(' ').Append(Rssi.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(" dBm");
            if (Name != null)
            {
                text.Append(" name=").Append(Name.Replace(' ', '_'));
            }

            if (ServiceUuids.Count > 0)
            {
                text.Append(" services=").Append(string.Join(",", ServiceUuids.Select(uuid => uuid.ToShortString())));
            }

            foreach (BleServiceData data in ServiceData)
            {
                text.Append(" data=").Append(data.Uuid.ToShortString()).Append(':').Append(BridgeProtocol.ToHex(data.Data.Span));
            }

            foreach (BridgeManufacturerData data in ManufacturerData)
            {
                text.Append(" mfr=").Append(data.CompanyId.ToString("x4", System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(BridgeProtocol.ToHex(data.Data.Span));
            }

            if (Appearance.HasValue)
            {
                text.Append(" appearance=").Append(Appearance.Value.ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
            }

            if (Connectable == true)
            {
                text.Append(" connectable");
            }

            return text.ToString();
        }

        internal string ToEventLine()
        {
            BridgeLineWriter line = BridgeLineWriter.Event(BridgeProtocol.Events.Advertisement)
                .String("address", Address);
            if (AddressType != null)
            {
                line.String("addressType", AddressType);
            }

            if (Name != null)
            {
                line.String("name", Name);
            }

            line.Number("rssi", Rssi).UuidArray("services", ServiceUuids);
            if (ServiceData.Count > 0)
            {
                line.Json.WritePropertyName("serviceData");
                line.Json.WriteStartArray();
                for (int i = 0; i < ServiceData.Count; i++)
                {
                    line.Json.WriteStartObject();
                    line.Json.WritePropertyName("uuid");
                    line.Json.WriteValue(BridgeProtocol.FormatUuid(ServiceData[i].Uuid));
                    line.Json.WritePropertyName("hex");
                    line.Json.WriteValue(BridgeProtocol.ToHex(ServiceData[i].Data.Span));
                    line.Json.WriteEndObject();
                }

                line.Json.WriteEndArray();
            }

            if (ManufacturerData.Count > 0)
            {
                line.Json.WritePropertyName("manufacturerData");
                line.Json.WriteStartArray();
                for (int i = 0; i < ManufacturerData.Count; i++)
                {
                    line.Json.WriteStartObject();
                    line.Json.WritePropertyName("company");
                    line.Json.WriteValue(ManufacturerData[i].CompanyId);
                    line.Json.WritePropertyName("hex");
                    line.Json.WriteValue(BridgeProtocol.ToHex(ManufacturerData[i].Data.Span));
                    line.Json.WriteEndObject();
                }

                line.Json.WriteEndArray();
            }

            if (Appearance.HasValue)
            {
                line.Number("appearance", Appearance.Value);
            }

            if (Connectable.HasValue)
            {
                line.Bool("connectable", Connectable.Value);
            }

            return line.Number("ts", TimestampUs).Finish();
        }

        /// <summary>Reads an <c>advertisement</c> event; null with a reason when a required field is missing or malformed.</summary>
        internal static BridgeAdvertisement? FromEvent(JObject message, out string? error)
        {
            error = null;
            string? address = BridgeJson.GetString(message, "address");
            if (string.IsNullOrEmpty(address))
            {
                error = "advertisement without an address";
                return null;
            }

            if (!BridgeJson.TryGetInt(message, "rssi", out int rssi))
            {
                error = "advertisement without rssi";
                return null;
            }

            var services = new List<BleUuid>();
            JArray? serviceArray = BridgeJson.GetArray(message, "services");
            if (serviceArray != null)
            {
                foreach (JToken item in serviceArray)
                {
                    if (item.Type != JTokenType.String || !BleUuid.TryParse((string?)item, out BleUuid uuid))
                    {
                        error = "advertisement with a malformed service UUID";
                        return null;
                    }

                    services.Add(uuid);
                }
            }

            var serviceData = new List<BleServiceData>();
            JArray? dataArray = BridgeJson.GetArray(message, "serviceData");
            if (dataArray != null)
            {
                foreach (JToken item in dataArray)
                {
                    if (!(item is JObject entry) || !BridgeJson.TryGetUuid(entry, "uuid", out BleUuid uuid) || !BridgeJson.TryGetHex(entry, "hex", out byte[] data))
                    {
                        error = "advertisement with malformed service data";
                        return null;
                    }

                    serviceData.Add(new BleServiceData(uuid, data));
                }
            }

            var manufacturer = new List<BridgeManufacturerData>();
            JArray? manufacturerArray = BridgeJson.GetArray(message, "manufacturerData");
            if (manufacturerArray != null)
            {
                foreach (JToken item in manufacturerArray)
                {
                    if (!(item is JObject entry)
                        || !BridgeJson.TryGetInt(entry, "company", out int company)
                        || company < 0
                        || company > ushort.MaxValue
                        || !BridgeJson.TryGetHex(entry, "hex", out byte[] data))
                    {
                        error = "advertisement with malformed manufacturer data";
                        return null;
                    }

                    manufacturer.Add(new BridgeManufacturerData((ushort)company, data));
                }
            }

            int? appearance = BridgeJson.TryGetInt(message, "appearance", out int value) ? value : (int?)null;
            BridgeJson.TryGetLong(message, "ts", out long timestamp);
            return new BridgeAdvertisement(
                address!,
                BridgeJson.GetString(message, "addressType"),
                BridgeJson.GetString(message, "name"),
                rssi,
                services,
                serviceData,
                manufacturer,
                appearance,
                BridgeJson.GetBool(message, "connectable"),
                timestamp);
        }
    }

    /// <summary>
    /// What <c>scan.start</c> asks for. An advertisement matches when it lists any of <see cref="ServiceUuids"/> or its
    /// name starts with any of <see cref="NamePrefixes"/> (ordinal, ignoring case); an empty filter matches everything.
    /// The bridge filters on the merged advertisement, so a scan response passes once its address has shown a match.
    /// </summary>
    public sealed class BridgeScanFilter
    {
        public static readonly BridgeScanFilter All = new BridgeScanFilter(null, null);

        public BridgeScanFilter(IEnumerable<BleUuid>? serviceUuids, IEnumerable<string>? namePrefixes)
        {
            ServiceUuids = serviceUuids == null ? Array.Empty<BleUuid>() : serviceUuids.Distinct().ToArray();
            NamePrefixes = namePrefixes == null
                ? Array.Empty<string>()
                : namePrefixes.Where(prefix => !string.IsNullOrEmpty(prefix)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public IReadOnlyList<BleUuid> ServiceUuids { get; }

        public IReadOnlyList<string> NamePrefixes { get; }

        public bool IsEmpty
        {
            get { return ServiceUuids.Count == 0 && NamePrefixes.Count == 0; }
        }

        public bool Matches(BridgeAdvertisement advertisement)
        {
            if (advertisement == null)
            {
                throw new ArgumentNullException(nameof(advertisement));
            }

            if (IsEmpty)
            {
                return true;
            }

            for (int i = 0; i < ServiceUuids.Count; i++)
            {
                if (advertisement.HasService(ServiceUuids[i]))
                {
                    return true;
                }
            }

            string? name = advertisement.Name;
            if (name != null)
            {
                for (int i = 0; i < NamePrefixes.Count; i++)
                {
                    if (name.StartsWith(NamePrefixes[i], StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>An order-independent key: equal filters have equal keys.</summary>
        internal string Key
        {
            get
            {
                string services = string.Join(",", ServiceUuids.Select(uuid => uuid.ToString()).OrderBy(text => text, StringComparer.Ordinal));
                string names = string.Join(",", NamePrefixes.Select(name => name.ToUpperInvariant()).OrderBy(text => text, StringComparer.Ordinal));
                return services + "|" + names;
            }
        }

        /// <summary>Reads the filter fields of a <c>scan.start</c> request; false when one is malformed.</summary>
        internal static bool TryFromRequest(JObject request, out BridgeScanFilter filter, out string? error)
        {
            filter = All;
            error = null;
            var services = new List<BleUuid>();
            JToken? servicesToken = request["services"];
            if (servicesToken != null && servicesToken.Type != JTokenType.Null)
            {
                if (!(servicesToken is JArray array))
                {
                    error = "services must be an array of UUID strings";
                    return false;
                }

                foreach (JToken item in array)
                {
                    if (item.Type != JTokenType.String || !BleUuid.TryParse((string?)item, out BleUuid uuid))
                    {
                        error = "services must be an array of UUID strings";
                        return false;
                    }

                    services.Add(uuid);
                }
            }

            var names = new List<string>();
            JToken? namesToken = request["namePrefixes"];
            if (namesToken != null && namesToken.Type != JTokenType.Null)
            {
                if (!(namesToken is JArray array))
                {
                    error = "namePrefixes must be an array of strings";
                    return false;
                }

                foreach (JToken item in array)
                {
                    if (item.Type != JTokenType.String)
                    {
                        error = "namePrefixes must be an array of strings";
                        return false;
                    }

                    names.Add((string)item!);
                }
            }

            filter = new BridgeScanFilter(services, names);
            return true;
        }
    }
}
