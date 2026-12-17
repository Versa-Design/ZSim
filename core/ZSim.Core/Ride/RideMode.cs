#nullable enable
namespace ZSim.Core.Ride
{
    /// <summary>
    /// The ride modes that the engine runs without UI. Showroom (no bike) needs no mode here, and the
    /// Climbs mode is a <see cref="Route"/> ride on an Any-Route climb.
    /// </summary>
    public enum RideMode
    {
        /// <summary>Ride the world: turn at junctions, optional traffic NPCs; ends at the end of a point-to-point road or on stop.</summary>
        FreeRide = 0,

        /// <summary>A curated route: finishes at its end, or after <see cref="RideSetup.Laps"/> laps of a loop; per-route PB.</summary>
        Route = 1,

        /// <summary>Ride with a pacer at a chosen W/kg and its companion group; the pacer's rubber band keeps the player close.</summary>
        PacePartner = 2,

        /// <summary>A structured workout: the session drives ERG targets; SIM blocks (and "ERG off") ride the route at flat grade.</summary>
        Workout = 3,

        /// <summary>The 20-minute FTP test of the library: FTP = 0.95 x the best 20-minute power (FtpTestProtocols).</summary>
        FtpTest = 4,

        /// <summary>The ramp test of the library: +20 W per minute in ERG until failure, FTP = 0.75 x the best minute.</summary>
        RampTest = 5,

        /// <summary>An instant race against a generated NPC field: start pen with countdown, results order at the finish.</summary>
        Race = 6,

        /// <summary>Solo, no draft, split times (laps and segments); a ghost can ride along.</summary>
        TimeTrial = 7,

        /// <summary>Ride the route by the physics while the bike holds an ERG target (Watt Lock).</summary>
        WattLock = 8,

        /// <summary>Ride a route against a recorded trace replayed as a translucent rider (<see cref="RideSetup.Ghost"/>).</summary>
        Ghost = 9,
    }

    /// <summary>The ride mode ids written in summary.json and the history index.</summary>
    public static class RideModeIds
    {
        private static readonly string[] Ids =
        {
            "free_ride", "route", "pace_partner", "workout", "ftp_test", "ramp_test", "race", "time_trial", "watt_lock", "ghost",
        };

        public static string ToId(RideMode mode)
        {
            int index = (int)mode;
            return index >= 0 && index < Ids.Length ? Ids[index] : "free_ride";
        }

        /// <summary>The mode of an id; false for an unknown one (a newer file).</summary>
        public static bool TryParse(string? id, out RideMode mode)
        {
            for (int i = 0; i < Ids.Length; i++)
            {
                if (Ids[i] == id)
                {
                    mode = (RideMode)i;
                    return true;
                }
            }

            mode = RideMode.FreeRide;
            return false;
        }
    }
}
