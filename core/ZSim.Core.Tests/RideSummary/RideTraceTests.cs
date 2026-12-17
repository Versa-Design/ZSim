#nullable enable
using System.IO;
using NUnit.Framework;
using ZSim.Core.Fit;
using ZSim.Core.RideSummary;
using ZSim.Core.Tests.Fit;

namespace ZSim.Core.Tests.RideSummary
{
    [TestFixture]
    public class RideTraceTests
    {
        private const uint Start = FitTestData.Start;

        private static byte[] Encode(FitRecord[] records)
        {
            var encoder = new FitActivityEncoder(new FitActivityInfo { TimeCreated = Start });
            encoder.WriteTimerEvent(Start, FitEventType.Start);
            foreach (FitRecord record in records)
            {
                encoder.WriteRecord(record);
            }

            uint end = records[records.Length - 1].Timestamp + 1;
            encoder.WriteTimerEvent(end, FitEventType.StopAll);
            encoder.WriteSession(new FitSession { StartTime = Start, Timestamp = end, TotalElapsedTimeS = end - Start, TotalTimerTimeS = records.Length, NumLaps = 0 });
            encoder.WriteActivity(new FitActivity { Timestamp = end, TotalTimerTimeS = records.Length, LocalTimestamp = end });
            return encoder.ToArray();
        }

        /// <summary>10 minutes at 1 Hz: 200 W for the first half, 300 W for the second, 90 rpm, altitude 100 m rising by 0.1 m/s.</summary>
        private static FitRecord[] Steps(int seconds = 600, int? heartRate = 140)
        {
            var records = new FitRecord[seconds];
            for (int t = 0; t < seconds; t++)
            {
                records[t] = new FitRecord(Start + (uint)t, t < seconds / 2 ? 200 : 300, 90, heartRate, 8.0, t * 8.0, 100.0 + (t / 10.0), 1.0);
            }

            return records;
        }

        [Test]
        public void ARideIsReducedToTheAskedNumberOfPointsKeepingItsShape()
        {
            RideTrace? trace = RideTrace.FromFit(Encode(Steps()), 60);

            Assert.That(trace, Is.Not.Null);
            Assert.That(trace!.Count, Is.EqualTo(60));
            Assert.That(trace.PowerW[0], Is.EqualTo(200f));
            Assert.That(trace.PowerW[29], Is.EqualTo(200f));
            Assert.That(trace.PowerW[30], Is.EqualTo(300f));
            Assert.That(trace.PowerW[59], Is.EqualTo(300f));
            Assert.That(trace.CadenceRpm[17], Is.EqualTo(90f));
            Assert.That(trace.MaxPowerW, Is.EqualTo(300f));
            Assert.That(trace.DurationS, Is.EqualTo(600.0).Within(0.001));
            Assert.That(trace.DistanceM, Is.EqualTo(599 * 8.0).Within(0.01));
            Assert.That(trace.EndTimeS[59], Is.EqualTo(599f).Within(0.001f));
        }

        [Test]
        public void ABucketAveragesItsRecordsAndKeepsTheirPeak()
        {
            FitRecord[] records = Steps(20);
            records[3] = new FitRecord(Start + 3, 1000, 90, 140, 8.0, 24.0, 100.3, 1.0);
            RideTrace? trace = RideTrace.FromFit(Encode(records), 2);

            Assert.That(trace!.PowerW[0], Is.EqualTo((9 * 200f + 1000f) / 10f).Within(0.001f));
            Assert.That(trace.PeakPowerW[0], Is.EqualTo(1000f));
            Assert.That(trace.PeakPowerW[1], Is.EqualTo(300f));
        }

        [Test]
        public void AltitudeIsReadInMetres()
        {
            RideTrace? trace = RideTrace.FromFit(Encode(Steps()), 600);

            Assert.That(trace!.AltitudeM[0], Is.EqualTo(100f).Within(0.2f));
            Assert.That(trace.AltitudeM[599], Is.EqualTo(159.9f).Within(0.2f));
            Assert.That(trace.MinAltitudeM, Is.EqualTo(100f).Within(0.2f));
            Assert.That(trace.MaxAltitudeM, Is.EqualTo(159.9f).Within(0.2f));
        }

        [Test]
        public void APauseCountsAsAtMostFiveSeconds()
        {
            FitRecord[] records = Steps(20);
            for (int t = 10; t < 20; t++)
            {
                FitRecord r = records[t];
                records[t] = new FitRecord(r.Timestamp + 3600, r.PowerW, r.CadenceRpm, r.HeartRateBpm, r.SpeedMps, r.DistanceM, r.AltitudeM, r.GradePercent);
            }

            RideTrace? trace = RideTrace.FromFit(Encode(records), 20);

            Assert.That(trace!.EndTimeS[9], Is.EqualTo(9f));
            Assert.That(trace.EndTimeS[10], Is.EqualTo(9f + (float)RideTrace.MaxGapS));
            Assert.That(trace.DurationS, Is.EqualTo(19.0 + RideTrace.MaxGapS));
        }

        [Test]
        public void HeartRateIsOptional()
        {
            RideTrace? without = RideTrace.FromFit(Encode(Steps(60, null)), 10);
            RideTrace? with = RideTrace.FromFit(Encode(Steps(60, 150)), 10);

            Assert.That(without!.HasHeartRate, Is.False);
            Assert.That(without.HeartRateBpm[4], Is.EqualTo(0f));
            Assert.That(with!.HasHeartRate, Is.True);
            Assert.That(with.HeartRateBpm[4], Is.EqualTo(150f));
            Assert.That(with.MinHeartRateBpm, Is.EqualTo(150f));
        }

        [Test]
        public void AShortRideHasOnePointPerRecord()
        {
            RideTrace? trace = RideTrace.FromFit(Encode(Steps(40)), 600);

            Assert.That(trace!.Count, Is.EqualTo(40));
        }

        [Test]
        public void AFileThatIsNotFitGivesNoTrace()
        {
            Assert.That(RideTrace.FromFit(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 }), Is.Null);
            Assert.That(RideTrace.FromFit(new byte[0]), Is.Null);
        }

        [Test]
        public void TheSampleRideHasATrace()
        {
            string? directory = System.AppContext.BaseDirectory;
            while (directory != null && !Directory.Exists(Path.Combine(directory, "testdata", "fit")))
            {
                directory = Path.GetDirectoryName(directory);
            }

            if (directory == null)
            {
                Assert.Inconclusive("testdata/fit was not found above " + System.AppContext.BaseDirectory);
            }

            string path = Path.Combine(directory!, "testdata", "fit", "sample-ride.fit");
            RideTrace? trace = RideTrace.FromFit(File.ReadAllBytes(path));

            Assert.That(trace, Is.Not.Null);
            Assert.That(trace!.Count, Is.GreaterThan(10));
            Assert.That(trace.MaxPowerW, Is.GreaterThan(0f));
            Assert.That(trace.DurationS, Is.GreaterThanOrEqualTo(30.0));
        }
    }
}
