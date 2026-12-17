#nullable enable
using UnityEngine;
using ZSim.Core.Ride;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Split
{
    /// <summary>
    /// One rider of a split-screen ride as the ride scene holds it: the seat (bike, name, colour), the avatar in the
    /// world, the buffer its bike's telemetry goes through, and its state after the last engine step for the pane HUD.
    /// </summary>
    public sealed class SplitRider
    {
        public SplitRider(LocalSeat seat, Transform root, DemoRiderAvatar? avatar, PlayerTelemetryBuffer telemetry)
        {
            Seat = seat;
            Root = root;
            Avatar = avatar;
            Telemetry = telemetry;
        }

        public LocalSeat Seat { get; }

        public IBikeDevice Bike => Seat.Bike;

        public Transform Root { get; }

        public DemoRiderAvatar? Avatar { get; }

        public PlayerTelemetryBuffer Telemetry { get; }

        /// <summary>The rider's state after the last engine step.</summary>
        public RidePlayerState State { get; set; }

        /// <summary>Place among the riders of the ride, 1 for the leader.</summary>
        public int Rank { get; set; } = 1;

        /// <summary>Distance behind the leading rider, m (0 for the leader).</summary>
        public double GapToLeaderM { get; set; }

        public bool HasFinished { get; set; }

        /// <summary>Ride time at the finish line, s; NaN until finished.</summary>
        public double FinishTimeS { get; set; } = double.NaN;

        /// <summary>The avatar's lean into the bend, degrees (presentation).</summary>
        public float LeanDeg { get; set; }

        /// <summary>The rider's boosts after the last engine step: the one held and the ones running.</summary>
        public RideBoostState Boost { get; set; }

        /// <summary>Distance to the finish line, m; NaN while the ride has none.</summary>
        public double ToFinishM { get; set; } = double.NaN;

        /// <summary>Until this <see cref="Time.unscaledTime"/> the pane says the boost could not be used here (the Ballast off a descent).</summary>
        public float RefusedUntil { get; set; }

        /// <summary>The icon and ring everybody sees while one of the rider's boosts runs; null in a ride without boosts.</summary>
        public BoostAura? Aura { get; set; }

        /// <summary>Ride time at which a demo rider uses the boost it holds, s; negative while it holds none.</summary>
        public double AutoUseAtS { get; set; } = -1.0;
    }
}
