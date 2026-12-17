#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// Writes a <see cref="RideSummaryDto"/> as <c>summary.json</c>. Keys are the property names in camelCase; members that
    /// are null are left out; times are ISO 8601 in UTC (<c>2026-10-15T09:00:00Z</c>); the kind of a lap is the lower-case
    /// name of <see cref="RideSplitKind"/>. Numbers carry at most three decimals.
    /// </summary>
    public static class RideSummaryJson
    {
        /// <summary>Version written as <c>schemaVersion</c>; raise it when the layout changes incompatibly.</summary>
        public const int SchemaVersion = 3;

        public static string Write(RideSummaryDto summary)
        {
            if (summary == null)
            {
                throw new ArgumentNullException(nameof(summary));
            }

            var json = new SummaryJsonWriter();
            json.BeginObject();
            json.Name("schemaVersion");
            json.Value(summary.SchemaVersion);
            json.Name("startTimeUtc");
            json.Value(FormatTime(summary.StartTimeUtc));
            json.Name("endTimeUtc");
            json.Value(FormatTime(summary.EndTimeUtc));
            json.Name("elapsedTimeS");
            json.Value(summary.ElapsedTimeS);
            json.Name("timerTimeS");
            json.Value(summary.TimerTimeS);
            json.Name("distanceM");
            json.Value(summary.DistanceM);
            json.Name("ascentM");
            json.Value(summary.AscentM);
            json.Name("ftpW");
            json.Value(summary.FtpW);
            json.Name("averagePowerW");
            json.Value(summary.AveragePowerW);
            json.Name("maxPowerW");
            json.Value(summary.MaxPowerW);
            json.Name("normalizedPowerW");
            json.Value(summary.NormalizedPowerW);
            Optional(json, "intensityFactor", summary.IntensityFactor);
            Optional(json, "trainingStressScore", summary.TrainingStressScore);
            json.Name("workKilojoules");
            json.Value(summary.WorkKilojoules);
            json.Name("averageCadenceRpm");
            json.Value(summary.AverageCadenceRpm);
            json.Name("maxCadenceRpm");
            json.Value(summary.MaxCadenceRpm);
            Optional(json, "averageHeartRateBpm", summary.AverageHeartRateBpm);
            if (summary.MaxHeartRateBpm.HasValue)
            {
                json.Name("maxHeartRateBpm");
                json.Value(summary.MaxHeartRateBpm.Value);
            }

            json.Name("averageSpeedMps");
            json.Value(summary.AverageSpeedMps);
            json.Name("maxSpeedMps");
            json.Value(summary.MaxSpeedMps);
            if (summary.TimeInZonesS != null)
            {
                json.Name("timeInZonesS");
                json.InlineArray(summary.TimeInZonesS);
            }

            json.Name("bestEfforts");
            json.BeginArray();
            foreach (BestEffort effort in summary.BestEfforts)
            {
                json.BeginObject();
                json.Name("windowSeconds");
                json.Value(effort.WindowSeconds);
                json.Name("averagePowerW");
                json.Value(effort.AveragePowerW);
                json.Name("startOffsetS");
                json.Value(effort.StartOffsetS);
                json.EndObject();
            }

            json.EndArray();

            WriteSplits(json, "laps", summary.Laps);
            WriteSplits(json, "segments", summary.Segments);

            if (summary.ZoneUpperPercent != null)
            {
                json.Name("zoneUpperPercent");
                json.InlineArray(summary.ZoneUpperPercent);
            }

            if (summary.PowerCurve != null)
            {
                json.Name("powerCurve");
                json.BeginArray();
                foreach (BestEffort effort in summary.PowerCurve)
                {
                    json.BeginObject();
                    json.Name("windowSeconds");
                    json.Value(effort.WindowSeconds);
                    json.Name("averagePowerW");
                    json.Value(effort.AveragePowerW);
                    json.Name("startOffsetS");
                    json.Value(effort.StartOffsetS);
                    json.EndObject();
                }

                json.EndArray();
            }

            OptionalText(json, "riderId", summary.RiderId);
            OptionalText(json, "mode", summary.Mode);
            if (summary.IsDemo.HasValue)
            {
                json.Name("isDemo");
                json.Value(summary.IsDemo.Value);
            }

            OptionalText(json, "routeId", summary.RouteId);
            OptionalText(json, "routeName", summary.RouteName);
            OptionalText(json, "workoutId", summary.WorkoutId);
            OptionalText(json, "workoutName", summary.WorkoutName);
            Optional(json, "routeTimeS", summary.RouteTimeS);
            if (summary.RoutePersonalBest.HasValue)
            {
                json.Name("routePersonalBest");
                json.Value(summary.RoutePersonalBest.Value);
            }

            Optional(json, "previousRouteBestS", summary.PreviousRouteBestS);
            if (summary.FtpEstimateW.HasValue)
            {
                json.Name("ftpEstimateW");
                json.Value(summary.FtpEstimateW.Value);
            }

            if (summary.SegmentTimes != null)
            {
                json.Name("segmentTimes");
                json.BeginArray();
                foreach (SegmentTimeDto segment in summary.SegmentTimes)
                {
                    json.BeginObject();
                    json.Name("id");
                    json.Value(segment.Id);
                    json.Name("name");
                    json.Value(segment.Name);
                    json.Name("type");
                    json.Value(segment.Type);
                    json.Name("lapIndex");
                    json.Value(segment.LapIndex);
                    json.Name("elapsedS");
                    json.Value(segment.ElapsedS);
                    json.Name("averagePowerW");
                    json.Value(segment.AveragePowerW);
                    json.Name("personalBest");
                    json.Value(segment.PersonalBest);
                    Optional(json, "previousBestS", segment.PreviousBestS);
                    json.Name("counts");
                    json.Value(segment.Counts);
                    json.EndObject();
                }

                json.EndArray();
            }

            if (summary.Race != null)
            {
                WriteRace(json, summary.Race);
            }

            json.EndObject();
            return json.ToString() + "\n";
        }

        private static void WriteRace(SummaryJsonWriter json, RaceSummaryDto race)
        {
            json.Name("race");
            json.BeginObject();
            json.Name("category");
            json.Value(race.Category);
            json.Name("riders");
            json.Value(race.Riders);
            json.Name("position");
            json.Value(race.Position);
            json.Name("standings");
            json.BeginArray();
            foreach (RaceStandingDto row in race.Standings)
            {
                json.BeginObject();
                json.Name("position");
                json.Value(row.Position);
                json.Name("name");
                json.Value(row.Name);
                json.Name("country");
                json.Value(row.Country);
                json.Name("isPlayer");
                json.Value(row.IsPlayer);
                json.Name("finished");
                json.Value(row.Finished);
                Optional(json, "timeS", row.TimeS);
                Optional(json, "gapS", row.GapS);
                json.Name("distanceM");
                json.Value(row.DistanceM);
                json.Name("sprintPoints");
                json.Value(row.SprintPoints);
                json.Name("komPoints");
                json.Value(row.KomPoints);
                json.EndObject();
            }

            json.EndArray();
            WriteJersey(json, "sprintJersey", race.SprintJersey);
            WriteJersey(json, "komJersey", race.KomJersey);
            json.EndObject();
        }

        private static void WriteJersey(SummaryJsonWriter json, string name, RaceJerseyDto? jersey)
        {
            if (jersey == null)
            {
                return;
            }

            json.Name(name);
            json.BeginObject();
            json.Name("name");
            json.Value(jersey.Name);
            json.Name("country");
            json.Value(jersey.Country);
            json.Name("isPlayer");
            json.Value(jersey.IsPlayer);
            json.Name("points");
            json.Value(jersey.Points);
            json.EndObject();
        }

        private static void OptionalText(SummaryJsonWriter json, string name, string? value)
        {
            if (value != null)
            {
                json.Name(name);
                json.Value(value);
            }
        }

        private static void WriteSplits(SummaryJsonWriter json, string name, List<SplitSummaryDto> splits)
        {
            json.Name(name);
            json.BeginArray();
            foreach (SplitSummaryDto split in splits)
            {
                json.BeginObject();
                json.Name("index");
                json.Value(split.Index);
                json.Name("kind");
                json.Value(KindName(split.Kind));
                if (split.Name != null)
                {
                    json.Name("name");
                    json.Value(split.Name);
                }

                if (split.Id != null)
                {
                    json.Name("id");
                    json.Value(split.Id);
                }

                json.Name("startOffsetS");
                json.Value(split.StartOffsetS);
                json.Name("timerTimeS");
                json.Value(split.TimerTimeS);
                json.Name("distanceM");
                json.Value(split.DistanceM);
                json.Name("ascentM");
                json.Value(split.AscentM);
                json.Name("averagePowerW");
                json.Value(split.AveragePowerW);
                json.Name("maxPowerW");
                json.Value(split.MaxPowerW);
                json.Name("averageCadenceRpm");
                json.Value(split.AverageCadenceRpm);
                Optional(json, "averageHeartRateBpm", split.AverageHeartRateBpm);
                if (split.MaxHeartRateBpm.HasValue)
                {
                    json.Name("maxHeartRateBpm");
                    json.Value(split.MaxHeartRateBpm.Value);
                }

                json.Name("averageSpeedMps");
                json.Value(split.AverageSpeedMps);
                json.EndObject();
            }

            json.EndArray();
        }

        private static void Optional(SummaryJsonWriter json, string name, double? value)
        {
            if (value.HasValue)
            {
                json.Name(name);
                json.Value(value.Value);
            }
        }

        private static string KindName(RideSplitKind kind)
        {
            switch (kind)
            {
                case RideSplitKind.Interval:
                    return "interval";
                case RideSplitKind.Segment:
                    return "segment";
                default:
                    return "lap";
            }
        }

        private static string FormatTime(DateTime utc)
        {
            return utc.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture);
        }
    }
}
