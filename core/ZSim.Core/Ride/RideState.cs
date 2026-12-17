#nullable enable
namespace ZSim.Core.Ride
{
    /// <summary>
    /// The ride state machine: the 3-2-1 countdown starts once the rider has pedalled for
    /// 2 s, then Riding, AutoPaused after 5 s without power (and back on the next pedal stroke), the pause menu, Finished.
    /// </summary>
    public enum RideState
    {
        /// <summary>Set up and waiting for the rider to pedal (cadence above 0 for <see cref="RideSetup.CadenceStartHoldS"/>).</summary>
        WaitingForRider = 0,

        /// <summary>3-2-1: nobody moves yet (the start pen of a race).</summary>
        Countdown = 1,

        /// <summary>The ride clock runs; every rider moves.</summary>
        Riding = 2,

        /// <summary>
        /// No power for <see cref="RideSetup.AutoPauseDelayS"/>: the moving time, the recorder and the workout stop while the
        /// world keeps moving (the avatar coasts, NPCs ride on); the next pedal stroke resumes.
        /// </summary>
        AutoPaused = 3,

        /// <summary>The pause menu: everything stops until <see cref="RideEngine.Resume"/>.</summary>
        Paused = 4,

        /// <summary>The ride is over; <see cref="RideEngine.BuildResult"/> gives the files and the results.</summary>
        Finished = 5,
    }

    /// <summary>Why a ride finished.</summary>
    public enum RideFinishReason
    {
        /// <summary>Not finished yet.</summary>
        None = 0,

        /// <summary>The player reached the end of the road or the finish line (the last lap of a loop, the race finish).</summary>
        RouteEnd = 1,

        /// <summary>The rider ended the ride (pause menu "end", or <see cref="RideEngine.Stop"/>).</summary>
        UserStop = 2,

        /// <summary>The workout ran to its end.</summary>
        WorkoutComplete = 3,

        /// <summary>The ramp test ended because the rider could no longer hold the target.</summary>
        TestEnded = 4,

        /// <summary>A race with a goal was cut off after the first finisher; riders still on the road rank by distance.</summary>
        CutOff = 5,
    }
}
