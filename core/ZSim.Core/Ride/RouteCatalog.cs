#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Ride
{
    /// <summary>Finds the route a junction branch leads to (a branch names its target route id).</summary>
    public interface IRouteResolver
    {
        bool TryGetRoute(string routeId, [NotNullWhen(true)] out RouteTrack? route);
    }

    /// <summary>
    /// A route resolver that can also say what it holds, for the route picker: the descriptors of its routes, by category, without
    /// loading them. <see cref="IRouteResolver.TryGetRoute"/> then loads the one the rider picks.
    /// </summary>
    public interface IRouteDirectory : IRouteResolver
    {
        /// <summary>Every descriptor, in listing order.</summary>
        IReadOnlyList<RouteDescriptor> Descriptors { get; }

        /// <summary>The descriptors of one category, in listing order.</summary>
        IReadOnlyList<RouteDescriptor> GetDescriptors(RouteCategory category);

        bool TryGetDescriptor(string routeId, [NotNullWhen(true)] out RouteDescriptor? descriptor);
    }

    /// <summary>
    /// The routes of a world held in memory, by id: the simplest <see cref="IRouteResolver"/>. Route libraries added with
    /// <see cref="AddLibrary"/> are searched after the routes added directly, in the order they were added, and their routes are
    /// loaded on first use; their descriptors are what <see cref="IRouteDirectory"/> lists.
    /// </summary>
    public sealed class RouteCatalog : IRouteDirectory
    {
        private readonly Dictionary<string, RouteTrack> routes = new Dictionary<string, RouteTrack>(StringComparer.Ordinal);
        private readonly List<RouteLibrary> libraries = new List<RouteLibrary>();

        public RouteCatalog(IEnumerable<RouteTrack>? routes = null)
        {
            if (routes != null)
            {
                foreach (RouteTrack route in routes)
                {
                    Add(route);
                }
            }
        }

        /// <summary>The number of routes added directly (library routes are not counted).</summary>
        public int Count
        {
            get { return routes.Count; }
        }

        /// <summary>The libraries added with <see cref="AddLibrary"/>, in search order.</summary>
        public IReadOnlyList<RouteLibrary> Libraries
        {
            get { return libraries.AsReadOnly(); }
        }

        /// <summary>
        /// The descriptors of every library, in library order then listing order; when two libraries share an id, the first one's
        /// descriptor is listed, as that is the route <see cref="TryGetRoute"/> returns.
        /// </summary>
        public IReadOnlyList<RouteDescriptor> Descriptors
        {
            get { return Collect(null); }
        }

        /// <summary>Adds a route, or replaces the one with the same id.</summary>
        public void Add(RouteTrack route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            routes[route.Id] = route;
        }

        /// <summary>Adds a route library; adding the same library twice has no effect.</summary>
        public void AddLibrary(RouteLibrary library)
        {
            if (library == null)
            {
                throw new ArgumentNullException(nameof(library));
            }

            if (!libraries.Contains(library))
            {
                libraries.Add(library);
            }
        }

        /// <summary>Removes a library (for example the custom routes before a rescan of the routes folder).</summary>
        public bool RemoveLibrary(RouteLibrary library)
        {
            return library != null && libraries.Remove(library);
        }

        /// <summary>The descriptors of one category (see <see cref="Descriptors"/>).</summary>
        public IReadOnlyList<RouteDescriptor> GetDescriptors(RouteCategory category)
        {
            return Collect(category);
        }

        /// <summary>The descriptor of a library route; routes added directly have none.</summary>
        public bool TryGetDescriptor(string routeId, [NotNullWhen(true)] out RouteDescriptor? descriptor)
        {
            if (routeId != null)
            {
                foreach (RouteLibrary library in libraries)
                {
                    if (library.TryGetDescriptor(routeId, out descriptor))
                    {
                        return true;
                    }
                }
            }

            descriptor = null;
            return false;
        }

        /// <summary>The route with this id: a route added directly first, else the first library that has it (loading it if needed).</summary>
        public bool TryGetRoute(string routeId, [NotNullWhen(true)] out RouteTrack? route)
        {
            if (routeId == null)
            {
                route = null;
                return false;
            }

            if (routes.TryGetValue(routeId, out route))
            {
                return true;
            }

            foreach (RouteLibrary library in libraries)
            {
                if (library.TryGetRoute(routeId, out route))
                {
                    return true;
                }
            }

            route = null;
            return false;
        }

        private IReadOnlyList<RouteDescriptor> Collect(RouteCategory? category)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var descriptors = new List<RouteDescriptor>();
            foreach (RouteLibrary library in libraries)
            {
                foreach (RouteDescriptor descriptor in library.Descriptors)
                {
                    // The first library with an id wins, whatever the category asked for, so the listing matches TryGetRoute.
                    if (seen.Add(descriptor.Id) && (!category.HasValue || descriptor.Category == category.Value))
                    {
                        descriptors.Add(descriptor);
                    }
                }
            }

            return descriptors;
        }
    }
}
