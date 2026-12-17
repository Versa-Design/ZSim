#nullable enable
using System;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// What happened during one <see cref="RideEngine.Step"/> (all the ticks it ran), as bits so that reporting them never
    /// allocates. The details are on the engine (<see cref="RideEngine.SegmentResults"/>, <see cref="RideEngine.LapResults"/>,
    /// <see cref="RideEngine.LastWorkoutCue"/>, ...).
    /// </summary>
    [Flags]
    public enum RideEvents
    {
        None = 0,

        /// <summary>The <see cref="RideState"/> changed at least once.</summary>
        StateChanged = 1 << 0,

        /// <summary>The rider pedalled long enough: the 3-2-1 started.</summary>
        CountdownStarted = 1 << 1,

        /// <summary>Go: the ride clock started.</summary>
        Started = 1 << 2,

        AutoPaused = 1 << 3,

        /// <summary>The ride left an automatic or manual pause.</summary>
        Resumed = 1 << 4,

        Finished = 1 << 5,

        /// <summary>The player crossed the lap line of a loop (<see cref="RideEngine.LapResults"/>).</summary>
        LapCompleted = 1 << 6,

        SegmentEntered = 1 << 7,

        /// <summary>The player left a segment (<see cref="RideEngine.SegmentResults"/>).</summary>
        SegmentCompleted = 1 << 8,

        /// <summary>A segment or route time beat the stored personal best.</summary>
        PersonalBest = 1 << 9,

        /// <summary>A junction came within the prompt distance (150 m) ahead of the player.</summary>
        JunctionAhead = 1 << 10,

        /// <summary>The player passed a junction (<see cref="RideEngine.LastJunctionResolution"/>).</summary>
        JunctionPassed = 1 << 11,

        /// <summary>The player joined another route at a junction.</summary>
        RouteChanged = 1 << 12,

        /// <summary>A workout interval began (its ERG target or SIM block applied).</summary>
        IntervalStarted = 1 << 13,

        /// <summary>A workout text message is due (<see cref="RideEngine.LastWorkoutCue"/>).</summary>
        WorkoutCue = 1 << 14,

        /// <summary>At least one trainer command was queued for the device layer.</summary>
        TrainerCommand = 1 << 15,

        /// <summary>The session host published a round of snapshots (10 Hz).</summary>
        SnapshotsPublished = 1 << 16,

        /// <summary>An NPC crossed the race finish line.</summary>
        RiderFinished = 1 << 17,

        /// <summary>A 1 Hz recorder sample was taken.</summary>
        Sampled = 1 << 18,

        /// <summary>A human rider got a boost at a gate (<see cref="RideEngine.HumanBoost"/>).</summary>
        BoostPickedUp = 1 << 19,

        /// <summary>A human rider's boost started (<see cref="RideEngine.ActivateBoost"/>).</summary>
        BoostStarted = 1 << 20,

        /// <summary>A running boost ran out.</summary>
        BoostEnded = 1 << 21,

        /// <summary>The time of a time race is up: the finish line now stands ahead of the leader (<see cref="RideEngine.RaceLineDistanceM"/>).</summary>
        RaceTimeUp = 1 << 22,

        /// <summary>In a race the player crossed a sprint or KOM line (<see cref="RideEngine.LastPlayerRaceLine"/>).</summary>
        RaceLine = 1 << 23,

        /// <summary>A time-trial split was taken (<see cref="RideEngine.Splits"/>).</summary>
        Split = 1 << 24,
    }

    /// <summary>What one <see cref="RideEngine.Step"/> did.</summary>
    public readonly struct RideStepResult
    {
        public RideStepResult(int ticks, RideEvents events, RideState state, long timeMs)
        {
            Ticks = ticks;
            Events = events;
            State = state;
            TimeMs = timeMs;
        }

        /// <summary>Fixed 20 ms ticks run by the call (0 when the clock has not moved a whole tick since the last one).</summary>
        public int Ticks { get; }

        public RideEvents Events { get; }

        /// <summary>The state after the call.</summary>
        public RideState State { get; }

        /// <summary>Clock time the simulation has reached, ms.</summary>
        public long TimeMs { get; }

        /// <summary>True when any of <paramref name="events"/> happened.</summary>
        public bool Has(RideEvents events)
        {
            return (Events & events) != 0;
        }
    }
}
