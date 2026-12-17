#nullable enable
using System;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The mean of the last <see cref="Capacity"/> power samples, one per engine tick (150 ticks of 20 ms: the 3 s power of the
    /// riders-nearby panel). A ring with a running sum: adding is O(1) and allocates nothing.
    /// </summary>
    public sealed class PowerWindow
    {
        private readonly double[] samples;
        private int next;
        private int count;
        private double sum;

        public PowerWindow(int capacity)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "At least one sample.");
            }

            samples = new double[capacity];
        }

        public int Capacity
        {
            get { return samples.Length; }
        }

        /// <summary>Samples held (at most <see cref="Capacity"/>).</summary>
        public int Count
        {
            get { return count; }
        }

        /// <summary>The mean of the samples held, W; 0 before the first one.</summary>
        public double MeanW
        {
            get { return count > 0 ? Math.Max(0.0, sum / count) : 0.0; }
        }

        public void Add(double powerW)
        {
            if (count == samples.Length)
            {
                sum -= samples[next];
            }
            else
            {
                count++;
            }

            samples[next] = powerW;
            sum += powerW;
            next = (next + 1) % samples.Length;
            if (next == 0)
            {
                // Once per lap of the ring, so the rounding of the running sum never builds up.
                sum = 0.0;
                for (int i = 0; i < count; i++)
                {
                    sum += samples[i];
                }
            }
        }
    }
}
