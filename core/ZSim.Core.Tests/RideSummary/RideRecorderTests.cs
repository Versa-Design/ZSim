#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using ZSim.Core.Fit;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.RideSummary
{
    [TestFixture]
    public class RideRecorderTests
    {
        private static readonly DateTime Start = SyntheticRide.Start;
        private static readonly uint StartFit = FitTime.FromUtc(SyntheticRide.Start);

        private static RideRecorder Started(int ftp = 250, Action<RideRecorderOptions>? configure = null)
        {
            var options = new RideRecorderOptions { FtpW = ftp };
            configure?.Invoke(options);
            var recorder = new RideRecorder(options);
            recorder.Start();
            return recorder;
        }

        private static RideSample At(int second, int power = 200, int cadence = 90, int? heartRate = 140, double speed = 10.0, double distance = 0.0, double altitude = 100.0, double grade = 0.0, int? gearIndex = 6, double? gearRatio = 2.5)
        {
            return new RideSample(Start.AddSeconds(second), power, cadence, heartRate, speed, distance, altitude, grade, gearIndex, gearRatio);
        }

        /// <summary>Feeds 10 m/s samples (second t at distance 10 t) with the markers placed before the given sample indexes.</summary>
        private static RideRecording RideWithMarkers(int seconds, Action<RideRecorder, int> beforeSample)
        {
            RideRecorder recorder = Started();
            for (int t = 0; t < seconds; t++)
            {
                beforeSample(recorder, t);
                recorder.AddSample(new RideSample(Start.AddSeconds(t), 200, 90, 140, 10.0, 10.0 * t, 100.0, 0.0, 6, 2.5));
            }

            return recorder.Stop();
        }

        [Test]
        public void AnHourAt200WattsWithAnFtpOf250IsNp200If08AndTss64()
        {
            RideRecorder recorder = Started(250);
            SyntheticRide.Feed(recorder, SyntheticRide.Constant(3600, 200));

            RideRecording recording = recorder.Stop();
            RideSummaryDto summary = recording.Summary;
            FitMessage session = FitDecoder.Decode(recording.FitBytes).Of(FitProfile.MesgNum.Session).Single();

            Assert.Multiple(() =>
            {
                Assert.That(summary.AveragePowerW, Is.EqualTo(200.0));
                Assert.That(summary.MaxPowerW, Is.EqualTo(200));
                Assert.That(summary.NormalizedPowerW, Is.EqualTo(200.0).Within(1e-9));
                Assert.That(summary.IntensityFactor, Is.EqualTo(0.8).Within(1e-9));
                Assert.That(summary.TrainingStressScore, Is.EqualTo(64.0).Within(1e-9));
                Assert.That(summary.WorkKilojoules, Is.EqualTo(720.0).Within(1e-9));
                Assert.That(summary.TimerTimeS, Is.EqualTo(3600));
                Assert.That(summary.ElapsedTimeS, Is.EqualTo(3600));
                Assert.That(summary.TimeInZonesS, Is.EqualTo(new[] { 0, 0, 3600, 0, 0, 0, 0 }));

                Assert.That(session.GetInteger(FitProfile.SessionField.NormalizedPower), Is.EqualTo(200));
                Assert.That(session.GetInteger(FitProfile.SessionField.TrainingStressScore), Is.EqualTo(640), "64.0 with a scale of 10");
                Assert.That(session.GetInteger(FitProfile.SessionField.IntensityFactor), Is.EqualTo(800), "0.800 with a scale of 1000");
                Assert.That(session.GetInteger(FitProfile.SessionField.ThresholdPower), Is.EqualTo(250));
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalWork), Is.EqualTo(720000), "joules");
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalTimerTime), Is.EqualTo(3600000), "ms");
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalElapsedTime), Is.EqualTo(3600000), "ms");
                Assert.That(session.GetInteger(FitProfile.SessionField.Sport), Is.EqualTo(2));
                Assert.That(session.GetInteger(FitProfile.SessionField.SubSport), Is.EqualTo(58));
                Assert.That(session.GetInteger(FitProfile.SessionField.NumLaps), Is.EqualTo(1));
            });
        }

        [Test]
        public void AThreeHourRideKeepsEverySecondInTheFitFile()
        {
            List<RideSample> ride = SyntheticRide.Varied(3 * 3600);
            RideRecorder recorder = Started(250);
            SyntheticRide.Feed(recorder, ride);

            RideRecording recording = recorder.Stop();
            FitFile fit = FitDecoder.Decode(recording.FitBytes);
            FitMessage[] records = fit.Of(FitProfile.MesgNum.Record).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(recorder.SampleCount, Is.EqualTo(10800));
                Assert.That(recorder.IgnoredSampleCount, Is.EqualTo(0));
                Assert.That(FitDecoder.CheckIntegrity(recording.FitBytes), Is.True);
                Assert.That(records, Has.Length.EqualTo(10800), "no lost samples");
                Assert.That(recording.FitBytes.Length, Is.InRange(250_000, 300_000), "about 260 KB for three hours");
                Assert.That(recording.Summary.TimerTimeS, Is.EqualTo(10800));
                Assert.That(recording.Summary.ElapsedTimeS, Is.EqualTo(10800));
            });

            int wrong = 0;
            for (int i = 0; i < records.Length; i++)
            {
                FitMessage m = records[i];
                RideSample s = ride[i];
                bool ok = m.GetInteger(FitProfile.Timestamp) == StartFit + i
                    && m.GetInteger(FitProfile.RecordField.Power) == s.PowerW
                    && m.GetInteger(FitProfile.RecordField.Cadence) == s.CadenceRpm
                    && m.GetInteger(FitProfile.RecordField.HeartRate) == s.HeartRateBpm
                    && m.GetDeveloperField("gear_index")!.GetInt64() == s.GearIndex
                    && m.GetDeveloperField("gear_ratio")!.GetDouble() == s.GearRatio;
                if (!ok)
                {
                    wrong++;
                }
            }

            Assert.That(wrong, Is.EqualTo(0), "records whose values differ from the samples");
        }

        [Test]
        public void MarkersCutTheRideIntoLapsThatTileIt()
        {
            RideRecording recording = RideWithMarkers(120, (recorder, t) =>
            {
                if (t == 30)
                {
                    recorder.MarkLap("Interval 1");
                }

                if (t == 50)
                {
                    recorder.BeginSegment("sprint", "Sprint");
                }

                if (t == 80)
                {
                    recorder.EndSegment();
                }
            });

            FitFile fit = FitDecoder.Decode(recording.FitBytes);
            FitMessage[] laps = fit.Of(FitProfile.MesgNum.Lap).ToArray();
            FitMessage session = fit.Of(FitProfile.MesgNum.Session).Single();
            int[] startOffsets = { 0, 30, 50, 80 };
            int[] lengths = { 30, 20, 30, 40 };
            int[] distances = { 300, 200, 300, 390 };
            int[] triggers = { 0, 6, 6, 7 };

            Assert.Multiple(() =>
            {
                Assert.That(laps, Has.Length.EqualTo(4));
                for (int i = 0; i < laps.Length; i++)
                {
                    Assert.That(laps[i].GetInteger(FitProfile.MessageIndex), Is.EqualTo(i), "message_index of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.LapField.StartTime), Is.EqualTo(StartFit + startOffsets[i]), "start of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.Timestamp), Is.EqualTo(StartFit + startOffsets[i] + lengths[i]), "end of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.LapField.TotalTimerTime), Is.EqualTo(lengths[i] * 1000), "timer time of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.LapField.TotalElapsedTime), Is.EqualTo(lengths[i] * 1000), "elapsed time of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.LapField.TotalDistance), Is.EqualTo(distances[i] * 100), "distance of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.LapField.LapTrigger), Is.EqualTo(triggers[i]), "trigger of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.LapField.AvgPower), Is.EqualTo(200));
                }

                Assert.That(distances.Sum(), Is.EqualTo(1190), "the laps add up to the session distance");
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalDistance), Is.EqualTo(119000));
                Assert.That(session.GetInteger(FitProfile.SessionField.NumLaps), Is.EqualTo(4));
                Assert.That(session.GetInteger(FitProfile.SessionField.FirstLapIndex), Is.EqualTo(0));
            });
        }

        [Test]
        public void EachLapMessageFollowsTheRecordsOfItsLapAndTheTimerStopsBeforeTheLastOne()
        {
            RideRecording recording = RideWithMarkers(120, (recorder, t) =>
            {
                if (t == 30)
                {
                    recorder.MarkLap();
                }

                if (t == 70)
                {
                    recorder.MarkLap();
                }
            });

            FitFile fit = FitDecoder.Decode(recording.FitBytes);
            var recordsSinceLap = new List<int>();
            int records = 0;
            string tail = string.Empty;
            foreach (FitMessage m in fit.Messages)
            {
                if (m.GlobalMessageNumber == FitProfile.MesgNum.Record)
                {
                    records++;
                }
                else if (m.GlobalMessageNumber == FitProfile.MesgNum.Lap)
                {
                    recordsSinceLap.Add(records);
                    records = 0;
                }

                if (m.GlobalMessageNumber != FitProfile.MesgNum.Record)
                {
                    tail += m.GlobalMessageNumber + " ";
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(recordsSinceLap, Is.EqualTo(new[] { 30, 40, 50 }), "each lap message comes right after its own records");
                Assert.That(tail, Does.EndWith("21 19 18 34 "), "event (stop), the last lap, session, activity");
                Assert.That(tail, Does.StartWith("0 49 207 206 206 23 21 "), "file_id, file_creator, developer data, device_info, timer start");
            });
        }

        [Test]
        public void TheSummaryListsTheLapsAndSegmentsWithTheirLabels()
        {
            RideRecording recording = RideWithMarkers(120, (recorder, t) =>
            {
                if (t == 30)
                {
                    recorder.MarkLap("Interval 1");
                }

                if (t == 50)
                {
                    recorder.BeginSegment("sprint", "Sprint");
                }

                if (t == 80)
                {
                    recorder.EndSegment();
                }
            });
            RideSummaryDto summary = recording.Summary;

            Assert.Multiple(() =>
            {
                Assert.That(summary.Laps, Has.Count.EqualTo(4));
                Assert.That(summary.Laps.Select(l => l.Kind), Is.EqualTo(new[] { RideSplitKind.Lap, RideSplitKind.Interval, RideSplitKind.Segment, RideSplitKind.Lap }));
                Assert.That(summary.Laps.Select(l => l.Name), Is.EqualTo(new[] { null, "Interval 1", "Sprint", null }));
                Assert.That(summary.Laps.Select(l => l.StartOffsetS), Is.EqualTo(new[] { 0, 30, 50, 80 }));
                Assert.That(summary.Laps.Select(l => l.TimerTimeS), Is.EqualTo(new[] { 30, 20, 30, 40 }));
                Assert.That(summary.Laps.Sum(l => l.DistanceM), Is.EqualTo(summary.DistanceM).Within(1e-9));
                Assert.That(summary.Segments, Has.Count.EqualTo(1));
                Assert.That(summary.Segments[0].Id, Is.EqualTo("sprint"));
                Assert.That(summary.Segments[0].Name, Is.EqualTo("Sprint"));
                Assert.That(summary.Segments[0].StartOffsetS, Is.EqualTo(50));
                Assert.That(summary.Segments[0].TimerTimeS, Is.EqualTo(30));
                Assert.That(summary.Segments[0].DistanceM, Is.EqualTo(300.0));
            });
        }

        [Test]
        public void SummaryJsonIsTheSerialisedSummary()
        {
            RideRecording recording = RideWithMarkers(60, (recorder, t) =>
            {
                if (t == 20)
                {
                    recorder.BeginSegment("climb", "Climb");
                }

                if (t == 40)
                {
                    recorder.EndSegment();
                }
            });

            JsonElement root = JsonDocument.Parse(recording.SummaryJson).RootElement;

            Assert.Multiple(() =>
            {
                Assert.That(recording.SummaryJson, Is.EqualTo(RideSummaryJson.Write(recording.Summary)));
                Assert.That(root.GetProperty("timerTimeS").GetInt32(), Is.EqualTo(60));
                Assert.That(root.GetProperty("laps").GetArrayLength(), Is.EqualTo(3));
                Assert.That(root.GetProperty("segments")[0].GetProperty("id").GetString(), Is.EqualTo("climb"));
            });
        }

        [Test]
        public void MarkersWithoutSamplesBetweenThemDoNotCreateEmptyLaps()
        {
            RideRecorder recorder = Started();
            recorder.MarkLap("Warm-up");
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t, distance: 10.0 * t));
            }

            recorder.MarkLap("A");
            recorder.MarkLap("B");
            for (int t = 10; t < 20; t++)
            {
                recorder.AddSample(At(t, distance: 10.0 * t));
            }

            recorder.MarkLap("after the last sample");
            RideRecording recording = recorder.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(recording.Summary.Laps, Has.Count.EqualTo(2));
                Assert.That(recording.Summary.Laps.Select(l => l.Name), Is.EqualTo(new[] { "Warm-up", "B" }), "the second marker relabels the lap that is starting");
                Assert.That(FitDecoder.Decode(recording.FitBytes).CountOf(FitProfile.MesgNum.Lap), Is.EqualTo(2));
                Assert.That(FitDecoder.Decode(recording.FitBytes).Of(FitProfile.MesgNum.Lap).Last().GetInteger(FitProfile.LapField.LapTrigger), Is.EqualTo((int)FitLapTrigger.SessionEnd));
            });
        }

        [Test]
        public void ALapMarkerAtTheVeryEndStillLeavesTheLastLapEndingWithTheSession()
        {
            RideRecorder recorder = Started();
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.MarkLap();
            RideRecording recording = recorder.Stop();
            FitMessage lap = FitDecoder.Decode(recording.FitBytes).Of(FitProfile.MesgNum.Lap).Single();

            Assert.That(lap.GetInteger(FitProfile.LapField.LapTrigger), Is.EqualTo((int)FitLapTrigger.SessionEnd));
        }

        [Test]
        public void ARideWithoutMarkersIsOneLapEndingWithTheSession()
        {
            RideRecorder recorder = Started();
            SyntheticRide.Feed(recorder, SyntheticRide.Constant(90, 200));

            RideRecording recording = recorder.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(recording.Summary.Laps, Has.Count.EqualTo(1));
                Assert.That(recording.Summary.Laps[0].Kind, Is.EqualTo(RideSplitKind.Lap));
                Assert.That(recording.Summary.Laps[0].TimerTimeS, Is.EqualTo(90));
                Assert.That(recording.Summary.Segments, Is.Empty);
                Assert.That(FitDecoder.Decode(recording.FitBytes).Of(FitProfile.MesgNum.Lap).Single().GetInteger(FitProfile.LapField.LapTrigger), Is.EqualTo(7));
            });
        }

        [Test]
        public void ASegmentLeftOpenAtTheEndIsNotAResultButItsLapStays()
        {
            RideRecorder recorder = Started();
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.BeginSegment("s1", "S1");
            for (int t = 10; t < 20; t++)
            {
                recorder.AddSample(At(t));
            }

            Assert.That(recorder.InSegment, Is.True);
            RideRecording recording = recorder.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(recording.Summary.Segments, Is.Empty);
                Assert.That(recording.Summary.Laps, Has.Count.EqualTo(2));
                Assert.That(recording.Summary.Laps[1].Kind, Is.EqualTo(RideSplitKind.Segment));
            });
        }

        [Test]
        public void BeginningASegmentWhileAnotherIsOpenEndsTheFirst()
        {
            RideRecorder recorder = Started();
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.BeginSegment("s1", "S1");
            for (int t = 10; t < 20; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.BeginSegment("s2", "S2");
            for (int t = 20; t < 30; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.EndSegment();
            for (int t = 30; t < 40; t++)
            {
                recorder.AddSample(At(t));
            }

            RideSummaryDto summary = recorder.Stop().Summary;

            Assert.Multiple(() =>
            {
                Assert.That(summary.Segments.Select(s => s.Id), Is.EqualTo(new[] { "s1", "s2" }));
                Assert.That(summary.Segments.Select(s => s.StartOffsetS), Is.EqualTo(new[] { 10, 20 }));
                Assert.That(summary.Laps.Select(l => l.Kind), Is.EqualTo(new[] { RideSplitKind.Lap, RideSplitKind.Segment, RideSplitKind.Segment, RideSplitKind.Lap }));
            });
        }

        [Test]
        public void EndingASegmentThatIsNotOpenDoesNothing()
        {
            RideRecorder recorder = Started();
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.EndSegment();
            for (int t = 10; t < 20; t++)
            {
                recorder.AddSample(At(t));
            }

            Assert.That(recorder.Stop().Summary.Laps, Has.Count.EqualTo(1));
        }

        [Test]
        public void ALapMarkerInsideASegmentCutsTheLapButNotTheSegment()
        {
            RideRecorder recorder = Started();
            recorder.BeginSegment("climb", "Climb");
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.MarkLap();
            for (int t = 10; t < 20; t++)
            {
                recorder.AddSample(At(t));
            }

            recorder.EndSegment();
            RideSummaryDto summary = recorder.Stop().Summary;

            Assert.Multiple(() =>
            {
                Assert.That(summary.Segments, Has.Count.EqualTo(1));
                Assert.That(summary.Segments[0].TimerTimeS, Is.EqualTo(20), "the segment spans both laps");
                Assert.That(summary.Laps, Has.Count.EqualTo(2));
            });
        }

        [Test]
        public void ASampleInTheSameSecondOrEarlierIsIgnored()
        {
            RideRecorder recorder = Started();

            Assert.Multiple(() =>
            {
                Assert.That(recorder.AddSample(At(5)), Is.True);
                Assert.That(recorder.AddSample(At(5)), Is.False, "same second");
                Assert.That(recorder.AddSample(At(4)), Is.False, "earlier");
                Assert.That(recorder.AddSample(At(6)), Is.True);
                Assert.That(recorder.SampleCount, Is.EqualTo(2));
                Assert.That(recorder.IgnoredSampleCount, Is.EqualTo(2));
            });
        }

        [Test]
        public void TwoSamplesInTheSameSecondAreTheSameSampleWhateverTheirFractions()
        {
            RideRecorder recorder = Started();

            Assert.That(recorder.AddSample(new RideSample(Start.AddMilliseconds(100), 200, 90, 140, 10, 0, 100, 0)), Is.True);
            Assert.That(recorder.AddSample(new RideSample(Start.AddMilliseconds(900), 300, 90, 140, 10, 10, 100, 0)), Is.False);
            Assert.That(recorder.AddSample(new RideSample(Start.AddMilliseconds(1100), 250, 90, 140, 10, 20, 100, 0)), Is.True);
            Assert.That(recorder.SampleCount, Is.EqualTo(2));
        }

        [Test]
        public void AGapInTheSamplesCountsTowardsTheElapsedTimeButNotTheTimerTime()
        {
            RideRecorder recorder = Started();
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t));
            }

            for (int t = 20; t < 30; t++)
            {
                recorder.AddSample(At(t));
            }

            RideRecording recording = recorder.Stop();
            FitFile fit = FitDecoder.Decode(recording.FitBytes);
            FitMessage session = fit.Of(FitProfile.MesgNum.Session).Single();

            Assert.Multiple(() =>
            {
                Assert.That(fit.CountOf(FitProfile.MesgNum.Record), Is.EqualTo(20));
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalElapsedTime), Is.EqualTo(30000));
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalTimerTime), Is.EqualTo(20000));
                Assert.That(recording.Summary.ElapsedTimeS, Is.EqualTo(30));
                Assert.That(recording.Summary.TimerTimeS, Is.EqualTo(20));
            });
        }

        [Test]
        public void APauseBetweenTwoLapsCountsAsElapsedTimeOfTheLapBeforeIt()
        {
            RideRecorder recorder = Started();
            for (int t = 0; t < 10; t++)
            {
                recorder.AddSample(At(t, distance: 10.0 * t));
            }

            recorder.MarkLap();
            for (int t = 20; t < 30; t++)
            {
                recorder.AddSample(At(t, distance: 10.0 * t));
            }

            RideRecording recording = recorder.Stop();
            FitFile fit = FitDecoder.Decode(recording.FitBytes);
            FitMessage[] laps = fit.Of(FitProfile.MesgNum.Lap).ToArray();
            FitMessage session = fit.Of(FitProfile.MesgNum.Session).Single();

            Assert.Multiple(() =>
            {
                Assert.That(laps, Has.Length.EqualTo(2));
                Assert.That(laps[0].GetInteger(FitProfile.LapField.StartTime), Is.EqualTo(StartFit));
                Assert.That(laps[0].GetInteger(FitProfile.Timestamp), Is.EqualTo(StartFit + 20), "ends where the next lap starts");
                Assert.That(laps[0].GetInteger(FitProfile.LapField.TotalElapsedTime), Is.EqualTo(20000), "the pause is elapsed time");
                Assert.That(laps[0].GetInteger(FitProfile.LapField.TotalTimerTime), Is.EqualTo(10000), "but not timer time");
                Assert.That(laps[1].GetInteger(FitProfile.LapField.StartTime), Is.EqualTo(StartFit + 20));
                Assert.That(laps[1].GetInteger(FitProfile.LapField.TotalElapsedTime), Is.EqualTo(10000));
                Assert.That(
                    laps.Sum(l => l.GetInteger(FitProfile.LapField.TotalElapsedTime)),
                    Is.EqualTo(session.GetInteger(FitProfile.SessionField.TotalElapsedTime)),
                    "the elapsed times of the laps add up to the session's");
                Assert.That(
                    laps.Sum(l => l.GetInteger(FitProfile.LapField.TotalDistance)),
                    Is.EqualTo(session.GetInteger(FitProfile.SessionField.TotalDistance)),
                    "and so do the distances");
            });
        }

        [Test]
        public void ValuesTheFileCannotHoldAreClamped()
        {
            RideRecorder recorder = Started();
            recorder.AddSample(At(0, power: -50, cadence: 300, heartRate: 0, gearIndex: -3, gearRatio: double.NaN));
            recorder.AddSample(At(1, power: 100000, cadence: -4, heartRate: 400, gearIndex: 400, gearRatio: 3.0));

            RideRecording recording = recorder.Stop();
            FitMessage[] records = FitDecoder.Decode(recording.FitBytes).Of(FitProfile.MesgNum.Record).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(records[0].GetInteger(FitProfile.RecordField.Power), Is.EqualTo(0));
                Assert.That(records[0].GetInteger(FitProfile.RecordField.Cadence), Is.EqualTo(254));
                Assert.That(records[0].GetInteger(FitProfile.RecordField.HeartRate), Is.Null);
                Assert.That(records[0].GetDeveloperField("gear_index")!.IsValid, Is.False);
                Assert.That(records[0].GetDeveloperField("gear_ratio")!.IsValid, Is.False);
                Assert.That(records[1].GetInteger(FitProfile.RecordField.Power), Is.EqualTo(65534));
                Assert.That(records[1].GetInteger(FitProfile.RecordField.Cadence), Is.EqualTo(0));
                Assert.That(records[1].GetInteger(FitProfile.RecordField.HeartRate), Is.EqualTo(254));
                Assert.That(records[1].GetDeveloperField("gear_index")!.GetInt64(), Is.EqualTo(254));
                Assert.That(records[1].GetDeveloperField("gear_ratio")!.GetDouble(), Is.EqualTo(3.0));
                Assert.That(recording.Summary.MaxPowerW, Is.EqualTo(65534));
            });
        }

        [Test]
        public void ANonNumericSpeedDistanceAltitudeOrGradeCannotPoisonTheTotals()
        {
            RideRecorder recorder = Started();
            recorder.AddSample(At(0, speed: 10, distance: 0, altitude: 100, grade: 1));
            recorder.AddSample(At(1, speed: double.NaN, distance: double.NaN, altitude: double.NaN, grade: double.PositiveInfinity));
            recorder.AddSample(At(2, speed: 10, distance: 20, altitude: 102, grade: 1));

            RideSummaryDto summary = recorder.Stop().Summary;

            Assert.Multiple(() =>
            {
                Assert.That(summary.DistanceM, Is.EqualTo(20.0), "the bad distance was replaced by the previous one");
                Assert.That(summary.AscentM, Is.EqualTo(2.0), "the bad altitude was replaced by the previous one");
                Assert.That(summary.AverageSpeedMps, Is.EqualTo(20.0 / 3.0).Within(1e-9), "the bad speed counted as zero");
                Assert.That(double.IsNaN(summary.MaxSpeedMps), Is.False);
            });
        }

        [Test]
        public void WithoutAHeartRateSensorTheFileAndTheSummaryHaveNoHeartRate()
        {
            RideRecorder recorder = Started();
            SyntheticRide.Feed(recorder, SyntheticRide.Varied(120, heartRate: false));

            RideRecording recording = recorder.Stop();
            FitFile fit = FitDecoder.Decode(recording.FitBytes);

            Assert.Multiple(() =>
            {
                Assert.That(fit.Of(FitProfile.MesgNum.Record).All(r => r.GetInteger(FitProfile.RecordField.HeartRate) == null), Is.True);
                Assert.That(fit.Of(FitProfile.MesgNum.Session).Single().GetInteger(FitProfile.SessionField.AvgHeartRate), Is.Null);
                Assert.That(fit.Of(FitProfile.MesgNum.Lap).Single().GetInteger(FitProfile.LapField.MaxHeartRate), Is.Null);
                Assert.That(recording.Summary.AverageHeartRateBpm, Is.Null);
                Assert.That(recording.SummaryJson, Does.Not.Contain("HeartRate"));
            });
        }

        [Test]
        public void GearFieldsCanBeLeftOut()
        {
            RideRecorder recorder = Started(250, o => o.RecordGear = false);
            SyntheticRide.Feed(recorder, SyntheticRide.Varied(60));

            FitFile fit = FitDecoder.Decode(recorder.Stop().FitBytes);

            Assert.Multiple(() =>
            {
                Assert.That(fit.CountOf(FitProfile.MesgNum.DeveloperDataId), Is.EqualTo(0));
                Assert.That(fit.CountOf(FitProfile.MesgNum.FieldDescription), Is.EqualTo(0));
                Assert.That(fit.Of(FitProfile.MesgNum.Record).All(r => r.DeveloperFields.Count == 0), Is.True);
            });
        }

        [Test]
        public void AnUnknownFtpLeavesOutTheMetricsThatNeedIt()
        {
            RideRecorder recorder = Started(0);
            SyntheticRide.Feed(recorder, SyntheticRide.Constant(120, 200));

            RideRecording recording = recorder.Stop();
            FitMessage session = FitDecoder.Decode(recording.FitBytes).Of(FitProfile.MesgNum.Session).Single();

            Assert.Multiple(() =>
            {
                Assert.That(recording.Summary.FtpW, Is.EqualTo(0));
                Assert.That(recording.Summary.IntensityFactor, Is.Null);
                Assert.That(recording.Summary.TrainingStressScore, Is.Null);
                Assert.That(recording.Summary.TimeInZonesS, Is.Null);
                Assert.That(recording.Summary.NormalizedPowerW, Is.EqualTo(200.0).Within(1e-9));
                Assert.That(session.GetInteger(FitProfile.SessionField.ThresholdPower), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.IntensityFactor), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.TrainingStressScore), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.NormalizedPower), Is.EqualTo(200));
                Assert.That(recording.SummaryJson, Does.Not.Contain("intensityFactor"));
            });
        }

        [TestCase(7200)]
        [TestCase(0)]
        [TestCase(-18000)]
        public void TheActivityCarriesTheLocalTimeFromTheConfiguredOffset(int offsetSeconds)
        {
            RideRecorder recorder = Started(250, o => o.LocalUtcOffsetSeconds = offsetSeconds);
            SyntheticRide.Feed(recorder, SyntheticRide.Constant(60, 200));

            FitMessage activity = FitDecoder.Decode(recorder.Stop().FitBytes).Of(FitProfile.MesgNum.Activity).Single();

            Assert.That(activity.GetInteger(FitProfile.Timestamp), Is.EqualTo(StartFit + 60));
            Assert.That(activity.GetInteger(FitProfile.ActivityField.LocalTimestamp), Is.EqualTo(StartFit + 60 + offsetSeconds));
        }

        [Test]
        public void TheFileIdentifiesTheCreatorFromTheOptions()
        {
            RideRecorder recorder = Started(250, o =>
            {
                o.SerialNumber = 424242;
                o.ProductName = "ZSim Windows";
                o.ProductId = 7;
                o.SoftwareVersion = 123;
            });
            SyntheticRide.Feed(recorder, SyntheticRide.Constant(30, 200));

            FitFile fit = FitDecoder.Decode(recorder.Stop().FitBytes);
            FitMessage fileId = fit.Messages[0];

            Assert.Multiple(() =>
            {
                Assert.That(fileId.GetInteger(FitProfile.FileIdField.Type), Is.EqualTo(FitProfile.FileType.Activity));
                Assert.That(fileId.GetInteger(FitProfile.FileIdField.SerialNumber), Is.EqualTo(424242));
                Assert.That(fileId.GetString(FitProfile.FileIdField.ProductName), Is.EqualTo("ZSim Windows"));
                Assert.That(fileId.GetInteger(FitProfile.FileIdField.Product), Is.EqualTo(7));
                Assert.That(fileId.GetInteger(FitProfile.FileIdField.TimeCreated), Is.EqualTo(StartFit), "the start of the ride");
                Assert.That(fit.Of(FitProfile.MesgNum.FileCreator).Single().GetInteger(FitProfile.FileCreatorField.SoftwareVersion), Is.EqualTo(123));
            });
        }

        [Test]
        public void TimerEventsMarkTheFirstAndTheEndOfTheLastSecond()
        {
            RideRecorder recorder = Started();
            SyntheticRide.Feed(recorder, SyntheticRide.Constant(45, 200));

            FitMessage[] events = FitDecoder.Decode(recorder.Stop().FitBytes).Of(FitProfile.MesgNum.Event).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(events, Has.Length.EqualTo(2));
                Assert.That(events[0].GetInteger(FitProfile.Timestamp), Is.EqualTo(StartFit));
                Assert.That(events[0].GetInteger(FitProfile.EventField.EventType), Is.EqualTo((int)FitEventType.Start));
                Assert.That(events[1].GetInteger(FitProfile.Timestamp), Is.EqualTo(StartFit + 45));
                Assert.That(events[1].GetInteger(FitProfile.EventField.EventType), Is.EqualTo((int)FitEventType.StopAll));
            });
        }

        [Test]
        public void TheSameSamplesAlwaysGiveTheSameBytesAndTheSameJson()
        {
            RideRecording a = RideWithMarkers(90, (recorder, t) => { if (t == 45) { recorder.MarkLap("x"); } });
            RideRecording b = RideWithMarkers(90, (recorder, t) => { if (t == 45) { recorder.MarkLap("x"); } });

            Assert.That(a.FitBytes, Is.EqualTo(b.FitBytes));
            Assert.That(a.SummaryJson, Is.EqualTo(b.SummaryJson));
        }

        [Test]
        public void ALocalTimeKindGivesTheSameFileAsTheEquivalentUtcTime()
        {
            RideRecorder utc = Started();
            RideRecorder local = Started();
            for (int t = 0; t < 30; t++)
            {
                utc.AddSample(new RideSample(Start.AddSeconds(t), 200, 90, 140, 10, 10.0 * t, 100, 0));
                local.AddSample(new RideSample(Start.AddSeconds(t).ToLocalTime(), 200, 90, 140, 10, 10.0 * t, 100, 0));
            }

            Assert.That(local.Stop().FitBytes, Is.EqualTo(utc.Stop().FitBytes));
        }

        [Test]
        public void FractionsOfASecondInTheTimestampsDoNotChangeTheFile()
        {
            RideRecorder whole = Started();
            RideRecorder fractional = Started();
            for (int t = 0; t < 30; t++)
            {
                whole.AddSample(new RideSample(Start.AddSeconds(t), 200, 90, 140, 10, 10.0 * t, 100, 0));
                fractional.AddSample(new RideSample(Start.AddSeconds(t).AddMilliseconds(437), 200, 90, 140, 10, 10.0 * t, 100, 0));
            }

            Assert.That(fractional.Stop().FitBytes, Is.EqualTo(whole.Stop().FitBytes));
        }

        [Test]
        public void TheLifecycleIsEnforced()
        {
            var fresh = new RideRecorder();
            RideRecorder stopped = Started();
            stopped.AddSample(At(0));
            stopped.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(fresh.IsRecording, Is.False);
                Assert.Throws<InvalidOperationException>(() => fresh.AddSample(At(0)), "AddSample before Start");
                Assert.Throws<InvalidOperationException>(() => fresh.MarkLap(), "MarkLap before Start");
                Assert.Throws<InvalidOperationException>(() => fresh.BeginSegment("s", "S"), "BeginSegment before Start");
                Assert.Throws<InvalidOperationException>(() => fresh.EndSegment(), "EndSegment before Start");
                Assert.Throws<InvalidOperationException>(() => fresh.Stop(), "Stop before Start");

                fresh.Start();
                Assert.That(fresh.IsRecording, Is.True);
                Assert.Throws<InvalidOperationException>(() => fresh.Start(), "Start twice");

                Assert.That(stopped.IsRecording, Is.False);
                Assert.Throws<InvalidOperationException>(() => stopped.AddSample(At(1)), "AddSample after Stop");
                Assert.Throws<InvalidOperationException>(() => stopped.Stop(), "Stop twice");
                Assert.Throws<InvalidOperationException>(() => stopped.Start(), "Start after Stop");
                Assert.Throws<InvalidOperationException>(() => stopped.MarkLap(), "MarkLap after Stop");
            });
        }

        [Test]
        public void StoppingWithoutASampleIsAnErrorThatHasSamplesLetsTheCallerAvoid()
        {
            RideRecorder recorder = Started();

            Assert.That(recorder.HasSamples, Is.False);
            Assert.Throws<InvalidOperationException>(() => recorder.Stop());

            recorder.AddSample(At(0));
            Assert.That(recorder.HasSamples, Is.True);
            Assert.DoesNotThrow(() => recorder.Stop());
        }

        [Test]
        public void ARideOfASingleSampleIsOneSecondLong()
        {
            RideRecorder recorder = Started();
            recorder.AddSample(At(0));

            RideRecording recording = recorder.Stop();
            FitFile fit = FitDecoder.Decode(recording.FitBytes);

            Assert.Multiple(() =>
            {
                Assert.That(recording.Summary.TimerTimeS, Is.EqualTo(1));
                Assert.That(recording.Summary.ElapsedTimeS, Is.EqualTo(1));
                Assert.That(fit.CountOf(FitProfile.MesgNum.Record), Is.EqualTo(1));
                Assert.That(fit.Of(FitProfile.MesgNum.Session).Single().GetInteger(FitProfile.SessionField.TotalTimerTime), Is.EqualTo(1000));
            });
        }

        [Test]
        public void ATimestampWithoutAUtcFitTimestampIsRefused()
        {
            RideRecorder recorder = Started();

            Assert.Throws<ArgumentOutOfRangeException>(() => recorder.AddSample(new RideSample(default(DateTime), 200, 90, 140, 10, 0, 100, 0)));
            Assert.That(recorder.SampleCount, Is.EqualTo(0));
        }

        [Test]
        public void TheCountersFollowTheRide()
        {
            RideRecorder recorder = Started();

            Assert.That(recorder.LapCount, Is.EqualTo(0));
            recorder.AddSample(At(0));
            Assert.That(recorder.LapCount, Is.EqualTo(1));
            recorder.MarkLap();
            Assert.That(recorder.LapCount, Is.EqualTo(1), "the new lap has no sample yet");
            recorder.AddSample(At(1));
            Assert.That(recorder.LapCount, Is.EqualTo(2));
            recorder.BeginSegment("s", "S");
            recorder.AddSample(At(2));
            Assert.That(recorder.InSegment, Is.True);
            Assert.That(recorder.CompletedSegmentCount, Is.EqualTo(0));
            recorder.EndSegment();
            Assert.That(recorder.InSegment, Is.False);
            Assert.That(recorder.CompletedSegmentCount, Is.EqualTo(1));
            Assert.That(recorder.SampleCount, Is.EqualTo(3));
        }

        [Test]
        public void DefaultOptionsAreUsedWhenNoneAreGiven()
        {
            var recorder = new RideRecorder();
            recorder.Start();
            SyntheticRide.Feed(recorder, SyntheticRide.Constant(60, 200));

            RideRecording recording = recorder.Stop();

            Assert.That(recording.Summary.FtpW, Is.EqualTo(0));
            Assert.That(FitDecoder.CheckIntegrity(recording.FitBytes), Is.True);
        }
    }
}
