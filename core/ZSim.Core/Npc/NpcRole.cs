#nullable enable
namespace ZSim.Core.Npc
{
    /// <summary>What an NPC is in the ride for.</summary>
    public enum NpcRole
    {
        /// <summary>Holds a target W/kg for the player to ride with; may carry a rubber band (pace-partner rides).</summary>
        Pacer = 0,

        /// <summary>Rides in the player's group and keeps it together (group rides, pacer groups).</summary>
        Companion = 1,

        /// <summary>Races: sits in, attacks, chases, leads out and sprints (instant races).</summary>
        Racer = 2,

        /// <summary>Rides its own pace through the world (free ride traffic).</summary>
        Traffic = 3,
    }
}
