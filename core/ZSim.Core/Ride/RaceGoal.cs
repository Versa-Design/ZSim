#nullable enable
using System;

namespace ZSim.Core.Ride
{
    /// <summary>What decides the finish of a ride with a <see cref="RaceGoal"/>.</summary>
    public enum RaceGoalKind
    {
        /// <summary>No goal: the ride ends as its mode and route say.</summary>
        None = 0,

        /// <summary>The finish line is a fixed distance from the start line.</summary>
        Distance = 1,

        /// <summary>When the time is up the finish line is put ahead of the leading rider.</summary>
        Time = 2,
    }

    /// <summary>
    /// A race over a chosen distance or time on any route (local split screen): a distance may
    /// span several laps of a loop and is capped at the end of a point-to-point road; a time ends with one finish line
    /// for everybody, <see cref="RideSetup.RaceRunInM"/> ahead of the leading human when the time is up.
    /// </summary>
    public readonly struct RaceGoal : IEquatable<RaceGoal>
    {
        private RaceGoal(RaceGoalKind kind, double distanceM, double durationS)
        {
            Kind = kind;
            DistanceM = distanceM;
            DurationS = durationS;
        }

        /// <summary>No goal.</summary>
        public static RaceGoal None
        {
            get { return default; }
        }

        public RaceGoalKind Kind { get; }

        /// <summary>The race distance from the start line, m (0 unless <see cref="RaceGoalKind.Distance"/>).</summary>
        public double DistanceM { get; }

        /// <summary>The race time, s (0 unless <see cref="RaceGoalKind.Time"/>).</summary>
        public double DurationS { get; }

        /// <summary>A race to a line <paramref name="distanceM"/> from the start.</summary>
        public static RaceGoal Distance(double distanceM)
        {
            if (!(distanceM > 0.0) || double.IsInfinity(distanceM))
            {
                throw new ArgumentOutOfRangeException(nameof(distanceM), distanceM, "The race distance must be a finite number of metres above 0.");
            }

            return new RaceGoal(RaceGoalKind.Distance, distanceM, 0.0);
        }

        /// <summary>A race of <paramref name="durationS"/> seconds, then to the line set ahead of the leader.</summary>
        public static RaceGoal Time(double durationS)
        {
            if (!(durationS > 0.0) || double.IsInfinity(durationS))
            {
                throw new ArgumentOutOfRangeException(nameof(durationS), durationS, "The race time must be a finite number of seconds above 0.");
            }

            return new RaceGoal(RaceGoalKind.Time, 0.0, durationS);
        }

        public bool Equals(RaceGoal other)
        {
            return Kind == other.Kind && DistanceM == other.DistanceM && DurationS == other.DurationS;
        }

        public override bool Equals(object? obj)
        {
            return obj is RaceGoal other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (((int)Kind * 397) ^ DistanceM.GetHashCode()) * 397 ^ DurationS.GetHashCode();
            }
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case RaceGoalKind.Distance:
                    return (DistanceM / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km";
                case RaceGoalKind.Time:
                    return (DurationS / 60.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " min";
                default:
                    return "none";
            }
        }
    }
}
