#nullable enable
using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// The garages of every rider on this device: three presets per rider and the active
    /// one, which is the bike the rider rides. Kept as one small JSON file next to the profiles (<see cref="ToJson"/>,
    /// <see cref="Parse"/>); a missing, damaged or partly invalid file never throws: what cannot be read gets the defaults.
    /// </summary>
    public sealed class GarageStore
    {
        public const int FormatVersion = 1;

        private readonly Dictionary<string, RiderGarage> riders = new Dictionary<string, RiderGarage>(StringComparer.Ordinal);

        public GarageStore(ItemCatalog catalog)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public ItemCatalog Catalog { get; }

        /// <summary>The ids of the riders with a garage, in no particular order.</summary>
        public IEnumerable<string> RiderIds => riders.Keys;

        /// <summary>A rider's garage; a rider without one gets the three default presets.</summary>
        public RiderGarage For(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                throw new ArgumentException("A garage belongs to a profile id.", nameof(profileId));
            }

            if (!riders.TryGetValue(profileId, out RiderGarage? garage))
            {
                garage = new RiderGarage(Catalog);
                riders.Add(profileId, garage);
            }

            return garage;
        }

        /// <summary>Forgets a rider's garage (the profile was deleted).</summary>
        public bool Remove(string profileId)
        {
            return riders.Remove(profileId);
        }

        public string ToJson()
        {
            var list = new JObject();
            foreach (KeyValuePair<string, RiderGarage> pair in riders)
            {
                var presets = new JArray();
                foreach (AvatarConfig preset in pair.Value.Presets)
                {
                    presets.Add(preset.ToJObject());
                }

                list[pair.Key] = new JObject { ["active"] = pair.Value.ActiveIndex, ["presets"] = presets };
            }

            return new JObject { ["version"] = FormatVersion, ["riders"] = list }.ToString(Formatting.Indented);
        }

        /// <summary>Reads a saved store. Never throws: unreadable input gives an empty store, bad presets the slot's default.</summary>
        public static GarageStore Parse(string? json, ItemCatalog catalog)
        {
            var store = new GarageStore(catalog);
            if (string.IsNullOrWhiteSpace(json))
            {
                return store;
            }

            JObject root;
            try
            {
                root = JObject.Parse(json!);
            }
            catch (JsonException)
            {
                return store;
            }

            if (!(root["riders"] is JObject list))
            {
                return store;
            }

            foreach (KeyValuePair<string, JToken?> pair in list)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || !(pair.Value is JObject entry))
                {
                    continue;
                }

                RiderGarage garage = store.For(pair.Key);
                if (entry["presets"] is JArray presets)
                {
                    for (int i = 0; i < RiderGarage.PresetCount && i < presets.Count; i++)
                    {
                        if (presets[i] is JObject preset)
                        {
                            garage.Set(i, AvatarConfig.FromJObject(preset));
                        }
                    }
                }

                if (entry["active"] != null && entry["active"]!.Type == JTokenType.Integer)
                {
                    garage.ActiveIndex = (int)(long)entry["active"]!;
                }
            }

            return store;
        }
    }

    /// <summary>One rider's three presets and the active one.</summary>
    public sealed class RiderGarage
    {
        public const int PresetCount = 3;

        private readonly ItemCatalog catalog;
        private readonly AvatarConfig[] presets = new AvatarConfig[PresetCount];
        private int activeIndex;

        public RiderGarage(ItemCatalog catalog)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            for (int i = 0; i < PresetCount; i++)
            {
                presets[i] = DefaultPreset(i).Normalised(catalog);
            }
        }

        public IReadOnlyList<AvatarConfig> Presets => presets;

        /// <summary>The active preset, 0 to 2; anything else selects the first.</summary>
        public int ActiveIndex
        {
            get => activeIndex;
            set => activeIndex = value >= 0 && value < PresetCount ? value : 0;
        }

        /// <summary>The preset the rider rides (a copy: change it through <see cref="Set"/>).</summary>
        public AvatarConfig Active => presets[activeIndex].Copy();

        /// <summary>Stores a preset in a slot, normalised against the catalogue.</summary>
        public void Set(int index, AvatarConfig config)
        {
            CheckIndex(index);
            presets[index] = (config ?? throw new ArgumentNullException(nameof(config))).Normalised(catalog);
        }

        /// <summary>Renames a preset; blank goes back to the slot's default name.</summary>
        public void Rename(int index, string? name)
        {
            CheckIndex(index);
            AvatarConfig copy = presets[index].Copy();
            copy.Name = name;
            presets[index] = copy.Normalised(catalog);
        }

        /// <summary>Puts a slot back to its default preset (RESET), keeping the preset's name.</summary>
        public void Reset(int index)
        {
            CheckIndex(index);
            AvatarConfig reset = DefaultPreset(index);
            reset.Name = presets[index].Name;
            presets[index] = reset.Normalised(catalog);
        }

        /// <summary>The localisation key of a slot's default name: Bike 1, Bike 2, Bike 3.</summary>
        public static string DefaultNameKey(int index)
        {
            return "garage.preset." + (Math.Max(0, Math.Min(PresetCount - 1, index)) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The slot's default preset: 0 the reference road bike (what every rider rode before the garage), 1 a race bike (aero frame,
        /// 50 mm wheels, aero helmet), 2 a gravel bike.
        /// </summary>
        public static AvatarConfig DefaultPreset(int index)
        {
            AvatarConfig config = AvatarConfig.Reference();
            switch (index)
            {
                case 1:
                    config.Frame = "frame_aero";
                    config.Wheels = "wheels_50";
                    config.Tyres = "tyre_slick25";
                    config.Helmet = "helmet_aero";
                    config.Jersey = "zycle_aero";
                    config.Shoes = "shoes_black";
                    config.FrameColour = 1;
                    break;
                case 2:
                    config.Frame = "frame_gravel";
                    config.Wheels = "wheels_shallow";
                    config.Tyres = "tyre_gravel40";
                    config.Helmet = "helmet_gravel";
                    config.Jersey = "calderona_green";
                    config.Bib = "bib_charcoal";
                    config.Socks = "socks_high_kit";
                    config.Gloves = "gloves_full";
                    config.FrameColour = 4;
                    break;
            }

            return config;
        }

        private static void CheckIndex(int index)
        {
            if (index < 0 || index >= PresetCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "A garage has three presets.");
            }
        }
    }
}
