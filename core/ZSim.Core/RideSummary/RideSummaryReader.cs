#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// Reads a <c>summary.json</c> written by <see cref="RideSummaryJson"/> (schema 1 and 2) back into a
    /// <see cref="RideSummaryDto"/> for the summary screen and the history. Fields a file lacks keep their defaults; a file
    /// that is not a summary gives null. Never throws.
    /// </summary>
    public static class RideSummaryReader
    {
        public static RideSummaryDto? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            JObject root;
            try
            {
                root = JObject.Parse(json!);
            }
            catch (JsonException)
            {
                return null;
            }

            if (root["schemaVersion"] == null || root["startTimeUtc"] == null)
            {
                return null;
            }

            try
            {
                var dto = new RideSummaryDto
                {
                    SchemaVersion = Int(root, "schemaVersion"),
                    StartTimeUtc = Time(root, "startTimeUtc"),
                    EndTimeUtc = Time(root, "endTimeUtc"),
                    ElapsedTimeS = Int(root, "elapsedTimeS"),
                    TimerTimeS = Int(root, "timerTimeS"),
                    DistanceM = Number(root, "distanceM"),
                    AscentM = Number(root, "ascentM"),
                    FtpW = Int(root, "ftpW"),
                    AveragePowerW = Number(root, "averagePowerW"),
                    MaxPowerW = Int(root, "maxPowerW"),
                    NormalizedPowerW = Number(root, "normalizedPowerW"),
                    IntensityFactor = OptionalNumber(root, "intensityFactor"),
                    TrainingStressScore = OptionalNumber(root, "trainingStressScore"),
                    WorkKilojoules = Number(root, "workKilojoules"),
                    AverageCadenceRpm = Number(root, "averageCadenceRpm"),
                    MaxCadenceRpm = Int(root, "maxCadenceRpm"),
                    AverageHeartRateBpm = OptionalNumber(root, "averageHeartRateBpm"),
                    MaxHeartRateBpm = OptionalNumber(root, "maxHeartRateBpm") is double hr ? (int)Math.Round(hr) : (int?)null,
                    AverageSpeedMps = Number(root, "averageSpeedMps"),
                    MaxSpeedMps = Number(root, "maxSpeedMps"),
                    TimeInZonesS = Ints(root, "timeInZonesS"),
                    ZoneUpperPercent = Ints(root, "zoneUpperPercent"),
                    RiderId = Text(root, "riderId"),
                    Mode = Text(root, "mode"),
                    IsDemo = root["isDemo"]?.Type == JTokenType.Boolean ? root.Value<bool>("isDemo") : (bool?)null,
                    RouteId = Text(root, "routeId"),
                    RouteName = Text(root, "routeName"),
                    WorkoutId = Text(root, "workoutId"),
                    WorkoutName = Text(root, "workoutName"),
                    RouteTimeS = OptionalNumber(root, "routeTimeS"),
                    RoutePersonalBest = root["routePersonalBest"]?.Type == JTokenType.Boolean ? root.Value<bool>("routePersonalBest") : (bool?)null,
                    PreviousRouteBestS = OptionalNumber(root, "previousRouteBestS"),
                    FtpEstimateW = OptionalNumber(root, "ftpEstimateW") is double ftp ? (int)Math.Round(ftp) : (int?)null,
                };
                dto.BestEfforts = Efforts(root["bestEfforts"]) ?? new List<BestEffort>();
                dto.PowerCurve = Efforts(root["powerCurve"]);
                dto.Laps = Splits(root["laps"]);
                dto.Segments = Splits(root["segments"]);
                dto.SegmentTimes = SegmentTimes(root["segmentTimes"]);
                dto.Race = Race(root["race"]);
                return dto;
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException || exception is OverflowException || exception is ArgumentException)
            {
                return null;
            }
        }

        private static RaceSummaryDto? Race(JToken? token)
        {
            if (!(token is JObject o))
            {
                return null;
            }

            var race = new RaceSummaryDto
            {
                Category = Text(o, "category") ?? string.Empty,
                Riders = Int(o, "riders"),
                Position = Int(o, "position"),
                SprintJersey = Jersey(o["sprintJersey"]),
                KomJersey = Jersey(o["komJersey"]),
            };
            if (o["standings"] is JArray rows)
            {
                foreach (JToken item in rows)
                {
                    if (!(item is JObject row))
                    {
                        continue;
                    }

                    race.Standings.Add(new RaceStandingDto
                    {
                        Position = Int(row, "position"),
                        Name = Text(row, "name") ?? string.Empty,
                        Country = Text(row, "country") ?? string.Empty,
                        IsPlayer = row["isPlayer"]?.Type == JTokenType.Boolean && row.Value<bool>("isPlayer"),
                        Finished = row["finished"]?.Type == JTokenType.Boolean && row.Value<bool>("finished"),
                        TimeS = OptionalNumber(row, "timeS"),
                        GapS = OptionalNumber(row, "gapS"),
                        DistanceM = Number(row, "distanceM"),
                        SprintPoints = Int(row, "sprintPoints"),
                        KomPoints = Int(row, "komPoints"),
                    });
                }
            }

            return race;
        }

        private static RaceJerseyDto? Jersey(JToken? token)
        {
            if (!(token is JObject o))
            {
                return null;
            }

            return new RaceJerseyDto
            {
                Name = Text(o, "name") ?? string.Empty,
                Country = Text(o, "country") ?? string.Empty,
                IsPlayer = o["isPlayer"]?.Type == JTokenType.Boolean && o.Value<bool>("isPlayer"),
                Points = Int(o, "points"),
            };
        }

        private static List<BestEffort>? Efforts(JToken? token)
        {
            if (!(token is JArray array))
            {
                return null;
            }

            var efforts = new List<BestEffort>();
            foreach (JToken item in array)
            {
                if (item is JObject o)
                {
                    efforts.Add(new BestEffort(Int(o, "windowSeconds"), Number(o, "averagePowerW"), Int(o, "startOffsetS")));
                }
            }

            return efforts;
        }

        private static List<SplitSummaryDto> Splits(JToken? token)
        {
            var splits = new List<SplitSummaryDto>();
            if (!(token is JArray array))
            {
                return splits;
            }

            foreach (JToken item in array)
            {
                if (!(item is JObject o))
                {
                    continue;
                }

                string kind = Text(o, "kind") ?? "lap";
                splits.Add(new SplitSummaryDto
                {
                    Index = Int(o, "index"),
                    Kind = kind == "interval" ? RideSplitKind.Interval : kind == "segment" ? RideSplitKind.Segment : RideSplitKind.Lap,
                    Name = Text(o, "name"),
                    Id = Text(o, "id"),
                    StartOffsetS = Int(o, "startOffsetS"),
                    TimerTimeS = Int(o, "timerTimeS"),
                    DistanceM = Number(o, "distanceM"),
                    AscentM = Number(o, "ascentM"),
                    AveragePowerW = Number(o, "averagePowerW"),
                    MaxPowerW = Int(o, "maxPowerW"),
                    AverageCadenceRpm = Number(o, "averageCadenceRpm"),
                    AverageHeartRateBpm = OptionalNumber(o, "averageHeartRateBpm"),
                    AverageSpeedMps = Number(o, "averageSpeedMps"),
                });
            }

            return splits;
        }

        private static List<SegmentTimeDto>? SegmentTimes(JToken? token)
        {
            if (!(token is JArray array))
            {
                return null;
            }

            var times = new List<SegmentTimeDto>();
            foreach (JToken item in array)
            {
                if (item is JObject o)
                {
                    times.Add(new SegmentTimeDto
                    {
                        Id = Text(o, "id") ?? string.Empty,
                        Name = Text(o, "name") ?? string.Empty,
                        Type = Text(o, "type") ?? string.Empty,
                        LapIndex = Int(o, "lapIndex"),
                        ElapsedS = Number(o, "elapsedS"),
                        AveragePowerW = Number(o, "averagePowerW"),
                        PersonalBest = o["personalBest"]?.Type == JTokenType.Boolean && o.Value<bool>("personalBest"),
                        PreviousBestS = OptionalNumber(o, "previousBestS"),
                        Counts = o["counts"]?.Type == JTokenType.Boolean && o.Value<bool>("counts"),
                    });
                }
            }

            return times;
        }

        private static string? Text(JObject o, string name)
        {
            return o[name]?.Type == JTokenType.String ? o.Value<string>(name) : null;
        }

        private static double Number(JObject o, string name)
        {
            return OptionalNumber(o, name) ?? 0.0;
        }

        private static double? OptionalNumber(JObject o, string name)
        {
            JToken? token = o[name];
            return token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) ? token.Value<double>() : (double?)null;
        }

        private static int Int(JObject o, string name)
        {
            return (int)Math.Round(Number(o, name));
        }

        private static int[]? Ints(JObject o, string name)
        {
            if (!(o[name] is JArray array))
            {
                return null;
            }

            var values = new int[array.Count];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = array[i].Type == JTokenType.Integer || array[i].Type == JTokenType.Float ? (int)Math.Round(array[i].Value<double>()) : 0;
            }

            return values;
        }

        private static DateTime Time(JObject o, string name)
        {
            string? text = Text(o, name);
            if (text == null)
            {
                // Newtonsoft turns ISO strings into dates while parsing.
                JToken? token = o[name];
                return token != null && token.Type == JTokenType.Date ? DateTime.SpecifyKind(token.Value<DateTime>().ToUniversalTime(), DateTimeKind.Utc) : default;
            }

            return DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        }
    }
}
