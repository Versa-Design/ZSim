#nullable enable
using System;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// Coggan's seven power zones as percentages of FTP: 1 Active Recovery (up to 55 %), 2 Endurance (up to 75 %),
    /// 3 Tempo (up to 90 %), 4 Threshold (up to 105 %), 5 VO2 Max (up to 120 %), 6 Anaerobic Capacity (up to 150 %) and
    /// 7 Neuromuscular Power (above 150 %). Each upper bound belongs to its zone, and the bounds are whole watts: the
    /// percentage of FTP rounded down, as TrainingPeaks lists them.
    /// </summary>
    public static class PowerZones
    {
        public const int Count = 7;

        // Upper bound of zones 1-6 in percent of FTP; zone 7 has none.
        private static readonly int[] UpperPercent = { 55, 75, 90, 105, 120, 150 };

        private static readonly string[] Names =
        {
            "Active Recovery",
            "Endurance",
            "Tempo",
            "Threshold",
            "VO2 Max",
            "Anaerobic Capacity",
            "Neuromuscular Power",
        };

        public static string Name(int zone)
        {
            RequireZone(zone);
            return Names[zone - 1];
        }

        /// <summary>The upper bound of zones 1-6 in percent of FTP (55, 75, 90, 105, 120, 150).</summary>
        public static int UpperPercentOfFtp(int zone)
        {
            RequireZone(zone);
            if (zone == Count)
            {
                throw new ArgumentOutOfRangeException(nameof(zone), zone, "Zone 7 has no upper bound.");
            }

            return UpperPercent[zone - 1];
        }

        /// <summary>The highest whole watt that is still in the zone; <see cref="int.MaxValue"/> for zone 7.</summary>
        public static int UpperBoundW(int zone, int ftpW)
        {
            RequireZone(zone);
            RequireFtp(ftpW);
            return zone == Count ? int.MaxValue : (int)((long)ftpW * UpperPercent[zone - 1] / 100);
        }

        /// <summary>The lowest whole watt in the zone: 0 for zone 1, otherwise one above the upper bound of the zone below.</summary>
        public static int LowerBoundW(int zone, int ftpW)
        {
            RequireZone(zone);
            RequireFtp(ftpW);
            return zone == 1 ? 0 : UpperBoundW(zone - 1, ftpW) + 1;
        }

        /// <summary>The zone (1-7) of a power; any power at or below the upper bound of zone 1 (negative included) is zone 1.</summary>
        public static int ZoneOf(int powerW, int ftpW)
        {
            RequireFtp(ftpW);
            for (int zone = 1; zone < Count; zone++)
            {
                if (powerW <= UpperBoundW(zone, ftpW))
                {
                    return zone;
                }
            }

            return Count;
        }

        /// <summary>Seconds spent in each zone (seven entries, zone 1 first); one sample is one second.</summary>
        public static int[] TimeInZones(ReadOnlySpan<int> powerW, int ftpW)
        {
            RequireFtp(ftpW);
            var seconds = new int[Count];
            for (int i = 0; i < powerW.Length; i++)
            {
                seconds[ZoneOf(powerW[i], ftpW) - 1]++;
            }

            return seconds;
        }

        private static void RequireZone(int zone)
        {
            if (zone < 1 || zone > Count)
            {
                throw new ArgumentOutOfRangeException(nameof(zone), zone, "A power zone is 1 to 7.");
            }
        }

        private static void RequireFtp(int ftpW)
        {
            if (ftpW <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ftpW), ftpW, "FTP must be positive.");
            }
        }
    }
}
