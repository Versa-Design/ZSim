#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>Profile type <c>lap_trigger</c>: what ended a lap.</summary>
    public enum FitLapTrigger : byte
    {
        /// <summary>The rider or the application cut the lap (a workout interval boundary).</summary>
        Manual = 0,

        /// <summary>The lap ended at a marked position (here: the start or end of a segment).</summary>
        PositionMarked = 6,

        /// <summary>The lap ended because the session ended (the last lap of the ride).</summary>
        SessionEnd = 7,
    }
}
