#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Workouts
{
    public enum WorkoutSessionState
    {
        /// <summary>Created, waiting for <see cref="WorkoutSession.Start"/>.</summary>
        NotStarted = 0,

        /// <summary>The workout clock is running.</summary>
        Running = 1,

        /// <summary>The clock is stopped (the rider stopped pedalling or opened the pause menu) and can be resumed.</summary>
        Paused = 2,

        /// <summary>The last interval ended, or the session was stopped.</summary>
        Finished = 3,
    }

    public enum WorkoutSessionEventKind
    {
        /// <summary>The session started (workout time 0).</summary>
        Started = 0,

        /// <summary>An interval began: the first one at the start, then each time a boundary is crossed.</summary>
        IntervalStarted = 1,

        /// <summary>A text message of the workout is due.</summary>
        TextCue = 2,

        Paused = 3,

        Resumed = 4,

        /// <summary>The session ended: <see cref="WorkoutSessionEvent.Completed"/> says whether every interval was ridden.</summary>
        Finished = 5,
    }

    /// <summary>Something that happened in a <see cref="WorkoutSession"/>, at a moment of the workout clock.</summary>
    public readonly struct WorkoutSessionEvent
    {
        internal WorkoutSessionEvent(WorkoutSessionEventKind kind, double timeS, int intervalIndex, TimelineTextCue? cue, bool completed)
        {
            Kind = kind;
            TimeS = timeS;
            IntervalIndex = intervalIndex;
            Cue = cue;
            Completed = completed;
        }

        public WorkoutSessionEventKind Kind { get; }

        /// <summary>The workout clock when it happened, in seconds (an interval start or a cue time, not the end of the step that found it).</summary>
        public double TimeS { get; }

        /// <summary>The interval that started (<see cref="WorkoutSessionEventKind.IntervalStarted"/>), the one running otherwise; -1 when none.</summary>
        public int IntervalIndex { get; }

        /// <summary>The message of a <see cref="WorkoutSessionEventKind.TextCue"/> event.</summary>
        public TimelineTextCue? Cue { get; }

        /// <summary>For a <see cref="WorkoutSessionEventKind.Finished"/> event: true when the workout ran to its end, false when it was stopped early.</summary>
        public bool Completed { get; }
    }

    /// <summary>
    /// The state machine that walks a rider through a workout
    /// (each interval in ERG or SIM mode): not started, running, paused, finished. The ride engine drives it with <see cref="Advance"/> on its fixed step; the
    /// workout clock only moves while the session is running, so a pause (auto-pause when the rider stops, or the pause menu) never
    /// eats workout time. The session holds no clock of its own, so it is deterministic.
    /// </summary>
    /// <remarks>
    /// Events (<see cref="EventRaised"/>) are raised after the state of the call is complete, in time order: a step that crosses several
    /// boundaries reports each interval start and text cue with its own time, an interval start before a cue at the same instant.
    /// A handler may call back into the session; the new events are delivered after the current ones. The session is not thread-safe.
    /// </remarks>
    public sealed class WorkoutSession
    {
        private const double TimeToleranceS = 1e-9;

        private readonly WorkoutTimeline _timeline;
        private readonly List<WorkoutSessionEvent> _outbox = new List<WorkoutSessionEvent>();
        private bool _dispatching;
        private int _nextInterval;
        private int _nextCue;
        private double _elapsedS;
        private double _ftpW;

        public WorkoutSession(Workout workout, double ftpW)
            : this(new WorkoutTimeline(workout ?? throw new ArgumentNullException(nameof(workout))), ftpW)
        {
        }

        public WorkoutSession(WorkoutTimeline timeline, double ftpW)
        {
            _timeline = timeline ?? throw new ArgumentNullException(nameof(timeline));
            FtpW = ftpW;
        }

        /// <summary>Raised for every <see cref="WorkoutSessionEvent"/>; handlers must be quick.</summary>
        public event Action<WorkoutSessionEvent>? EventRaised;

        public WorkoutSessionState State { get; private set; }

        public WorkoutTimeline Timeline
        {
            get { return _timeline; }
        }

        public Workout Workout
        {
            get { return _timeline.Workout; }
        }

        /// <summary>
        /// The rider's FTP in watts, from which fractions of FTP become watts. It may be changed while riding (the targets follow);
        /// it must be positive.
        /// </summary>
        public double FtpW
        {
            get
            {
                return _ftpW;
            }

            set
            {
                if (!(value > 0.0) || double.IsInfinity(value))
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "The FTP must be a positive number of watts.");
                }

                _ftpW = value;
            }
        }

        /// <summary>The workout clock in seconds; it does not advance while the session is paused.</summary>
        public double ElapsedS
        {
            get { return _elapsedS; }
        }

        public double TotalDurationS
        {
            get { return _timeline.TotalDurationS; }
        }

        public double RemainingS
        {
            get { return Math.Max(0.0, _timeline.TotalDurationS - _elapsedS); }
        }

        /// <summary>Fraction of the workout done, 0 to 1.</summary>
        public double Progress
        {
            get { return Math.Min(1.0, _elapsedS / _timeline.TotalDurationS); }
        }

        /// <summary>The interval the rider is in; null before the start and after the end.</summary>
        public TimelineInterval? CurrentInterval
        {
            get { return IsActive ? _timeline.CurrentAt(_elapsedS) : null; }
        }

        /// <summary>The interval that follows the current one; before the start, the first interval. Null in the last interval and after the end.</summary>
        public TimelineInterval? NextInterval
        {
            get
            {
                if (State == WorkoutSessionState.NotStarted)
                {
                    return _timeline.Intervals[0];
                }

                return IsActive ? _timeline.NextAfter(_elapsedS) : null;
            }
        }

        /// <summary>Seconds into the current interval (0 when there is none).</summary>
        public double IntervalElapsedS
        {
            get
            {
                TimelineInterval? interval = CurrentInterval;
                return interval == null ? 0.0 : _elapsedS - interval.StartS;
            }
        }

        /// <summary>Seconds left in the current interval (0 when there is none).</summary>
        public double IntervalRemainingS
        {
            get
            {
                TimelineInterval? interval = CurrentInterval;
                return interval == null ? 0.0 : Math.Max(0.0, interval.EndS - _elapsedS);
            }
        }

        /// <summary>The target power now in watts (ramps interpolated); null when the interval has no target or the workout is not under way.</summary>
        public double? TargetPowerW
        {
            get { return CurrentInterval?.TargetPowerW(_elapsedS, _ftpW); }
        }

        public CadenceTarget? TargetCadence
        {
            get { return CurrentInterval?.Cadence; }
        }

        /// <summary>ERG or SIM for the current interval; null when the workout is not under way.</summary>
        public WorkoutControlMode? Mode
        {
            get { return CurrentInterval?.Mode; }
        }

        private bool IsActive
        {
            get { return State == WorkoutSessionState.Running || State == WorkoutSessionState.Paused; }
        }

        /// <summary>Starts the workout at time 0; false (and nothing happens) unless the session has not started yet.</summary>
        public bool Start()
        {
            if (State != WorkoutSessionState.NotStarted)
            {
                return false;
            }

            State = WorkoutSessionState.Running;
            _outbox.Add(new WorkoutSessionEvent(WorkoutSessionEventKind.Started, 0.0, 0, null, false));
            CollectDueEvents(0.0);
            Flush();
            return true;
        }

        /// <summary>Stops the clock; false unless the session is running.</summary>
        public bool Pause()
        {
            if (State != WorkoutSessionState.Running)
            {
                return false;
            }

            State = WorkoutSessionState.Paused;
            _outbox.Add(new WorkoutSessionEvent(WorkoutSessionEventKind.Paused, _elapsedS, CurrentIndex(), null, false));
            Flush();
            return true;
        }

        /// <summary>Restarts the clock; false unless the session is paused.</summary>
        public bool Resume()
        {
            if (State != WorkoutSessionState.Paused)
            {
                return false;
            }

            State = WorkoutSessionState.Running;
            _outbox.Add(new WorkoutSessionEvent(WorkoutSessionEventKind.Resumed, _elapsedS, CurrentIndex(), null, false));
            Flush();
            return true;
        }

        /// <summary>Ends the workout early (the rider quit, or the ramp test reached failure); false unless it is running or paused.</summary>
        public bool Stop()
        {
            if (!IsActive)
            {
                return false;
            }

            _outbox.Add(new WorkoutSessionEvent(WorkoutSessionEventKind.Finished, _elapsedS, CurrentIndex(), null, false));
            State = WorkoutSessionState.Finished;
            Flush();
            return true;
        }

        /// <summary>Goes back to the not-started state with the clock at 0, for riding the workout again. Raises no event.</summary>
        public void Reset()
        {
            State = WorkoutSessionState.NotStarted;
            _elapsedS = 0.0;
            _nextInterval = 0;
            _nextCue = 0;
            _outbox.Clear();
        }

        /// <summary>
        /// Moves the workout clock on by <paramref name="dtS"/> seconds while the session is running (a paused, finished or not-started
        /// session ignores the call). Raises the interval starts and text cues that fall in the step, and <c>Finished</c> when the last
        /// interval ends. A step may be any length, however many boundaries it crosses.
        /// </summary>
        public void Advance(double dtS)
        {
            if (double.IsNaN(dtS) || double.IsInfinity(dtS) || dtS < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(dtS), "The step must be a finite number of seconds, 0 or more.");
            }

            if (State != WorkoutSessionState.Running)
            {
                return;
            }

            double target = Snap(Math.Min(_timeline.TotalDurationS, _elapsedS + dtS));
            CollectDueEvents(target);
            _elapsedS = target;
            if (_elapsedS >= _timeline.TotalDurationS)
            {
                _outbox.Add(new WorkoutSessionEvent(WorkoutSessionEventKind.Finished, _elapsedS, -1, null, true));
                State = WorkoutSessionState.Finished;
            }

            Flush();
        }

        /// <summary>Queues, in time order, the interval starts and cues with a time up to and including <paramref name="timeS"/>.</summary>
        private void CollectDueEvents(double timeS)
        {
            IReadOnlyList<TimelineInterval> intervals = _timeline.Intervals;
            IReadOnlyList<TimelineTextCue> cues = _timeline.TextCues;
            while (true)
            {
                bool intervalDue = _nextInterval < intervals.Count && intervals[_nextInterval].StartS <= timeS;
                bool cueDue = _nextCue < cues.Count && cues[_nextCue].TimeS <= timeS;
                if (!intervalDue && !cueDue)
                {
                    return;
                }

                // An interval start comes before a cue at the same instant, so a message appears with the interval it belongs to.
                if (intervalDue && (!cueDue || intervals[_nextInterval].StartS <= cues[_nextCue].TimeS))
                {
                    TimelineInterval interval = intervals[_nextInterval++];
                    _outbox.Add(new WorkoutSessionEvent(WorkoutSessionEventKind.IntervalStarted, interval.StartS, interval.Index, null, false));
                }
                else
                {
                    TimelineTextCue cue = cues[_nextCue++];
                    _outbox.Add(new WorkoutSessionEvent(WorkoutSessionEventKind.TextCue, cue.TimeS, cue.IntervalIndex, cue, false));
                }
            }
        }

        private int CurrentIndex()
        {
            return _timeline.IndexAt(_elapsedS);
        }

        /// <summary>
        /// Adding 20 ms a few thousand times lands a hair short of a round boundary; a time within a nanosecond of the next interval start
        /// or of the end of the workout is taken to be exactly there, so a boundary is never a whole step late because of rounding.
        /// </summary>
        private double Snap(double timeS)
        {
            if (Math.Abs(_timeline.TotalDurationS - timeS) < TimeToleranceS)
            {
                return _timeline.TotalDurationS;
            }

            IReadOnlyList<TimelineInterval> intervals = _timeline.Intervals;
            for (int i = _nextInterval; i < intervals.Count; i++)
            {
                double start = intervals[i].StartS;
                if (start - timeS >= TimeToleranceS)
                {
                    break;
                }

                if (Math.Abs(start - timeS) < TimeToleranceS)
                {
                    return start;
                }
            }

            return timeS;
        }

        /// <summary>Delivers the queued events; a call made from inside a handler leaves its events to the loop already running.</summary>
        private void Flush()
        {
            if (_dispatching)
            {
                return;
            }

            _dispatching = true;
            try
            {
                for (int i = 0; i < _outbox.Count; i++)
                {
                    EventRaised?.Invoke(_outbox[i]);
                }
            }
            finally
            {
                _outbox.Clear();
                _dispatching = false;
            }
        }
    }
}
