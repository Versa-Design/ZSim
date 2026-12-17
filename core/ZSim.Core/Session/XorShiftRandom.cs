#nullable enable
using System;

namespace ZSim.Core.Session
{
    /// <summary>
    /// xorshift128+ generator (Vigna, shifts 23/18/5) seeded through SplitMix64, so every 64-bit seed, zero
    /// included, gives a well-mixed non-zero state. Small, fast, allocation-free and bit-identical on every
    /// platform: the deterministic random source of the core. Not for cryptography.
    /// </summary>
    public sealed class XorShiftRandom : IRandomSource
    {
        private const ulong GoldenGamma = 0x9E3779B97F4A7C15UL;
        private const ulong FnvOffset = 0xCBF29CE484222325UL;
        private const ulong FnvPrime = 0x00000100000001B3UL;

        private ulong _s0;
        private ulong _s1;

        public XorShiftRandom(ulong seed)
        {
            Seed = seed;
            ulong state = seed;
            _s0 = SplitMix64(ref state);
            _s1 = SplitMix64(ref state);
            if ((_s0 | _s1) == 0)
            {
                _s1 = GoldenGamma; // the all-zero state is the one state xorshift cannot leave
            }
        }

        /// <summary>The seed this generator was created with.</summary>
        public ulong Seed { get; }

        /// <summary>
        /// An independent stream for one consumer of a seeded session (an NPC, a transport endpoint, ...): the same
        /// (seed, stream) pair always gives the same sequence, and adding or removing other streams changes nothing.
        /// </summary>
        public static XorShiftRandom ForStream(ulong seed, ulong stream)
        {
            ulong state = stream ^ GoldenGamma;
            ulong mixedStream = SplitMix64(ref state);
            return new XorShiftRandom(seed ^ mixedStream);
        }

        /// <summary>As <see cref="ForStream(ulong, ulong)"/> with the stream named by a string (an NPC id, for example).</summary>
        public static XorShiftRandom ForStream(ulong seed, string streamName)
        {
            return ForStream(seed, StableHash(streamName));
        }

        /// <summary>
        /// 64-bit FNV-1a over the UTF-16 code units of <paramref name="text"/>. Unlike <see cref="string.GetHashCode()"/>,
        /// which .NET randomises per process, it is the same on every run and platform, so it can feed a seed.
        /// </summary>
        public static ulong StableHash(string text)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            ulong hash = FnvOffset;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= FnvPrime;
            }

            return hash;
        }

        public ulong NextUInt64()
        {
            ulong s1 = _s0;
            ulong s0 = _s1;
            ulong result = s0 + s1;
            _s0 = s0;
            s1 ^= s1 << 23;
            _s1 = s1 ^ s0 ^ (s1 >> 18) ^ (s0 >> 5);
            return result;
        }

        /// <summary>A child generator seeded from this one's next draw (consumes one draw).</summary>
        public XorShiftRandom Fork()
        {
            return new XorShiftRandom(NextUInt64());
        }

        internal static ulong SplitMix64(ref ulong state)
        {
            state += GoldenGamma;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
