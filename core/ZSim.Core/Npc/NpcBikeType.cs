#nullable enable
namespace ZSim.Core.Npc
{
    /// <summary>
    /// Frame family of an NPC's bike (<c>bikeType</c>); the physics maps it to a CdA base and
    /// a tyre class, and time-trial bikes get no draft. CSV names: road, aero, tt, gravel, mtb, classic.
    /// </summary>
    public enum NpcBikeType
    {
        Road = 0,
        Aero = 1,
        TimeTrial = 2,
        Gravel = 3,
        Mtb = 4,
        Classic = 5,
    }
}
