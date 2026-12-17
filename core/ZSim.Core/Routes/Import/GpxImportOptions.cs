#nullable enable

namespace ZSim.Core.Routes.Import
{
    /// <summary>Settings of <see cref="GpxImporter"/>.</summary>
    public sealed class GpxImportOptions
    {
        /// <summary>Route id; derived from the name when null (lower case, letters and digits, underscores).</summary>
        public string? Id { get; set; }

        /// <summary>Route name; taken from the GPX track (or metadata) name when null, "Imported route" if the file has none.</summary>
        public string? Name { get; set; }

        /// <summary>World the route belongs to.</summary>
        public string World { get; set; } = "any-route";

        public int Version { get; set; } = 1;

        /// <summary>Distance between output samples in metres, 0.5 to 5. The actual step is the route length divided by a whole number of steps, so it is never more than this.</summary>
        public double StepM { get; set; } = 5.0;

        /// <summary>Smooth the elevation with the 11-point Savitzky-Golay filter (see <see cref="SavitzkyGolay"/>).</summary>
        public bool SmoothElevation { get; set; } = true;

        /// <summary>How many times the smoothing filter is applied; more passes smooth further (useful with a small <see cref="StepM"/>).</summary>
        public int SmoothingPasses { get; set; } = 1;

        /// <summary>The window the grade is computed over, in metres (grade smoothed over 5 m).</summary>
        public double GradeWindowM { get; set; } = RouteSampleBuilder.DefaultGradeWindowM;

        /// <summary>Grades beyond this magnitude, in percent, are clamped to it.</summary>
        public double MaxGradePercent { get; set; } = RouteTrack.MaxGradePercent;

        /// <summary>GPS points closer than this to the previous kept point are dropped, in metres.</summary>
        public double MinPointSpacingM { get; set; } = 0.05;

        /// <summary>Surface for the whole route (a GPX file does not say).</summary>
        public RouteSurface Surface { get; set; } = RouteSurface.Asphalt;

        /// <summary>Road width for the whole route in metres.</summary>
        public double WidthM { get; set; } = 6.0;

        public int LaneCount { get; set; } = 2;

        /// <summary>
        /// Treat a track whose end is within <see cref="LoopClosureToleranceM"/> of its start as a circuit: close the gap with a
        /// straight link, remove the net elevation drift, add a lap segment and set a clockwise/counter-clockwise direction.
        /// </summary>
        public bool DetectLoop { get; set; } = true;

        /// <summary>How close the end must be to the start for a track to count as a loop, in metres.</summary>
        public double LoopClosureToleranceM { get; set; } = 30.0;

        internal GpxImportOptions Clone()
        {
            return (GpxImportOptions)MemberwiseClone();
        }
    }
}
