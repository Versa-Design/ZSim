#nullable enable

namespace ZSim.Core.Routes.Generation
{
    /// <summary>
    /// The random source of the path generator: SplitMix64. It is spelled out here instead of using
    /// <c>System.Random</c> because the sequence for a given seed must be identical on .NET, Mono and IL2CPP,
    /// which is what "same input, same world" depends on.
    /// </summary>
    internal sealed class PathRandom
    {
        private ulong _state;

        public PathRandom(int seed)
        {
            unchecked
            {
                _state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL;
            }
        }

        public ulong NextUInt64()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                ulong z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>A uniform number in [0, 1) with 53 random bits.</summary>
        public double NextDouble()
        {
            return (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);
        }

        /// <summary>A uniform number in [min, max).</summary>
        public double Range(double min, double max)
        {
            return min + ((max - min) * NextDouble());
        }

        public bool NextBool()
        {
            return (NextUInt64() >> 63) != 0UL;
        }
    }
}
