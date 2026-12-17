#nullable enable
using System;

namespace ZSim.Core.Quality
{
    /// <summary>
    /// Frame times over a sliding window: mean, 95th percentile, maximum and frames per second, for the
    /// frame readout and the <c>Perf</c> log line. Fixed buffers, no allocation per frame.
    /// </summary>
    public sealed class FrameStats
    {
        private readonly float[] times;
        private readonly float[] sorted;
        private int next;
        private int count;
        private double sum;

        /// <param name="capacity">The most frames the window holds (at 144 Hz, 288 frames are two seconds).</param>
        public FrameStats(int capacity = 512)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }

            times = new float[capacity];
            sorted = new float[capacity];
        }

        /// <summary>Frames in the window.</summary>
        public int Count => count;

        /// <summary>The frames' total time, in seconds.</summary>
        public double SpanS => sum / 1000.0;

        /// <summary>Adds one frame's time in milliseconds; the oldest frame drops out once the window is full.</summary>
        public void Add(float frameMs)
        {
            if (count == times.Length)
            {
                sum -= times[next];
            }
            else
            {
                count++;
            }

            times[next] = frameMs;
            sum += frameMs;
            next = (next + 1) % times.Length;
        }

        /// <summary>Empties the window.</summary>
        public void Clear()
        {
            next = 0;
            count = 0;
            sum = 0.0;
        }

        /// <summary>Mean frame time in milliseconds (0 with no frames).</summary>
        public float MeanMs => count == 0 ? 0f : (float)(sum / count);

        /// <summary>Frames per second over the window (0 with no frames).</summary>
        public float Fps => sum <= 0.0 ? 0f : (float)(count * 1000.0 / sum);

        /// <summary>The longest frame in the window, in milliseconds.</summary>
        public float MaxMs
        {
            get
            {
                float max = 0f;
                for (int i = 0; i < count; i++)
                {
                    max = Math.Max(max, times[i]);
                }

                return max;
            }
        }

        /// <summary>The frame time that <paramref name="fraction"/> of the frames stay under (nearest rank), in milliseconds.</summary>
        public float PercentileMs(float fraction)
        {
            if (count == 0)
            {
                return 0f;
            }

            Array.Copy(times, sorted, count);
            Array.Sort(sorted, 0, count);
            int rank = (int)Math.Ceiling(Math.Clamp(fraction, 0f, 1f) * count) - 1;
            return sorted[Math.Clamp(rank, 0, count - 1)];
        }
    }
}
