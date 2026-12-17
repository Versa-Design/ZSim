#nullable enable
using System;
using ZSim.Core.Npc;

namespace ZSim.Core.Ride
{
    /// <summary>The riders-nearby panel.</summary>
    public sealed partial class RideEngine
    {
        /// <summary>Below this speed the time gap is taken at this speed, m/s (a stopped player would give infinite gaps).</summary>
        public const double NearbyMinSpeedMps = 1.0;

        private double[] nearbyKeys = Array.Empty<double>();
        private int[] nearbyIndex = Array.Empty<int>();

        /// <summary>
        /// Fills <paramref name="rows"/> with the player and the NPCs nearest to the player on the player's route (those
        /// with the smallest absolute gap; finished riders are left out), sorted by gap with the riders ahead first; the
        /// player is always one of the rows. Returns the number of rows filled: at most <c>rows.Length</c>, fewer when the
        /// ride has fewer riders. Allocates nothing after the first call.
        /// </summary>
        public int FillNearbyRiders(NearbyRider[] rows)
        {
            if (rows == null)
            {
                throw new ArgumentNullException(nameof(rows));
            }

            if (rows.Length == 0)
            {
                return 0;
            }

            if (nearbyKeys.Length < bodies.Length)
            {
                nearbyKeys = new double[bodies.Length];
                nearbyIndex = new int[bodies.Length];
            }

            int candidates = 0;
            for (int i = 1; i < npcEnd; i++)
            {
                RideBody body = bodies[i];
                if (body.Finished || body.Route != player.Route)
                {
                    continue;
                }

                nearbyKeys[candidates] = Math.Abs(body.RouteDistanceM - player.RouteDistanceM);
                nearbyIndex[candidates] = i;
                candidates++;
            }

            Array.Sort(nearbyKeys, nearbyIndex, 0, candidates);
            int others = Math.Min(candidates, rows.Length - 1);
            double speed = Math.Max(NearbyMinSpeedMps, player.Dynamics.SpeedMps);
            rows[0] = new NearbyRider(
                player.Id, player.Name, string.Empty, true, false, 0.0, 0.0,
                player.Power3s.MeanW / playerSetup.RiderMassKg, player.DraftSaving);
            for (int k = 0; k < others; k++)
            {
                RideBody body = bodies[nearbyIndex[k]];
                NpcPersonality personality = body.Npc!.Personality;
                double gapM = body.RouteDistanceM - player.RouteDistanceM;
                rows[k + 1] = new NearbyRider(
                    body.Id, body.Name, personality.Country, false, personality.Role == NpcRole.Pacer, gapM, gapM / speed,
                    body.Power3s.MeanW / personality.WeightKg, body.DraftSaving);
            }

            // By gap, ahead first (insertion sort: a handful of rows); the player sits at gap 0 among them.
            int count = others + 1;
            for (int i = 1; i < count; i++)
            {
                NearbyRider row = rows[i];
                int j = i - 1;
                while (j >= 0 && Ahead(row, rows[j]))
                {
                    rows[j + 1] = rows[j];
                    j--;
                }

                rows[j + 1] = row;
            }

            return count;
        }

        /// <summary>Further ahead; an NPC level with the player sorts ahead of the player.</summary>
        private static bool Ahead(in NearbyRider a, in NearbyRider b)
        {
            if (a.GapM != b.GapM)
            {
                return a.GapM > b.GapM;
            }

            return b.IsPlayer && !a.IsPlayer;
        }
    }
}
