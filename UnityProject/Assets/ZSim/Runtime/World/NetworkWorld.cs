#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.Demo;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Builds a hand-laid road network world once at ride start, whichever of its routes is ridden: every road
    /// once (a town circuit as one loop, every other link along its own direction), an asphalt plate at each fork, the ground
    /// from the samples of all roads shaped by the world's own land, then each road dressed by its biome and the living layer
    /// along the ridden route. W1 Costa d'Azahar: the shoreline, cliffs, lagoon basin and flat rice fields, the sea, the town,
    /// its white and red posts. W2 Alta Montaña: the valley, the massif and the lake's bowl (<see cref="W2Terrain"/>), the river,
    /// its bridges and the lake's water (<see cref="RiverBuilder"/>), no sea and no snow. Nothing is rebuilt when the rider
    /// turns: the same world holds every route.
    /// </summary>
    public static class NetworkWorld
    {
        /// <summary>What the ride controller hands over: where to build, the scene's materials and the ridden route.</summary>
        public sealed class Inputs
        {
            public Transform Root = null!;
            public Transform? Rider;
            public Material? Road;
            public Material? Marking;
            public Material? Ground;
            public Material? Sea;
            public int Seed;
            public RouteTrack Route = null!;
        }

        /// <summary>What was built: the context of the ridden route (for the living layer and the finish arch) and the ground height.</summary>
        public sealed class Result
        {
            public WorldContext? Context;
            public WorldLife? Life;
            public Func<float, float, float> GroundHeight = (x, z) => 0f;
            public float SeaLevelY;
            public int RoadCount;
            public int ForkCount;
        }

        /// <summary>One road of the world as it is drawn and dressed: a track along the link and the link's biome.</summary>
        private readonly struct Road
        {
            public Road(RouteTrack track, WorldBiome biome)
            {
                Track = track;
                Biome = biome;
            }

            public RouteTrack Track { get; }

            public WorldBiome Biome { get; }
        }

        /// <summary>W2: snow from this height up, on the highest tops only (the summit road is at 1,210 m).</summary>
        public const float SnowAboveM = 1650f;

        public static bool IsNetworkRoute(RouteTrack? track)
        {
            return HeroWorlds.TryGetWorldOf(track, out _);
        }

        /// <summary>Builds the whole world in one call (scripted runs and tests), with the builders' one-call forms.</summary>
        public static Result Build(Inputs inputs)
        {
            var result = new Result();
            System.Collections.IEnumerator steps = BuildSteps(inputs, result, false);
            while (steps.MoveNext())
            {
            }

            return result;
        }

        /// <summary>
        /// Builds the world into <paramref name="result"/> in steps (point 9): each step yields the share of the
        /// build done so far (a float from 0 to 1, from the phase times measured on W1 and W2), so a loading screen can show a
        /// frame between them. The world is the same as <see cref="Build"/>'s. <paramref name="fine"/> also steps
        /// inside the long pieces (the ground every few rows, the river, the paint every few thousand vertices), so on a slow
        /// tablet the bar moves every second or two; without it each piece is built in one call, as <see cref="Build"/> does.
        /// </summary>
        public static System.Collections.IEnumerator BuildSteps(Inputs inputs, Result result, bool fine = true)
        {
            var clock = Stopwatch.StartNew();
            if (!HeroWorlds.TryGetWorldOf(inputs.Route, out HeroWorld? world))
            {
                throw new ArgumentException("Route " + inputs.Route.Id + " belongs to no road network world.", nameof(inputs));
            }

            WorldNetwork network = world.Network;
            bool alta = world.Id == W2AltaMontana.WorldId;
            string label = world.Id.ToUpperInvariant();
            RouteWorldTheme worldTheme = alta ? RouteWorldTheme.Mountain : RouteWorldTheme.Coast;
            List<Road> roads = RoadsOf(network);
            var samples = new List<RouteSample>();
            foreach (Road road in roads)
            {
                samples.AddRange(road.Track.Samples);
            }

            // The turns at places cut inside the corners: their asphalt counts as road for the ground.
            foreach (WorldPlaceTurn turn in network.PlaceTurns)
            {
                samples.AddRange(turn.Track.Samples);
            }

            W1Terrain? coast = alta ? null : new W1Terrain(network);
            W2Terrain? mountains = alta ? new W2Terrain(network) : null;
            IGroundOverlay terrain = mountains != null ? mountains : coast!;
            Bounds bounds = RoadRibbonBuilder.BoundsOf(samples);
            const float seaLevel = 0f;
            var shape = new RoadRibbonBuilder.GroundShape(samples, bounds, Vector2.right, seaLevel, inputs.Seed, worldTheme, terrain);
            result.SeaLevelY = seaLevel;
            result.GroundHeight = (x, z) => RoadRibbonBuilder.GroundHeight(samples, x, z, shape);
            result.RoadCount = roads.Count;

            Transform root = inputs.Root;
            var grounds = new List<MeshRenderer>();
            var roadRoot = Child(root, "Roads");
            Dictionary<string, Meeting> meetings = MeetingsOf(network, roads);
            var clear = new List<Vector3>();
            foreach (KeyValuePair<string, Meeting> meeting in meetings)
            {
                if (meeting.Value.ClearM > 0f)
                {
                    WorldPlace place = network.Map.Place(meeting.Key);
                    clear.Add(new Vector3((float)place.X, (float)place.Z, meeting.Value.ClearM));
                }
            }

            for (int i = 0; i < roads.Count; i++)
            {
                Road road = roads[i];
                Transform parent = Child(roadRoot, road.Track.Id);
                AddMesh(parent, "Road", RoadRibbonBuilder.BuildRoad(road.Track), inputs.Road, ShadowCastingMode.Off);
                AddMesh(parent, "EdgeLines", RoadRibbonBuilder.BuildEdgeLines(road.Track, clear), inputs.Marking, ShadowCastingMode.Off);
                AddMesh(parent, "CentreDashes", RoadRibbonBuilder.BuildCentreDashes(road.Track, clear), inputs.Marking, ShadowCastingMode.Off);
                if (fine)
                {
                    yield return 0.03f * (i + 1) / roads.Count;
                }
            }

            // A patch of asphalt under every turn at a place, 2 cm under the roads so the two never flicker where they overlap.
            Transform turnRoot = Child(roadRoot, "Turns");
            var turnMarks = new List<PlaceTurnMark>();
            foreach (WorldPlaceTurn turn in network.PlaceTurns)
            {
                Transform parent = Child(turnRoot, turn.Track.Id);
                parent.localPosition = new Vector3(0f, -0.02f, 0f);
                AddMesh(parent, "Patch", RoadRibbonBuilder.BuildRoad(turn.Track), inputs.Road, ShadowCastingMode.Off);
                RouteSample first = turn.Track.GetSample(0);
                turnMarks.Add(new PlaceTurnMark(new Vector3((float)turn.X, (float)first.Y, (float)turn.Z), (float)turn.RadiusM, (float)turn.TangentM));
            }

            var forks = new List<Vector3>();
            result.ForkCount = BuildForkPlates(roadRoot, network, samples, inputs.Road, forks, meetings);
            long roadsMs = clock.ElapsedMilliseconds;
            yield return 0.04f;

            // The far ground: one block of 241 x 241 heights, 23 s of W1 on a low-end tablet with the strips.
            if (fine)
            {
                var far = new RoadRibbonBuilder.MeshSlot();
                System.Collections.IEnumerator sub = RoadRibbonBuilder.BuildGroundSteps(samples, shape, 240, true, far);
                while (sub.MoveNext())
                {
                    yield return Share(sub.Current, 0.04f, 0.12f);
                }

                grounds.Add(AddMesh(root, "GroundFar", far.Mesh!, inputs.Ground, ShadowCastingMode.On));
            }
            else
            {
                grounds.Add(AddMesh(root, "GroundFar", RoadRibbonBuilder.BuildGround(samples, shape, 240, true), inputs.Ground, ShadowCastingMode.On));
            }

            // The ground takes about 9 s of W1 on the tablet: a frame after each piece keeps the loading screen moving.
            yield return 0.12f;
            for (int i = 0; i < roads.Count; i++)
            {
                Road road = roads[i];
                float from = 0.12f + (0.18f * i / roads.Count);
                float to = 0.12f + (0.18f * (i + 1) / roads.Count);
                Mesh strip;
                if (fine)
                {
                    var slot = new RoadRibbonBuilder.MeshSlot();
                    System.Collections.IEnumerator sub = RoadRibbonBuilder.BuildGroundStripSteps(road.Track.Samples, samples, shape, 2, true, forks, slot);
                    while (sub.MoveNext())
                    {
                        yield return Share(sub.Current, from, to);
                    }

                    strip = slot.Mesh!;
                }
                else
                {
                    strip = RoadRibbonBuilder.BuildGroundStrip(road.Track.Samples, samples, shape, 2, true, forks);
                }

                grounds.Add(AddMesh(root, "Ground " + road.Track.Id, strip, inputs.Ground, ShadowCastingMode.On));
                yield return to;
            }

            if (coast != null)
            {
                AddMesh(root, "Sea", RoadRibbonBuilder.BuildSea(bounds.center, (shape.HalfSizeM + 1600f) * 2f, seaLevel, 220), inputs.Sea, ShadowCastingMode.Off);
            }

            long groundMs = clock.ElapsedMilliseconds - roadsMs;

            yield return 0.30f;
            if (inputs.Rider == null)
            {
                yield break;
            }

            var context = new WorldContext(inputs.Route, worldTheme, result.GroundHeight, root, inputs.Rider, inputs.Seed)
            {
                Probe = (float x, float z, out float distance) => RoadRibbonBuilder.GroundHeight(samples, x, z, shape, out distance),
                RoadProbe = (float x, float z, out float distance, out float roadY) => RoadRibbonBuilder.GroundHeight(samples, x, z, shape, out distance, out roadY),
                Centre = shape.Centre,
                RouteRadiusM = shape.RouteRadiusM,
                SeaDirection = Vector2.right,
                SeaLevelY = seaLevel,
                SeaReachM = shape.SeaReachM,
                ShoreY = seaLevel + 1.2f,
                FarHillsStartM = shape.MountainStartM,
                RouteMinY = bounds.min.y,
                RouteMaxY = bounds.max.y,
                ShoreBeyond = coast != null ? (x, z) => coast.BeyondShore(x, z, out _) : (Func<float, float, float>?)null,
                Snow = true,
                SnowAboveY = alta ? SnowAboveM : float.NaN,
                Asturias = alta,
                Banks = mountains != null ? mountains.Banks : (Func<float, float, float>?)null,
                Forks = forks,
                PlaceTurns = turnMarks,
                Villages = BrandPlacement.VillageStretches(inputs.Route, network.Map.Places),
                // The tier's density: 0.25 at Low to 1 at Ultra; read at the build, so a tier change applies next ride.
                // A split-screen ride of 3 or 4 panes on Low plants 0.6 of it.
                Density = FeatureSwitches.Density(ZSim.Core.Quality.QualityTierCatalog.Get(QualityTierController.Applied ?? QualityTierController.EffectiveTier()).VegetationDensity)
                    * RideCulling.Trim(QualityTierController.Applied ?? QualityTierController.EffectiveTier()).DensityFactor,
            };
            if (!context.CreateMaterials())
            {
                ZSimRuntime.Log.Warning("World", "world shader " + WorldContext.ShaderResource + " not in the build; " + label + " has roads and ground only");
                yield break;
            }

            WorldSky.Apply(worldTheme);
            var phases = new System.Text.StringBuilder();
            long phase = clock.ElapsedMilliseconds;
            void Phase(string name)
            {
                long now = clock.ElapsedMilliseconds;
                phases.Append(phases.Length > 0 ? ", " : string.Empty).Append(name).Append(' ').Append(now - phase).Append(" ms");
                phase = now;
            }

            // W2's waters come before the painting: the river's channel ground is painted with the rest.
            WorldFootprints? water = null;
            int bridges = 0;
            if (mountains != null)
            {
                var tracks = new List<RouteTrack>(roads.Count);
                foreach (Road road in roads)
                {
                    tracks.Add(road.Track);
                }

                RiverBuilder.Built waters;
                if (fine)
                {
                    // 13.7 s on a low-end tablet: the channel in rows, then the water, the stone and the footprints.
                    waters = new RiverBuilder.Built();
                    System.Collections.IEnumerator sub = RiverBuilder.BuildSteps(context, Child(root, "Waters"), mountains, tracks, inputs.Sea, inputs.Ground, waters);
                    while (sub.MoveNext())
                    {
                        yield return Share(sub.Current, 0.30f, 0.45f);
                    }
                }
                else
                {
                    waters = RiverBuilder.Build(context, Child(root, "Waters"), mountains, tracks, inputs.Sea, inputs.Ground);
                }

                if (waters.Channel != null)
                {
                    grounds.Add(waters.Channel);
                }

                water = waters.Water;
                bridges = waters.Bridges;
            }

            Phase("waters");
            yield return 0.45f;

            // What stands near the roads stands on the ground as built (the strips and the river's channel).
            var nearGround = new List<MeshFilter>();
            foreach (MeshRenderer ground in grounds)
            {
                if (ground.gameObject.name != "GroundFar")
                {
                    nearGround.Add(ground.GetComponent<MeshFilter>());
                }
            }

            context.MeshGround = new MeshHeights(nearGround);
            Material? worldGround = WorldGround.MakeMaterial(inputs.Ground != null ? inputs.Ground.mainTexture : null);
            if (worldGround != null)
            {
                for (int i = 0; i < grounds.Count; i++)
                {
                    MeshRenderer ground = grounds[i];
                    if (fine)
                    {
                        // 7 s of W2 on a low-end tablet: a frame every few thousand vertices.
                        System.Collections.IEnumerator sub = WorldGround.PaintSteps(ground.GetComponent<MeshFilter>().sharedMesh, context);
                        while (sub.MoveNext())
                        {
                            yield return Share(sub.Current, 0.45f + (0.12f * i / grounds.Count), 0.45f + (0.12f * (i + 1) / grounds.Count));
                        }
                    }
                    else
                    {
                        WorldGround.Paint(ground.GetComponent<MeshFilter>().sharedMesh, context);
                    }

                    ground.sharedMaterial = worldGround;
                }
            }

            Phase("paint");
            yield return 0.57f;

            // Each road dressed by its biome; the town first, so the other roads' trees keep off its streets and blocks.
            var contexts = new List<WorldContext>(roads.Count);
            for (int i = 0; i < roads.Count; i++)
            {
                Road road = roads[i];
                RouteWorldTheme theme = alta ? RouteWorldTheme.Mountain : road.Biome == WorldBiome.Town ? RouteWorldTheme.City : RouteWorldTheme.Coast;
                contexts.Add(context.ForRoad(road.Track, theme, road.Biome, 97 * (i + 1)));
            }

            var cityRoot = Child(root, "GeneratedCity");
            WorldFootprints? town = null;
            for (int i = 0; i < roads.Count; i++)
            {
                if (roads[i].Biome == WorldBiome.Town)
                {
                    var others = new List<RouteTrack>();
                    foreach (Road other in roads)
                    {
                        if (other.Biome != WorldBiome.Town)
                        {
                            others.Add(other.Track);
                        }
                    }

                    int buildings = CityBlocks.Build(contexts[i], cityRoot, others);
                    town = contexts[i].Footprints;
                    ZSimRuntime.Log.Info("World", "W1 town: " + buildings + " buildings");
                }
            }

            context.Blocked = town ?? water;
            string asturias = string.Empty;
            if (mountains != null && water != null)
            {
                // The fields mark their walls and hedges on the water's footprint map before the trees are planted.
                var dressed = new List<AsturianDressing.Road>(roads.Count);
                foreach (Road road in roads)
                {
                    dressed.Add(new AsturianDressing.Road(LinkOfRoad(network, road.Track), road.Track, road.Biome));
                }

                long dressFrom = clock.ElapsedMilliseconds;
                // The village first: the fields and the trees keep off its houses.
                string village = AsturianVillage.Build(context, Child(root, "Soto"), network, mountains, water);
                asturias = village + ", " + AsturianDressing.Build(context, Child(root, "Asturias"), network, mountains, water, dressed);
                asturias += " in " + (clock.ElapsedMilliseconds - dressFrom) + " ms";
            }
            Phase("town and dressing");
            yield return 0.67f;
            var vegetationRoot = Child(root, "GeneratedVegetation");
            var routeLinks = LinksOf(network.Map, inputs.Route.Id);
            var propsRoot = Child(root, "RoadsideOffRoute");
            int trees = 0;
            for (int i = 0; i < roads.Count; i++)
            {
                WorldContext road = contexts[i];
                if (road.Footprints == null)
                {
                    road.Blocked = town ?? water;
                }

                float roadFrom = 0.67f + (0.27f * i / roads.Count);
                float roadSpan = 0.27f / roads.Count;
                context.AddMesh(root, "Shoulders " + road.Track.Id, WorldGround.BuildShoulders(road.Track, inputs.Seed + i, alta ? 0.45f : 1f), context.SolidFar, context.FarLayer, false);
                if (fine)
                {
                    // A frame between a road's shoulders, its trees and its roadside (0.5 s of W1's longest road on the PC).
                    yield return roadFrom + (roadSpan * 0.2f);
                }

                var generated = new WorldVegetation(road);
                generated.Build(Child(vegetationRoot, road.Track.Id));
                trees += generated.TreeCount;
                if (fine)
                {
                    yield return roadFrom + (roadSpan * 0.7f);
                }

                if (!routeLinks.Contains(LinkOfRoad(network, road.Track)))
                {
                    // Roads the ridden route does not take get their posts, stones and rails; the route's own get the living layer.
                    RoadsideProps.Build(road, Child(propsRoot, road.Track.Id), new List<RoadsideEvent>());
                }

                if (coast != null && roads[i].Biome == WorldBiome.Marsh && roads[i].Track.IsClosedLoop)
                {
                    MarshFeatures.Build(road, root, coast);
                }

                // The longest step (about 9 s of W1 on the tablet): a frame between roads keeps the loading screen moving.
                yield return 0.67f + (0.27f * (i + 1) / roads.Count);
            }

            Phase("trees and roadside");
            yield return 0.94f;
            int posts = alta ? 0 : BuildPosts(context, Child(root, "Posts"), roads);
            List<(double From, double To)> repeats = RepeatedStretches(network, inputs.Route);
            if (repeats.Count > 0)
            {
                context.Repeats = s =>
                {
                    foreach ((double from, double to) in repeats)
                    {
                        if (s >= from && s <= to)
                        {
                            return true;
                        }
                    }

                    return false;
                };
            }

            long dressMs = clock.ElapsedMilliseconds - roadsMs - groundMs;
            result.Context = context;
            result.Life = WorldLife.Build(context);
            context.MeshGround = null;
            Phase("posts and living layer");
            ZSimRuntime.Log.Info("World", label + " build phases: " + phases);
            ZSimRuntime.Log.Info("World", label + " network world: " + roads.Count + " roads, " + result.ForkCount + " forks, " + samples.Count + " samples, " + trees
                + " trees, " + posts + " posts, " + (alta ? bridges + " bridges, " + asturias + ", " : string.Empty) + repeats.Count + " repeated stretches; roads " + roadsMs + " ms, ground " + groundMs + " ms, dressing " + dressMs + " ms, total " + clock.ElapsedMilliseconds + " ms");
            yield return 1f;
        }

        /// <summary>A share between <paramref name="from"/> and <paramref name="to"/> from a sub-step's own share done (0 to 1).</summary>
        private static float Share(object? done, float from, float to)
        {
            return from + ((to - from) * (done is float f ? Mathf.Clamp01(f) : 0f));
        }

        /// <summary>
        /// The stretches of a listed route on links it already rode earlier (in either direction), as route distances: the
        /// living layer is laid on the first pass only. Empty for a route that rides every link once, and for a link track.
        /// </summary>
        private static List<(double From, double To)> RepeatedStretches(WorldNetwork network, RouteTrack route)
        {
            var stretches = new List<(double From, double To)>();
            WorldRoute? listed = null;
            foreach (WorldRoute candidate in network.Map.Routes)
            {
                if (candidate.Id == route.Id)
                {
                    listed = candidate;
                }
            }

            if (listed == null)
            {
                return stretches;
            }

            var ridden = new HashSet<string>(StringComparer.Ordinal);
            var starts = new List<double>();
            int cursor = 0;
            foreach (WorldStep step in listed.Steps)
            {
                WorldLink link = network.Map.Link(step.LinkId);
                WorldPlace place = network.Map.Place(step.Forward ? link.From : link.To);
                // Every step starts on a sample that is exactly its start place.
                while (cursor < route.SampleCount - 1)
                {
                    RouteSample sample = route.GetSample(cursor);
                    double dx = sample.X - place.X;
                    double dz = sample.Z - place.Z;
                    if (dx * dx + dz * dz < 0.01)
                    {
                        break;
                    }

                    cursor++;
                }

                starts.Add(route.GetSample(cursor).S);
                cursor = Math.Min(route.SampleCount - 1, cursor + 1);
            }

            for (int i = 0; i < listed.Steps.Count; i++)
            {
                double from = starts[i];
                double to = i + 1 < starts.Count ? starts[i + 1] : route.LastS;
                if (!ridden.Add(listed.Steps[i].LinkId))
                {
                    stretches.Add((from, to));
                }
            }

            return stretches;
        }

        /// <summary>White roadside posts with a red band every 50 m along every road, both sides, none on a fork or across another road.</summary>
        private static int BuildPosts(WorldContext context, Transform parent, List<Road> roads)
        {
            var white = new Color(0.92f, 0.92f, 0.9f);
            // One mesh per 300 m tile: the camera culls the near layer by the distance to each renderer's centre.
            var tiles = new Dictionary<(int, int), WorldMeshBuilder>();
            int count = 0;
            foreach (Road road in roads)
            {
                RouteTrack track = road.Track;
                for (double s = track.FirstS + 25.0; s < track.LastS - 5.0; s += 50.0)
                {
                    RoutePose pose = track.PoseAt(s);
                    Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                    Vector3 right = RoadRibbonBuilder.RightOf(pose);
                    float half = (float)pose.WidthM * 0.5f + 0.5f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 p = centre + right * (side * half);
                        context.Probe(p.x, p.z, out float toRoad);
                        if (toRoad < half - 0.3f || context.NearFork(p, 25f))
                        {
                            continue;
                        }

                        p.y = Mathf.Min(p.y, context.Ground(p.x, p.z) + 0.05f);
                        var key = (Mathf.FloorToInt(p.x / 300f), Mathf.FloorToInt(p.z / 300f));
                        if (!tiles.TryGetValue(key, out WorldMeshBuilder? builder))
                        {
                            builder = new WorldMeshBuilder();
                            tiles.Add(key, builder);
                        }

                        builder.Box(p + Vector3.up * 0.5f, new Vector3(0.14f, 1f, 0.14f), Quaternion.identity, white);
                        builder.Box(p + Vector3.up * 0.82f, new Vector3(0.15f, 0.1f, 0.15f), Quaternion.identity, WorldContext.ZycleRed);
                        count++;
                    }
                }
            }

            int chunk = 0;
            foreach (WorldMeshBuilder builder in tiles.Values)
            {
                context.AddMesh(parent, "Posts" + chunk++, builder.ToMesh("Posts"), context.Solid, context.NearLayer, false);
            }

            return count;
        }

        /// <summary>The roads to draw: the town circuit route as one loop, and every other link along its own direction.</summary>
        private static List<Road> RoadsOf(WorldNetwork network)
        {
            var roads = new List<Road>();
            var circuits = new HashSet<string>(StringComparer.Ordinal);
            foreach (LinkGeometry link in network.Links)
            {
                if (link.Link.JoinRoute != null)
                {
                    if (circuits.Add(link.Link.JoinRoute) && network.TryGetTrack(link.Link.JoinRoute, out RouteTrack? circuit))
                    {
                        roads.Add(new Road(circuit, link.Link.Biome));
                    }

                    continue;
                }

                if (network.TryGetTrack(WorldNetwork.LinkTrackId(network.Map.Id, link.Link.Id, true), out RouteTrack? track))
                {
                    roads.Add(new Road(track, link.Link.Biome));
                }
            }

            return roads;
        }

        /// <summary>The links a listed route rides (empty for a link track).</summary>
        private static HashSet<string> LinksOf(WorldMap map, string routeId)
        {
            var links = new HashSet<string>(StringComparer.Ordinal);
            foreach (WorldRoute route in map.Routes)
            {
                if (route.Id == routeId)
                {
                    foreach (WorldStep step in route.Steps)
                    {
                        links.Add(step.LinkId);
                    }
                }
            }

            return links;
        }

        /// <summary>The link a drawn road stands for (the circuit route stands for its first link).</summary>
        private static string LinkOfRoad(WorldNetwork network, RouteTrack road)
        {
            foreach (LinkGeometry link in network.Links)
            {
                if (link.Link.JoinRoute == road.Id || WorldNetwork.LinkTrackId(network.Map.Id, link.Link.Id, true) == road.Id)
                {
                    return link.Link.Id;
                }
            }

            return string.Empty;
        }

        /// <summary>How the drawn roads meet at a place.</summary>
        private readonly struct Meeting
        {
            public Meeting(int arms, bool angled, float widthM, float clearM)
            {
                Arms = arms;
                Angled = angled;
                WidthM = widthM;
                ClearM = clearM;
            }

            /// <summary>Ways out of the place along the drawn roads.</summary>
            public int Arms { get; }

            /// <summary>Two ways out on different roads, not straight on: a corner where two ribbons end.</summary>
            public bool Angled { get; }

            public float WidthM { get; }

            /// <summary>No markings within this of the place (0: they run through).</summary>
            public float ClearM { get; }
        }

        /// <summary>Distance from a place at which the drawn roads' ways out are told apart, m.</summary>
        private const float ArmProbeM = 22f;

        /// <summary>Furthest a place clears the markings, m.</summary>
        private const float MaxClearM = 30f;

        /// <summary>
        /// The ways out of every place along the drawn roads, from their samples about <see cref="ArmProbeM"/> away, and how far
        /// the markings must stop short of it: where the edge lines of two ways out cross, plus 2 m. A circuit passing a place
        /// as one rounded road keeps its markings.
        /// </summary>
        private static Dictionary<string, Meeting> MeetingsOf(WorldNetwork network, List<Road> roads)
        {
            var meetings = new Dictionary<string, Meeting>(StringComparer.Ordinal);
            foreach (WorldPlace place in network.Map.Places)
            {
                var angles = new List<(float Angle, int Road)>();
                float width = 0f;
                for (int r = 0; r < roads.Count; r++)
                {
                    IReadOnlyList<RouteSample> list = roads[r].Track.Samples;
                    for (int i = 0; i < list.Count; i++)
                    {
                        RouteSample sample = list[i];
                        float dx = (float)(sample.X - place.X);
                        float dz = (float)(sample.Z - place.Z);
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d < 8f)
                        {
                            width = Mathf.Max(width, (float)sample.WidthM);
                        }

                        if (Mathf.Abs(d - ArmProbeM) < 4f)
                        {
                            angles.Add((Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, r));
                        }
                    }
                }

                if (width <= 0f || angles.Count == 0)
                {
                    continue;
                }

                // Ways out: the angles in clusters (8 degrees apart or more), each with the roads it holds.
                angles.Sort((a, b) => a.Angle.CompareTo(b.Angle));
                var arms = new List<(float Angle, HashSet<int> Roads)>();
                foreach ((float angle, int road) in angles)
                {
                    if (arms.Count > 0 && Mathf.Abs(Mathf.DeltaAngle(arms[arms.Count - 1].Angle, angle)) < 8f)
                    {
                        arms[arms.Count - 1].Roads.Add(road);
                        continue;
                    }

                    arms.Add((angle, new HashSet<int> { road }));
                }

                if (arms.Count > 1 && Mathf.Abs(Mathf.DeltaAngle(arms[0].Angle, arms[arms.Count - 1].Angle)) < 8f)
                {
                    arms[0].Roads.UnionWith(arms[arms.Count - 1].Roads);
                    arms.RemoveAt(arms.Count - 1);
                }

                bool oneRoad = arms.Count == 2 && arms[0].Roads.Count == 1 && arms[1].Roads.SetEquals(arms[0].Roads);
                float narrowest = 180f;
                for (int a = 0; a < arms.Count; a++)
                {
                    for (int b = a + 1; b < arms.Count; b++)
                    {
                        narrowest = Mathf.Min(narrowest, Mathf.Abs(Mathf.DeltaAngle(arms[a].Angle, arms[b].Angle)));
                    }
                }

                bool angled = arms.Count == 2 && !oneRoad && narrowest < 170f;
                float clear = 0f;
                if (arms.Count >= 3 || angled)
                {
                    float half = Mathf.Max(1f, narrowest * 0.5f) * Mathf.Deg2Rad;
                    clear = Mathf.Min(MaxClearM, Mathf.Max(width * 1.6f, (width * 0.5f + 0.5f) / Mathf.Tan(half) + 2f));
                }

                meetings[place.Id] = new Meeting(arms.Count, angled, width, clear);
            }

            return meetings;
        }

        /// <summary>
        /// A flat asphalt plate over the meeting of three or more roads, or of two ribbons ending at a corner,
        /// a little above them so their markings stop at its edge.
        /// </summary>
        private static int BuildForkPlates(Transform parent, WorldNetwork network, List<RouteSample> samples, Material? material, List<Vector3> forks, Dictionary<string, Meeting> meetings)
        {
            int count = 0;
            foreach (WorldPlace place in network.Map.Places)
            {
                int arms = 0;
                float width = 0f;
                foreach (WorldLink link in network.Map.Links)
                {
                    int ends = (link.From == place.Id ? 1 : 0) + (link.To == place.Id ? 1 : 0);
                    arms += ends;
                    if (ends > 0)
                    {
                        width = Mathf.Max(width, (float)link.WidthM);
                    }
                }

                if (arms < 3 && !(meetings.TryGetValue(place.Id, out Meeting meeting) && meeting.Angled))
                {
                    continue;
                }

                float radius = width * 1.6f;
                forks.Add(new Vector3((float)place.X, (float)place.ElevationM, (float)place.Z));
                var near = new List<RouteSample>();
                foreach (RouteSample sample in samples)
                {
                    double dx = sample.X - place.X;
                    double dz = sample.Z - place.Z;
                    if (dx * dx + dz * dz < (radius + 12f) * (radius + 12f))
                    {
                        near.Add(sample);
                    }
                }

                const int sides = 28;
                var vertices = new Vector3[sides + 1];
                var uvs = new Vector2[sides + 1];
                var triangles = new int[sides * 3];
                vertices[0] = new Vector3((float)place.X, HeightNear(near, place.X, place.Z, (float)place.ElevationM) + 0.03f, (float)place.Z);
                uvs[0] = new Vector2(vertices[0].x / 10f, vertices[0].z / 10f);
                for (int i = 0; i < sides; i++)
                {
                    float angle = -i / (float)sides * Mathf.PI * 2f;
                    float x = (float)place.X + Mathf.Cos(angle) * radius;
                    float z = (float)place.Z + Mathf.Sin(angle) * radius;
                    vertices[i + 1] = new Vector3(x, HeightNear(near, x, z, vertices[0].y) + 0.03f, z);
                    uvs[i + 1] = new Vector2(x / 10f, z / 10f);
                    triangles[i * 3] = 0;
                    triangles[i * 3 + 1] = i + 1;
                    triangles[i * 3 + 2] = (i + 1) % sides + 1;
                }

                var mesh = new Mesh { name = "Fork " + place.Id, vertices = vertices, uv = uvs, triangles = triangles };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AddMesh(parent, "Fork " + place.Id, mesh, material, ShadowCastingMode.Off);
                count++;
            }

            return count;
        }

        /// <summary>The road height at the nearest sample (the plate follows the roads' grade under it).</summary>
        private static float HeightNear(List<RouteSample> near, double x, double z, float fallback)
        {
            double best = double.MaxValue;
            float y = fallback;
            foreach (RouteSample sample in near)
            {
                double d = (sample.X - x) * (sample.X - x) + (sample.Z - z) * (sample.Z - z);
                if (d < best)
                {
                    best = d;
                    y = (float)sample.Y;
                }
            }

            return y;
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static MeshRenderer AddMesh(Transform parent, string name, Mesh mesh, Material? material, ShadowCastingMode shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            renderer.receiveShadows = true;
            return renderer;
        }
    }
}
