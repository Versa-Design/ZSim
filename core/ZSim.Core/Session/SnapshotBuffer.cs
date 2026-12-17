#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ZSim.Core.Session
{
    /// <summary>
    /// The simplest <see cref="ISnapshotSource"/>: a list of the latest snapshot per rider that its owner (the ride
    /// engine for the player and the NPCs) overwrites as the simulation runs. Riders keep the order in which they
    /// were first set.
    /// </summary>
    public sealed class SnapshotBuffer : ISnapshotSource
    {
        private readonly List<RiderSnapshot> _items = new List<RiderSnapshot>();
        private readonly ReadOnlyCollection<RiderSnapshot> _view;

        public SnapshotBuffer()
        {
            _view = _items.AsReadOnly();
        }

        public int Count
        {
            get { return _items.Count; }
        }

        /// <summary>Adds the rider or replaces its previous snapshot, keeping its position.</summary>
        public void Set(in RiderSnapshot snapshot)
        {
            if (snapshot.RiderId.Length == 0)
            {
                throw new ArgumentException("A snapshot needs a rider id.", nameof(snapshot));
            }

            int index = IndexOf(snapshot.RiderId);
            if (index >= 0)
            {
                _items[index] = snapshot;
            }
            else
            {
                _items.Add(snapshot);
            }
        }

        public bool Remove(string riderId)
        {
            int index = IndexOf(riderId);
            if (index < 0)
            {
                return false;
            }

            _items.RemoveAt(index);
            return true;
        }

        public void Clear()
        {
            _items.Clear();
        }

        public IEnumerable<RiderSnapshot> Current()
        {
            return _view;
        }

        private int IndexOf(string riderId)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].RiderId, riderId, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
