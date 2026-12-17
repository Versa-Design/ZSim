#nullable enable
using System;

namespace ZSim.Core.Workouts
{
    /// <summary>
    /// Thrown when a workout file cannot be used: a .zwo that is not well-formed XML, has an unknown block or a missing or
    /// out-of-range attribute. The message names the element and the line.
    /// </summary>
    public sealed class WorkoutFormatException : Exception
    {
        public WorkoutFormatException(string message)
            : base(message)
        {
        }

        public WorkoutFormatException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
