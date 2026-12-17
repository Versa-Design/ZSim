#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.RideSummary;
using ZSim.Core.Workouts;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// What a finished ride leaves ("summary" and "Ride file"): the FIT file and summary.json from the
    /// recorder (statistics by RideSummaryCalculator), the segment and lap results, the race standings, the FTP test result.
    /// </summary>
    public sealed class RideResult
    {
        internal RideResult(
            RideMode mode,
            RideFinishReason finishReason,
            RideRecording? recording,
            IReadOnlyList<SegmentResult> segments,
            IReadOnlyList<LapResult> laps,
            IReadOnlyList<RaceStanding> raceStandings,
            FtpTestResult? ftpTest,
            double elapsedS,
            double movingTimeS,
            double distanceM,
            double? routeTimeS,
            bool routePersonalBest,
            double? previousRouteBestS,
            bool isDemo)
        {
            Mode = mode;
            FinishReason = finishReason;
            Recording = recording;
            Segments = segments;
            Laps = laps;
            RaceStandings = raceStandings;
            FtpTest = ftpTest;
            ElapsedS = elapsedS;
            MovingTimeS = movingTimeS;
            DistanceM = distanceM;
            RouteTimeS = routeTimeS;
            RoutePersonalBest = routePersonalBest;
            PreviousRouteBestS = previousRouteBestS;
            IsDemo = isDemo;
        }

        public RideMode Mode { get; }

        public RideFinishReason FinishReason { get; }

        /// <summary>The recorder's output; null when the ride never got going (no sample was taken).</summary>
        public RideRecording? Recording { get; }

        /// <summary>The statistics of the ride (RideSummaryCalculator through the recorder); null without a recording.</summary>
        public RideSummaryDto? Summary
        {
            get { return Recording?.Summary; }
        }

        /// <summary>The FIT activity file (empty without a recording).</summary>
        public byte[] FitBytes
        {
            get { return Recording?.FitBytes ?? Array.Empty<byte>(); }
        }

        /// <summary>The content of summary.json (empty without a recording).</summary>
        public string SummaryJson
        {
            get { return Recording?.SummaryJson ?? string.Empty; }
        }

        public IReadOnlyList<SegmentResult> Segments { get; }

        public IReadOnlyList<LapResult> Laps { get; }

        /// <summary>The results board of a race (empty in the other modes).</summary>
        public IReadOnlyList<RaceStanding> RaceStandings { get; }

        /// <summary>The FTP estimate of an FTP or ramp test (FtpTestProtocols over the 1 Hz power); null in the other modes.</summary>
        public FtpTestResult? FtpTest { get; }

        /// <summary>From go to the finish on the ride clock, pauses included, s.</summary>
        public double ElapsedS { get; }

        /// <summary>Time spent riding (auto-pauses and the pause menu excluded), s.</summary>
        public double MovingTimeS { get; }

        /// <summary>Distance ridden, m.</summary>
        public double DistanceM { get; }

        /// <summary>Time from go to the finish line when the ride ended there (Route, Race, Time trial, Ghost), s.</summary>
        public double? RouteTimeS { get; }

        /// <summary>The route time beat the stored best (or there was none).</summary>
        public bool RoutePersonalBest { get; }

        public double? PreviousRouteBestS { get; }

        /// <summary>Ridden on the demo bike: nothing counted for personal bests.</summary>
        public bool IsDemo { get; }
    }
}
