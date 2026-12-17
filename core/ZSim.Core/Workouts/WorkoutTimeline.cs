#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Workouts
{
    /// <summary>Which part of an intervals block a <see cref="TimelineInterval"/> is.</summary>
    public enum IntervalPhase
    {
        /// <summary>A whole block that is not a set of repeats.</summary>
        Block = 0,

        /// <summary>The "on" part of a repeat.</summary>
        Work = 1,

        /// <summary>The "off" recovery of a repeat.</summary>
        Rest = 2,
    }

    /// <summary>
    /// One stretch of a workout with a single target, after the repeats have been expanded: a steady power, a ramp, a recovery, a
    /// free ride. Times are seconds from the start of the workout; the interval covers [<see cref="StartS"/>, <see cref="EndS"/>).
    /// </summary>
    public sealed class TimelineInterval
    {
        internal TimelineInterval(
            int index,
            int blockIndex,
            WorkoutBlockType blockType,
            IntervalPhase phase,
            int repeatIndex,
            int repeatCount,
            double startS,
            double endS,
            PowerTarget? powerStart,
            PowerTarget? powerEnd,
            CadenceTarget? cadence,
            WorkoutControlMode mode)
        {
            Index = index;
            BlockIndex = blockIndex;
            BlockType = blockType;
            Phase = phase;
            RepeatIndex = repeatIndex;
            RepeatCount = repeatCount;
            StartS = startS;
            EndS = endS;
            PowerStart = powerStart;
            PowerEnd = powerEnd;
            Cadence = cadence;
            Mode = mode;
        }

        /// <summary>Position in <see cref="WorkoutTimeline.Intervals"/>.</summary>
        public int Index { get; }

        /// <summary>Index of the <see cref="WorkoutBlock"/> this interval comes from.</summary>
        public int BlockIndex { get; }

        public WorkoutBlockType BlockType { get; }

        public IntervalPhase Phase { get; }

        /// <summary>Zero-based repeat number within an intervals block; -1 for other blocks.</summary>
        public int RepeatIndex { get; }

        /// <summary>Number of repeats of the intervals block; 1 for other blocks.</summary>
        public int RepeatCount { get; }

        public double StartS { get; }

        public double EndS { get; }

        public double DurationS
        {
            get { return EndS - StartS; }
        }

        /// <summary>The target at the start of the interval; null when there is none (free ride, max effort).</summary>
        public PowerTarget? PowerStart { get; }

        /// <summary>The target at the end of the interval.</summary>
        public PowerTarget? PowerEnd { get; }

        public CadenceTarget? Cadence { get; }

        public WorkoutControlMode Mode { get; }

        public bool HasPowerTarget
        {
            get { return PowerStart.HasValue; }
        }

        /// <summary>True when the target changes during the interval.</summary>
        public bool IsRamp
        {
            get { return PowerStart.HasValue && PowerEnd.HasValue && PowerStart.Value != PowerEnd.Value; }
        }

        /// <summary>
        /// The target power in watts at workout time <paramref name="timeS"/> for a rider with the given FTP: constant for a steady
        /// interval, linearly interpolated from start to end for a ramp (times outside the interval are clamped to its ends).
        /// Null when the interval has no target.
        /// </summary>
        public double? TargetPowerW(double timeS, double ftpW)
        {
            if (!PowerStart.HasValue || !PowerEnd.HasValue)
            {
                return null;
            }

            double start = PowerStart.Value.ToWatts(ftpW);
            double end = PowerEnd.Value.ToWatts(ftpW);
            if (start == end)
            {
                return start;
            }

            double fraction = (timeS - StartS) / (EndS - StartS);
            fraction = Math.Max(0.0, Math.Min(1.0, fraction));
            return start + (fraction * (end - start));
        }
    }

    /// <summary>A text message of the workout with its time on the workout clock.</summary>
    public sealed class TimelineTextCue
    {
        internal TimelineTextCue(double timeS, string message, double displayDurationS, int intervalIndex, int blockIndex)
        {
            TimeS = timeS;
            Message = message;
            DisplayDurationS = displayDurationS;
            IntervalIndex = intervalIndex;
            BlockIndex = blockIndex;
        }

        /// <summary>Seconds from the start of the workout.</summary>
        public double TimeS { get; }

        public string Message { get; }

        public double DisplayDurationS { get; }

        /// <summary>The interval running when the message appears (the last one for a message at the very end of the workout).</summary>
        public int IntervalIndex { get; }

        public int BlockIndex { get; }
    }

    /// <summary>
    /// A workout laid out on a clock: every block expanded into intervals with absolute start and end times (an intervals block with 5
    /// repeats becomes 10 intervals) and every text event given its time. Queries by time are binary searches and allocate nothing.
    /// The timeline does not depend on the FTP; the FTP is passed to the queries that return watts.
    /// </summary>
    public sealed class WorkoutTimeline
    {
        private readonly TimelineInterval[] _intervals;
        private readonly TimelineTextCue[] _cues;

        public WorkoutTimeline(Workout workout)
        {
            Workout = workout ?? throw new ArgumentNullException(nameof(workout));

            var intervals = new List<TimelineInterval>();
            var cueTimes = new List<(double Time, WorkoutTextEvent Event, int Block)>();
            double blockStart = 0.0;
            for (int b = 0; b < workout.Blocks.Count; b++)
            {
                WorkoutBlock block = workout.Blocks[b];
                double blockEnd = blockStart + block.DurationS;
                if (block.Type == WorkoutBlockType.IntervalsT)
                {
                    AddRepeats(intervals, b, block, blockStart, blockEnd);
                }
                else
                {
                    intervals.Add(new TimelineInterval(
                        intervals.Count,
                        b,
                        block.Type,
                        IntervalPhase.Block,
                        -1,
                        1,
                        blockStart,
                        blockEnd,
                        block.PowerStart,
                        block.PowerEnd,
                        block.Cadence,
                        block.Mode));
                }

                foreach (WorkoutTextEvent textEvent in block.TextEvents)
                {
                    cueTimes.Add((blockStart + textEvent.OffsetS, textEvent, b));
                }

                blockStart = blockEnd;
            }

            _intervals = intervals.ToArray();
            TotalDurationS = blockStart;
            Intervals = Array.AsReadOnly(_intervals);

            var cues = new List<TimelineTextCue>(cueTimes.Count);
            foreach ((double time, WorkoutTextEvent textEvent, int block) in cueTimes)
            {
                int index = IndexAt(time);
                cues.Add(new TimelineTextCue(time, textEvent.Message, textEvent.DisplayDurationS, index < 0 ? _intervals.Length - 1 : index, block));
            }

            _cues = cues.ToArray();
            TextCues = Array.AsReadOnly(_cues);
        }

        public Workout Workout { get; }

        /// <summary>The expanded intervals in time order; they tile [0, <see cref="TotalDurationS"/>) without gaps.</summary>
        public IReadOnlyList<TimelineInterval> Intervals { get; }

        /// <summary>All the text messages in time order.</summary>
        public IReadOnlyList<TimelineTextCue> TextCues { get; }

        public double TotalDurationS { get; }

        /// <summary>
        /// The index of the interval running at workout time <paramref name="timeS"/>; an interval starts exactly at its start time.
        /// -1 before the start and at or after the end of the workout.
        /// </summary>
        public int IndexAt(double timeS)
        {
            if (double.IsNaN(timeS) || timeS < 0.0 || timeS >= TotalDurationS)
            {
                return -1;
            }

            int lo = 0;
            int hi = _intervals.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (_intervals[mid].StartS <= timeS)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return lo;
        }

        /// <summary>The interval running at <paramref name="timeS"/>, or null outside the workout.</summary>
        public TimelineInterval? CurrentAt(double timeS)
        {
            int index = IndexAt(timeS);
            return index < 0 ? null : _intervals[index];
        }

        /// <summary>
        /// The interval after the one running at <paramref name="timeS"/>: the first interval before the start, null in the last
        /// interval and after the end.
        /// </summary>
        public TimelineInterval? NextAfter(double timeS)
        {
            if (!double.IsNaN(timeS) && timeS < 0.0)
            {
                return _intervals[0];
            }

            int index = IndexAt(timeS);
            return index < 0 || index + 1 >= _intervals.Length ? null : _intervals[index + 1];
        }

        /// <summary>
        /// The target power in watts at <paramref name="timeS"/> for a rider with FTP <paramref name="ftpW"/>; ramps are interpolated
        /// linearly. Null when there is no target there (a free ride or max effort, or outside the workout).
        /// </summary>
        public double? TargetPowerW(double timeS, double ftpW)
        {
            TimelineInterval? interval = CurrentAt(timeS);
            return interval?.TargetPowerW(timeS, ftpW);
        }

        public CadenceTarget? TargetCadenceAt(double timeS)
        {
            return CurrentAt(timeS)?.Cadence;
        }

        public WorkoutControlMode? ModeAt(double timeS)
        {
            TimelineInterval? interval = CurrentAt(timeS);
            return interval == null ? (WorkoutControlMode?)null : interval.Mode;
        }

        /// <summary>
        /// Lays the repeats of an intervals block out as work and rest intervals. Each interval ends where the next starts and the last
        /// ends at the block end, so the repeats tile the block exactly whatever the rounding of the durations.
        /// </summary>
        private static void AddRepeats(List<TimelineInterval> intervals, int blockIndex, WorkoutBlock block, double blockStart, double blockEnd)
        {
            double period = block.OnDurationS + block.OffDurationS;
            var starts = new List<(double Start, IntervalPhase Phase, int Repeat)>();
            for (int r = 0; r < block.Repeat; r++)
            {
                double repeatStart = blockStart + (r * period);
                starts.Add((repeatStart, IntervalPhase.Work, r));
                if (block.OffDurationS > 0.0)
                {
                    starts.Add((repeatStart + block.OnDurationS, IntervalPhase.Rest, r));
                }
            }

            for (int i = 0; i < starts.Count; i++)
            {
                (double start, IntervalPhase phase, int repeat) = starts[i];
                double end = i + 1 < starts.Count ? starts[i + 1].Start : blockEnd;
                PowerTarget? power = phase == IntervalPhase.Work ? block.OnPower : block.OffPower;
                CadenceTarget? cadence = phase == IntervalPhase.Work ? block.Cadence : block.OffCadence;
                intervals.Add(new TimelineInterval(
                    intervals.Count,
                    blockIndex,
                    block.Type,
                    phase,
                    repeat,
                    block.Repeat,
                    start,
                    end,
                    power,
                    power,
                    cadence,
                    block.Mode));
            }
        }
    }
}
