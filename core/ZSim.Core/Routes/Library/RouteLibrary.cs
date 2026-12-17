#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Routes.Library
{
    /// <summary>
    /// The routes the picker offers, by category: a descriptor per route and a loader that builds its <see cref="RouteTrack"/>
    /// the first time it is asked for (generated library routes cost a few milliseconds and a few hundred kilobytes each, so
    /// nothing is built until a rider picks it). Loaded tracks are cached until <see cref="ClearCache"/>. Safe to use from several
    /// threads: a route is built once even when two threads ask for it at the same time.
    /// </summary>
    /// <remarks>
    /// <see cref="CreateBuiltIn"/> returns the shipped routes: the three authored routes (<see cref="AuthoredRoutes"/>) and the
    /// Grand Tours profile approximations (<see cref="GrandTourRoutes"/>). Rider files are added with
    /// <see cref="Import.RouteFolderImporter"/>. <c>ZSim.Core.Ride.RouteCatalog.AddLibrary</c> makes a library's routes reachable by id
    /// from the ride engine (junction branches) and lists its descriptors for the picker.
    /// </remarks>
    public sealed class RouteLibrary
    {
        private readonly object _gate = new object();
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<string, Entry> _byId = new Dictionary<string, Entry>(StringComparer.Ordinal);

        /// <summary>
        /// A new library with the shipped routes: the routes of the hero worlds, W1 Costa d'Azahar and W2 Alta Montaña (their tracks
        /// built with the world network on first use), the authored City, Mountains and Sea routes, then the Grand Tours set.
        /// </summary>
        public static RouteLibrary CreateBuiltIn()
        {
            var library = new RouteLibrary();
            foreach (HeroWorld world in HeroWorlds.All)
            {
                foreach (RouteDescriptor descriptor in world.Descriptors)
                {
                    string id = descriptor.Id;
                    HeroWorld owner = world;
                    library.Register(descriptor, () => owner.Network.TryGetTrack(id, out RouteTrack? track) ? track : throw new InvalidOperationException("World " + owner.Id + " has no route " + id + "."));
                }
            }

            foreach (ProfileRoute route in AuthoredRoutes.All)
            {
                library.Register(route);
            }

            foreach (ProfileRoute route in GrandTourRoutes.All)
            {
                library.Register(route);
            }

            return library;
        }

        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _entries.Count;
                }
            }
        }

        /// <summary>Every descriptor, in the order the routes were registered.</summary>
        public IReadOnlyList<RouteDescriptor> Descriptors
        {
            get
            {
                lock (_gate)
                {
                    var descriptors = new RouteDescriptor[_entries.Count];
                    for (int i = 0; i < descriptors.Length; i++)
                    {
                        descriptors[i] = _entries[i].Descriptor;
                    }

                    return descriptors;
                }
            }
        }

        /// <summary>The categories that hold at least one route, in <see cref="RouteCategories.DisplayOrder"/>.</summary>
        public IReadOnlyList<RouteCategory> Categories
        {
            get
            {
                var present = new HashSet<RouteCategory>();
                lock (_gate)
                {
                    foreach (Entry entry in _entries)
                    {
                        present.Add(entry.Descriptor.Category);
                    }
                }

                var categories = new List<RouteCategory>();
                foreach (RouteCategory category in RouteCategories.DisplayOrder)
                {
                    if (present.Contains(category))
                    {
                        categories.Add(category);
                    }
                }

                return categories;
            }
        }

        /// <summary>The descriptors of one category, in registration order.</summary>
        public IReadOnlyList<RouteDescriptor> GetByCategory(RouteCategory category)
        {
            var descriptors = new List<RouteDescriptor>();
            lock (_gate)
            {
                foreach (Entry entry in _entries)
                {
                    if (entry.Descriptor.Category == category)
                    {
                        descriptors.Add(entry.Descriptor);
                    }
                }
            }

            return descriptors;
        }

        public bool Contains(string routeId)
        {
            return routeId != null && FindEntry(routeId) != null;
        }

        public bool TryGetDescriptor(string routeId, [NotNullWhen(true)] out RouteDescriptor? descriptor)
        {
            Entry? entry = routeId == null ? null : FindEntry(routeId);
            descriptor = entry?.Descriptor;
            return descriptor != null;
        }

        /// <summary>
        /// Adds a route whose track <paramref name="loader"/> builds on first use (it must return a track with the descriptor's id).
        /// A route with the same id is replaced in place, keeping its position in the listing.
        /// </summary>
        public void Register(RouteDescriptor descriptor, Func<RouteTrack> loader)
        {
            if (descriptor == null)
            {
                throw new ArgumentNullException(nameof(descriptor));
            }

            if (loader == null)
            {
                throw new ArgumentNullException(nameof(loader));
            }

            Add(new Entry(descriptor, loader, null));
        }

        /// <summary>Adds a route whose track is already loaded (an imported file). A route with the same id is replaced in place.</summary>
        public void Register(RouteDescriptor descriptor, RouteTrack track)
        {
            if (descriptor == null)
            {
                throw new ArgumentNullException(nameof(descriptor));
            }

            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            CheckId(descriptor, track);
            Add(new Entry(descriptor, null, track));
        }

        /// <summary>Adds a generated library route; its track is built on first use.</summary>
        public void Register(ProfileRoute route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            Register(route.Descriptor, route.Build);
        }

        public bool Remove(string routeId)
        {
            if (routeId == null)
            {
                return false;
            }

            lock (_gate)
            {
                if (!_byId.TryGetValue(routeId, out Entry? entry))
                {
                    return false;
                }

                _byId.Remove(routeId);
                _entries.Remove(entry);
                return true;
            }
        }

        /// <summary>True when the route's track is in memory (built, or registered already loaded).</summary>
        public bool IsLoaded(string routeId)
        {
            Entry? entry = routeId == null ? null : FindEntry(routeId);
            if (entry == null)
            {
                return false;
            }

            lock (entry.LoadGate)
            {
                return entry.Track != null;
            }
        }

        /// <summary>
        /// The track of a route, built on first use and cached. False only for an unknown id; an exception from the loader (or a
        /// track whose id is not the descriptor's) propagates and nothing is cached, so the next call tries again.
        /// </summary>
        public bool TryGetRoute(string routeId, [NotNullWhen(true)] out RouteTrack? route)
        {
            Entry? entry = routeId == null ? null : FindEntry(routeId);
            if (entry == null)
            {
                route = null;
                return false;
            }

            route = Load(entry);
            return true;
        }

        /// <summary>The track of a route (see <see cref="TryGetRoute"/>); throws <see cref="KeyNotFoundException"/> for an unknown id.</summary>
        public RouteTrack GetRoute(string routeId)
        {
            if (!TryGetRoute(routeId, out RouteTrack? route))
            {
                throw new KeyNotFoundException("No route with id '" + routeId + "' in the library.");
            }

            return route;
        }

        /// <summary>Drops the cached tracks of the routes that have a loader (the next request builds them again).</summary>
        public void ClearCache()
        {
            Entry[] entries;
            lock (_gate)
            {
                entries = _entries.ToArray();
            }

            foreach (Entry entry in entries)
            {
                if (entry.Loader != null)
                {
                    lock (entry.LoadGate)
                    {
                        entry.Track = null;
                    }
                }
            }
        }

        private static RouteTrack Load(Entry entry)
        {
            lock (entry.LoadGate)
            {
                if (entry.Track == null)
                {
                    RouteTrack track = entry.Loader!()
                        ?? throw new InvalidOperationException("The loader of route '" + entry.Descriptor.Id + "' returned no track.");
                    CheckId(entry.Descriptor, track);
                    entry.Track = track;
                }

                return entry.Track;
            }
        }

        private static void CheckId(RouteDescriptor descriptor, RouteTrack track)
        {
            if (!string.Equals(descriptor.Id, track.Id, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The track of route '" + descriptor.Id + "' has the id '" + track.Id + "'; a descriptor and its track must share the id.");
            }
        }

        private void Add(Entry entry)
        {
            lock (_gate)
            {
                if (_byId.TryGetValue(entry.Descriptor.Id, out Entry? existing))
                {
                    _entries[_entries.IndexOf(existing)] = entry;
                }
                else
                {
                    _entries.Add(entry);
                }

                _byId[entry.Descriptor.Id] = entry;
            }
        }

        private Entry? FindEntry(string routeId)
        {
            lock (_gate)
            {
                return _byId.TryGetValue(routeId, out Entry? entry) ? entry : null;
            }
        }

        private sealed class Entry
        {
            public Entry(RouteDescriptor descriptor, Func<RouteTrack>? loader, RouteTrack? track)
            {
                Descriptor = descriptor;
                Loader = loader;
                Track = track;
            }

            public RouteDescriptor Descriptor { get; }

            public Func<RouteTrack>? Loader { get; }

            /// <summary>Guarded by <see cref="LoadGate"/>.</summary>
            public RouteTrack? Track { get; set; }

            public object LoadGate { get; } = new object();
        }
    }
}
