#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Profiles
{
    /// <summary>
    /// The seven power zones of a rider as upper bounds of zones 1-6 in percent of FTP (zone 7 is open). Automatic
    /// zones are Coggan's 55/75/90/105/120/150 % (<see cref="PowerZones"/>); custom zones are a rider's or coach's own
    /// bounds, strictly rising. A bound belongs to its zone and the watts are the percentage of FTP rounded down, as in
    /// <see cref="PowerZones"/>.
    /// </summary>
    public sealed class ZoneScheme
    {
        public const int Count = PowerZones.Count;
        public const int MinPercent = 10;
        public const int MaxPercent = 400;

        private readonly int[] upper;

        private ZoneScheme(int[] upper)
        {
            this.upper = upper;
        }

        /// <summary>Coggan's zones: 55, 75, 90, 105, 120, 150 %.</summary>
        public static ZoneScheme Automatic { get; } = new ZoneScheme(new[] { 55, 75, 90, 105, 120, 150 });

        /// <summary>The upper bounds of zones 1-6 in percent of FTP.</summary>
        public IReadOnlyList<int> UpperPercent => upper;

        public bool IsAutomatic
        {
            get
            {
                for (int i = 0; i < upper.Length; i++)
                {
                    if (upper[i] != Automatic.upper[i])
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>Custom zones from six upper bounds; throws unless they rise strictly within 10-400 %.</summary>
        public static ZoneScheme Custom(IReadOnlyList<int> upperPercent)
        {
            string? problem = Validate(upperPercent);
            if (problem != null)
            {
                throw new ArgumentException(problem, nameof(upperPercent));
            }

            var copy = new int[Count - 1];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = upperPercent[i];
            }

            return new ZoneScheme(copy);
        }

        /// <summary>What is wrong with six custom bounds, as a code the screen translates; <see cref="ZoneProblem.None"/> when valid.</summary>
        public static ZoneProblem Check(IReadOnlyList<int>? upperPercent)
        {
            if (upperPercent == null || upperPercent.Count != Count - 1)
            {
                return new ZoneProblem(ZoneProblemKind.WrongCount, 0);
            }

            for (int i = 0; i < upperPercent.Count; i++)
            {
                if (upperPercent[i] < MinPercent || upperPercent[i] > MaxPercent)
                {
                    return new ZoneProblem(ZoneProblemKind.OutOfRange, i + 1);
                }

                if (i > 0 && upperPercent[i] <= upperPercent[i - 1])
                {
                    return new ZoneProblem(ZoneProblemKind.NotRising, i + 1);
                }
            }

            return ZoneProblem.None;
        }

        /// <summary>Null when the six bounds make a valid scheme; otherwise the problem in English (logs and exceptions).</summary>
        public static string? Validate(IReadOnlyList<int>? upperPercent)
        {
            ZoneProblem problem = Check(upperPercent);
            switch (problem.Kind)
            {
                case ZoneProblemKind.WrongCount: return "Six zone limits are needed (zones 1 to 6; zone 7 has none).";
                case ZoneProblemKind.OutOfRange: return "Zone " + problem.Zone + " must end between " + MinPercent + " and " + MaxPercent + " % of FTP.";
                case ZoneProblemKind.NotRising: return "Zone " + problem.Zone + " must end above zone " + (problem.Zone - 1) + ".";
                default: return null;
            }
        }

        /// <summary>The highest whole watt still in the zone; <see cref="int.MaxValue"/> for zone 7.</summary>
        public int UpperBoundW(int zone, int ftpW)
        {
            RequireZone(zone);
            return zone == Count ? int.MaxValue : (int)((long)Math.Max(1, ftpW) * upper[zone - 1] / 100);
        }

        /// <summary>The lowest whole watt in the zone: 0 for zone 1.</summary>
        public int LowerBoundW(int zone, int ftpW)
        {
            RequireZone(zone);
            return zone == 1 ? 0 : UpperBoundW(zone - 1, ftpW) + 1;
        }

        /// <summary>The zone (1-7) of a power at an FTP.</summary>
        public int ZoneOf(double powerW, int ftpW)
        {
            for (int zone = 1; zone < Count; zone++)
            {
                if (powerW <= UpperBoundW(zone, ftpW))
                {
                    return zone;
                }
            }

            return Count;
        }

        /// <summary>The zone (1-7) of a fraction of FTP (1.0 = FTP), for targets written in percent.</summary>
        public int[] TimeInZones(ReadOnlySpan<int> powerW, int ftpW)
        {
            var seconds = new int[Count];
            for (int i = 0; i < powerW.Length; i++)
            {
                seconds[ZoneOf(powerW[i], ftpW) - 1]++;
            }

            return seconds;
        }

        public int ZoneOfFraction(double fractionOfFtp)
        {
            double percent = fractionOfFtp * 100.0;
            for (int zone = 1; zone < Count; zone++)
            {
                if (percent <= upper[zone - 1])
                {
                    return zone;
                }
            }

            return Count;
        }

        private static void RequireZone(int zone)
        {
            if (zone < 1 || zone > Count)
            {
                throw new ArgumentOutOfRangeException(nameof(zone), zone, "Zones are numbered 1 to 7.");
            }
        }
    }

    /// <summary>Why a set of custom zone limits was refused.</summary>
    public enum ZoneProblemKind
    {
        None,

        /// <summary>Not exactly six limits.</summary>
        WrongCount,

        /// <summary>A limit outside <see cref="ZoneScheme.MinPercent"/>-<see cref="ZoneScheme.MaxPercent"/> %.</summary>
        OutOfRange,

        /// <summary>A limit not above the one before it.</summary>
        NotRising,
    }

    /// <summary>A refused limit: the kind and the zone (1-6) it concerns; zone 0 for <see cref="ZoneProblemKind.WrongCount"/>.</summary>
    public readonly struct ZoneProblem
    {
        public ZoneProblem(ZoneProblemKind kind, int zone)
        {
            Kind = kind;
            Zone = zone;
        }

        public static ZoneProblem None => default;

        public ZoneProblemKind Kind { get; }

        public int Zone { get; }

        public bool IsNone => Kind == ZoneProblemKind.None;
    }
}
