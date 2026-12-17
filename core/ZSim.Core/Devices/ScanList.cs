#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// The order of a Devices scan list. A row keeps its place while the scan runs: devices are added at the
    /// end in the order they are first heard and removed when they leave the results, so nothing moves under a finger in
    /// the middle of a tap. The device that is connected or connecting (the pinned one) goes first and stays listed even
    /// when it stops advertising, as a connected bike does.
    /// </summary>
    public sealed class ScanListOrder
    {
        private readonly List<string> order = new List<string>();
        private readonly HashSet<string> present = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> scratch = new List<string>();

        /// <summary>The ids in list order.</summary>
        public IReadOnlyList<string> Ids => order;

        /// <summary>
        /// Brings the order in line with the scan results (<paramref name="ids"/>, in the scan's order) and the pinned device;
        /// true when the list changed (an id came, went or moved), false when every row keeps its place.
        /// </summary>
        public bool Update(IReadOnlyList<string> ids, string? pinned)
        {
            if (ids == null)
            {
                throw new ArgumentNullException(nameof(ids));
            }

            present.Clear();
            for (int i = 0; i < ids.Count; i++)
            {
                present.Add(ids[i]);
            }

            if (!string.IsNullOrEmpty(pinned))
            {
                present.Add(pinned!);
            }

            scratch.Clear();
            if (!string.IsNullOrEmpty(pinned))
            {
                scratch.Add(pinned!);
            }

            for (int i = 0; i < order.Count; i++)
            {
                string id = order[i];
                if (present.Contains(id) && !string.Equals(id, pinned, StringComparison.Ordinal))
                {
                    scratch.Add(id);
                }
            }

            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                if (!scratch.Contains(id))
                {
                    scratch.Add(id);
                }
            }

            bool changed = scratch.Count != order.Count;
            for (int i = 0; !changed && i < scratch.Count; i++)
            {
                changed = !string.Equals(scratch[i], order[i], StringComparison.Ordinal);
            }

            if (changed)
            {
                order.Clear();
                order.AddRange(scratch);
            }

            return changed;
        }

        /// <summary>Empties the list (RESCAN).</summary>
        public void Clear() => order.Clear();
    }

    /// <summary>What a scan row's button shows.</summary>
    public enum ScanRowState
    {
        /// <summary>CONNECT, ready to tap.</summary>
        Connect,

        /// <summary>CONNECT, greyed: another device of the same kind is connected or connecting.</summary>
        ConnectDisabled,

        /// <summary>Three moving dots: this device is connecting (or reconnecting).</summary>
        Connecting,

        /// <summary>No button: this is the connected device (first in the list, with the CONNECTED tag).</summary>
        Connected,

        /// <summary>TRY AGAIN: the rider's last connection to this device failed (the reason is in <see cref="ConnectAttempts.FailedReason"/>).</summary>
        Failed,

        /// <summary>Dimmed with its reason: a trainer that is not a Zycle device.</summary>
        Refused,
    }

    /// <summary>
    /// The rider's connection attempts on one controller (the bike's or the heart rate's), for the scan rows:
    /// which device is connecting, which is connected, and which failed last and why. A connection that gives up after its
    /// retries (the controller ends in Disconnected or Idle without reaching Ready) is a failure; one the rider cancels is not.
    /// </summary>
    public sealed class ConnectAttempts
    {
        private string? attempting;

        /// <summary>The device whose last attempt failed, until the next attempt or a successful connection.</summary>
        public string? FailedId { get; private set; }

        /// <summary>The controller's error for the failure, when it gave one.</summary>
        public string? FailedReason { get; private set; }

        /// <summary>The rider tapped CONNECT on <paramref name="platformId"/>.</summary>
        public void Started(string platformId)
        {
            attempting = platformId;
            FailedId = null;
            FailedReason = null;
        }

        /// <summary>The rider cancelled (DISCONNECT, FORGET or leaving the device): no failure is shown.</summary>
        public void Cancelled()
        {
            attempting = null;
        }

        /// <summary>The controller changed state; <paramref name="lastError"/> is its last error.</summary>
        public void Observe(ConnectionState state, string? lastError)
        {
            if (state == ConnectionState.Ready)
            {
                attempting = null;
                FailedId = null;
                FailedReason = null;
            }
            else if (attempting != null && (state == ConnectionState.Disconnected || state == ConnectionState.Idle))
            {
                FailedId = attempting;
                FailedReason = lastError;
                attempting = null;
            }
        }

        /// <summary>
        /// The button of the row for <paramref name="id"/>, given the controller's state and device and whether the device was
        /// refused (not a Zycle trainer).
        /// </summary>
        public ScanRowState RowState(string id, ConnectionState state, string? controllerId, bool refused)
        {
            bool mine = string.Equals(id, controllerId, StringComparison.Ordinal);
            if (refused)
            {
                return ScanRowState.Refused;
            }

            if (mine && state == ConnectionState.Ready)
            {
                return ScanRowState.Connected;
            }

            bool busy = IsBusy(state);
            if (mine && busy)
            {
                return ScanRowState.Connecting;
            }

            if (busy || state == ConnectionState.Ready)
            {
                return ScanRowState.ConnectDisabled;
            }

            return string.Equals(id, FailedId, StringComparison.Ordinal) ? ScanRowState.Failed : ScanRowState.Connect;
        }

        /// <summary>The device to keep first in the list: the connected or connecting one, else none.</summary>
        public static string? Pinned(ConnectionState state, string? controllerId)
        {
            return state == ConnectionState.Ready || IsBusy(state) ? controllerId : null;
        }

        /// <summary>Connecting, discovering, configuring, or lost and retrying.</summary>
        public static bool IsBusy(ConnectionState state)
        {
            return state == ConnectionState.Connecting || state == ConnectionState.Discovering || state == ConnectionState.Configuring || state == ConnectionState.Lost;
        }
    }
}
