#nullable enable

namespace ZSim.Core.Routes.Library
{
    /// <summary>The shelves of the route picker.</summary>
    public enum RouteCategory
    {
        /// <summary>City circuits. Unused since M7 stage I (the authored routes moved to <see cref="Others"/>); kept so stored values keep their meaning.</summary>
        City = 0,

        /// <summary>Mountain roads and passes. Unused since M7 stage I (see <see cref="City"/>).</summary>
        Mountains = 1,

        /// <summary>Coastal roads. Unused since M7 stage I (see <see cref="City"/>).</summary>
        Sea = 2,

        /// <summary>Profile approximations of famous Grand Tour climbs and finishing circuits.</summary>
        GrandTours = 3,

        /// <summary>Routes the rider dropped into the routes folder (GPX or route.json files).</summary>
        Custom = 4,

        /// <summary>W1 Mediterranean Coast (shown name; was Costa d'Azahar): the routes of the hand-laid road network (ADR-0017).</summary>
        CostaAzahar = 5,

        /// <summary>W2 Northern Valleys (shown name; was Alta Montaña): the routes of the second road network (valley and pass).</summary>
        AltaMontana = 6,

        /// <summary>
        /// The authored routes of their own roads (Old Town Circuit, Sierra Pass, Seaside Loop): one shelf instead of a
        /// shelf each. Their scenery comes from <see cref="RouteWorldTheme"/>, not from the shelf.
        /// </summary>
        Others = 7,
    }

    /// <summary>The scenery the world builder dresses a library route with.</summary>
    public static class RouteCategories
    {
        /// <summary>The order the Routes screen shows the categories in: the worlds first, the user's own routes last.</summary>
        public static readonly System.Collections.Generic.IReadOnlyList<RouteCategory> DisplayOrder = new[]
        {
            RouteCategory.CostaAzahar,
            RouteCategory.AltaMontana,
            RouteCategory.GrandTours,
            RouteCategory.Others,
            RouteCategory.Custom,
        };
    }

    public enum RouteWorldTheme
    {
        City = 0,
        Mountain = 1,
        Coast = 2,
    }

    /// <summary>Where a library route comes from, for the credits and so approximations are never presented as the real thing.</summary>
    public enum RouteSourceKind
    {
        /// <summary>Designed for ZSim (or a route.json file someone authored), not modelled on a real road.</summary>
        Authored = 0,

        /// <summary>An elevation profile approximated from published kilometre-by-kilometre figures over a synthetic road: not the official route.</summary>
        ProfileApproximation = 1,

        /// <summary>Imported from a GPX file the rider supplied.</summary>
        GpxImport = 2,
    }
}
