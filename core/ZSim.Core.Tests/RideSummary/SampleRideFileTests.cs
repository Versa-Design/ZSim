#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Fit;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.RideSummary
{
    /// <summary>
    /// The 60 s sample ride committed in <c>testdata/fit/</c> so that an external FIT decoder (the Garmin SDK, Strava,
    /// intervals.icu) can be pointed at a file this code wrote. The tests rebuild the ride and compare it byte for byte with the
    /// committed files; after an intended change of the format, regenerate them with the environment variable
    /// <c>ZSIM_UPDATE_TESTDATA=1</c> (<c>ZSIM_UPDATE_TESTDATA=1 dotnet test core/ --filter SampleRideFileTests</c>) and commit the result.
    /// </summary>
    [TestFixture]
    public class SampleRideFileTests
    {
        private const string UpdateVariable = "ZSIM_UPDATE_TESTDATA";

        /// <summary>
        /// 60 seconds starting 2026-10-15T09:00:00Z: a varied synthetic ride with a heart-rate sensor and gear data, an FTP of 250 W, a
        /// lap marker at 30 s ("Interval 2") and a segment from 40 s to 50 s ("Marina Sprint"), so four laps.
        /// </summary>
        internal static RideRecording Build()
        {
            var recorder = new RideRecorder(new RideRecorderOptions
            {
                FtpW = 250,
                SerialNumber = 1,
                ProductName = "ZSim",
                LocalUtcOffsetSeconds = 7200,
            });
            recorder.Start();
            List<RideSample> ride = SyntheticRide.Varied(60);
            for (int t = 0; t < ride.Count; t++)
            {
                if (t == 30)
                {
                    recorder.MarkLap("Interval 2");
                }

                if (t == 40)
                {
                    recorder.BeginSegment("sprint_marina", "Marina Sprint");
                }

                if (t == 50)
                {
                    recorder.EndSegment();
                }

                recorder.AddSample(ride[t]);
            }

            return recorder.Stop();
        }

        private static string? FindRepositoryRoot()
        {
            string? directory = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(directory))
            {
                if (Directory.Exists(Path.Combine(directory, "testdata")) && Directory.Exists(Path.Combine(directory, "core")))
                {
                    return directory;
                }

                directory = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            }

            return null;
        }

        private static string SampleDirectory()
        {
            string? root = FindRepositoryRoot();
            if (root == null)
            {
                Assert.Inconclusive("The repository root (the folder with core/ and testdata/) was not found above " + AppContext.BaseDirectory);
            }

            return Path.Combine(root!, "testdata", "fit");
        }

        [Test]
        public void TheCommittedSampleFilesAreWhatTheRecorderWritesToday()
        {
            string directory = SampleDirectory();
            string fitPath = Path.Combine(directory, "sample-ride.fit");
            string jsonPath = Path.Combine(directory, "sample-ride.summary.json");
            RideRecording recording = Build();

            if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(fitPath, recording.FitBytes);
                File.WriteAllText(jsonPath, recording.SummaryJson, new UTF8Encoding(false));
                Assert.Pass("Regenerated " + fitPath + " and " + jsonPath);
            }

            Assert.That(File.Exists(fitPath), Is.True, "missing " + fitPath + "; create it with " + UpdateVariable + "=1");
            Assert.That(File.Exists(jsonPath), Is.True, "missing " + jsonPath + "; create it with " + UpdateVariable + "=1");
            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllBytes(fitPath), Is.EqualTo(recording.FitBytes), "sample-ride.fit differs; if the change is intended, regenerate with " + UpdateVariable + "=1");
                Assert.That(File.ReadAllText(jsonPath), Is.EqualTo(recording.SummaryJson), "sample-ride.summary.json differs; if the change is intended, regenerate with " + UpdateVariable + "=1");
            });
        }

        [Test]
        public void TheCommittedSampleFileDecodesToTheSixtySecondRide()
        {
            string fitPath = Path.Combine(SampleDirectory(), "sample-ride.fit");
            Assert.That(File.Exists(fitPath), Is.True, "missing " + fitPath);
            byte[] bytes = File.ReadAllBytes(fitPath);

            FitFile fit = FitDecoder.Decode(bytes);
            FitMessage session = fit.Of(FitProfile.MesgNum.Session).Single();
            FitMessage[] laps = fit.Of(FitProfile.MesgNum.Lap).ToArray();
            FitMessage firstRecord = fit.Of(FitProfile.MesgNum.Record).First();

            Assert.Multiple(() =>
            {
                Assert.That(FitDecoder.CheckIntegrity(bytes), Is.True);
                Assert.That(fit.Header.Size, Is.EqualTo(14));
                Assert.That(fit.Header.ProtocolVersion, Is.EqualTo(0x20));
                Assert.That(fit.TrailingBytes, Is.EqualTo(0));
                Assert.That(fit.CountOf(FitProfile.MesgNum.Record), Is.EqualTo(60));
                Assert.That(laps, Has.Length.EqualTo(4));
                Assert.That(laps.Select(l => l.GetInteger(FitProfile.LapField.TotalTimerTime)), Is.EqualTo(new long?[] { 30000, 10000, 10000, 10000 }));
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalTimerTime), Is.EqualTo(60000));
                Assert.That(session.GetInteger(FitProfile.SessionField.ThresholdPower), Is.EqualTo(250));
                Assert.That(session.GetInteger(FitProfile.SessionField.SubSport), Is.EqualTo(58));
                Assert.That(firstRecord.GetInteger(FitProfile.Timestamp), Is.EqualTo(1160989200));
                Assert.That(firstRecord.GetDeveloperField("gear_index"), Is.Not.Null);
                Assert.That(firstRecord.GetDeveloperField("gear_ratio"), Is.Not.Null);
            });
        }

        [Test]
        public void TheSampleIsSmall()
        {
            Assert.That(Build().FitBytes.Length, Is.LessThan(4096));
        }
    }
}
