#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Session
{
    /// <summary>
    /// The in-process "network" behind <see cref="InProcessSessionTransport"/> endpoints: a snapshot sent by one
    /// endpoint is encoded with <see cref="RiderSnapshotCodec"/> and delivered to every other endpoint joined to the
    /// same session (and to the sender itself when it was created as a loopback), through a per-endpoint
    /// <see cref="DelayLine{T}"/> with the hub's <see cref="Conditions"/>. Each endpoint draws from its own random
    /// stream derived from the hub seed, so a test with latency, jitter and loss replays exactly.
    /// </summary>
    public sealed class InProcessSessionHub
    {
        private readonly List<InProcessSessionTransport> _endpoints = new List<InProcessSessionTransport>();
        private readonly IClock _clock;
        private readonly ulong _seed;

        public InProcessSessionHub(IClock clock, NetworkConditions conditions = default, ulong seed = 1)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Conditions = conditions;
            _seed = seed;
        }

        /// <summary>Link conditions applied to snapshots sent from now on.</summary>
        public NetworkConditions Conditions { get; set; }

        public IClock Clock
        {
            get { return _clock; }
        }

        /// <summary>Creates an endpoint; with <paramref name="loopback"/> it also receives what it sends.</summary>
        public InProcessSessionTransport CreateEndpoint(bool loopback = false)
        {
            var endpoint = new InProcessSessionTransport(this, XorShiftRandom.ForStream(_seed, (ulong)_endpoints.Count), loopback);
            _endpoints.Add(endpoint);
            return endpoint;
        }

        internal void Deliver(InProcessSessionTransport sender, byte[] frame)
        {
            long now = _clock.NowMs;
            for (int i = 0; i < _endpoints.Count; i++)
            {
                InProcessSessionTransport endpoint = _endpoints[i];
                if (!endpoint.IsJoined || endpoint.Session != sender.Session)
                {
                    continue;
                }

                if (ReferenceEquals(endpoint, sender) && !sender.IsLoopback)
                {
                    continue;
                }

                endpoint.Accept(frame, now, Conditions);
            }
        }
    }
}
