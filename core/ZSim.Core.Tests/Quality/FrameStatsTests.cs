#nullable enable
using NUnit.Framework;
using ZSim.Core.Quality;

namespace ZSim.Core.Tests.Quality
{
    [TestFixture]
    public class FrameStatsTests
    {
        [Test]
        public void Empty_window_reports_zeros()
        {
            var stats = new FrameStats(8);
            Assert.Multiple(() =>
            {
                Assert.That(stats.Count, Is.Zero);
                Assert.That(stats.MeanMs, Is.Zero);
                Assert.That(stats.Fps, Is.Zero);
                Assert.That(stats.MaxMs, Is.Zero);
                Assert.That(stats.PercentileMs(0.95f), Is.Zero);
            });
        }

        [Test]
        public void Steady_60_fps_gives_its_mean_and_rate()
        {
            var stats = new FrameStats(120);
            for (int i = 0; i < 120; i++)
            {
                stats.Add(1000f / 60f);
            }

            Assert.Multiple(() =>
            {
                Assert.That(stats.MeanMs, Is.EqualTo(16.667f).Within(0.01f));
                Assert.That(stats.Fps, Is.EqualTo(60f).Within(0.01f));
                Assert.That(stats.SpanS, Is.EqualTo(2.0).Within(1e-4));
            });
        }

        [Test]
        public void Percentile_and_max_see_the_slow_frames()
        {
            // 60 Hz judder on a 144 Hz panel: frames alternate between two and three refreshes.
            var stats = new FrameStats(100);
            for (int i = 0; i < 90; i++)
            {
                stats.Add(13.9f);
            }

            for (int i = 0; i < 10; i++)
            {
                stats.Add(41.7f);
            }

            Assert.Multiple(() =>
            {
                Assert.That(stats.PercentileMs(0.95f), Is.EqualTo(41.7f));
                Assert.That(stats.PercentileMs(0.5f), Is.EqualTo(13.9f));
                Assert.That(stats.MaxMs, Is.EqualTo(41.7f));
            });
        }

        [Test]
        public void Oldest_frames_drop_out_of_a_full_window()
        {
            var stats = new FrameStats(4);
            stats.Add(100f);
            for (int i = 0; i < 4; i++)
            {
                stats.Add(10f);
            }

            Assert.Multiple(() =>
            {
                Assert.That(stats.Count, Is.EqualTo(4));
                Assert.That(stats.MeanMs, Is.EqualTo(10f).Within(1e-4f));
                Assert.That(stats.MaxMs, Is.EqualTo(10f));
            });
        }

        [Test]
        public void Clear_empties_the_window()
        {
            var stats = new FrameStats(4);
            stats.Add(20f);
            stats.Clear();
            Assert.That((stats.Count, stats.MeanMs), Is.EqualTo((0, 0f)));
        }
    }
}
