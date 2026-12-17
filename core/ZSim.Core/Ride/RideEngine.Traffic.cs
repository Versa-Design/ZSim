#nullable enable
using ZSim.Core.Routes;
using ZSim.Core.Session;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// Traffic over a road network: a traffic rider draws its own way at every fork, every way as likely, from
    /// the ride's seeded stream (the same seed and the same riding give the same turns); one that ends up on another road
    /// than the rider it streams around rides on for <see cref="TrafficRejoinAfterM"/> before it rejoins that rider's road
    /// at the edge of the traffic window, out of sight.
    /// </summary>
    public sealed partial class RideEngine
    {
        /// <summary>How far a traffic rider on another road rides on before it rejoins the rider's road, m.</summary>
        public const double TrafficRejoinAfterM = 400.0;

        private IRandomSource turnRandom = null!;

        /// <summary>A traffic rider's way at a fork: staying on its road or one of the branches, all equally likely.</summary>
        private string DrawTurn(RouteJunction junction)
        {
            int ways = 1 + junction.Branches.Count;
            int pick = turnRandom.NextInt(0, ways);
            return pick == 0 ? RouteJunction.ContinueId : junction.Branches[pick - 1].Route;
        }
    }
}
