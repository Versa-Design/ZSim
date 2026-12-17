#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ZSim.Core.RideSummary
{
    /// <summary>One ride in the history: what the list shows without opening its summary.json.</summary>
    public sealed class RideIndexEntry
    {
        /// <summary>The file name without extension shared by the ride's .fit and .summary.json (the ride's id).</summary>
        public string Stem { get; set; } = string.Empty;

        public DateTime StartTimeUtc { get; set; }

        /// <summary>The rider's profile id; null for rides recorded before profiles (shown to every rider).</summary>
        public string? RiderId { get; set; }

        public string Title { get; set; } = string.Empty;

        /// <summary>The ride mode id (<see cref="ZSim.Core.Ride.RideModeIds"/>); null for older rides.</summary>
        public string? Mode { get; set; }

        public bool IsDemo { get; set; }

        public double DistanceM { get; set; }

        public double AscentM { get; set; }

        public int TimerTimeS { get; set; }

        public double AveragePowerW { get; set; }

        public double? TrainingStressScore { get; set; }

        /// <summary>The list entry of a ride from its summary.</summary>
        public static RideIndexEntry FromSummary(string stem, RideSummaryDto summary)
        {
            return new RideIndexEntry
            {
                Stem = stem ?? throw new ArgumentNullException(nameof(stem)),
                StartTimeUtc = summary.StartTimeUtc,
                RiderId = summary.RiderId,
                Title = summary.Title,
                Mode = summary.Mode,
                IsDemo = summary.IsDemo ?? false,
                DistanceM = summary.DistanceM,
                AscentM = summary.AscentM,
                TimerTimeS = summary.TimerTimeS,
                AveragePowerW = summary.AveragePowerW,
                TrainingStressScore = summary.TrainingStressScore,
            };
        }
    }

    /// <summary>
    /// The ride history's index (with a JSON file in place of SQLite): one entry per saved
    /// ride, kept next to the rides as <c>index.json</c>. <see cref="Reconcile"/> brings it in line with the files on disk
    /// (rides added by hand or from before the index, files deleted outside the app). <see cref="Parse"/> never throws.
    /// </summary>
    public sealed class RideIndex
    {
        public const int Version = 1;

        private readonly Dictionary<string, RideIndexEntry> entries = new Dictionary<string, RideIndexEntry>(StringComparer.OrdinalIgnoreCase);

        public int Count => entries.Count;

        public IEnumerable<RideIndexEntry> Entries => entries.Values;

        /// <summary>Adds a ride, or replaces the entry with the same stem.</summary>
        public void Add(RideIndexEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            if (entry.Stem.Length == 0)
            {
                throw new ArgumentException("A ride needs its file stem.", nameof(entry));
            }

            entries[entry.Stem] = entry;
        }

        public bool Remove(string stem)
        {
            return stem != null && entries.Remove(stem);
        }

        public bool TryGet(string stem, out RideIndexEntry entry)
        {
            return entries.TryGetValue(stem, out entry!);
        }

        /// <summary>
        /// The newest ride of a list kept newest first (<see cref="ForRider"/>) that was a workout, an FTP test or a ramp
        /// test: Home's Last workout card. Null when there is none.
        /// </summary>
        public static RideIndexEntry? LastWorkout(IReadOnlyList<RideIndexEntry> newestFirst)
        {
            foreach (RideIndexEntry entry in newestFirst)
            {
                if (ZSim.Core.Ride.RideModeIds.TryParse(entry.Mode, out ZSim.Core.Ride.RideMode mode)
                    && (mode == ZSim.Core.Ride.RideMode.Workout || mode == ZSim.Core.Ride.RideMode.FtpTest || mode == ZSim.Core.Ride.RideMode.RampTest))
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>The rider's rides and the rides from before profiles, newest first.</summary>
        public List<RideIndexEntry> ForRider(string? riderId)
        {
            var list = new List<RideIndexEntry>();
            foreach (RideIndexEntry entry in entries.Values)
            {
                if (entry.RiderId == null || entry.RiderId == riderId)
                {
                    list.Add(entry);
                }
            }

            list.Sort((a, b) =>
            {
                int byTime = b.StartTimeUtc.CompareTo(a.StartTimeUtc);
                return byTime != 0 ? byTime : string.CompareOrdinal(b.Stem, a.Stem);
            });
            return list;
        }

        /// <summary>
        /// Drops the entries whose files are gone and adds the rides on disk the index lacks, loading their summary with
        /// <paramref name="load"/> (a ride whose summary cannot be read stays out). Returns true when the index changed.
        /// </summary>
        public bool Reconcile(IReadOnlyCollection<string> stemsOnDisk, Func<string, RideSummaryDto?> load)
        {
            if (stemsOnDisk == null)
            {
                throw new ArgumentNullException(nameof(stemsOnDisk));
            }

            if (load == null)
            {
                throw new ArgumentNullException(nameof(load));
            }

            var onDisk = new HashSet<string>(stemsOnDisk, StringComparer.OrdinalIgnoreCase);
            bool changed = false;
            foreach (string stem in new List<string>(entries.Keys))
            {
                if (!onDisk.Contains(stem))
                {
                    entries.Remove(stem);
                    changed = true;
                }
            }

            foreach (string stem in onDisk)
            {
                if (entries.ContainsKey(stem))
                {
                    continue;
                }

                RideSummaryDto? summary = load(stem);
                if (summary != null)
                {
                    entries[stem] = RideIndexEntry.FromSummary(stem, summary);
                    changed = true;
                }
            }

            return changed;
        }

        public string ToJson()
        {
            var rides = new JArray();
            foreach (RideIndexEntry entry in ForAll())
            {
                var item = new JObject
                {
                    ["stem"] = entry.Stem,
                    ["startTimeUtc"] = entry.StartTimeUtc.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture),
                    ["title"] = entry.Title,
                    ["isDemo"] = entry.IsDemo,
                    ["distanceM"] = Math.Round(entry.DistanceM, 1),
                    ["ascentM"] = Math.Round(entry.AscentM, 1),
                    ["timerTimeS"] = entry.TimerTimeS,
                    ["averagePowerW"] = Math.Round(entry.AveragePowerW, 1),
                };
                if (entry.RiderId != null)
                {
                    item["riderId"] = entry.RiderId;
                }

                if (entry.Mode != null)
                {
                    item["mode"] = entry.Mode;
                }

                if (entry.TrainingStressScore.HasValue)
                {
                    item["trainingStressScore"] = Math.Round(entry.TrainingStressScore.Value, 1);
                }

                rides.Add(item);
            }

            return new JObject { ["version"] = Version, ["rides"] = rides }.ToString(Formatting.Indented);
        }

        /// <summary>Reads an index; entries that cannot be read are skipped, anything else gives an empty index.</summary>
        public static RideIndex Parse(string? json)
        {
            var index = new RideIndex();
            if (string.IsNullOrWhiteSpace(json))
            {
                return index;
            }

            JObject root;
            try
            {
                root = JObject.Parse(json!, new JsonLoadSettings());
            }
            catch (JsonException)
            {
                return index;
            }

            if (!(root["rides"] is JArray rides))
            {
                return index;
            }

            foreach (JToken token in rides)
            {
                if (!(token is JObject o) || !(o["stem"]?.Type == JTokenType.String) || o.Value<string>("stem")!.Length == 0)
                {
                    continue;
                }

                index.entries[o.Value<string>("stem")!] = new RideIndexEntry
                {
                    Stem = o.Value<string>("stem")!,
                    StartTimeUtc = TimeOf(o["startTimeUtc"]),
                    RiderId = o["riderId"]?.Type == JTokenType.String ? o.Value<string>("riderId") : null,
                    Title = o["title"]?.Type == JTokenType.String ? o.Value<string>("title")! : string.Empty,
                    Mode = o["mode"]?.Type == JTokenType.String ? o.Value<string>("mode") : null,
                    IsDemo = o["isDemo"]?.Type == JTokenType.Boolean && o.Value<bool>("isDemo"),
                    DistanceM = NumberOf(o["distanceM"]) ?? 0.0,
                    AscentM = NumberOf(o["ascentM"]) ?? 0.0,
                    TimerTimeS = (int)Math.Round(NumberOf(o["timerTimeS"]) ?? 0.0),
                    AveragePowerW = NumberOf(o["averagePowerW"]) ?? 0.0,
                    TrainingStressScore = NumberOf(o["trainingStressScore"]),
                };
            }

            return index;
        }

        private IEnumerable<RideIndexEntry> ForAll()
        {
            var all = new List<RideIndexEntry>(entries.Values);
            all.Sort((a, b) => b.StartTimeUtc.CompareTo(a.StartTimeUtc));
            return all;
        }

        private static double? NumberOf(JToken? token)
        {
            return token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) ? token.Value<double>() : (double?)null;
        }

        private static DateTime TimeOf(JToken? token)
        {
            if (token == null)
            {
                return default;
            }

            if (token.Type == JTokenType.Date)
            {
                return DateTime.SpecifyKind(token.Value<DateTime>().ToUniversalTime(), DateTimeKind.Utc);
            }

            return token.Type == JTokenType.String && DateTime.TryParse(token.Value<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime time)
                ? time
                : default;
        }
    }
}
