#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Fit;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// Records a ride at 1 Hz and turns it into a FIT activity file plus a <c>summary.json</c> ("Ride file").
    /// <para>
    /// Usage: <see cref="Start"/>, then <see cref="AddSample"/> once per second, optionally <see cref="MarkLap"/> at workout
    /// interval boundaries and <see cref="BeginSegment"/> / <see cref="EndSegment"/> around segments, and finally
    /// <see cref="Stop"/>. Nothing is read from the clock or the machine's time zone: the same samples always give the same bytes.
    /// </para>
    /// <para>
    /// Time. A sample stands for the second that starts at its timestamp. The ride starts at the first sample and ends one second
    /// after the last one, so a ride of N consecutive samples lasts N seconds, and the timer time is the number of samples. A gap
    /// in the timestamps is not filled: it counts towards the elapsed time (of the lap before it, so that the laps' elapsed times
    /// add up to the session's, as Garmin's Activity file rules ask) but not towards the timer time.
    /// </para>
    /// <para>
    /// Laps. A marker cuts the ride: the samples added before it form one lap and the samples after it the next, so the laps tile
    /// the ride and never overlap. <see cref="MarkLap"/> cuts with the lap trigger "manual"; the start and the end of a segment cut
    /// with "position_marked"; the last lap ends with "session_end". A marker with no sample since the previous marker does not
    /// create an empty lap; it only relabels the lap that is starting. Segment results are computed over their own sample range
    /// and reported in <c>summary.json</c> next to the laps. A marker inside a segment (a workout interval boundary) cuts the lap
    /// but does not end the segment.
    /// </para>
    /// <para>
    /// Not thread-safe: call it from one thread (the main thread).
    /// </para>
    /// </summary>
    public sealed class RideRecorder
    {
        private readonly RideRecorderOptions options;
        private readonly List<RideSample> samples = new List<RideSample>(4096);
        private readonly List<Lap> laps = new List<Lap>();
        private readonly List<RideSplit> segments = new List<RideSplit>();
        private State state;
        private long lastSecond;
        private int ignoredSamples;

        private int lapStart;
        private RideSplitKind lapKind = RideSplitKind.Lap;
        private string? lapName;
        private string? lapId;

        private bool segmentActive;
        private int segmentStart;
        private string segmentId = string.Empty;
        private string segmentName = string.Empty;

        public RideRecorder(RideRecorderOptions? options = null)
        {
            this.options = options ?? new RideRecorderOptions();
        }

        private enum State
        {
            Created,
            Recording,
            Stopped,
        }

        public bool IsRecording
        {
            get { return state == State.Recording; }
        }

        /// <summary>True once a sample has been accepted; <see cref="Stop"/> needs at least one.</summary>
        public bool HasSamples
        {
            get { return samples.Count > 0; }
        }

        /// <summary>Samples accepted so far (the timer time in seconds).</summary>
        public int SampleCount
        {
            get { return samples.Count; }
        }

        /// <summary>Samples refused because their second was not later than the previous sample's.</summary>
        public int IgnoredSampleCount
        {
            get { return ignoredSamples; }
        }

        /// <summary>Laps so far, the one in progress included once it has a sample.</summary>
        public int LapCount
        {
            get { return laps.Count + (samples.Count > lapStart ? 1 : 0); }
        }

        /// <summary>Segments completed so far.</summary>
        public int CompletedSegmentCount
        {
            get { return segments.Count; }
        }

        public bool InSegment
        {
            get { return segmentActive; }
        }

        /// <summary>Begins recording. A recorder records one ride; it cannot be restarted after <see cref="Stop"/>.</summary>
        public void Start()
        {
            if (state != State.Created)
            {
                throw new InvalidOperationException("The recorder has already been started.");
            }

            state = State.Recording;
        }

        /// <summary>
        /// Adds the sample of one second. Returns false, and counts the sample as ignored, when its second is not later than the
        /// previous sample's (a duplicate or out-of-order sample). Power, cadence, heart rate and gear are clamped to what the FIT
        /// file can hold, and a speed, distance, altitude or grade that is not a number is replaced by the previous value (zero
        /// at the start) so that one bad value cannot poison the totals.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The timestamp has no UTC FIT timestamp (before mid 1998, or the default <see cref="DateTime"/>).</exception>
        public bool AddSample(in RideSample sample)
        {
            if (state != State.Recording)
            {
                throw new InvalidOperationException(state == State.Created ? "Call Start() before AddSample()." : "The recorder has been stopped.");
            }

            uint fitSecond = FitTime.FromUtc(sample.TimestampUtc);
            long second = fitSecond;
            if (samples.Count > 0 && second <= lastSecond)
            {
                ignoredSamples++;
                return false;
            }

            samples.Add(Sanitize(sample, FitTime.ToUtc(fitSecond)));
            lastSecond = second;
            return true;
        }

        /// <summary>Cuts the ride into a new lap, for a workout interval boundary; the name labels the lap that starts here (in <c>summary.json</c> only).</summary>
        public void MarkLap(string? name = null)
        {
            RequireRecording();
            CutLap(FitLapTrigger.Manual, RideSplitKind.Interval, name, null);
        }

        /// <summary>
        /// Marks the start of a segment: cuts the ride into a new lap that carries the segment's name and id. A segment that was
        /// still open ends here.
        /// </summary>
        public void BeginSegment(string id, string name)
        {
            RequireRecording();
            if (id == null)
            {
                throw new ArgumentNullException(nameof(id));
            }

            if (segmentActive)
            {
                CompleteSegment();
            }

            CutLap(FitLapTrigger.PositionMarked, RideSplitKind.Segment, name, id);
            segmentActive = true;
            segmentStart = samples.Count;
            segmentId = id;
            segmentName = name ?? string.Empty;
        }

        /// <summary>Marks the end of the open segment: records its result and cuts the ride into a new plain lap. Does nothing when no segment is open.</summary>
        public void EndSegment()
        {
            RequireRecording();
            if (!segmentActive)
            {
                return;
            }

            CompleteSegment();
            CutLap(FitLapTrigger.PositionMarked, RideSplitKind.Lap, null, null);
        }

        /// <summary>
        /// Ends the ride and builds the FIT file and the summary. A segment still open is dropped from the segment results (its
        /// lap stays). Requires at least one sample; check <see cref="HasSamples"/> first.
        /// </summary>
        public RideRecording Stop()
        {
            RequireRecording();
            if (samples.Count == 0)
            {
                throw new InvalidOperationException("No sample was recorded, so there is no ride to save. Check HasSamples before Stop().");
            }

            CutLap(FitLapTrigger.SessionEnd, RideSplitKind.Lap, null, null);

            // The last lap of the ride always ends with the session, whichever marker came last.
            Lap finalLap = laps[laps.Count - 1];
            if (finalLap.EndTrigger != FitLapTrigger.SessionEnd)
            {
                laps[laps.Count - 1] = new Lap(finalLap.Split, FitLapTrigger.SessionEnd);
            }

            segmentActive = false;
            state = State.Stopped;
            return Build();
        }

        private static RideSample Sanitize(in RideSample sample, DateTime utc, RideSample? previous)
        {
            return new RideSample(
                utc,
                Math.Min(Math.Max(sample.PowerW, 0), 65534),
                Math.Min(Math.Max(sample.CadenceRpm, 0), 254),
                sample.HeartRateBpm.HasValue && sample.HeartRateBpm.Value > 0 ? Math.Min(sample.HeartRateBpm.Value, 254) : (int?)null,
                Math.Max(Finite(sample.SpeedMps, 0), 0),
                Math.Max(Finite(sample.DistanceM, previous.HasValue ? previous.Value.DistanceM : 0), 0),
                Finite(sample.AltitudeM, previous.HasValue ? previous.Value.AltitudeM : 0),
                Finite(sample.GradePercent, 0),
                sample.GearIndex.HasValue && sample.GearIndex.Value >= 0 ? Math.Min(sample.GearIndex.Value, 254) : (int?)null,
                sample.GearRatio.HasValue && IsFinite(sample.GearRatio.Value) && sample.GearRatio.Value > 0 ? sample.GearRatio : null);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double Finite(double value, double fallback)
        {
            return IsFinite(value) ? value : fallback;
        }

        private static FitRecord ToFitRecord(RideSample s)
        {
            return new FitRecord(
                FitTime.FromUtc(s.TimestampUtc),
                s.PowerW,
                s.CadenceRpm,
                s.HeartRateBpm,
                s.SpeedMps,
                s.DistanceM,
                s.AltitudeM,
                s.GradePercent,
                s.GearIndex,
                s.GearRatio);
        }

        private RideSample Sanitize(in RideSample sample, DateTime utc)
        {
            RideSample? previous = samples.Count > 0 ? samples[samples.Count - 1] : (RideSample?)null;
            return Sanitize(sample, utc, previous);
        }

        private void RequireRecording()
        {
            if (state != State.Recording)
            {
                throw new InvalidOperationException(state == State.Created ? "Call Start() first." : "The recorder has been stopped.");
            }
        }

        /// <summary>Closes the lap in progress, if it has samples, and starts the next one with the given label.</summary>
        private void CutLap(FitLapTrigger endTrigger, RideSplitKind nextKind, string? nextName, string? nextId)
        {
            if (samples.Count > lapStart)
            {
                laps.Add(new Lap(new RideSplit(lapStart, samples.Count - lapStart, lapKind, lapName, lapId), endTrigger));
                lapStart = samples.Count;
            }

            lapKind = nextKind;
            lapName = nextName;
            lapId = nextId;
        }

        private void CompleteSegment()
        {
            if (samples.Count > segmentStart)
            {
                segments.Add(new RideSplit(segmentStart, samples.Count - segmentStart, RideSplitKind.Segment, segmentName, segmentId));
            }

            segmentActive = false;
        }

        private RideRecording Build()
        {
            int ftp = options.FtpW > 0 ? options.FtpW : 0;
            var lapSplits = new List<RideSplit>(laps.Count);
            foreach (Lap lap in laps)
            {
                lapSplits.Add(lap.Split);
            }

            uint startTime = FitTime.FromUtc(samples[0].TimestampUtc);
            uint endTime = FitTime.FromUtc(samples[samples.Count - 1].TimestampUtc) + 1;

            var encoder = new FitActivityEncoder(new FitActivityInfo
            {
                TimeCreated = startTime,
                SerialNumber = options.SerialNumber,
                ProductName = options.ProductName,
                Product = options.ProductId,
                SoftwareVersion = options.SoftwareVersion,
                GearDeveloperFields = options.RecordGear,
            });
            encoder.WriteTimerEvent(startTime, FitEventType.Start);

            for (int i = 0; i < laps.Count; i++)
            {
                RideSplit split = laps[i].Split;
                for (int j = split.StartIndex; j < split.StartIndex + split.Count; j++)
                {
                    encoder.WriteRecord(ToFitRecord(samples[j]));
                }

                bool last = i == laps.Count - 1;
                if (last)
                {
                    encoder.WriteTimerEvent(endTime, FitEventType.StopAll);
                }

                // A lap ends where the next one starts, so that the elapsed times of the laps add up to the session's even when a
                // gap in the samples (a pause) falls between two laps; the gap counts as elapsed time of the lap before it.
                uint lapStartTime = FitTime.FromUtc(samples[split.StartIndex].TimestampUtc);
                uint lapEndTime = last
                    ? endTime
                    : FitTime.FromUtc(samples[laps[i + 1].Split.StartIndex].TimestampUtc);
                RideStatistics stats = RideSummaryCalculator.Compute(samples, split.StartIndex, split.Count, ftp);
                encoder.WriteLap(new FitLap
                {
                    MessageIndex = (ushort)i,
                    StartTime = lapStartTime,
                    Timestamp = lapEndTime,
                    TotalElapsedTimeS = lapEndTime - lapStartTime,
                    TotalTimerTimeS = stats.SampleCount,
                    TotalDistanceM = stats.DistanceM,
                    AvgSpeedMps = stats.AverageSpeedMps,
                    MaxSpeedMps = stats.MaxSpeedMps,
                    AvgHeartRateBpm = stats.AverageHeartRateBpm,
                    MaxHeartRateBpm = stats.MaxHeartRateBpm,
                    AvgCadenceRpm = stats.AverageCadenceRpm,
                    MaxCadenceRpm = stats.MaxCadenceRpm,
                    AvgPowerW = stats.AveragePowerW,
                    MaxPowerW = stats.MaxPowerW,
                    TotalAscentM = stats.AscentM,
                    TotalWorkJ = stats.WorkKilojoules * 1000.0,
                    Trigger = laps[i].EndTrigger,
                });
            }

            RideStatistics ride = RideSummaryCalculator.Compute(samples, 0, samples.Count, ftp);
            encoder.WriteSession(new FitSession
            {
                MessageIndex = 0,
                StartTime = startTime,
                Timestamp = endTime,
                TotalElapsedTimeS = endTime - startTime,
                TotalTimerTimeS = ride.SampleCount,
                TotalDistanceM = ride.DistanceM,
                AvgSpeedMps = ride.AverageSpeedMps,
                MaxSpeedMps = ride.MaxSpeedMps,
                AvgHeartRateBpm = ride.AverageHeartRateBpm,
                MaxHeartRateBpm = ride.MaxHeartRateBpm,
                AvgCadenceRpm = ride.AverageCadenceRpm,
                MaxCadenceRpm = ride.MaxCadenceRpm,
                AvgPowerW = ride.AveragePowerW,
                MaxPowerW = ride.MaxPowerW,
                TotalAscentM = ride.AscentM,
                TotalWorkJ = ride.WorkKilojoules * 1000.0,
                FirstLapIndex = 0,
                NumLaps = (ushort)laps.Count,
                NormalizedPowerW = ride.NormalizedPowerW,
                TrainingStressScore = ride.TrainingStressScore,
                IntensityFactor = ride.IntensityFactor,
                ThresholdPowerW = ftp > 0 ? ftp : (double?)null,
            });
            encoder.WriteActivity(new FitActivity
            {
                Timestamp = endTime,
                TotalTimerTimeS = ride.SampleCount,
                NumSessions = 1,
                LocalTimestamp = unchecked((uint)((long)endTime + options.LocalUtcOffsetSeconds)),
            });

            RideSummaryDto summary = RideSummaryCalculator.Summarize(samples, ftp, lapSplits, segments, options.Zones);
            return new RideRecording(encoder.ToArray(), summary, RideSummaryJson.Write(summary));
        }

        private readonly struct Lap
        {
            public Lap(RideSplit split, FitLapTrigger endTrigger)
            {
                Split = split;
                EndTrigger = endTrigger;
            }

            public RideSplit Split { get; }

            public FitLapTrigger EndTrigger { get; }
        }
    }
}
