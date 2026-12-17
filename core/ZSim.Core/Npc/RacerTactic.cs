#nullable enable
namespace ZSim.Core.Npc
{
    /// <summary>States of a racer's tactic machine. Riders in other roles stay in <see cref="SitIn"/>.</summary>
    public enum RacerTactic
    {
        /// <summary>Riding in the group at a sustainable pace, on a wheel when possible.</summary>
        SitIn = 0,

        /// <summary>A planned high effort to break away, ended by its duration or by a draining W'.</summary>
        Attack = 1,

        /// <summary>Closing a gap to the rider ahead.</summary>
        Chase = 2,

        /// <summary>Raising the pace on the approach to a sprint.</summary>
        LeadOut = 3,

        /// <summary>All-out to the end of a sprint or finish segment.</summary>
        Sprint = 4,
    }
}
