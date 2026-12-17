#nullable enable
using ZSim.Core.Npc;
using ZSim.Core.Physics;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// One rider in the engine's world, the player or an NPC: its dynamics, where it is (route, unwrapped route distance,
    /// lane) and what it did in the last tick. Mutable fields for the engine's hot loop.
    /// </summary>
    /// <remarks>
    /// The route distance is "unwrapped": it grows without bound on a circuit (<see cref="RouteContext.Locate"/> wraps it
    /// into a route position), so gaps between riders on the same route are plain differences. It is
    /// <see cref="RouteBaseM"/> + the distance the dynamics travelled, so moving a rider (a junction, traffic streaming)
    /// only changes the base.
    /// </remarks>
    internal sealed class RideBody
    {
        public RideBody(int index, string id, string name, bool isPlayer, RiderDynamics dynamics, NpcRider? npc, bool isTraffic)
        {
            Index = index;
            Id = id;
            Name = name;
            IsPlayer = isPlayer;
            Dynamics = dynamics;
            Npc = npc;
            IsTraffic = isTraffic;
        }

        public int Index { get; }

        public string Id { get; }

        public string Name { get; }

        public bool IsPlayer { get; }

        public bool IsTraffic { get; }

        /// <summary>A further human rider of a split-screen ride (RideGuestSetup).</summary>
        public bool IsGuest;

        /// <summary>The player or a guest: somebody pedalling a bike.</summary>
        public bool IsHuman
        {
            get { return IsPlayer || IsGuest; }
        }

        /// <summary>A human rider's own line, which it returns to when it is not on a wheel (split-screen rides), m.</summary>
        public double HomeLaneM;

        public RiderDynamics Dynamics { get; }

        public NpcRider? Npc { get; }

        public RouteContext Route = null!;

        public double RouteBaseM;

        public double RouteDistanceM;

        public double PrevRouteDistanceM;

        public double PositionS;

        public double PrevPositionS;

        public int LapIndex;

        public int PrevLapIndex;

        public double LaneM;

        public double TargetLaneM;

        /// <summary>Pedal power applied in the last tick, W.</summary>
        public double PowerW;

        /// <summary>Pedal power of the last 3 s of riding (150 ticks), for the riders-nearby panel.</summary>
        public readonly PowerWindow Power3s = new PowerWindow(150);

        /// <summary>Draft saving applied in the last tick.</summary>
        public double DraftSaving;

        public RacerTactic Tactic;

        /// <summary>Unwrapped distance of the finish line (a race, a route's last lap), or +infinity.</summary>
        public double FinishRouteDistanceM = double.PositiveInfinity;

        /// <summary>Unwrapped distance of the race start line (race distance = route distance - this).</summary>
        public double StartLineRouteDistanceM;

        public bool Finished;

        /// <summary>Ride time at the finish line, s; NaN until finished.</summary>
        public double FinishTimeS = double.NaN;

        /// <summary>Stopped at the end of a point-to-point road: no more physics.</summary>
        public bool AtRouteEnd;

        /// <summary>Position in the leader-first order of the last tick.</summary>
        public int OrderIndex;

        public RideNpc? View;

        /// <summary>
        /// A traffic rider on another road than its anchor's: the distance its dynamics had ridden when that was first seen
        /// (it rejoins the anchor's road some way further on, out of sight); NaN while on the same road.
        /// </summary>
        public double OffRoadFromM = double.NaN;
    }
}
