#nullable enable
using NUnit.Framework;
using ZSim.Core.Ride;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The telemetry gap diagnostics: histogram of sample gaps and the no-data episodes.</summary>
    [TestFixture]
    public class TelemetryGapStatsTests
    {
        [Test]
        public void GapsLandInTheirBucketsAndTheLongestIsKept()
        {
            var stats = new TelemetryGapStats();
            foreach (long t in new long[] { 0, 200, 400, 1100, 4500 })
            {
                stats.OnSample(t);
            }

            Assert.Multiple(() =>
            {
                Assert.That(stats.Samples, Is.EqualTo(5));
                Assert.That(stats.Bucket(0), Is.EqualTo(2), "200 ms twice");
                Assert.That(stats.Bucket(2), Is.EqualTo(1), "700 ms in the <=750 bucket");
                Assert.That(stats.Bucket(TelemetryGapStats.BucketUpperMs.Length), Is.EqualTo(1), "3400 ms beyond the last bound");
                Assert.That(stats.MaxGapMs, Is.EqualTo(3400));
            });
        }

        [Test]
        public void TheWaitForTheFirstSampleIsNotAnEpisode()
        {
            var stats = new TelemetryGapStats();
            Assert.That(stats.OnStep(100, true, out _), Is.False);
            Assert.That(stats.NoDataEpisodes, Is.EqualTo(0));
        }

        [Test]
        public void AnEpisodeIsCountedWithItsLength()
        {
            var stats = new TelemetryGapStats();
            stats.OnSample(0);
            Assert.That(stats.OnStep(20, false, out _), Is.False);
            Assert.That(stats.OnStep(600, true, out long started), Is.True);
            Assert.That(started, Is.EqualTo(0));
            Assert.That(stats.OnStep(620, true, out _), Is.False);
            Assert.That(stats.OnStep(1400, false, out long ended), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(ended, Is.EqualTo(800));
                Assert.That(stats.NoDataEpisodes, Is.EqualTo(1));
                Assert.That(stats.NoDataTotalMs, Is.EqualTo(800));
                Assert.That(stats.LongestNoDataMs, Is.EqualTo(800));
                Assert.That(stats.NoData, Is.False);
                Assert.That(stats.Describe(), Does.Contain("no data 1 times"));
            });
        }

        [Test]
        public void TheEngineCountsAGuestsSilenceAsOneEpisode()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(5000.0));
            var telemetry = new PlayerTelemetryBuffer(1.0);
            var guestTelemetry = new PlayerTelemetryBuffer(1.0);
            setup.Bike.TelemetryPeriodS = 1.0;
            setup.CountdownS = 0.0;
            setup.CadenceStartHoldS = 0.0;
            setup.Guests.Add(new RideGuestSetup { Id = "g", Telemetry = guestTelemetry, Bike = new RideBikeSetup { TelemetryPeriodS = 1.0 } });
            var clock = new ManualClock();
            var engine = new RideEngine(setup, clock, telemetry);
            for (int i = 0; i < 60 * 50; i++)
            {
                clock.Advance(RideEngine.StepMs);
                if (clock.NowMs % 1000 == 0)
                {
                    telemetry.PushBike(clock.NowMs, 200.0, 90.0);
                    if (clock.NowMs <= 20_000 || clock.NowMs >= 30_000)
                    {
                        guestTelemetry.PushBike(clock.NowMs, 200.0, 90.0);
                    }
                }

                engine.Step(default);
            }

            TelemetryGapStats guest = engine.Guests[0].TelemetryGaps;
            Assert.Multiple(() =>
            {
                Assert.That(engine.PlayerTelemetryGaps.NoDataEpisodes, Is.EqualTo(0));
                Assert.That(engine.PlayerTelemetryGaps.MaxGapMs, Is.EqualTo(1000));
                Assert.That(guest.NoDataEpisodes, Is.EqualTo(1));
                Assert.That(guest.MaxGapMs, Is.EqualTo(10_000));
                Assert.That(guest.LongestNoDataMs, Is.InRange(7000, 8000), "stale 2.5 s after the last sample at 20 s, back at 30 s");
            });
        }
    }
}
