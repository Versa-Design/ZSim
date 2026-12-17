#nullable enable
using System.Collections.Generic;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// What an NPC brain needs to know for one tick: its own state, the route around it and the riders nearby.
    /// Filled by the ride engine (or a test world) from its own physics and route types, which the NPC layer does
    /// not depend on. The default value means: standing still on a flat road, alone, with an empty W' (so set
    /// <see cref="WPrimeBalanceJ"/>, or use <see cref="NpcRider"/>, which does).
    /// </summary>
    public struct NpcContext
    {
        /// <summary>Tick length in seconds; 0 means the default 20 ms.</summary>
        public double DeltaTimeS { get; set; }

        public double SpeedMps { get; set; }

        /// <summary>Distance <c>s</c> along the route, in metres.</summary>
        public double DistanceM { get; set; }

        /// <summary>Own lateral offset from the road centre line, in metres.</summary>
        public double LaneM { get; set; }

        /// <summary>Half the usable road width, in metres; 0 means the default 2.5 (lanes -2.5 to +2.5).</summary>
        public double LaneHalfWidthM { get; set; }

        /// <summary>Road grade under the rider, in percent.</summary>
        public double GradePercent { get; set; }

        /// <summary>The segments the rider is inside.</summary>
        public NpcSegmentFlags Segment { get; set; }

        /// <summary>Distance to the end of the sprint, KOM or finish segment the rider is in, in metres.</summary>
        public double SegmentRemainingM { get; set; }

        /// <summary>Distance to the start of the next sprint or finish segment ahead, in metres; 0 or less when there is none in sight.</summary>
        public double NextSprintDistanceM { get; set; }

        /// <summary>Current W' balance in joules, maintained by the caller with the power the rider actually rode.</summary>
        public double WPrimeBalanceJ { get; set; }

        /// <summary>True when a player is riding with this NPC; <see cref="PlayerGapM"/> is meaningful only then.</summary>
        public bool HasPlayer { get; set; }

        /// <summary>The player's distance along the route minus this rider's, in metres (positive: the player is ahead).</summary>
        public double PlayerGapM { get; set; }

        /// <summary>Riders nearby (the player included), in any order; null means none.</summary>
        public IReadOnlyList<NpcNeighbour>? Neighbours { get; set; }
    }
}
