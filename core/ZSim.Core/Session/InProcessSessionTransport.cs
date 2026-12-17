#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ZSim.Core.Session
{
    /// <summary>
    /// The v1 <see cref="ISessionTransport"/>: an endpoint of an <see cref="InProcessSessionHub"/>.
    /// Snapshots travel as encoded frames, so the codec is exercised on every send, and arrive after the hub's
    /// simulated latency and jitter unless lost. <see cref="CreateLoopback"/> gives a single endpoint that receives
    /// its own snapshots, the simplest way to put a session host on both ends of a link in a test.
    /// </summary>
    public sealed class InProcessSessionTransport : ISessionTransport
    {
        private readonly InProcessSessionHub _hub;
        private readonly DelayLine<byte[]> _line;
        private readonly List<RiderSnapshot> _received = new List<RiderSnapshot>();

        internal InProcessSessionTransport(InProcessSessionHub hub, IRandomSource random, bool loopback)
        {
            _hub = hub;
            _line = new DelayLine<byte[]>(random);
            IsLoopback = loopback;
        }

        /// <summary>True when this endpoint receives the snapshots it sends.</summary>
        public bool IsLoopback { get; }

        public bool IsJoined { get; private set; }

        /// <summary>The joined session; meaningful only when <see cref="IsJoined"/>.</summary>
        public SessionId Session { get; private set; }

        public long SentCount { get; private set; }

        public long ReceivedCount { get; private set; }

        /// <summary>Snapshots addressed to this endpoint that the simulated link lost.</summary>
        public long LostCount
        {
            get { return _line.DroppedCount; }
        }

        /// <summary>Frames that arrived but did not decode (always 0 unless the codec is broken).</summary>
        public long CorruptCount { get; private set; }

        /// <summary>Snapshots in flight towards this endpoint.</summary>
        public int InFlightCount
        {
            get { return _line.Count; }
        }

        /// <summary>A hub with one loopback endpoint, joined to nothing yet.</summary>
        public static InProcessSessionTransport CreateLoopback(IClock clock, NetworkConditions conditions = default, ulong seed = 1)
        {
            return new InProcessSessionHub(clock, conditions, seed).CreateEndpoint(loopback: true);
        }

        public Task JoinAsync(SessionId id)
        {
            if (id.Value.Length == 0)
            {
                throw new ArgumentException("A session id cannot be empty.", nameof(id));
            }

            if (!IsJoined || Session != id)
            {
                _line.Clear();
            }

            Session = id;
            IsJoined = true;
            return Task.CompletedTask;
        }

        /// <summary>Leaves the session; snapshots in flight towards this endpoint are discarded.</summary>
        public void Leave()
        {
            IsJoined = false;
            _line.Clear();
        }

        public void Send(RiderSnapshot snapshot)
        {
            if (!IsJoined)
            {
                throw new InvalidOperationException("Join a session before sending.");
            }

            byte[] frame = RiderSnapshotCodec.Encode(snapshot);
            SentCount++;
            _hub.Deliver(this, frame);
        }

        public IEnumerable<RiderSnapshot> Receive()
        {
            _received.Clear();
            if (!IsJoined)
            {
                return _received;
            }

            long now = _hub.Clock.NowMs;
            while (_line.TryDequeue(now, out byte[]? frame))
            {
                if (RiderSnapshotCodec.TryDecode(frame, out RiderSnapshot snapshot))
                {
                    _received.Add(snapshot);
                    ReceivedCount++;
                }
                else
                {
                    CorruptCount++;
                }
            }

            return _received;
        }

        internal void Accept(byte[] frame, long nowMs, NetworkConditions conditions)
        {
            _line.Conditions = conditions;
            _line.Enqueue(frame, nowMs);
        }
    }
}
