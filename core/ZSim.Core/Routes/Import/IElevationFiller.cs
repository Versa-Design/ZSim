#nullable enable
using System.Collections.Generic;

namespace ZSim.Core.Routes.Import
{
    /// <summary>
    /// Supplies elevations for GPX points that have none (a route drawn on a map, a file exported without <c>ele</c>), so a
    /// digital elevation model service can be plugged into the importer later. The importer only calls it
    /// when at least one point lacks an elevation, and only takes values for those points: elevations the file already has are
    /// never replaced.
    /// </summary>
    public interface IElevationFiller
    {
        /// <summary>A short name for the import report (for example the service's name).</summary>
        string Name { get; }

        /// <summary>
        /// Returns the points with as many missing elevations filled in as the filler can: the same number of points in the same
        /// order with the same latitude and longitude; a point it cannot fill keeps <see cref="double.NaN"/>. It may block (the
        /// importer is meant to run off the main thread) and should not throw for points it does not know.
        /// </summary>
        IReadOnlyList<GpxPoint> Fill(IReadOnlyList<GpxPoint> points);
    }

    /// <summary>The default <see cref="IElevationFiller"/>: fills nothing, so a GPX file without elevations imports flat.</summary>
    public sealed class NoElevationFiller : IElevationFiller
    {
        public static readonly NoElevationFiller Instance = new NoElevationFiller();

        private NoElevationFiller()
        {
        }

        public string Name
        {
            get { return "none"; }
        }

        public IReadOnlyList<GpxPoint> Fill(IReadOnlyList<GpxPoint> points)
        {
            return points;
        }
    }
}
