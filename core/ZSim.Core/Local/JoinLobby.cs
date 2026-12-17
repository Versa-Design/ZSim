#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Local
{
    /// <summary>
    /// "Pedal to join": every Zycle bike advertises under the same name, so the lobby of a split-screen ride
    /// cannot ask which bike is whose. Instead it connects to every bike it hears and gives the next free seat to the
    /// bike whose cranks turn: a bike takes a seat once its cadence has stayed at or above <see cref="JoinCadenceRpm"/>
    /// for <see cref="HoldS"/>. Seats are numbered in joining order; when a rider leaves (the bike disconnects, or
    /// <see cref="Remove"/>), the riders behind move up.
    /// </summary>
    /// <remarks>Feed <see cref="Report"/> for every connected bike every frame, on one thread. No allocation after the first reports.</remarks>
    public sealed class JoinLobby
    {
        public const double DefaultJoinCadenceRpm = 30.0;
        public const double DefaultHoldS = 1.5;

        private readonly List<string> seats = new List<string>(SplitLayout.MaxPanes);
        private readonly Dictionary<string, Candidate> candidates = new Dictionary<string, Candidate>();

        public JoinLobby(int maxRiders = SplitLayout.MaxPanes, double joinCadenceRpm = DefaultJoinCadenceRpm, double holdS = DefaultHoldS)
        {
            if (maxRiders < 1 || maxRiders > SplitLayout.MaxPanes)
            {
                throw new ArgumentOutOfRangeException(nameof(maxRiders), maxRiders, "1 to 4 riders");
            }

            if (!(joinCadenceRpm > 0.0) || !(holdS >= 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(joinCadenceRpm), "The cadence must be positive and the hold 0 s or more.");
            }

            MaxRiders = maxRiders;
            JoinCadenceRpm = joinCadenceRpm;
            HoldS = holdS;
        }

        public int MaxRiders { get; }

        public double JoinCadenceRpm { get; }

        public double HoldS { get; }

        /// <summary>The bikes that have a seat, in seat order (index 0 rides in the first pane).</summary>
        public IReadOnlyList<string> Seats
        {
            get { return seats; }
        }

        public bool IsFull
        {
            get { return seats.Count >= MaxRiders; }
        }

        /// <summary>Raised when a bike takes a seat (bike id, 0-based seat).</summary>
        public event Action<string, int>? Joined;

        /// <summary>Raised when a bike gives its seat up (bike id).</summary>
        public event Action<string>? Left;

        /// <summary>
        /// One bike's state at <paramref name="nowS"/> (any monotonic clock): whether its link is up and its cadence. A
        /// bike that is not connected loses its seat. Returns true when this call gave the bike a seat.
        /// </summary>
        public bool Report(string bikeId, bool connected, double cadenceRpm, double nowS)
        {
            if (string.IsNullOrEmpty(bikeId))
            {
                throw new ArgumentException("A bike needs an id.", nameof(bikeId));
            }

            if (!candidates.TryGetValue(bikeId, out Candidate? candidate))
            {
                candidate = new Candidate();
                candidates.Add(bikeId, candidate);
            }

            if (!connected)
            {
                candidate.PedallingSinceS = double.NaN;
                candidate.MustStopFirst = false;
                Vacate(bikeId);
                return false;
            }

            bool pedalling = cadenceRpm >= JoinCadenceRpm;
            if (!pedalling)
            {
                candidate.PedallingSinceS = double.NaN;
                candidate.MustStopFirst = false;
                return false;
            }

            if (candidate.MustStopFirst || seats.Contains(bikeId))
            {
                return false;
            }

            if (double.IsNaN(candidate.PedallingSinceS))
            {
                candidate.PedallingSinceS = nowS;
            }

            if (IsFull || nowS - candidate.PedallingSinceS < HoldS)
            {
                return false;
            }

            seats.Add(bikeId);
            Joined?.Invoke(bikeId, seats.Count - 1);
            return true;
        }

        /// <summary>The seat of a bike, 0-based; -1 without one.</summary>
        public int SeatOf(string bikeId)
        {
            return seats.IndexOf(bikeId);
        }

        /// <summary>How far a pedalling bike is through the hold that earns a seat, 0 to 1 (1 with a seat; 0 when it is not pedalling).</summary>
        public double Progress(string bikeId, double nowS)
        {
            if (seats.Contains(bikeId))
            {
                return 1.0;
            }

            if (!candidates.TryGetValue(bikeId, out Candidate? candidate) || double.IsNaN(candidate.PedallingSinceS) || candidate.MustStopFirst)
            {
                return 0.0;
            }

            return HoldS <= 0.0 ? 1.0 : Math.Max(0.0, Math.Min(1.0, (nowS - candidate.PedallingSinceS) / HoldS));
        }

        /// <summary>
        /// Takes a bike's seat away (the lobby's remove button). It can join again, but only after its cranks have stopped
        /// once, so a rider still spinning does not come straight back.
        /// </summary>
        public bool Remove(string bikeId)
        {
            if (!Vacate(bikeId))
            {
                return false;
            }

            if (candidates.TryGetValue(bikeId, out Candidate? candidate))
            {
                candidate.PedallingSinceS = double.NaN;
                candidate.MustStopFirst = true;
            }

            return true;
        }

        /// <summary>Empties every seat and forgets every bike.</summary>
        public void Clear()
        {
            while (seats.Count > 0)
            {
                Vacate(seats[seats.Count - 1]);
            }

            candidates.Clear();
        }

        private bool Vacate(string bikeId)
        {
            if (!seats.Remove(bikeId))
            {
                return false;
            }

            Left?.Invoke(bikeId);
            return true;
        }

        private sealed class Candidate
        {
            public double PedallingSinceS = double.NaN;
            public bool MustStopFirst;
        }
    }
}
