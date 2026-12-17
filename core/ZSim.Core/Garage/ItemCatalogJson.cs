#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ZSim.Core.Physics;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// The catalogue as JSON (item catalogues are ScriptableObjects in Unity and JSON in core, with one schema).
    /// testdata/garage/catalog.json is <see cref="Write"/> of <see cref="ItemCatalog.BuiltIn"/>, kept in step by a test.
    /// Only the fields an item uses are written. <see cref="Parse"/> is strict: a catalogue file is data the app ships.
    /// </summary>
    public static class ItemCatalogJson
    {
        public const int FormatVersion = 1;

        public static string Write(ItemCatalog catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var list = new JArray();
            foreach (CatalogItem item in catalog.Items)
            {
                var o = new JObject { ["id"] = item.Id, ["category"] = Name(item.Category) };
                if (item.NameKey != "garage.item." + item.Id)
                {
                    o["nameKey"] = item.NameKey;
                }

                if (item.Cut is JerseyCut cut)
                {
                    o["cut"] = Name(cut);
                }

                if (item.Pattern != null)
                {
                    o["pattern"] = item.Pattern;
                }

                if (item.Print != null)
                {
                    o["print"] = item.Print;
                }

                if (item.Colours.Count > 0)
                {
                    o["colours"] = new JArray(item.Colours);
                }

                if (item.Variant != null)
                {
                    o["variant"] = item.Variant;
                }

                if (item.Family is FrameFamily family)
                {
                    o["family"] = Name(family);
                }

                if (item.Position is RidingPosition position)
                {
                    o["position"] = Name(position);
                }

                if (item.MassKg != 0.0)
                {
                    o["massKg"] = item.MassKg;
                }

                if (item.AllowedTyres.Count > 0)
                {
                    o["allowedTyres"] = new JArray(item.AllowedTyres);
                }

                if (item.AllowedWheels.Count > 0)
                {
                    o["allowedWheels"] = new JArray(item.AllowedWheels);
                }

                if (item.Wheels is WheelSet wheels)
                {
                    o["wheels"] = Name(wheels);
                }

                if (item.Tyre is TyreClass tyre)
                {
                    o["tyre"] = Name(tyre);
                }

                if (item.WidthMm != 0)
                {
                    o["widthMm"] = item.WidthMm;
                }

                if (item.AeroHelmet)
                {
                    o["aeroHelmet"] = true;
                }

                if (item.IsNone)
                {
                    o["none"] = true;
                }

                list.Add(o);
            }

            var root = new JObject
            {
                ["version"] = FormatVersion,
                ["palettes"] = new JObject
                {
                    ["skin"] = new JArray(catalog.SkinTones),
                    ["hair"] = new JArray(catalog.HairColours),
                    ["frame"] = new JArray(catalog.FrameColours),
                },
                ["items"] = list,
            };
            return root.ToString(Formatting.Indented);
        }

        /// <summary>Reads a catalogue; throws <see cref="InvalidDataException"/> with the reason when the file is not a valid one.</summary>
        public static ItemCatalog Parse(string json)
        {
            try
            {
                JObject root = JObject.Parse(json ?? throw new ArgumentNullException(nameof(json)));
                if ((int?)root["version"] != FormatVersion)
                {
                    throw new InvalidDataException("Catalogue version " + root["version"] + " is not " + FormatVersion + ".");
                }

                var palettes = root["palettes"] as JObject ?? throw new InvalidDataException("The catalogue has no palettes.");
                var items = new List<CatalogItem>();
                foreach (JToken token in root["items"] as JArray ?? throw new InvalidDataException("The catalogue has no items."))
                {
                    var o = (JObject)token;
                    var item = new CatalogItem(Required(o, "id"), ParseEnum<ItemCategory>(Required(o, "category")));
                    item.NameKey = (string?)o["nameKey"] ?? item.NameKey;
                    item.Cut = o["cut"] != null ? ParseEnum<JerseyCut>((string)o["cut"]!) : (JerseyCut?)null;
                    item.Pattern = (string?)o["pattern"];
                    item.Print = (string?)o["print"];
                    item.Colours = Strings(o["colours"]);
                    item.Variant = (string?)o["variant"];
                    item.Family = o["family"] != null ? ParseEnum<FrameFamily>((string)o["family"]!) : (FrameFamily?)null;
                    item.Position = o["position"] != null ? ParseEnum<RidingPosition>((string)o["position"]!) : (RidingPosition?)null;
                    item.MassKg = (double?)o["massKg"] ?? 0.0;
                    item.AllowedTyres = Strings(o["allowedTyres"]);
                    item.AllowedWheels = Strings(o["allowedWheels"]);
                    item.Wheels = o["wheels"] != null ? ParseEnum<WheelSet>((string)o["wheels"]!) : (WheelSet?)null;
                    item.Tyre = o["tyre"] != null ? ParseEnum<TyreClass>((string)o["tyre"]!) : (TyreClass?)null;
                    item.WidthMm = (int?)o["widthMm"] ?? 0;
                    item.AeroHelmet = (bool?)o["aeroHelmet"] ?? false;
                    item.IsNone = (bool?)o["none"] ?? false;
                    items.Add(item);
                }

                return new ItemCatalog(items, Strings(palettes["skin"]), Strings(palettes["hair"]), Strings(palettes["frame"]));
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is InvalidCastException || e is FormatException)
            {
                throw new InvalidDataException("Not a valid garage catalogue: " + e.Message, e);
            }
        }

        /// <summary>An enum value as written in the file: the member name with a lower-case first letter ("shortSleeve").</summary>
        public static string Name<T>(T value)
            where T : struct, Enum
        {
            string name = value.ToString();
            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        private static T ParseEnum<T>(string text)
            where T : struct, Enum
        {
            if (string.IsNullOrEmpty(text) || char.IsDigit(text[0]) || !System.Enum.TryParse(text, true, out T value) || !System.Enum.IsDefined(typeof(T), value))
            {
                throw new InvalidDataException("'" + text + "' is not a " + typeof(T).Name + ".");
            }

            return value;
        }

        private static string Required(JObject o, string field)
        {
            string? text = (string?)o[field];
            if (string.IsNullOrEmpty(text))
            {
                throw new InvalidDataException("An item has no " + field + ".");
            }

            return text!;
        }

        private static IReadOnlyList<string> Strings(JToken? token)
        {
            if (token == null)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>();
            foreach (JToken entry in (JArray)token)
            {
                list.Add(Convert.ToString((string?)entry, CultureInfo.InvariantCulture) ?? string.Empty);
            }

            return list;
        }
    }
}
