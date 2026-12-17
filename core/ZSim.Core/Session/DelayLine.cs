#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace ZSim.Core.Session
{
    /// <summary>
    /// A simulated link: items go in with their send time and come out once the clock passes their delivery time
    /// (send time + latency + jitter), in delivery-time order, ties in send order; lost items never come out.
    /// Every item consumes exactly two random draws (loss, jitter) whatever the conditions, so changing the
    /// conditions does not shift the random stream of later items. Single-threaded, like the rest of the core.
    /// </summary>
    public sealed class DelayLine<T>
    {
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly IRandomSource _random;

        public DelayLine(IRandomSource random, NetworkConditions conditions = default)
        {
            _random = random ?? throw new ArgumentNullException(nameof(random));
            Conditions = conditions;
        }

        /// <summary>Conditions applied to items enqueued from now on.</summary>
        public NetworkConditions Conditions { get; set; }

        /// <summary>Items in flight.</summary>
        public int Count
        {
            get { return _entries.Count; }
        }

        public long EnqueuedCount { get; private set; }

        public long DroppedCount { get; private set; }

        public long DeliveredCount { get; private set; }

        /// <summary>Delivery time of the next item in flight, or null when the line is empty.</summary>
        public long? NextDeliveryMs
        {
            get { return _entries.Count > 0 ? _entries[0].DeliveryMs : (long?)null; }
        }

        /// <summary>Sends <paramref name="item"/> at <paramref name="sentAtMs"/>; false when the link loses it.</summary>
        public bool Enqueue(T item, long sentAtMs)
        {
            EnqueuedCount++;
            double lossDraw = _random.NextDouble();
            double jitterDraw = _random.NextDouble();
            NetworkConditions conditions = Conditions;
            if (lossDraw < conditions.LossProbability)
            {
                DroppedCount++;
                return false;
            }

            long jitter = (long)(jitterDraw * (conditions.JitterMs + 1));
            if (jitter > conditions.JitterMs)
            {
                jitter = conditions.JitterMs;
            }

            var entry = new Entry(item, sentAtMs + conditions.LatencyMs + jitter);
            int index = _entries.Count;
            while (index > 0 && _entries[index - 1].DeliveryMs > entry.DeliveryMs)
            {
                index--;
            }

            _entries.Insert(index, entry);
            return true;
        }

        /// <summary>Takes the next item due at <paramref name="nowMs"/>; false when nothing is due yet.</summary>
        public bool TryDequeue(long nowMs, [MaybeNullWhen(false)] out T item)
        {
            if (_entries.Count > 0 && _entries[0].DeliveryMs <= nowMs)
            {
                item = _entries[0].Item;
                _entries.RemoveAt(0);
                DeliveredCount++;
                return true;
            }

            item = default;
            return false;
        }

        /// <summary>Discards everything in flight.</summary>
        public void Clear()
        {
            _entries.Clear();
        }

        private readonly struct Entry
        {
            public Entry(T item, long deliveryMs)
            {
                Item = item;
                DeliveryMs = deliveryMs;
            }

            public T Item { get; }

            public long DeliveryMs { get; }
        }
    }
}
