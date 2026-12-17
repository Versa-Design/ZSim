#nullable enable
using ZSim.Core.Npc;

namespace ZSim.Core.Ride
{
    /// <summary>A read-only view of one NPC of the ride (riders-nearby panel, NPC lab, tests).</summary>
    public sealed class RideNpc
    {
        private readonly RideBody body;

        internal RideNpc(RideBody body)
        {
            this.body = body;
        }

        public string Id
        {
            get { return body.Id; }
        }

        public NpcPersonality Personality
        {
            get { return body.Npc!.Personality; }
        }

        /// <summary>The brain and W' balance driving the rider.</summary>
        public NpcRider Rider
        {
            get { return body.Npc!; }
        }

        public bool IsTraffic
        {
            get { return body.IsTraffic; }
        }

        public string RouteId
        {
            get { return body.Route.Id; }
        }

        /// <summary>Position on the route, m (wrapped every lap of a circuit).</summary>
        public double PositionS
        {
            get { return body.PositionS; }
        }

        /// <summary>Unwrapped route distance, m: comparable with the player's <see cref="RidePlayerState.RouteDistanceM"/> on the same route.</summary>
        public double RouteDistanceM
        {
            get { return body.RouteDistanceM; }
        }

        public double LaneM
        {
            get { return body.LaneM; }
        }

        public double SpeedMps
        {
            get { return body.Dynamics.SpeedMps; }
        }

        public double PowerW
        {
            get { return body.PowerW; }
        }

        public double DraftSaving
        {
            get { return body.DraftSaving; }
        }

        /// <summary>Mean pedal power of the last 3 s of riding, W.</summary>
        public double Power3sW
        {
            get { return body.Power3s.MeanW; }
        }

        public RacerTactic Tactic
        {
            get { return body.Tactic; }
        }

        /// <summary>Crossed the race finish line.</summary>
        public bool HasFinished
        {
            get { return body.Finished; }
        }

        /// <summary>Ride time at the finish line, s; NaN until finished.</summary>
        public double FinishTimeS
        {
            get { return body.FinishTimeS; }
        }

        /// <summary>Stopped at the end of a point-to-point road.</summary>
        public bool AtRouteEnd
        {
            get { return body.AtRouteEnd; }
        }

        public override string ToString()
        {
            return body.Id + " @ " + body.PositionS.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m";
        }
    }
}
