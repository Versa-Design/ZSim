#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ZSim.Core.Workouts
{
    /// <summary>The kinds of block a workout is made of (the names are those of the .zwo elements).</summary>
    public enum WorkoutBlockType
    {
        /// <summary>A ramp, normally rising, at the start of a workout.</summary>
        Warmup = 0,

        /// <summary>A constant power target.</summary>
        SteadyState = 1,

        /// <summary>A set of repeats, each an "on" interval followed by an "off" recovery.</summary>
        IntervalsT = 2,

        /// <summary>A ramp between two targets, rising or falling.</summary>
        Ramp = 3,

        /// <summary>No target: the rider pedals as they like (the road is simulated, the trainer is not controlled).</summary>
        FreeRide = 4,

        /// <summary>A ramp, normally falling, at the end of a workout.</summary>
        Cooldown = 5,

        /// <summary>No target: the rider goes all out for the duration.</summary>
        MaxEffort = 6,
    }

    /// <summary>
    /// How the trainer is driven during a block ("ERG/SIM mode per interval"): in <see cref="Erg"/> the bike holds the
    /// target power; in <see cref="Sim"/> the bike simulates the road and the target is only shown ("ERG off").
    /// </summary>
    public enum WorkoutControlMode
    {
        Erg = 0,
        Sim = 1,
    }

    /// <summary>
    /// One block of a workout. Build blocks with the factory methods, which check their arguments:
    /// <see cref="Warmup"/>, <see cref="SteadyState"/>, <see cref="IntervalsT"/>, <see cref="Ramp"/>, <see cref="FreeRide"/>,
    /// <see cref="Cooldown"/> and <see cref="MaxEffort"/>. Warmup, ramp and cooldown go from <see cref="PowerStart"/> to
    /// <see cref="PowerEnd"/> (in .zwo these are <c>PowerLow</c> and <c>PowerHigh</c>, in that order, even for a cooldown that falls).
    /// </summary>
    public sealed class WorkoutBlock
    {
        /// <summary>Most repeats an intervals block may have.</summary>
        public const int MaxRepeat = 1000;

        /// <summary>Longest block, in seconds (24 hours).</summary>
        public const double MaxDurationS = 24.0 * 3600.0;

        private const double MaxFraction = 10.0;
        private const double MaxWatts = 3000.0;

        private WorkoutBlock(
            WorkoutBlockType type,
            double durationS,
            PowerTarget? powerStart,
            PowerTarget? powerEnd,
            int repeat,
            double onDurationS,
            double offDurationS,
            PowerTarget? onPower,
            PowerTarget? offPower,
            CadenceTarget? cadence,
            CadenceTarget? offCadence,
            WorkoutControlMode mode,
            IEnumerable<WorkoutTextEvent>? textEvents)
        {
            Type = type;
            DurationS = durationS;
            PowerStart = powerStart;
            PowerEnd = powerEnd;
            Repeat = repeat;
            OnDurationS = onDurationS;
            OffDurationS = offDurationS;
            OnPower = onPower;
            OffPower = offPower;
            Cadence = cadence;
            OffCadence = offCadence;
            Mode = mode;
            TextEvents = (textEvents ?? Enumerable.Empty<WorkoutTextEvent>()).OrderBy(e => e.OffsetS).ToList().AsReadOnly();
            foreach (WorkoutTextEvent textEvent in TextEvents)
            {
                if (textEvent.OffsetS > durationS)
                {
                    throw new ArgumentException(
                        "A text event at " + textEvent.OffsetS + " s is after the end of its " + type + " block (" + durationS + " s).",
                        nameof(textEvents));
                }
            }
        }

        public WorkoutBlockType Type { get; }

        /// <summary>The length of the block in seconds; for an intervals block all the repeats together.</summary>
        public double DurationS { get; }

        /// <summary>The power at the start of the block (the whole block for a steady state); null for intervals, free ride and max effort.</summary>
        public PowerTarget? PowerStart { get; }

        /// <summary>The power at the end of the block; null for intervals, free ride and max effort.</summary>
        public PowerTarget? PowerEnd { get; }

        /// <summary>Number of repeats of an intervals block; 1 for every other block.</summary>
        public int Repeat { get; }

        /// <summary>Length of the "on" part of one repeat in seconds (intervals only, else 0).</summary>
        public double OnDurationS { get; }

        /// <summary>Length of the "off" part of one repeat in seconds (intervals only, else 0).</summary>
        public double OffDurationS { get; }

        public PowerTarget? OnPower { get; }

        public PowerTarget? OffPower { get; }

        /// <summary>The cadence asked for; for an intervals block, during the "on" parts.</summary>
        public CadenceTarget? Cadence { get; }

        /// <summary>The cadence asked for during the "off" parts of an intervals block.</summary>
        public CadenceTarget? OffCadence { get; }

        public WorkoutControlMode Mode { get; }

        /// <summary>The messages of the block sorted by time.</summary>
        public IReadOnlyList<WorkoutTextEvent> TextEvents { get; }

        /// <summary>True when the block has a power target (every type except free ride and max effort).</summary>
        public bool HasPowerTarget
        {
            get { return Type != WorkoutBlockType.FreeRide && Type != WorkoutBlockType.MaxEffort; }
        }

        /// <summary>True when the target changes during the block.</summary>
        public bool IsRamp
        {
            get { return PowerStart.HasValue && PowerEnd.HasValue && PowerStart.Value != PowerEnd.Value; }
        }

        /// <summary>True when any target of the block is in watts rather than a fraction of FTP.</summary>
        public bool UsesAbsolutePower
        {
            get
            {
                return (PowerStart.HasValue && PowerStart.Value.IsAbsolute)
                    || (PowerEnd.HasValue && PowerEnd.Value.IsAbsolute)
                    || (OnPower.HasValue && OnPower.Value.IsAbsolute)
                    || (OffPower.HasValue && OffPower.Value.IsAbsolute);
            }
        }

        public static WorkoutBlock Warmup(
            double durationS,
            PowerTarget start,
            PowerTarget end,
            CadenceTarget? cadence = null,
            IEnumerable<WorkoutTextEvent>? textEvents = null,
            WorkoutControlMode mode = WorkoutControlMode.Erg)
        {
            return Ramped(WorkoutBlockType.Warmup, durationS, start, end, cadence, textEvents, mode);
        }

        public static WorkoutBlock Cooldown(
            double durationS,
            PowerTarget start,
            PowerTarget end,
            CadenceTarget? cadence = null,
            IEnumerable<WorkoutTextEvent>? textEvents = null,
            WorkoutControlMode mode = WorkoutControlMode.Erg)
        {
            return Ramped(WorkoutBlockType.Cooldown, durationS, start, end, cadence, textEvents, mode);
        }

        public static WorkoutBlock Ramp(
            double durationS,
            PowerTarget start,
            PowerTarget end,
            CadenceTarget? cadence = null,
            IEnumerable<WorkoutTextEvent>? textEvents = null,
            WorkoutControlMode mode = WorkoutControlMode.Erg)
        {
            return Ramped(WorkoutBlockType.Ramp, durationS, start, end, cadence, textEvents, mode);
        }

        public static WorkoutBlock SteadyState(
            double durationS,
            PowerTarget power,
            CadenceTarget? cadence = null,
            IEnumerable<WorkoutTextEvent>? textEvents = null,
            WorkoutControlMode mode = WorkoutControlMode.Erg)
        {
            CheckDuration(durationS);
            CheckPower(power);
            return new WorkoutBlock(WorkoutBlockType.SteadyState, durationS, power, power, 1, 0.0, 0.0, null, null, cadence, null, mode, textEvents);
        }

        /// <summary>
        /// A set of <paramref name="repeat"/> repeats of an "on" interval and an "off" recovery; the "off" part may be 0 s long to
        /// chain "on" intervals. The block lasts <c>repeat * (on + off)</c> seconds.
        /// </summary>
        public static WorkoutBlock IntervalsT(
            int repeat,
            double onDurationS,
            PowerTarget onPower,
            double offDurationS,
            PowerTarget offPower,
            CadenceTarget? onCadence = null,
            CadenceTarget? offCadence = null,
            IEnumerable<WorkoutTextEvent>? textEvents = null,
            WorkoutControlMode mode = WorkoutControlMode.Erg)
        {
            if (repeat < 1 || repeat > MaxRepeat)
            {
                throw new ArgumentOutOfRangeException(nameof(repeat), "An intervals block repeats 1 to " + MaxRepeat + " times, not " + repeat + ".");
            }

            CheckDuration(onDurationS);
            if (double.IsNaN(offDurationS) || double.IsInfinity(offDurationS) || offDurationS < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(offDurationS), "The off duration must be 0 s or more.");
            }

            CheckPower(onPower);
            CheckPower(offPower);
            double total = repeat * (onDurationS + offDurationS);
            CheckDuration(total);
            return new WorkoutBlock(WorkoutBlockType.IntervalsT, total, null, null, repeat, onDurationS, offDurationS, onPower, offPower, onCadence, offCadence, mode, textEvents);
        }

        /// <summary>No target, no ERG: the rider pedals as they like.</summary>
        public static WorkoutBlock FreeRide(double durationS, CadenceTarget? cadence = null, IEnumerable<WorkoutTextEvent>? textEvents = null)
        {
            CheckDuration(durationS);
            return new WorkoutBlock(WorkoutBlockType.FreeRide, durationS, null, null, 1, 0.0, 0.0, null, null, cadence, null, WorkoutControlMode.Sim, textEvents);
        }

        /// <summary>No target, no ERG: the rider goes all out.</summary>
        public static WorkoutBlock MaxEffort(double durationS, IEnumerable<WorkoutTextEvent>? textEvents = null)
        {
            CheckDuration(durationS);
            return new WorkoutBlock(WorkoutBlockType.MaxEffort, durationS, null, null, 1, 0.0, 0.0, null, null, null, null, WorkoutControlMode.Sim, textEvents);
        }

        private static WorkoutBlock Ramped(
            WorkoutBlockType type,
            double durationS,
            PowerTarget start,
            PowerTarget end,
            CadenceTarget? cadence,
            IEnumerable<WorkoutTextEvent>? textEvents,
            WorkoutControlMode mode)
        {
            CheckDuration(durationS);
            CheckPower(start);
            CheckPower(end);
            return new WorkoutBlock(type, durationS, start, end, 1, 0.0, 0.0, null, null, cadence, null, mode, textEvents);
        }

        private static void CheckDuration(double durationS)
        {
            if (!(durationS > 0.0) || durationS > MaxDurationS)
            {
                throw new ArgumentOutOfRangeException(nameof(durationS), "A block lasts more than 0 s and at most 24 hours, not " + durationS + " s.");
            }
        }

        private static void CheckPower(PowerTarget power)
        {
            double limit = power.IsAbsolute ? MaxWatts : MaxFraction;
            if (double.IsNaN(power.Value) || power.Value < 0.0 || power.Value > limit)
            {
                throw new ArgumentOutOfRangeException(nameof(power), "A power target must be between 0 and " + limit + " (" + power + ").");
            }
        }
    }
}
