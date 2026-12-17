#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using ZSim.Core.Routes;

namespace ZSim.Core.Ride
{
    /// <summary>What a time-trial split marks.</summary>
    public enum TimeTrialSplitKind
    {
        /// <summary>A lap line of a loop.</summary>
        Lap = 0,

        /// <summary>The end of a timed sprint or KOM segment.</summary>
        Segment = 1,

        /// <summary>Every 5 km from the start.</summary>
        Distance = 2,
    }

    /// <summary>One split of a time trial (or of a ride against a ghost): where, when, and against the ghost.</summary>
    public readonly struct TimeTrialSplit
    {
        public TimeTrialSplit(int number, TimeTrialSplitKind kind, string label, double distanceM, double timeS, double? deltaS)
        {
            Number = number;
            Kind = kind;
            Label = label;
            DistanceM = distanceM;
            TimeS = timeS;
            DeltaS = deltaS;
        }

        /// <summary>1 for the first split.</summary>
        public int Number { get; }

        public TimeTrialSplitKind Kind { get; }

        /// <summary>The segment's name, the lap number ("2") or the distance in km ("10").</summary>
        public string Label { get; }

        /// <summary>Distance from the start, m.</summary>
        public double DistanceM { get; }

        /// <summary>Moving time at the split, s.</summary>
        public double TimeS { get; }

        /// <summary>Behind (+) or ahead of (-) the ghost at the same distance, s; null without a ghost.</summary>
        public double? DeltaS { get; }
    }

    /// <summary>
    /// The time trial and the ghost: where the ghost rides, the live gap to it, and the splits at
    /// every lap line, every timed segment end and every 5 km (in a time trial, and in any ride with a ghost).
    /// </summary>
    public sealed partial class RideEngine
    {
        /// <summary>Distance between two distance splits, m.</summary>
        public const double SplitEveryM = 5000.0;

        private readonly List<TimeTrialSplit> splits = new List<TimeTrialSplit>(16);
        private int splitLapsSeen;
        private int splitSegmentsSeen;
        private int splitDistancesSeen;

        /// <summary>The ride has a ghost to race (<see cref="RideSetup.Ghost"/>).</summary>
        public bool HasGhost
        {
            get { return ghostTrace != null; }
        }

        /// <summary>The ghost's whole riding time, s (its best); NaN without a ghost.</summary>
        public double GhostTimeS
        {
            get { return ghostTrace?.DurationS ?? double.NaN; }
        }

        /// <summary>Splits are taken: a time trial, or any ride with a ghost.</summary>
        public bool TakesSplits
        {
            get { return mode == RideMode.TimeTrial || ghostTrace != null; }
        }

        /// <summary>The splits so far, in order.</summary>
        public IReadOnlyList<TimeTrialSplit> Splits
        {
            get { return splits; }
        }

        /// <summary>The player's distance from its start, m.</summary>
        public double DistanceFromStartM
        {
            get { return player.RouteDistanceM - ghostStartRouteDistanceM; }
        }

        /// <summary>
        /// Behind (+) or ahead of (-) the ghost, s: the player's moving time now against the ghost's time at the player's
        /// distance; past the ghost's finish, against its whole time. Null without a ghost.
        /// </summary>
        public double? GhostDeltaS
        {
            get
            {
                if (ghostTrace == null)
                {
                    return null;
                }

                return DeltaAt(DistanceFromStartM, movingTimeS);
            }
        }

        /// <summary>Where the ghost rides now (its route, position and lane); false without a ghost.</summary>
        public bool TryGetGhostPose(out RouteTrack route, out double positionS, out double laneM)
        {
            if (ghostTrace == null)
            {
                route = player.Route.Track;
                positionS = 0.0;
                laneM = 0.0;
                return false;
            }

            GhostSample ghost = ghostTrace.Sample(movingTimeS);
            route = ghostRoute.Track;
            positionS = ghostRoute.Locate(ghostStartRouteDistanceM + ghost.DistanceM, wrapRoad, out _);
            laneM = ghostLaneM;
            return true;
        }

        private double? DeltaAt(double distanceM, double timeS)
        {
            if (ghostTrace == null)
            {
                return null;
            }

            double ghostTime = ghostTrace.TimeAtDistance(distanceM);
            return double.IsNaN(ghostTime) ? timeS - ghostTrace.DurationS : timeS - ghostTime;
        }

        /// <summary>After the player moved: a split at each new lap, timed segment end and 5 km.</summary>
        private void UpdateSplits()
        {
            if (!TakesSplits || state != RideState.Riding)
            {
                return;
            }

            while (splitLapsSeen < lapResults.Count)
            {
                LapResult lap = lapResults[splitLapsSeen++];
                if (lap.IsFullLap)
                {
                    AddSplit(TimeTrialSplitKind.Lap, lap.LapNumber.ToString(CultureInfo.InvariantCulture));
                }
            }

            while (splitSegmentsSeen < segmentResults.Count)
            {
                SegmentResult segment = segmentResults[splitSegmentsSeen++];
                AddSplit(TimeTrialSplitKind.Segment, segment.Name);
            }

            double from = DistanceFromStartM;
            while (from >= (splitDistancesSeen + 1) * SplitEveryM)
            {
                splitDistancesSeen++;
                AddSplit(TimeTrialSplitKind.Distance, (splitDistancesSeen * SplitEveryM / 1000.0).ToString("0", CultureInfo.InvariantCulture));
            }
        }

        private void AddSplit(TimeTrialSplitKind kind, string label)
        {
            double distance = DistanceFromStartM;
            splits.Add(new TimeTrialSplit(splits.Count + 1, kind, label, distance, movingTimeS, DeltaAt(distance, movingTimeS)));
            events |= RideEvents.Split;
        }
    }
}
