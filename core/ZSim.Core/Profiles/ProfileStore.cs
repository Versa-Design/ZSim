#nullable enable
using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ZSim.Core.Profiles
{
    /// <summary>
    /// The riders of this device and which one is riding: at least one profile always exists and one is active. Saved as
    /// a small JSON document (<see cref="ToJson"/>, <see cref="Parse"/>); a missing, damaged or partly invalid file never
    /// stops the app: what can be read is kept, the rest falls back to defaults.
    /// </summary>
    public sealed class ProfileStore
    {
        public const int MaxProfiles = 8;
        public const int FormatVersion = 1;

        private readonly List<RiderProfile> profiles = new List<RiderProfile>();
        private readonly Func<string> newId;
        private string activeId;

        /// <param name="newId">Makes the id of a new profile (default: a new GUID); tests inject a counter.</param>
        public ProfileStore(Func<string>? newId = null)
        {
            this.newId = newId ?? (() => Guid.NewGuid().ToString("N"));
            RiderProfile first = new RiderProfile(this.newId());
            profiles.Add(first);
            activeId = first.Id;
        }

        public IReadOnlyList<RiderProfile> Profiles => profiles;

        public RiderProfile Active
        {
            get
            {
                foreach (RiderProfile profile in profiles)
                {
                    if (profile.Id == activeId)
                    {
                        return profile;
                    }
                }

                return profiles[0];
            }
        }

        public bool CanAdd => profiles.Count < MaxProfiles;

        public bool CanRemove => profiles.Count > 1;

        /// <summary>Adds a profile with the defaults (and the active rider's units) and makes it active; null when the store is full.</summary>
        public RiderProfile? Add(string? name = null)
        {
            if (!CanAdd)
            {
                return null;
            }

            var profile = new RiderProfile(newId()) { Name = name ?? "Rider " + (profiles.Count + 1), Units = Active.Units };
            profiles.Add(profile);
            activeId = profile.Id;
            return profile;
        }

        /// <summary>Removes a profile unless it is the last one; the first remaining becomes active if it was.</summary>
        public bool Remove(string id)
        {
            if (!CanRemove)
            {
                return false;
            }

            int index = profiles.FindIndex(p => p.Id == id);
            if (index < 0)
            {
                return false;
            }

            profiles.RemoveAt(index);
            if (activeId == id)
            {
                activeId = profiles[Math.Min(index, profiles.Count - 1)].Id;
            }

            return true;
        }

        public bool Select(string id)
        {
            if (profiles.Exists(p => p.Id == id))
            {
                activeId = id;
                return true;
            }

            return false;
        }

        public string ToJson()
        {
            var list = new JArray();
            foreach (RiderProfile profile in profiles)
            {
                var item = new JObject
                {
                    ["id"] = profile.Id,
                    ["name"] = profile.Name,
                    ["ftpW"] = profile.FtpW,
                    ["weightKg"] = profile.WeightKg,
                    ["heightCm"] = profile.HeightCm,
                    ["sex"] = profile.Sex == Sex.Female ? "f" : "m",
                    ["units"] = profile.Units == UnitSystem.Imperial ? "imperial" : "metric",
                };
                if (profile.HasCustomZones)
                {
                    item["zoneUpperPercent"] = new JArray(profile.Zones.UpperPercent);
                }

                list.Add(item);
            }

            var root = new JObject
            {
                ["version"] = FormatVersion,
                ["active"] = activeId,
                ["profiles"] = list,
            };
            return root.ToString(Formatting.Indented);
        }

        /// <summary>Reads a saved store. Never throws: unreadable input gives one default profile, bad fields their defaults.</summary>
        public static ProfileStore Parse(string? json, Func<string>? newId = null)
        {
            var store = new ProfileStore(newId);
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

            var read = new List<RiderProfile>();
            if (root["profiles"] is JArray list)
            {
                foreach (JToken token in list)
                {
                    if (read.Count >= MaxProfiles || !(token is JObject item))
                    {
                        continue;
                    }

                    string? id = Text(item["id"]);
                    if (string.IsNullOrWhiteSpace(id) || read.Exists(p => p.Id == id))
                    {
                        id = store.newId();
                    }

                    var profile = new RiderProfile(id!) { Name = Text(item["name"]) ?? RiderProfile.DefaultName };
                    if (Number(item["ftpW"]) is double ftp)
                    {
                        profile.FtpW = (int)Math.Round(ftp);
                    }

                    if (Number(item["weightKg"]) is double weight)
                    {
                        profile.WeightKg = weight;
                    }

                    if (Number(item["heightCm"]) is double height)
                    {
                        profile.HeightCm = (int)Math.Round(height);
                    }

                    profile.Sex = string.Equals(Text(item["sex"]), "f", StringComparison.OrdinalIgnoreCase) ? Sex.Female : Sex.Male;
                    profile.Units = string.Equals(Text(item["units"]), "imperial", StringComparison.OrdinalIgnoreCase) ? UnitSystem.Imperial : UnitSystem.Metric;
                    if (item["zoneUpperPercent"] is JArray zones)
                    {
                        var bounds = new List<int>();
                        foreach (JToken bound in zones)
                        {
                            bounds.Add(Number(bound) is double value ? (int)Math.Round(value) : -1);
                        }

                        if (ZoneScheme.Validate(bounds) == null)
                        {
                            profile.SetCustomZones(bounds);
                        }
                    }

                    read.Add(profile);
                }
            }

            if (read.Count == 0)
            {
                return store;
            }

            store.profiles.Clear();
            store.profiles.AddRange(read);
            string? active = Text(root["active"]);
            store.activeId = active != null && read.Exists(p => p.Id == active) ? active : read[0].Id;
            return store;
        }

        private static string? Text(JToken? token)
        {
            return token != null && token.Type == JTokenType.String ? (string?)token : null;
        }

        private static double? Number(JToken? token)
        {
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float))
            {
                return null;
            }

            double value = (double)token;
            return double.IsNaN(value) || double.IsInfinity(value) ? (double?)null : value;
        }
    }
}
