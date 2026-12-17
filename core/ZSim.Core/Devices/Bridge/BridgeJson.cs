#nullable enable
using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// Builds one protocol line: a JSON object written with Newtonsoft's <see cref="JsonTextWriter"/>, no indentation, so
    /// the result never contains a newline (strings escape it).
    /// </summary>
    internal sealed class BridgeLineWriter
    {
        private readonly StringWriter text = new StringWriter(CultureInfo.InvariantCulture);
        private readonly JsonTextWriter json;

        public BridgeLineWriter()
        {
            json = new JsonTextWriter(text) { Formatting = Formatting.None };
            json.WriteStartObject();
        }

        /// <summary>For arrays and nested objects.</summary>
        public JsonTextWriter Json
        {
            get { return json; }
        }

        public static BridgeLineWriter Request(long id, string op)
        {
            return new BridgeLineWriter().Number("id", id).String("op", op);
        }

        public static BridgeLineWriter Response(long id, bool ok)
        {
            return new BridgeLineWriter().Number("id", id).Bool("ok", ok);
        }

        public static BridgeLineWriter Event(string name)
        {
            return new BridgeLineWriter().String("event", name);
        }

        public BridgeLineWriter String(string name, string? value)
        {
            json.WritePropertyName(name);
            json.WriteValue(value);
            return this;
        }

        public BridgeLineWriter Number(string name, long value)
        {
            json.WritePropertyName(name);
            json.WriteValue(value);
            return this;
        }

        public BridgeLineWriter Bool(string name, bool value)
        {
            json.WritePropertyName(name);
            json.WriteValue(value);
            return this;
        }

        public BridgeLineWriter Uuid(string name, BleUuid value)
        {
            return String(name, BridgeProtocol.FormatUuid(value));
        }

        public BridgeLineWriter Hex(string name, ReadOnlySpan<byte> value)
        {
            return String(name, BridgeProtocol.ToHex(value));
        }

        public BridgeLineWriter UuidArray(string name, System.Collections.Generic.IReadOnlyList<BleUuid> values)
        {
            json.WritePropertyName(name);
            json.WriteStartArray();
            for (int i = 0; i < values.Count; i++)
            {
                json.WriteValue(BridgeProtocol.FormatUuid(values[i]));
            }

            json.WriteEndArray();
            return this;
        }

        public BridgeLineWriter StringArray(string name, System.Collections.Generic.IReadOnlyList<string> values)
        {
            json.WritePropertyName(name);
            json.WriteStartArray();
            for (int i = 0; i < values.Count; i++)
            {
                json.WriteValue(values[i]);
            }

            json.WriteEndArray();
            return this;
        }

        public string Finish()
        {
            json.WriteEndObject();
            json.Flush();
            return text.ToString();
        }
    }

    /// <summary>Parses protocol lines and reads their fields without throwing on a missing or mistyped field.</summary>
    internal static class BridgeJson
    {
        /// <summary>
        /// One JSON object per line; anything else (invalid JSON, an array, trailing text) is null with a reason. A leading
        /// byte-order mark is ignored: some process writers start a pipe with one.
        /// </summary>
        public static JObject? TryParseObject(string? line, out string? error)
        {
            error = null;
            if (line != null && line.Length > 0 && line[0] == '﻿')
            {
                line = line.Substring(1);
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                error = "empty line";
                return null;
            }

            try
            {
                using (var reader = new JsonTextReader(new StringReader(line!)))
                {
                    reader.DateParseHandling = DateParseHandling.None;
                    reader.FloatParseHandling = FloatParseHandling.Double;
                    reader.MaxDepth = 16;
                    JToken token = JToken.ReadFrom(reader);
                    if (reader.Read())
                    {
                        error = "text after the JSON object";
                        return null;
                    }

                    if (token is JObject value)
                    {
                        return value;
                    }

                    error = "not a JSON object";
                    return null;
                }
            }
            catch (JsonException exception)
            {
                error = exception.Message;
                return null;
            }
        }

        public static string? GetString(JObject message, string name)
        {
            JToken? token = message[name];
            return token != null && token.Type == JTokenType.String ? (string?)token : null;
        }

        public static bool TryGetLong(JObject message, string name, out long value)
        {
            JToken? token = message[name];
            if (token != null && token.Type == JTokenType.Integer)
            {
                try
                {
                    value = (long)token;
                    return true;
                }
                catch (OverflowException)
                {
                }
            }

            value = 0;
            return false;
        }

        public static bool TryGetInt(JObject message, string name, out int value)
        {
            if (TryGetLong(message, name, out long wide) && wide >= int.MinValue && wide <= int.MaxValue)
            {
                value = (int)wide;
                return true;
            }

            value = 0;
            return false;
        }

        public static bool? GetBool(JObject message, string name)
        {
            JToken? token = message[name];
            return token != null && token.Type == JTokenType.Boolean ? (bool)token : (bool?)null;
        }

        public static bool TryGetUuid(JObject message, string name, out BleUuid uuid)
        {
            return BleUuid.TryParse(GetString(message, name), out uuid);
        }

        public static bool TryGetHex(JObject message, string name, out byte[] data)
        {
            return BridgeProtocol.TryParseHex(GetString(message, name), out data);
        }

        public static JArray? GetArray(JObject message, string name)
        {
            return message[name] as JArray;
        }
    }
}
