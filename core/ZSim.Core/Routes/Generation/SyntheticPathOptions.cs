#nullable enable
using System.Collections.Generic;
using ZSim.Core.Routes.Import;

namespace ZSim.Core.Routes.Generation
{
    /// <summary>Settings of <see cref="SyntheticPathGenerator"/>. The same profile and the same options always give the same route.</summary>
    public sealed class SyntheticPathOptions
    {
        public string Id { get; set; } = "synthetic_route";

        public string Name { get; set; } = "Synthetic route";

        public string World { get; set; } = "any-route";

        public int Version { get; set; } = 1;

        /// <summary>Seed of the random source that chooses where the bends fall and how long the straights are.</summary>
        public int Seed { get; set; } = 1;

        /// <summary>Largest distance between samples in metres, 0.5 to 5 (the actual step is the profile length divided by a whole number of steps).</summary>
        public double StepM { get; set; } = 5.0;

        /// <summary>Smooth the resampled profile with the 11-point Savitzky-Golay filter before computing grades.</summary>
        public bool SmoothElevation { get; set; } = true;

        /// <summary>The window the grade is computed over, in metres.</summary>
        public double GradeWindowM { get; set; } = RouteSampleBuilder.DefaultGradeWindowM;

        /// <summary>Grades beyond this magnitude, in percent, are clamped to it.</summary>
        public double MaxGradePercent { get; set; } = RouteTrack.MaxGradePercent;

        /// <summary>Where the road starts hairpinning: stretches steeper than this (up or down), in percent, get switchbacks; flatter stretches get long bends.</summary>
        public double HairpinGradePercent { get; set; } = 7.0;

        /// <summary>
        /// The main direction of the route in degrees clockwise from north (0 is north). An open road never turns more than 90 degrees
        /// away from it; a loop starts along it.
        /// </summary>
        public double StartHeadingDeg { get; set; }

        /// <summary>Banking in degrees per unit of curvature (1 / radius in metres): a 100 m radius bend gets 1.2 degrees.</summary>
        public double BankDegPerCurvature { get; set; } = 120.0;

        /// <summary>Banking never exceeds this magnitude in degrees.</summary>
        public double MaxBankDeg { get; set; } = 6.0;

        public RouteSurface Surface { get; set; } = RouteSurface.Asphalt;

        public double WidthM { get; set; } = 6.0;

        public int LaneCount { get; set; } = 2;

        /// <summary>When set, the route gets a KOM segment of this name covering all of it (the climbs end in a summit banner).</summary>
        public string? KomSegmentName { get; set; }

        /// <summary>
        /// The character of the road: an open mountain road, a city circuit or a coastal loop (see <see cref="SyntheticPathTheme"/>).
        /// Null keeps the version-1 open road that every route generated before the themes existed was made with.
        /// </summary>
        public SyntheticPathTheme? Theme { get; set; }

        /// <summary>
        /// For a loop theme only: the corners of the circuit in metres (x east, z north), in riding order, without repeating the first
        /// one. The generator rounds the corners with the theme's corner radii and scales the outline so that one lap is exactly the
        /// profile length; the shape and the corner order are kept. The lap starts in the middle of the longest straight, and the loop
        /// is turned so that straight heads along <see cref="StartHeadingDeg"/> and moved so it starts at the origin, as every
        /// generated route does. Null lets the theme draw an outline from <see cref="Seed"/>.
        /// </summary>
        public IReadOnlyList<(double X, double Z)>? Outline { get; set; }

        /// <summary>A copy that can be changed without touching this one (the theme is copied too, the outline is shared: it is read-only).</summary>
        internal SyntheticPathOptions Clone()
        {
            var copy = (SyntheticPathOptions)MemberwiseClone();
            copy.Theme = Theme?.Clone();
            return copy;
        }
    }
}
