#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using ZSim.Core.Session;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// An <see cref="ISnapshotSource"/> the engine refills before every session tick. Unlike a list exposed as
    /// <see cref="IEnumerable{T}"/> (whose enumerator is boxed on every foreach), it hands out one reusable enumerator, so the
    /// session host reading it 10 times a second allocates nothing. The host reads it once, immediately (ISnapshotSource contract).
    /// </summary>
    internal sealed class SnapshotListSource : ISnapshotSource
    {
        private readonly Enumerator enumerator;
        private RiderSnapshot[] items;
        private int count;

        public SnapshotListSource(int capacity)
        {
            items = new RiderSnapshot[Math.Max(1, capacity)];
            enumerator = new Enumerator(this);
        }

        public int Count
        {
            get { return count; }
        }

        public RiderSnapshot this[int index]
        {
            get
            {
                if (index < 0 || index >= count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }

                return items[index];
            }
        }

        public void Clear()
        {
            count = 0;
        }

        public void Add(in RiderSnapshot snapshot)
        {
            if (count == items.Length)
            {
                Array.Resize(ref items, items.Length * 2);
            }

            items[count++] = snapshot;
        }

        public IEnumerable<RiderSnapshot> Current()
        {
            enumerator.Reset();
            return enumerator;
        }

        private sealed class Enumerator : IEnumerable<RiderSnapshot>, IEnumerator<RiderSnapshot>
        {
            private readonly SnapshotListSource owner;
            private int index = -1;

            public Enumerator(SnapshotListSource owner)
            {
                this.owner = owner;
            }

            public RiderSnapshot Current
            {
                get { return owner.items[index]; }
            }

            object IEnumerator.Current
            {
                get { return Current; }
            }

            public bool MoveNext()
            {
                if (index < owner.count)
                {
                    index++;
                }

                return index < owner.count;
            }

            public void Reset()
            {
                index = -1;
            }

            public void Dispose()
            {
            }

            public IEnumerator<RiderSnapshot> GetEnumerator()
            {
                index = -1;
                return this;
            }

            IEnumerator IEnumerable.GetEnumerator()
            {
                return GetEnumerator();
            }
        }
    }
}
