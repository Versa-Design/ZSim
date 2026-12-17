#nullable enable

namespace ZSim.Core.Workouts
{
    /// <summary>The shelves of the Workouts panel; <see cref="WorkoutLibrary.CategoryOf"/> files each workout.</summary>
    public enum WorkoutCategory
    {
        /// <summary>A workout on no shelf of its own (the free ride): listed under ALL only.</summary>
        Other = 0,

        Endurance = 1,

        Tempo = 2,

        SweetSpot = 3,

        Threshold = 4,

        Vo2Max = 5,

        /// <summary>Sprints and anaerobic efforts.</summary>
        Sprint = 6,

        Recovery = 7,

        /// <summary>The FTP tests.</summary>
        Tests = 8,

        /// <summary>The rider's own .zwo files.</summary>
        Imported = 9,
    }
}
