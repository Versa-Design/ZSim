#nullable enable
using System.Collections.Generic;

namespace ZSim.Core.Routes.Import
{
    /// <summary>One point of a GPX track or route. Elevation is NaN when the file does not give one.</summary>
    public readonly struct GpxPoint
    {
        public GpxPoint(double latDeg, double lonDeg, double elevationM)
        {
            LatDeg = latDeg;
            LonDeg = lonDeg;
            ElevationM = elevationM;
        }

        public double LatDeg { get; }

        public double LonDeg { get; }

        /// <summary>Elevation in metres, or NaN when the point has none.</summary>
        public double ElevationM { get; }

        public bool HasElevation
        {
            get { return !double.IsNaN(ElevationM); }
        }
    }

    /// <summary>The route <see cref="GpxImporter"/> produced and what happened on the way.</summary>
    public sealed class GpxImportResult
    {
        internal GpxImportResult(
            RouteTrack route,
            IReadOnlyList<string> warnings,
            int rawPointCount,
            double rawLengthM,
            int clampedGradeSampleCount,
            bool isLoop)
        {
            Route = route;
            Warnings = warnings;
            RawPointCount = rawPointCount;
            RawLengthM = rawLengthM;
            ClampedGradeSampleCount = clampedGradeSampleCount;
            IsLoop = isLoop;
        }

        public RouteTrack Route { get; }

        /// <summary>Things the importer repaired or assumed, in plain words, for the import dialog and the log.</summary>
        public IReadOnlyList<string> Warnings { get; }

        /// <summary>Points read from the file (track points, or route points when the file has no track).</summary>
        public int RawPointCount { get; }

        /// <summary>The haversine length of the points kept, before resampling, in metres (horizontal distance, closing link included).</summary>
        public double RawLengthM { get; }

        /// <summary>Number of samples whose grade was beyond the limit and was clamped.</summary>
        public int ClampedGradeSampleCount { get; }

        /// <summary>True when the track was recognised as a circuit.</summary>
        public bool IsLoop { get; }
    }
}
