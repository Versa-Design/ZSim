#nullable enable
using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The personal bests of every rider on the device ("PBs per route and segment", per profile), as
    /// one JSON file: <c>{"version": 1, "riders": {"&lt;profile id&gt;": {"segment:route/seg": 123.4, "route:route/1": 3600.0}},
    /// "shapes": {"&lt;profile id&gt;": {"route:route/1": "&lt;shape version&gt;"}}}</c>.
    /// <see cref="StoreFor"/> gives a copy for a ride's <see cref="RideSetup.PersonalBests"/>; <see cref="Update"/> takes the
    /// store back after it. <see cref="Parse"/> never throws: a damaged file keeps what it can read. Each best keeps the shape
    /// version of the road it was set on (<see cref="RouteShapes"/>); <see cref="DropStale"/> forgets those set on
    /// a road that has changed since. Files written before H6 have no "shapes".
    /// </summary>
    public sealed class PersonalBestFile
    {
        public const int Version = 1;

        private readonly Dictionary<string, Dictionary<string, double>> riders = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> shapes = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        /// <summary>The riders with at least one best.</summary>
        public IEnumerable<string> Riders
        {
            get { return riders.Keys; }
        }

        /// <summary>A store holding a copy of the rider's bests (empty for a rider without any).</summary>
        public PersonalBestStore StoreFor(string profileId)
        {
            var store = new PersonalBestStore();
            if (profileId != null && riders.TryGetValue(profileId, out Dictionary<string, double>? bests))
            {
                foreach (KeyValuePair<string, double> entry in bests)
                {
                    store.Set(entry.Key, entry.Value);
                }
            }

            return store;
        }

        /// <summary>The shape version a rider's best was set on, or null (none kept: a file written before routes had shape versions).</summary>
        public string? ShapeOf(string profileId, string key)
        {
            return shapes.TryGetValue(profileId, out Dictionary<string, string>? kept) && kept.TryGetValue(key, out string? shape) ? shape : null;
        }

        /// <summary>
        /// Replaces the rider's bests with those of <paramref name="store"/>. <paramref name="shapeOf"/> gives the current shape
        /// version of a best's key (null when unknown): a new or improved best takes it; one left alone keeps the one it had.
        /// </summary>
        public void Update(string profileId, PersonalBestStore store, Func<string, string?>? shapeOf = null)
        {
            if (profileId == null)
            {
                throw new ArgumentNullException(nameof(profileId));
            }

            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            riders.TryGetValue(profileId, out Dictionary<string, double>? before);
            shapes.TryGetValue(profileId, out Dictionary<string, string>? shapesBefore);
            var bests = new Dictionary<string, double>(StringComparer.Ordinal);
            var kept = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, double> entry in store.Entries)
            {
                bests[entry.Key] = entry.Value;
                bool unchanged = before != null && before.TryGetValue(entry.Key, out double old) && old == entry.Value;
                string? shape = null;
                if (unchanged && shapesBefore != null)
                {
                    shapesBefore.TryGetValue(entry.Key, out shape);
                }

                if (shape == null && shapeOf != null)
                {
                    shape = shapeOf(entry.Key);
                }

                if (shape != null)
                {
                    kept[entry.Key] = shape;
                }
            }

            if (bests.Count == 0)
            {
                riders.Remove(profileId);
                shapes.Remove(profileId);
            }
            else
            {
                riders[profileId] = bests;
                if (kept.Count > 0)
                {
                    shapes[profileId] = kept;
                }
                else
                {
                    shapes.Remove(profileId);
                }
            }
        }

        /// <summary>
        /// Forgets every best set on a road that has changed since: <paramref name="isCurrent"/> is given a best's key and the
        /// shape version it was set on (null when none was kept) and says whether it still belongs to today's road. Returns
        /// how many bests went.
        /// </summary>
        public int DropStale(Func<string, string?, bool> isCurrent)
        {
            if (isCurrent == null)
            {
                throw new ArgumentNullException(nameof(isCurrent));
            }

            int dropped = 0;
            foreach (string rider in new List<string>(riders.Keys))
            {
                Dictionary<string, double> bests = riders[rider];
                shapes.TryGetValue(rider, out Dictionary<string, string>? kept);
                foreach (string key in new List<string>(bests.Keys))
                {
                    string? shape = null;
                    kept?.TryGetValue(key, out shape);
                    if (!isCurrent(key, shape))
                    {
                        bests.Remove(key);
                        kept?.Remove(key);
                        dropped++;
                    }
                }

                if (bests.Count == 0)
                {
                    riders.Remove(rider);
                    shapes.Remove(rider);
                }
            }

            return dropped;
        }

        /// <summary>Forgets a rider (the profile was deleted).</summary>
        public bool Remove(string profileId)
        {
            if (profileId == null)
            {
                return false;
            }

            shapes.Remove(profileId);
            return riders.Remove(profileId);
        }

        public string ToJson()
        {
            var all = new JObject();
            foreach (KeyValuePair<string, Dictionary<string, double>> rider in riders)
            {
                var bests = new JObject();
                foreach (KeyValuePair<string, double> entry in rider.Value)
                {
                    bests[entry.Key] = Math.Round(entry.Value, 3);
                }

                all[rider.Key] = bests;
            }

            var allShapes = new JObject();
            foreach (KeyValuePair<string, Dictionary<string, string>> rider in shapes)
            {
                var kept = new JObject();
                foreach (KeyValuePair<string, string> entry in rider.Value)
                {
                    kept[entry.Key] = entry.Value;
                }

                allShapes[rider.Key] = kept;
            }

            var root = new JObject
            {
                ["version"] = Version,
                ["riders"] = all,
                ["shapes"] = allShapes,
            };
            return root.ToString(Formatting.Indented);
        }

        /// <summary>Reads a file; unreadable parts are skipped (never throws). Null or empty text gives an empty file.</summary>
        public static PersonalBestFile Parse(string? json)
        {
            var file = new PersonalBestFile();
            if (string.IsNullOrWhiteSpace(json))
            {
                return file;
            }

            JObject root;
            try
            {
                root = JObject.Parse(json!);
            }
            catch (JsonException)
            {
                return file;
            }

            if (!(root["riders"] is JObject all))
            {
                return file;
            }

            foreach (JProperty rider in all.Properties())
            {
                if (!(rider.Value is JObject bests) || rider.Name.Length == 0)
                {
                    continue;
                }

                var read = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (JProperty entry in bests.Properties())
                {
                    if ((entry.Value.Type == JTokenType.Float || entry.Value.Type == JTokenType.Integer)
                        && (entry.Name.StartsWith("segment:", StringComparison.Ordinal) || entry.Name.StartsWith("route:", StringComparison.Ordinal)))
                    {
                        double seconds = entry.Value.Value<double>();
                        if (seconds > 0.0 && !double.IsInfinity(seconds) && !double.IsNaN(seconds))
                        {
                            read[entry.Name] = seconds;
                        }
                    }
                }

                if (read.Count > 0)
                {
                    file.riders[rider.Name] = read;
                }
            }

            if (root["shapes"] is JObject allShapes)
            {
                foreach (JProperty rider in allShapes.Properties())
                {
                    if (!(rider.Value is JObject kept) || !file.riders.TryGetValue(rider.Name, out Dictionary<string, double>? bests))
                    {
                        continue;
                    }

                    var read = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (JProperty entry in kept.Properties())
                    {
                        if (entry.Value.Type == JTokenType.String && bests.ContainsKey(entry.Name))
                        {
                            read[entry.Name] = entry.Value.Value<string>()!;
                        }
                    }

                    if (read.Count > 0)
                    {
                        file.shapes[rider.Name] = read;
                    }
                }
            }

            return file;
        }
    }
}
