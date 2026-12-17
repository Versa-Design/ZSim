#nullable enable
using System;

namespace ZSim.Core.Npc
{
    /// <summary>The route segments an NPC is currently inside (the finish counts as a sprint).</summary>
    [Flags]
    public enum NpcSegmentFlags
    {
        None = 0,

        /// <summary>A sprint segment: sprinters contest it, launching at a distance set by their aggression.</summary>
        Sprint = 1,

        /// <summary>A KOM (climb) segment: climbers push harder and attack more.</summary>
        Kom = 2,

        /// <summary>The run-in to the finish of a race or route: every racer sprints for it.</summary>
        Finish = 4,
    }
}
