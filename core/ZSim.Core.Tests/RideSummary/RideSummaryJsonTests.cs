#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using NUnit.Framework;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.RideSummary
{
    [TestFixture]
    public class RideSummaryJsonTests
    {
        private static RideSummaryDto Summary()
        {
            var dto = new RideSummaryDto
            {
                StartTimeUtc = new DateTime(2026, 10, 15, 9, 0, 0, DateTimeKind.Utc),
                EndTimeUtc = new DateTime(2026, 10, 15, 10, 0, 0, DateTimeKind.Utc),
                ElapsedTimeS = 3600,
                TimerTimeS = 3600,
                DistanceM = 31234.5678,
                AscentM = 123.4,
                FtpW = 250,
                AveragePowerW = 200,
                MaxPowerW = 412,
                NormalizedPowerW = 200.00000000000003,
                IntensityFactor = 0.8,
                TrainingStressScore = 64.00000000000001,
                WorkKilojoules = 720,
                AverageCadenceRpm = 88.5,
                MaxCadenceRpm = 112,
                AverageHeartRateBpm = 141.25,
                MaxHeartRateBpm = 172,
                AverageSpeedMps = 8.676,
                MaxSpeedMps = 14.2,
                TimeInZonesS = new[] { 0, 0, 3600, 0, 0, 0, 0 },
            };
            dto.BestEfforts.Add(new BestEffort(5, 412, 1000));
            dto.BestEfforts.Add(new BestEffort(60, 300.5, 1200));
            dto.Laps.Add(new SplitSummaryDto
            {
                Index = 0,
                Kind = RideSplitKind.Lap,
                StartOffsetS = 0,
                TimerTimeS = 1800,
                DistanceM = 15000,
                AscentM = 60,
                AveragePowerW = 190,
                MaxPowerW = 300,
                AverageCadenceRpm = 87,
                AverageSpeedMps = 8.3,
            });
            dto.Laps.Add(new SplitSummaryDto
            {
                Index = 1,
                Kind = RideSplitKind.Interval,
                Name = "Sweet spot 1",
                StartOffsetS = 1800,
                TimerTimeS = 1800,
                DistanceM = 16234.5678,
                AscentM = 63.4,
                AveragePowerW = 210,
                MaxPowerW = 412,
                AverageCadenceRpm = 90,
                AverageHeartRateBpm = 150,
                MaxHeartRateBpm = 172,
                AverageSpeedMps = 9.0,
            });
            dto.Segments.Add(new SplitSummaryDto
            {
                Index = 0,
                Kind = RideSplitKind.Segment,
                Name = "Marina Sprint",
                Id = "sprint_marina",
                StartOffsetS = 2100,
                TimerTimeS = 300,
                DistanceM = 3000,
                AveragePowerW = 320,
                MaxPowerW = 412,
            });
            dto.ZoneUpperPercent = new[] { 50, 70, 85, 100, 115, 140 };
            dto.PowerCurve = new List<BestEffort> { new BestEffort(1, 520, 1001), new BestEffort(5, 412, 1000) };
            dto.RiderId = "rider-1";
            dto.Mode = "route";
            dto.IsDemo = false;
            dto.RouteId = "fixture_coast_loop";
            dto.RouteName = "Coast Loop";
            dto.WorkoutId = "sweet-spot";
            dto.WorkoutName = "Sweet Spot";
            dto.RouteTimeS = 3500.5;
            dto.RoutePersonalBest = true;
            dto.PreviousRouteBestS = 3600;
            dto.FtpEstimateW = 255;
            dto.SegmentTimes = new List<SegmentTimeDto>
            {
                new SegmentTimeDto { Id = "sprint_marina", Name = "Marina Sprint", Type = "sprint", ElapsedS = 21.5, AveragePowerW = 520, PersonalBest = true, Counts = true },
            };
            dto.Race = new RaceSummaryDto
            {
                Category = "B",
                Riders = 2,
                Position = 2,
                Standings =
                {
                    new RaceStandingDto { Position = 1, Name = "Luc M.", Country = "FR", Finished = true, TimeS = 600.5, GapS = 0, DistanceM = 7700, SprintPoints = 5 },
                    new RaceStandingDto { Position = 2, IsPlayer = true, Finished = true, TimeS = 601.0, GapS = 0.5, DistanceM = 7700, KomPoints = 5 },
                },
                SprintJersey = new RaceJerseyDto { Name = "Luc M.", Country = "FR", Points = 5 },
                KomJersey = new RaceJerseyDto { IsPlayer = true, Points = 5 },
            };
            return dto;
        }

        private static JsonElement Parse(string json)
        {
            return JsonDocument.Parse(json).RootElement;
        }

        [Test]
        public void TheOutputIsValidJson()
        {
            string json = RideSummaryJson.Write(Summary());

            Assert.DoesNotThrow(() => JsonDocument.Parse(json));
        }

        [Test]
        public void TheRideLevelValuesAreWrittenUnderTheCamelCasePropertyNames()
        {
            JsonElement root = Parse(RideSummaryJson.Write(Summary()));

            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("schemaVersion").GetInt32(), Is.EqualTo(3));
                Assert.That(root.GetProperty("startTimeUtc").GetString(), Is.EqualTo("2026-10-15T09:00:00Z"));
                Assert.That(root.GetProperty("endTimeUtc").GetString(), Is.EqualTo("2026-10-15T10:00:00Z"));
                Assert.That(root.GetProperty("elapsedTimeS").GetInt32(), Is.EqualTo(3600));
                Assert.That(root.GetProperty("timerTimeS").GetInt32(), Is.EqualTo(3600));
                Assert.That(root.GetProperty("distanceM").GetDouble(), Is.EqualTo(31234.568).Within(1e-9));
                Assert.That(root.GetProperty("ascentM").GetDouble(), Is.EqualTo(123.4).Within(1e-9));
                Assert.That(root.GetProperty("ftpW").GetInt32(), Is.EqualTo(250));
                Assert.That(root.GetProperty("averagePowerW").GetDouble(), Is.EqualTo(200.0));
                Assert.That(root.GetProperty("maxPowerW").GetInt32(), Is.EqualTo(412));
                Assert.That(root.GetProperty("normalizedPowerW").GetDouble(), Is.EqualTo(200.0));
                Assert.That(root.GetProperty("intensityFactor").GetDouble(), Is.EqualTo(0.8));
                Assert.That(root.GetProperty("trainingStressScore").GetDouble(), Is.EqualTo(64.0));
                Assert.That(root.GetProperty("workKilojoules").GetDouble(), Is.EqualTo(720.0));
                Assert.That(root.GetProperty("averageCadenceRpm").GetDouble(), Is.EqualTo(88.5));
                Assert.That(root.GetProperty("maxCadenceRpm").GetInt32(), Is.EqualTo(112));
                Assert.That(root.GetProperty("averageHeartRateBpm").GetDouble(), Is.EqualTo(141.25));
                Assert.That(root.GetProperty("maxHeartRateBpm").GetInt32(), Is.EqualTo(172));
                Assert.That(root.GetProperty("averageSpeedMps").GetDouble(), Is.EqualTo(8.676).Within(1e-9));
                Assert.That(root.GetProperty("maxSpeedMps").GetDouble(), Is.EqualTo(14.2).Within(1e-9));
            });
        }

        [Test]
        public void TimeInZonesIsAnArrayOfSevenIntegers()
        {
            JsonElement zones = Parse(RideSummaryJson.Write(Summary())).GetProperty("timeInZonesS");

            Assert.That(zones.GetArrayLength(), Is.EqualTo(7));
            Assert.That(zones[2].GetInt32(), Is.EqualTo(3600));
            Assert.That(RideSummaryJson.Write(Summary()), Does.Contain("\"timeInZonesS\": [0, 0, 3600, 0, 0, 0, 0]"));
        }

        [Test]
        public void BestEffortsAreObjectsWithWindowPowerAndStart()
        {
            JsonElement efforts = Parse(RideSummaryJson.Write(Summary())).GetProperty("bestEfforts");

            Assert.Multiple(() =>
            {
                Assert.That(efforts.GetArrayLength(), Is.EqualTo(2));
                Assert.That(efforts[0].GetProperty("windowSeconds").GetInt32(), Is.EqualTo(5));
                Assert.That(efforts[0].GetProperty("averagePowerW").GetDouble(), Is.EqualTo(412.0));
                Assert.That(efforts[0].GetProperty("startOffsetS").GetInt32(), Is.EqualTo(1000));
                Assert.That(efforts[1].GetProperty("averagePowerW").GetDouble(), Is.EqualTo(300.5));
            });
        }

        [Test]
        public void LapsAndSegmentsCarryTheirKindNameAndId()
        {
            JsonElement root = Parse(RideSummaryJson.Write(Summary()));
            JsonElement laps = root.GetProperty("laps");
            JsonElement segment = root.GetProperty("segments")[0];

            Assert.Multiple(() =>
            {
                Assert.That(laps.GetArrayLength(), Is.EqualTo(2));
                Assert.That(laps[0].GetProperty("kind").GetString(), Is.EqualTo("lap"));
                Assert.That(laps[0].TryGetProperty("name", out _), Is.False, "a lap without a name has no name member");
                Assert.That(laps[0].TryGetProperty("averageHeartRateBpm", out _), Is.False, "no heart rate in that lap");
                Assert.That(laps[1].GetProperty("kind").GetString(), Is.EqualTo("interval"));
                Assert.That(laps[1].GetProperty("name").GetString(), Is.EqualTo("Sweet spot 1"));
                Assert.That(laps[1].GetProperty("index").GetInt32(), Is.EqualTo(1));
                Assert.That(laps[1].GetProperty("startOffsetS").GetInt32(), Is.EqualTo(1800));
                Assert.That(laps[1].GetProperty("distanceM").GetDouble(), Is.EqualTo(16234.568).Within(1e-9));
                Assert.That(laps[1].GetProperty("averageHeartRateBpm").GetDouble(), Is.EqualTo(150.0));
                Assert.That(segment.GetProperty("kind").GetString(), Is.EqualTo("segment"));
                Assert.That(segment.GetProperty("id").GetString(), Is.EqualTo("sprint_marina"));
                Assert.That(segment.GetProperty("name").GetString(), Is.EqualTo("Marina Sprint"));
                Assert.That(segment.GetProperty("timerTimeS").GetInt32(), Is.EqualTo(300));
            });
        }

        [Test]
        public void MembersThatAreNullAreLeftOut()
        {
            RideSummaryDto dto = Summary();
            dto.IntensityFactor = null;
            dto.TrainingStressScore = null;
            dto.AverageHeartRateBpm = null;
            dto.MaxHeartRateBpm = null;
            dto.TimeInZonesS = null;

            JsonElement root = Parse(RideSummaryJson.Write(dto));

            Assert.Multiple(() =>
            {
                Assert.That(root.TryGetProperty("intensityFactor", out _), Is.False);
                Assert.That(root.TryGetProperty("trainingStressScore", out _), Is.False);
                Assert.That(root.TryGetProperty("averageHeartRateBpm", out _), Is.False);
                Assert.That(root.TryGetProperty("maxHeartRateBpm", out _), Is.False);
                Assert.That(root.TryGetProperty("timeInZonesS", out _), Is.False);
                Assert.That(root.GetProperty("normalizedPowerW").GetDouble(), Is.EqualTo(200.0), "the rest is still there");
            });
        }

        [Test]
        public void EmptyListsAreEmptyArrays()
        {
            var dto = Summary();
            dto.BestEfforts.Clear();
            dto.Laps.Clear();
            dto.Segments.Clear();

            JsonElement root = Parse(RideSummaryJson.Write(dto));

            Assert.That(root.GetProperty("bestEfforts").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("laps").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("segments").GetArrayLength(), Is.EqualTo(0));
            Assert.That(RideSummaryJson.Write(dto), Does.Contain("\"laps\": []"));
        }

        [Test]
        public void NumbersAreRoundedToThreeDecimalsWithoutTrailingZeros()
        {
            string json = RideSummaryJson.Write(Summary());

            Assert.Multiple(() =>
            {
                Assert.That(json, Does.Contain("\"normalizedPowerW\": 200,"), "200.00000000000003 is written as 200");
                Assert.That(json, Does.Contain("\"trainingStressScore\": 64,"), "64.00000000000001 is written as 64");
                Assert.That(json, Does.Contain("\"distanceM\": 31234.568,"));
                Assert.That(json, Does.Contain("\"averageHeartRateBpm\": 141.25,"));
                Assert.That(json, Does.Contain("\"intensityFactor\": 0.8,"));
            });
        }

        [Test]
        public void MinusZeroIsWrittenAsZero()
        {
            RideSummaryDto dto = Summary();
            dto.AscentM = -0.0001;

            Assert.That(RideSummaryJson.Write(dto), Does.Contain("\"ascentM\": 0,"));
        }

        [Test]
        [SetCulture("es-ES")]
        public void NumbersUseTheInvariantCultureWhateverTheMachineCulture()
        {
            string json = RideSummaryJson.Write(Summary());

            Assert.That(json, Does.Contain("\"intensityFactor\": 0.8,"));
            Assert.That(json, Does.Not.Contain("0,8"));
            Assert.DoesNotThrow(() => JsonDocument.Parse(json));
        }

        [Test]
        public void ANumberThatIsNotANumberIsWrittenAsNull()
        {
            RideSummaryDto dto = Summary();
            dto.DistanceM = double.NaN;
            dto.AscentM = double.PositiveInfinity;

            JsonElement root = Parse(RideSummaryJson.Write(dto));

            Assert.That(root.GetProperty("distanceM").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("ascentM").ValueKind, Is.EqualTo(JsonValueKind.Null));
        }

        [Test]
        public void StringsAreEscaped()
        {
            RideSummaryDto dto = Summary();
            string tricky = "Quote \" backslash \\ newline \n tab \t control " + (char)1 + " separators " + (char)0x2028 + (char)0x2029 + " end";
            dto.Laps[1].Name = tricky;

            string json = RideSummaryJson.Write(dto);
            JsonElement root = Parse(json);

            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("laps")[1].GetProperty("name").GetString(), Is.EqualTo(tricky), "round trip through a real parser");
                Assert.That(json, Does.Not.Contain("\n tab"), "the newline inside the name is escaped");
                Assert.That(json, Does.Contain("\\u0001"));
                Assert.That(json, Does.Contain("\\u2028"));
                Assert.That(json, Does.Contain("\\u2029"));
            });
        }

        [Test]
        public void LettersOutsideAsciiPassThroughUnescaped()
        {
            RideSummaryDto dto = Summary();
            string name = new string(new[] { 'C', (char)0xF3, 'r', 'd', 'o', 'b', 'a' }); // "Cordoba" with an acute o
            dto.Laps[1].Name = name;

            string json = RideSummaryJson.Write(dto);

            Assert.That(json, Does.Contain(name));
            Assert.That(Parse(json).GetProperty("laps")[1].GetProperty("name").GetString(), Is.EqualTo(name));
        }

        [Test]
        public void TheTextIsIndentedWithTwoSpacesAndLfLineEnds()
        {
            string json = RideSummaryJson.Write(Summary());

            Assert.Multiple(() =>
            {
                Assert.That(json, Does.StartWith("{\n  \"schemaVersion\": 3,\n  \"startTimeUtc\": \"2026-10-15T09:00:00Z\",\n"));
                Assert.That(json, Does.EndWith("  }\n}\n"), "the race object closes the file (schema 3)");
                Assert.That(json, Does.Not.Contain("\r"));
                Assert.That(json, Does.Contain("\n    {\n      \"windowSeconds\": 5,\n"));
            });
        }

        [Test]
        public void TheSameSummaryAlwaysGivesTheSameText()
        {
            Assert.That(RideSummaryJson.Write(Summary()), Is.EqualTo(RideSummaryJson.Write(Summary())));
        }

        [Test]
        public void ANullSummaryIsRefused()
        {
            Assert.Throws<ArgumentNullException>(() => RideSummaryJson.Write(null!));
        }

        [Test]
        public void KeysAreExactlyThePropertyNamesOfTheDto()
        {
            // Guards the promise that Newtonsoft can read the file back into RideSummaryDto: every top-level key is a DTO property in camelCase.
            JsonElement root = Parse(RideSummaryJson.Write(Summary()));
            var propertyNames = new HashSet<string>();
            foreach (System.Reflection.PropertyInfo property in typeof(RideSummaryDto).GetProperties())
            {
                if (!property.CanWrite)
                {
                    continue; // Title is computed from the workout and route names
                }

                propertyNames.Add(char.ToLowerInvariant(property.Name[0]) + property.Name.Substring(1));
            }

            foreach (JsonProperty member in root.EnumerateObject())
            {
                Assert.That(propertyNames, Does.Contain(member.Name), "unknown key " + member.Name);
            }

            foreach (string name in propertyNames)
            {
                Assert.That(root.TryGetProperty(name, out _), Is.True, "missing key " + name);
            }
        }
    }
}
