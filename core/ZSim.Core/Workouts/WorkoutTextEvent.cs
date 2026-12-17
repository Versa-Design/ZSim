#nullable enable
using System;

namespace ZSim.Core.Workouts
{
    /// <summary>
    /// A message shown at a moment of a workout block (the .zwo <c>textevent</c>). <see cref="OffsetS"/> counts from the start
    /// of the block it belongs to; for an intervals block that is the start of the whole set, not of one repeat.
    /// </summary>
    public sealed class WorkoutTextEvent
    {
        /// <summary>How long a message stays on screen when the file does not say, in seconds.</summary>
        public const double DefaultDisplayS = 10.0;

        public WorkoutTextEvent(double offsetS, string message, double displayDurationS = DefaultDisplayS)
        {
            if (double.IsNaN(offsetS) || double.IsInfinity(offsetS) || offsetS < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(offsetS), "A text event offset must be a finite number of seconds, 0 or more.");
            }

            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                throw new ArgumentException("A text event needs a message.", nameof(message));
            }

            if (!(displayDurationS > 0.0) || double.IsInfinity(displayDurationS))
            {
                throw new ArgumentOutOfRangeException(nameof(displayDurationS), "A text event must stay on screen for a positive time.");
            }

            OffsetS = offsetS;
            Message = message;
            DisplayDurationS = displayDurationS;
        }

        /// <summary>Seconds after the start of the block.</summary>
        public double OffsetS { get; }

        public string Message { get; }

        /// <summary>Seconds the message stays on screen.</summary>
        public double DisplayDurationS { get; }
    }
}
