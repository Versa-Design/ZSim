#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace ZSim.Core.Session
{
    /// <summary>
    /// The single authority over who is where: it holds the rider registry (the local player, the NPC
    /// sources, the remote riders arriving through an <see cref="ISessionTransport"/>), publishes the local riders'
    /// snapshots at 10 Hz and gives presentation the interpolated state of every rider.
    /// </summary>
    /// <remarks>
    /// <para>Call <see cref="Update"/> from the main loop as often as convenient (every frame). It first drains the
    /// transport (remote snapshots go straight into the interpolation buffer), then runs at most one tick.</para>
    /// <para>Ticks fall on a fixed grid: the host's creation time plus multiples of <see cref="SessionHostOptions.TickIntervalMs"/>.
    /// When an update comes late the host runs the latest due grid point only and counts the others as skipped,
    /// because sources can only describe the present; it never publishes the same state under several times.</para>
    /// <para>A tick reads the player source first, then the NPC sources in the order they were added, each source's
    /// riders in its own order; that is the order of <see cref="LastTickSnapshots"/>, of what is sent through the
    /// transport, and of the registry within each origin. Every local snapshot is stamped with the tick time and its
    /// origin flag. A rider id seen twice in one tick, or a remote snapshot using a local rider's id, is rejected.
    /// Local riders a source stops reporting leave the registry at that tick; remote riders leave after
    /// <see cref="SessionHostOptions.RemoteTimeoutMs"/> without snapshots.</para>
    /// <para>Remote snapshot times are taken as session times: clock alignment between devices is v2 work.</para>
    /// </remarks>
    public sealed class SessionHost
    {
        private readonly IClock _clock;
        private readonly SessionHostOptions _options;
        private readonly SnapshotInterpolator _interpolator;
        private readonly List<ISnapshotSource> _npcSources = new List<ISnapshotSource>();
        private readonly Dictionary<string, SessionRider> _riders = new Dictionary<string, SessionRider>(StringComparer.Ordinal);
        private readonly List<SessionRider> _orderedRiders = new List<SessionRider>();
        private readonly List<SessionRider> _scratch = new List<SessionRider>();
        private readonly List<RiderSnapshot> _tickSnapshots = new List<RiderSnapshot>();
        private readonly HashSet<string> _seenThisTick = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<InterpolatedRiderState> _states = new List<InterpolatedRiderState>();
        private ISnapshotSource? _playerSource;
        private ISessionTransport? _transport;
        private long _nextTickMs;
        private long _registrations;
        private bool _orderDirty;

        public SessionHost(IClock clock, SessionHostOptions? options = null)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _options = options ?? new SessionHostOptions();
            if (_options.TickIntervalMs <= 0 || _options.RemoteTimeoutMs <= 0)
            {
                throw new ArgumentException("The tick interval and the remote timeout must be positive.", nameof(options));
            }

            _interpolator = new SnapshotInterpolator(_options.Interpolation);
            _nextTickMs = clock.NowMs;
            LastTickMs = -1;
        }

        /// <summary>Raised at the end of every tick, after the snapshots have been published.</summary>
        public event Action<SessionHost>? Ticked;

        public int TickIntervalMs
        {
            get { return _options.TickIntervalMs; }
        }

        public long TickCount { get; private set; }

        /// <summary>Grid points that passed without a tick because <see cref="Update"/> came late.</summary>
        public long SkippedTickCount { get; private set; }

        /// <summary>Time of the last tick, or -1 before the first.</summary>
        public long LastTickMs { get; private set; }

        public long NextTickMs
        {
            get { return _nextTickMs; }
        }

        /// <summary>Snapshots refused: empty rider id, duplicate id within a tick, remote snapshot with a local id.</summary>
        public long RejectedSnapshotCount { get; private set; }

        /// <summary>The local snapshots of the last tick in publication order (player, then NPC sources in order).</summary>
        public IReadOnlyList<RiderSnapshot> LastTickSnapshots
        {
            get { return _tickSnapshots; }
        }

        /// <summary>The registry: the player, then NPCs, then remote riders, each in order of first appearance.</summary>
        public IReadOnlyList<SessionRider> Riders
        {
            get
            {
                EnsureOrder();
                return _orderedRiders;
            }
        }

        /// <summary>The interpolation buffers (read-only use: sampling, diagnostics).</summary>
        public SnapshotInterpolator Interpolator
        {
            get { return _interpolator; }
        }

        /// <summary>Sets (or clears, with null) the source of the local player.</summary>
        public void SetPlayerSource(ISnapshotSource? source)
        {
            _playerSource = source;
        }

        public void AddNpcSource(ISnapshotSource source)
        {
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (_npcSources.Contains(source))
            {
                throw new ArgumentException("The source is already registered.", nameof(source));
            }

            _npcSources.Add(source);
        }

        /// <summary>Removes an NPC source; its riders leave the registry at the next tick.</summary>
        public bool RemoveNpcSource(ISnapshotSource source)
        {
            return _npcSources.Remove(source);
        }

        /// <summary>Attaches (or detaches, with null) the transport; it must already be joined to a session.</summary>
        public void AttachTransport(ISessionTransport? transport)
        {
            _transport = transport;
        }

        public bool TryGetRider(string riderId, [MaybeNullWhen(false)] out SessionRider rider)
        {
            return _riders.TryGetValue(riderId, out rider);
        }

        /// <summary>Drains the transport, runs the due tick if any and expires silent remote riders. True when a tick ran.</summary>
        public bool Update()
        {
            long now = _clock.NowMs;
            PumpTransport(now);
            bool ticked = false;
            if (now >= _nextTickMs)
            {
                long interval = _options.TickIntervalMs;
                long behind = (now - _nextTickMs) / interval;
                long tickMs = _nextTickMs + (behind * interval);
                SkippedTickCount += behind;
                RunTick(tickMs);
                _nextTickMs = tickMs + interval;
                ticked = true;
            }

            ExpireRemoteRiders(now);
            return ticked;
        }

        /// <summary>The interpolated state of every rider for a frame rendered now, in registry order.</summary>
        public IReadOnlyList<InterpolatedRiderState> SampleInterpolatedStates()
        {
            return SampleInterpolatedStates(_clock.NowMs);
        }

        /// <summary>
        /// The interpolated state of every rider for a frame rendered at <paramref name="renderTimeMs"/>, in registry
        /// order: the player sampled directly, every other rider through the buffer delay. The list is reused by the
        /// next call.
        /// </summary>
        public IReadOnlyList<InterpolatedRiderState> SampleInterpolatedStates(long renderTimeMs)
        {
            EnsureOrder();
            _states.Clear();
            for (int i = 0; i < _orderedRiders.Count; i++)
            {
                SessionRider rider = _orderedRiders[i];
                InterpolationMode mode = rider.Origin == RiderOrigin.Player ? InterpolationMode.Direct : InterpolationMode.Buffered;
                if (_interpolator.TrySample(rider.RiderId, renderTimeMs, mode, out InterpolatedRiderState state))
                {
                    _states.Add(state);
                }
            }

            return _states;
        }

        private static int CompareRiders(SessionRider left, SessionRider right)
        {
            int byOrigin = ((int)left.Origin).CompareTo((int)right.Origin);
            return byOrigin != 0 ? byOrigin : left.RegistrationOrder.CompareTo(right.RegistrationOrder);
        }

        private void RunTick(long tickMs)
        {
            _tickSnapshots.Clear();
            _seenThisTick.Clear();
            if (_playerSource != null)
            {
                Collect(_playerSource, RiderOrigin.Player, tickMs);
            }

            for (int i = 0; i < _npcSources.Count; i++)
            {
                Collect(_npcSources[i], RiderOrigin.Npc, tickMs);
            }

            RemoveVanishedLocalRiders();

            if (_transport != null)
            {
                for (int i = 0; i < _tickSnapshots.Count; i++)
                {
                    RiderSnapshot snapshot = _tickSnapshots[i];
                    if ((snapshot.Flags & RiderSnapshotFlags.Player) != 0 || _options.SendNpcSnapshots)
                    {
                        _transport.Send(snapshot);
                    }
                }
            }

            TickCount++;
            LastTickMs = tickMs;
            Ticked?.Invoke(this);
        }

        private void Collect(ISnapshotSource source, RiderOrigin origin, long tickMs)
        {
            RiderSnapshotFlags originFlag = origin == RiderOrigin.Player ? RiderSnapshotFlags.Player : RiderSnapshotFlags.Npc;
            foreach (RiderSnapshot raw in source.Current())
            {
                string id = raw.RiderId;
                if (id.Length == 0 || !_seenThisTick.Add(id))
                {
                    RejectedSnapshotCount++;
                    continue;
                }

                var snapshot = new RiderSnapshot(
                    id,
                    raw.RouteId,
                    raw.DistanceM,
                    raw.LaneM,
                    raw.SpeedMps,
                    raw.PowerW,
                    raw.CadenceRpm,
                    raw.HeartRateBpm,
                    raw.GearIndex,
                    raw.Pose,
                    tickMs,
                    (raw.Flags & ~RiderSnapshotFlags.OriginMask) | originFlag);

                if (_riders.TryGetValue(id, out SessionRider? rider))
                {
                    if (rider.Origin != origin)
                    {
                        if (rider.Origin == RiderOrigin.Remote)
                        {
                            _interpolator.Remove(id); // a local rider takes its id back from a remote one
                        }

                        rider.Origin = origin;
                        _orderDirty = true;
                    }
                }
                else
                {
                    rider = Register(id, origin);
                }

                rider.LastSnapshot = snapshot;
                rider.LastUpdateMs = tickMs;
                _interpolator.Push(snapshot);
                _tickSnapshots.Add(snapshot);
            }
        }

        private void PumpTransport(long now)
        {
            if (_transport == null)
            {
                return;
            }

            foreach (RiderSnapshot received in _transport.Receive())
            {
                string id = received.RiderId;
                if (id.Length == 0)
                {
                    RejectedSnapshotCount++;
                    continue;
                }

                if (_riders.TryGetValue(id, out SessionRider? rider))
                {
                    if (rider.Origin != RiderOrigin.Remote)
                    {
                        RejectedSnapshotCount++;
                        continue;
                    }
                }
                else
                {
                    rider = Register(id, RiderOrigin.Remote);
                }

                RiderSnapshot tagged = received.WithFlags((received.Flags & ~RiderSnapshotFlags.OriginMask) | RiderSnapshotFlags.Remote);
                if (_interpolator.Push(tagged))
                {
                    if (rider.LastSnapshot.RiderId.Length == 0 || tagged.TimeMs >= rider.LastSnapshot.TimeMs)
                    {
                        rider.LastSnapshot = tagged;
                    }

                    rider.LastUpdateMs = now;
                }
            }
        }

        private void RemoveVanishedLocalRiders()
        {
            _scratch.Clear();
            foreach (SessionRider rider in _riders.Values)
            {
                if (rider.Origin != RiderOrigin.Remote && !_seenThisTick.Contains(rider.RiderId))
                {
                    _scratch.Add(rider);
                }
            }

            for (int i = 0; i < _scratch.Count; i++)
            {
                Unregister(_scratch[i]);
            }
        }

        private void ExpireRemoteRiders(long now)
        {
            _scratch.Clear();
            foreach (SessionRider rider in _riders.Values)
            {
                if (rider.Origin == RiderOrigin.Remote && now - rider.LastUpdateMs > _options.RemoteTimeoutMs)
                {
                    _scratch.Add(rider);
                }
            }

            for (int i = 0; i < _scratch.Count; i++)
            {
                Unregister(_scratch[i]);
            }
        }

        private SessionRider Register(string id, RiderOrigin origin)
        {
            var rider = new SessionRider(id, origin, _registrations++);
            _riders.Add(id, rider);
            _orderedRiders.Add(rider);
            _orderDirty = true;
            return rider;
        }

        private void Unregister(SessionRider rider)
        {
            _riders.Remove(rider.RiderId);
            _orderedRiders.Remove(rider);
            _interpolator.Remove(rider.RiderId);
        }

        private void EnsureOrder()
        {
            if (_orderDirty)
            {
                _orderedRiders.Sort(CompareRiders);
                _orderDirty = false;
            }
        }
    }
}
