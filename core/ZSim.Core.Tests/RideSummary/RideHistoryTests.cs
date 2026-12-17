#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Profiles;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Tests.Ride;

namespace ZSim.Core.Tests.RideSummary
{
    /// <summary>The summary's rider zones, power curve and description, reading summary.json back, the history index.</summary>
    [TestFixture]
    public class RideHistoryTests
    {
        // ---- Home's Last workout card ---------------------------------------------------------------------

        [Test]
        public void LastWorkoutIsTheNewestWorkoutOrTestRide()
        {
            var rides = new List<RideIndexEntry>
            {
                new RideIndexEntry { Stem = "c", Mode = "route" },
                new RideIndexEntry { Stem = "b", Mode = "ramp_test" },
                new RideIndexEntry { Stem = "a", Mode = "workout" },
            };

            Assert.That(RideIndex.LastWorkout(rides)?.Stem, Is.EqualTo("b"));
            rides.RemoveAt(1);
            Assert.That(RideIndex.LastWorkout(rides)?.Stem, Is.EqualTo("a"));
            rides.Insert(0, new RideIndexEntry { Stem = "d", Mode = "ftp_test" });
            Assert.That(RideIndex.LastWorkout(rides)?.Stem, Is.EqualTo("d"));
        }

        [Test]
        public void LastWorkoutIsNullWithoutWorkouts()
        {
            var rides = new List<RideIndexEntry>
            {
                new RideIndexEntry { Stem = "a", Mode = "route" },
                new RideIndexEntry { Stem = "b", Mode = null },
                new RideIndexEntry { Stem = "c", Mode = "not-a-mode" },
            };

            Assert.That(RideIndex.LastWorkout(rides), Is.Null);
            Assert.That(RideIndex.LastWorkout(new List<RideIndexEntry>()), Is.Null);
        }

        // ---- summary ----------------------------------------------------------------------------------------------------

        [Test]
        public void TimeInZonesFollowsTheRidersCustomZones()
        {
            List<RideSample> samples = SyntheticRide.Constant(120, 200);
            RideSummaryDto coggan = RideSummaryCalculator.Summarize(samples, 250, Array.Empty<RideSplit>(), Array.Empty<RideSplit>());
            ZoneScheme custom = ZoneScheme.Custom(new[] { 50, 60, 70, 80, 90, 110 });
            RideSummaryDto own = RideSummaryCalculator.Summarize(samples, 250, Array.Empty<RideSplit>(), Array.Empty<RideSplit>(), custom);
            Assert.Multiple(() =>
            {
                Assert.That(coggan.TimeInZonesS![2], Is.EqualTo(120), "200 W of 250 = 80 %: Coggan zone 3");
                Assert.That(coggan.ZoneUpperPercent, Is.Null);
                Assert.That(own.TimeInZonesS![3], Is.EqualTo(120), "80 % is zone 4 with bounds 70/80");
                Assert.That(own.ZoneUpperPercent, Is.EqualTo(new[] { 50, 60, 70, 80, 90, 110 }));
                Assert.That(RideSummaryCalculator.Summarize(samples, 250, Array.Empty<RideSplit>(), Array.Empty<RideSplit>(), ZoneScheme.Automatic).ZoneUpperPercent, Is.Null, "automatic zones are not written");
            });
        }

        [Test]
        public void ThePowerCurveCoversTheWindowsTheRideIsLongEnoughFor()
        {
            List<RideSample> samples = SyntheticRide.Varied(400);
            RideSummaryDto summary = RideSummaryCalculator.Summarize(samples, 250, Array.Empty<RideSplit>(), Array.Empty<RideSplit>());
            Assert.Multiple(() =>
            {
                Assert.That(summary.PowerCurve!.Select(e => e.WindowSeconds), Is.EqualTo(new[] { 1, 5, 15, 30, 60, 120, 300 }));
                Assert.That(summary.PowerCurve.Select(e => e.AveragePowerW), Is.Ordered.Descending, "a longer window never averages more");
                Assert.That(summary.PowerCurve[0].AveragePowerW, Is.EqualTo(samples.Max(s => s.PowerW)));
            });
        }

        [Test]
        public void TheEngineDescribesTheRideInTheSummary()
        {
            var bests = new PersonalBestStore();
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, RideTestSupport.FixtureLoop());
            setup.PersonalBests = bests;
            setup.RiderId = "rider-1";
            setup.Zones = ZoneScheme.Custom(new[] { 50, 70, 85, 100, 115, 140 });
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0));
            RideTestSupport.RunUntil(ride, r => r.Engine.State == RideState.Finished, 900.0);
            RideResult result = ride.Engine.BuildResult();
            RideSummaryDto summary = result.Summary!;
            RideSummaryDto? read = RideSummaryReader.Parse(result.SummaryJson);
            Assert.Multiple(() =>
            {
                Assert.That(summary.RiderId, Is.EqualTo("rider-1"));
                Assert.That(summary.Mode, Is.EqualTo("route"));
                Assert.That(summary.IsDemo, Is.False);
                Assert.That(summary.RouteId, Is.EqualTo("fixture_coast_loop"));
                Assert.That(summary.Title, Is.EqualTo(summary.RouteName).And.Not.Empty);
                Assert.That(summary.RouteTimeS, Is.EqualTo(result.RouteTimeS));
                Assert.That(summary.RoutePersonalBest, Is.True);
                Assert.That(summary.SegmentTimes!.Select(s => s.Id), Is.EquivalentTo(new[] { "kom_hill", "sprint_marina" }));
                Assert.That(summary.SegmentTimes.All(s => s.PersonalBest && s.Counts), Is.True);
                Assert.That(summary.ZoneUpperPercent, Is.EqualTo(new[] { 50, 70, 85, 100, 115, 140 }));
                Assert.That(read, Is.Not.Null);
                Assert.That(read!.RiderId, Is.EqualTo("rider-1"));
                Assert.That(read.Mode, Is.EqualTo("route"));
                Assert.That(read.RouteTimeS, Is.EqualTo(summary.RouteTimeS).Within(0.001));
                Assert.That(read.SegmentTimes!.Count, Is.EqualTo(2));
                Assert.That(read.PowerCurve!.Count, Is.EqualTo(summary.PowerCurve!.Count));
                Assert.That(read.TimeInZonesS, Is.EqualTo(summary.TimeInZonesS));
                Assert.That(read.StartTimeUtc, Is.EqualTo(summary.StartTimeUtc));
                Assert.That(read.Laps.Count, Is.EqualTo(summary.Laps.Count));
                Assert.That(read.NormalizedPowerW, Is.EqualTo(summary.NormalizedPowerW).Within(0.001));
            });
        }

        [Test]
        public void ASchemaOneFileStillReads()
        {
            const string json = "{\"schemaVersion\":1,\"startTimeUtc\":\"2026-10-15T09:00:00Z\",\"endTimeUtc\":\"2026-10-15T10:00:00Z\",\"elapsedTimeS\":3600,\"timerTimeS\":3500,\"distanceM\":30000,\"ascentM\":120,\"ftpW\":250,\"averagePowerW\":200,\"maxPowerW\":400,\"normalizedPowerW\":210,\"workKilojoules\":700,\"averageCadenceRpm\":88,\"maxCadenceRpm\":110,\"averageSpeedMps\":8.5,\"maxSpeedMps\":15,\"timeInZonesS\":[1,2,3,4,5,6,7],\"bestEfforts\":[],\"laps\":[],\"segments\":[]}";
            RideSummaryDto? read = RideSummaryReader.Parse(json);
            Assert.Multiple(() =>
            {
                Assert.That(read, Is.Not.Null);
                Assert.That(read!.TimerTimeS, Is.EqualTo(3500));
                Assert.That(read.StartTimeUtc, Is.EqualTo(new DateTime(2026, 10, 15, 9, 0, 0, DateTimeKind.Utc)));
                Assert.That(read.RiderId, Is.Null);
                Assert.That(read.PowerCurve, Is.Null);
                Assert.That(read.SegmentTimes, Is.Null);
                Assert.That(read.Title, Is.Empty);
                Assert.That(read.TimeInZonesS, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6, 7 }));
            });
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not json")]
        [TestCase("{\"version\":1,\"rides\":[]}")]
        public void WhatIsNotASummaryReadsAsNull(string? json)
        {
            Assert.That(RideSummaryReader.Parse(json), Is.Null);
        }

        // ---- the history index -----------------------------------------------------------------------------------------

        private static RideIndexEntry Entry(string stem, int day, string? rider, string title = "Ride")
        {
            return new RideIndexEntry
            {
                Stem = stem,
                StartTimeUtc = new DateTime(2026, 11, day, 9, 0, 0, DateTimeKind.Utc),
                RiderId = rider,
                Title = title,
                Mode = "free_ride",
                DistanceM = 1000.0 * day,
                TimerTimeS = 60 * day,
                AveragePowerW = 150.0 + day,
            };
        }

        [Test]
        public void TheHistoryListsARidersRidesNewestFirstWithTheOlderUnassignedOnes()
        {
            var index = new RideIndex();
            index.Add(Entry("a", 3, "rider-a"));
            index.Add(Entry("b", 5, "rider-b"));
            index.Add(Entry("old", 1, null));
            index.Add(Entry("a2", 7, "rider-a"));
            Assert.Multiple(() =>
            {
                Assert.That(index.ForRider("rider-a").Select(e => e.Stem), Is.EqualTo(new[] { "a2", "a", "old" }));
                Assert.That(index.ForRider("rider-b").Select(e => e.Stem), Is.EqualTo(new[] { "b", "old" }));
                Assert.That(index.Remove("a"), Is.True);
                Assert.That(index.ForRider("rider-a").Select(e => e.Stem), Is.EqualTo(new[] { "a2", "old" }));
            });
        }

        [Test]
        public void TheIndexRoundTrips()
        {
            var index = new RideIndex();
            RideIndexEntry first = Entry("ZSim-20261103-0900-coast-loop", 3, "rider-a", "Coast Loop");
            first.TrainingStressScore = 42.5;
            first.IsDemo = true;
            index.Add(first);
            index.Add(Entry("legacy", 1, null));
            RideIndex read = RideIndex.Parse(index.ToJson());
            Assert.That(read.TryGet("ZSim-20261103-0900-coast-loop", out RideIndexEntry back), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(read.Count, Is.EqualTo(2));
                Assert.That(back.Title, Is.EqualTo("Coast Loop"));
                Assert.That(back.RiderId, Is.EqualTo("rider-a"));
                Assert.That(back.StartTimeUtc, Is.EqualTo(first.StartTimeUtc));
                Assert.That(back.IsDemo, Is.True);
                Assert.That(back.TrainingStressScore, Is.EqualTo(42.5));
                Assert.That(back.DistanceM, Is.EqualTo(3000.0));
                Assert.That(read.TryGet("legacy", out RideIndexEntry legacy) && legacy.RiderId == null, Is.True);
            });
        }

        [Test]
        public void ReconcileDropsMissingFilesAndAddsUnindexedRides()
        {
            var index = new RideIndex();
            index.Add(Entry("kept", 2, "r"));
            index.Add(Entry("deleted", 3, "r"));
            var loaded = new List<string>();
            bool changed = index.Reconcile(new[] { "kept", "new", "broken" }, stem =>
            {
                loaded.Add(stem);
                return stem == "new" ? new RideSummaryDto { StartTimeUtc = new DateTime(2026, 11, 9, 0, 0, 0, DateTimeKind.Utc), RouteName = "Old Town", TimerTimeS = 600 } : null;
            });
            Assert.Multiple(() =>
            {
                Assert.That(changed, Is.True);
                Assert.That(index.Entries.Select(e => e.Stem), Is.EquivalentTo(new[] { "kept", "new" }));
                Assert.That(loaded, Is.EquivalentTo(new[] { "new", "broken" }), "only the rides the index lacks are opened");
                Assert.That(index.TryGet("new", out RideIndexEntry added) && added.Title == "Old Town" && added.RiderId == null, Is.True);
                Assert.That(index.Reconcile(new[] { "kept", "new" }, _ => null), Is.False, "nothing to do the second time");
            });
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("[]")]
        [TestCase("{\"rides\": {}}")]
        [TestCase("{\"rides\": [1, {\"title\": \"no stem\"}, {\"stem\": \"\"}]}")]
        public void ADamagedIndexReadsAsEmpty(string? json)
        {
            Assert.That(RideIndex.Parse(json).Count, Is.Zero);
        }
    }
}
