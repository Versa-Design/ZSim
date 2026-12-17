#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Routes.Worlds
{
    /// <summary>A world laid out as a road network: its id, Routes shelf, listed routes and network.</summary>
    public sealed class HeroWorld
    {
        private readonly Func<WorldNetwork> network;

        public HeroWorld(string id, RouteCategory category, IReadOnlyList<RouteDescriptor> descriptors, Func<WorldNetwork> network)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Category = category;
            Descriptors = descriptors ?? throw new ArgumentNullException(nameof(descriptors));
            this.network = network ?? throw new ArgumentNullException(nameof(network));
        }

        /// <summary>The world id its tracks carry (route.json <c>world</c>).</summary>
        public string Id { get; }

        /// <summary>The Routes shelf its routes are listed on.</summary>
        public RouteCategory Category { get; }

        /// <summary>The routes the Routes screen lists, in the map's order.</summary>
        public IReadOnlyList<RouteDescriptor> Descriptors { get; }

        /// <summary>The network, built on first use.</summary>
        public WorldNetwork Network
        {
            get { return network(); }
        }
    }

    /// <summary>The worlds laid out as road networks, in the order the Routes screen lists them.</summary>
    public static class HeroWorlds
    {
        private static readonly HeroWorld[] Worlds =
        {
            new HeroWorld(W1CostaAzahar.WorldId, RouteCategory.CostaAzahar, W1CostaAzahar.Descriptors, () => W1CostaAzahar.Network),
            new HeroWorld(W2AltaMontana.WorldId, RouteCategory.AltaMontana, W2AltaMontana.Descriptors, () => W2AltaMontana.Network),
        };

        public static IReadOnlyList<HeroWorld> All
        {
            get { return Worlds; }
        }

        public static bool TryGet(string? worldId, [NotNullWhen(true)] out HeroWorld? world)
        {
            foreach (HeroWorld candidate in Worlds)
            {
                if (string.Equals(candidate.Id, worldId, StringComparison.Ordinal))
                {
                    world = candidate;
                    return true;
                }
            }

            world = null;
            return false;
        }

        /// <summary>The world whose network holds this track (a route or a link track); false for any other track.</summary>
        public static bool TryGetWorldOf(RouteTrack? track, [NotNullWhen(true)] out HeroWorld? world)
        {
            if (track != null && TryGet(track.World, out world) && world.Network.Contains(track.Id))
            {
                return true;
            }

            world = null;
            return false;
        }
    }

    /// <summary>The worlds laid out as road networks, as the ride sees them.</summary>
    public static class WorldMaps
    {
        /// <summary>True when the routes of <paramref name="worldId"/> share their roads, so a segment has one best for the whole world.</summary>
        public static bool SharesSegments(string? worldId)
        {
            return HeroWorlds.TryGet(worldId, out _);
        }
    }
}
