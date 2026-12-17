#nullable enable
using System.Globalization;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// Another rider as an NPC brain sees it, relative to itself: the input of the positional controller (draft
    /// seeking, gap keeping, overtaking, riding alongside) and of the race tactics (gaps to chase).
    /// </summary>
    public readonly struct NpcNeighbour
    {
        public NpcNeighbour(double gapM, double lateralM, double speedMps, bool isPlayer)
        {
            GapM = gapM;
            LateralM = lateralM;
            SpeedMps = speedMps;
            IsPlayer = isPlayer;
        }

        /// <summary>The neighbour's distance along the route minus this rider's, in metres: positive when it is ahead.</summary>
        public double GapM { get; }

        /// <summary>The neighbour's lane offset minus this rider's, in metres (same axis as the lane offset).</summary>
        public double LateralM { get; }

        public double SpeedMps { get; }

        public bool IsPlayer { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "gap {0:0.0} m, lateral {1:0.0} m, {2:0.0} m/s{3}", GapM, LateralM, SpeedMps, IsPlayer ? ", player" : string.Empty);
        }
    }
}
