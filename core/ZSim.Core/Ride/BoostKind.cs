#nullable enable
namespace ZSim.Core.Ride
{
    /// <summary>The boosts of the local split screen; the numbers are in <see cref="BoostConfig"/>.</summary>
    public enum BoostKind
    {
        None = 0,

        /// <summary>The rider weighs less for a while.</summary>
        Lightweight = 1,

        /// <summary>A stronger draft while on a wheel.</summary>
        Slipstream = 2,

        /// <summary>Less aerodynamic drag.</summary>
        Drs = 3,

        /// <summary>Heavier on a descent.</summary>
        Ballast = 4,

        /// <summary>A short burst of extra propulsion.</summary>
        Turbo = 5,
    }

    /// <summary>What <see cref="RideEngine.ActivateBoost"/> did.</summary>
    public enum BoostUse
    {
        /// <summary>The held boost is now running.</summary>
        Used = 0,

        /// <summary>The rider holds no boost.</summary>
        NothingHeld = 1,

        /// <summary>The boost cannot be used here (the Ballast off a descent, a finished rider, a ride not under way); it is kept.</summary>
        Refused = 2,
    }

    /// <summary>One human rider's boosts after the last tick: the one held and the seconds left of each one running.</summary>
    public readonly struct RideBoostState
    {
        internal RideBoostState(BoostKind held, double lightweightS, double slipstreamS, double drsS, double ballastS, double turboS, int pickups)
        {
            Held = held;
            LightweightLeftS = lightweightS;
            SlipstreamLeftS = slipstreamS;
            DrsLeftS = drsS;
            BallastLeftS = ballastS;
            TurboLeftS = turboS;
            Pickups = pickups;
        }

        /// <summary>The boost waiting to be used (<see cref="BoostKind.None"/>: the slot is empty).</summary>
        public BoostKind Held { get; }

        public double LightweightLeftS { get; }

        public double SlipstreamLeftS { get; }

        public double DrsLeftS { get; }

        public double BallastLeftS { get; }

        public double TurboLeftS { get; }

        /// <summary>Boosts this rider has picked up so far (it grows by one at each pickup: the cue for a toast).</summary>
        public int Pickups { get; }

        public bool AnyActive
        {
            get { return LightweightLeftS > 0.0 || SlipstreamLeftS > 0.0 || DrsLeftS > 0.0 || BallastLeftS > 0.0 || TurboLeftS > 0.0; }
        }

        /// <summary>Seconds left of <paramref name="kind"/> (0 when it is not running).</summary>
        public double LeftS(BoostKind kind)
        {
            switch (kind)
            {
                case BoostKind.Lightweight:
                    return LightweightLeftS;
                case BoostKind.Slipstream:
                    return SlipstreamLeftS;
                case BoostKind.Drs:
                    return DrsLeftS;
                case BoostKind.Ballast:
                    return BallastLeftS;
                case BoostKind.Turbo:
                    return TurboLeftS;
                default:
                    return 0.0;
            }
        }
    }
}
