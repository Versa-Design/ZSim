#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// The personality scalars of an NPC, each in [0, 1] (<c>personality</c>).
    /// </summary>
    public readonly struct NpcTraits : IEquatable<NpcTraits>
    {
        public NpcTraits(
            double steadiness,
            double aggression,
            double draftSeeking,
            double climber,
            double sprinter,
            double sociability,
            double fatigueResistance)
        {
            Steadiness = Check(steadiness, nameof(steadiness));
            Aggression = Check(aggression, nameof(aggression));
            DraftSeeking = Check(draftSeeking, nameof(draftSeeking));
            Climber = Check(climber, nameof(climber));
            Sprinter = Check(sprinter, nameof(sprinter));
            Sociability = Check(sociability, nameof(sociability));
            FatigueResistance = Check(fatigueResistance, nameof(fatigueResistance));
        }

        /// <summary>Every scalar at 0.5.</summary>
        public static NpcTraits Neutral
        {
            get { return new NpcTraits(0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5); }
        }

        /// <summary>How even the rider's power is: the power noise amplitude is proportional to 1 - steadiness.</summary>
        public double Steadiness { get; }

        /// <summary>Attack probability, sprint launch distance, chase and lead-out eagerness.</summary>
        public double Aggression { get; }

        /// <summary>Tendency to tuck in behind the nearest wheel.</summary>
        public double DraftSeeking { get; }

        /// <summary>Extra effort on climbs and attacks on gradients.</summary>
        public double Climber { get; }

        /// <summary>Sprint contest probability, sprint power and peak power.</summary>
        public double Sprinter { get; }

        /// <summary>Riding alongside others (companions and traffic) and the width of the group's gap band.</summary>
        public double Sociability { get; }

        /// <summary>W' recovery rate and how deep into W' the rider keeps attacking.</summary>
        public double FatigueResistance { get; }

        public static bool operator ==(NpcTraits left, NpcTraits right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(NpcTraits left, NpcTraits right)
        {
            return !left.Equals(right);
        }

        public bool Equals(NpcTraits other)
        {
            return Steadiness.Equals(other.Steadiness)
                && Aggression.Equals(other.Aggression)
                && DraftSeeking.Equals(other.DraftSeeking)
                && Climber.Equals(other.Climber)
                && Sprinter.Equals(other.Sprinter)
                && Sociability.Equals(other.Sociability)
                && FatigueResistance.Equals(other.FatigueResistance);
        }

        public override bool Equals(object? obj)
        {
            return obj is NpcTraits other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Steadiness, Aggression, DraftSeeking, Climber, Sprinter, Sociability, FatigueResistance);
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "steadiness {0:0.##}, aggression {1:0.##}, draft {2:0.##}, climber {3:0.##}, sprinter {4:0.##}, sociability {5:0.##}, fatigue resistance {6:0.##}",
                Steadiness,
                Aggression,
                DraftSeeking,
                Climber,
                Sprinter,
                Sociability,
                FatigueResistance);
        }

        private static double Check(double value, string name)
        {
            if (!(value >= 0.0 && value <= 1.0))
            {
                throw new ArgumentOutOfRangeException(name, value, name + " must be in [0, 1].");
            }

            return value;
        }
    }
}
