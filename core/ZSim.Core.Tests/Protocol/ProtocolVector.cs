#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ZSim.Core.Tests.Protocol
{
    /// <summary>
    /// One entry of a testdata/protocol/*.json fixture file (the schema of Zycle's published
    /// zbike-infinity-test-vectors.json): id, characteristic UUID, direction, the octets as hex and
    /// the expected decoded values as a free-form JSON object.
    /// </summary>
    public sealed class ProtocolVector
    {
        public ProtocolVector(string fixture, JsonElement element)
        {
            Fixture = fixture;
            Id = RequiredString(element, "id");
            Uuid = RequiredString(element, "uuid");
            Direction = RequiredString(element, "direction");
            Hex = RequiredString(element, "hex");
            DeclaredLength = element.GetProperty("length").GetInt32();
            Bytes = ParseHex(Hex);
            Decoded = element.GetProperty("decoded").Clone();
            Note = element.TryGetProperty("note", out JsonElement note) ? note.GetString() : null;
        }

        /// <summary>File name of the fixture without extension.</summary>
        public string Fixture { get; }

        public string Id { get; }

        /// <summary>As written in the file: "0x2AD2" for a 16-bit UUID, the full 128-bit form otherwise.</summary>
        public string Uuid { get; }

        public string Direction { get; }

        public string Hex { get; }

        public int DeclaredLength { get; }

        public byte[] Bytes { get; }

        public JsonElement Decoded { get; }

        public string? Note { get; }

        public bool IsCharacteristic(ushort uuid16)
        {
            if (!Uuid.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return ushort.Parse(Uuid.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) == uuid16;
        }

        public bool IsCharacteristic(string uuid128)
        {
            return string.Equals(Uuid, uuid128, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>True when the direction starts with <paramref name="direction"/> ("write" also matches "write (without response)").</summary>
        public bool IsDirection(string direction)
        {
            return Direction.StartsWith(direction, StringComparison.OrdinalIgnoreCase);
        }

        public bool Has(string key)
        {
            return Decoded.TryGetProperty(key, out _);
        }

        public int Int(string key)
        {
            return Decoded.GetProperty(key).GetInt32();
        }

        public double Double(string key)
        {
            return Decoded.GetProperty(key).GetDouble();
        }

        public string String(string key)
        {
            return Decoded.GetProperty(key).GetString() ?? throw new InvalidDataException(this + ": '" + key + "' is null");
        }

        /// <summary>A JSON array of integers, such as "fitness_machine_feature_bits" or the 26 "cogs".</summary>
        public IReadOnlyList<int> IntList(string key)
        {
            return Decoded.GetProperty(key).EnumerateArray().Select(element => element.GetInt32()).ToList();
        }

        /// <summary>Parses a hex-prefixed value such as "0x0874" or "0x01 Success" (the number before the first space).</summary>
        public int HexInt(string key)
        {
            string token = String(key).Split(' ')[0];
            if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                token = token.Substring(2);
            }

            return int.Parse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        public override string ToString()
        {
            return Fixture + ":" + Id;
        }

        private static string RequiredString(JsonElement element, string key)
        {
            return element.GetProperty(key).GetString() ?? throw new InvalidDataException("vector property '" + key + "' is null");
        }

        /// <summary>Parses space-separated octets such as "86 50 00 00" (also used by the tests for their inline frames).</summary>
        public static byte[] ParseHex(string hex)
        {
            return hex
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(octet => Convert.ToByte(octet, 16))
                .ToArray();
        }
    }
}
