#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.Demo;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The Asturian dressing of W2 Alta Montaña, built once at ride start
    /// over every road of the world: fields along the valley roads with dry-stone walls, hazel hedges and gates, hay bales and
    /// brown cows (the herds go to the living layer through <see cref="WorldContext.Herds"/>); alders along the river; reeds and
    /// stones on the lake shore; numbered plates at the hairpins of both climbs, counting down to the summit; red and white snow
    /// poles above 900 m; low stone parapets round the outside of the hairpins and along the lake; and the summit, with a hut,
    /// a chapel, a viewpoint over the lake and a few parked bikes and a campervan. Walls, hedges and poles are merged into one
    /// mesh per 400 m tile; nothing here runs per frame.
    /// </summary>
    public static class AsturianDressing
    {
        /// <summary>One road of the world and its biome.</summary>
        public readonly struct Road
        {
            public Road(string linkId, RouteTrack track, WorldBiome biome)
            {
                LinkId = linkId;
                Track = track;
                Biome = biome;
            }

            public string LinkId { get; }

            public RouteTrack Track { get; }

            public WorldBiome Biome { get; }
        }

        private const float TileM = 400f;
        private const float SnowPolesAboveM = 900f;

        private static readonly Color Stone = new Color(0.63f, 0.61f, 0.56f);
        private static readonly Color Wood = new Color(0.45f, 0.32f, 0.2f);
        private static readonly Color PoleRed = new Color(0.82f, 0.12f, 0.12f);
        private static readonly Color PoleWhite = new Color(0.93f, 0.93f, 0.9f);
        private static readonly Color PlateBlue = new Color(0.12f, 0.24f, 0.55f);

        /// <summary>Builds everything; returns a line for the log.</summary>
        public static string Build(WorldContext context, Transform parent, WorldNetwork network, W2Terrain terrain, WorldFootprints blocked, IReadOnlyList<Road> roads)
        {
            var random = new System.Random(context.Seed + 4441);
            var solid = new Dictionary<(int, int), WorldMeshBuilder>();
            var foliage = new Dictionary<(int, int), WorldMeshBuilder>();
            int fields = 0;
            int wallM = 0;
            foreach (Road road in roads)
            {
                if (road.Biome == WorldBiome.Valley)
                {
                    fields += Fields(context, road.Track, terrain, blocked, random, solid, foliage, ref wallM);
                }
            }

            int alders = Alders(context, Child(parent, "Alders"), terrain, blocked, random);
            int reeds = LakeShore(context, terrain, random, foliage, solid);
            int plates = 0;
            int poles = 0;
            int parapetM = 0;
            foreach (Road road in roads)
            {
                if (road.Biome != WorldBiome.Mountain)
                {
                    continue;
                }

                poles += SnowPoles(context, road.Track, solid);
                plates += HairpinPlates(context, Child(parent, "Plates " + road.LinkId), network, road, solid, ref parapetM);
                parapetM += LakeParapet(context, road.Track, terrain, solid);
            }

            Summit(context, network, random, solid);
            Emit(context, parent, solid, context.Solid, "Asturias");
            Emit(context, parent, foliage, context.Foliage, "Asturias green");
            return fields + " fields, " + wallM + " m of walls and hedges, " + context.Herds.Count + " herds, " + alders + " alders, " + reeds + " reeds and stones, "
                + plates + " hairpin plates, " + poles + " snow poles, " + parapetM + " m of parapets";
        }

        // ---- fields ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// Fields on both sides of a valley road, 70 to 130 m along it and 40 to 100 m deep, each closed by a dry-stone wall or a
        /// hazel hedge with a gate on the road side; never across the river, another road or a fork.
        /// </summary>
        private static int Fields(WorldContext context, RouteTrack track, W2Terrain terrain, WorldFootprints blocked, System.Random random,
            Dictionary<(int, int), WorldMeshBuilder> solid, Dictionary<(int, int), WorldMeshBuilder> foliage, ref int wallM)
        {
            int count = 0;
            foreach (int side in new[] { -1, 1 })
            {
                double s = track.FirstS + 45.0 + random.NextDouble() * 30.0;
                bool open = true;
                while (s < track.LastS - 60.0)
                {
                    double length = 70.0 + random.NextDouble() * 60.0;
                    double s1 = System.Math.Min(s + length, track.LastS - 40.0);
                    float depth = 40f + (float)random.NextDouble() * 60f;
                    bool wall = random.NextDouble() < 0.6;
                    double roll = random.NextDouble();
                    float half = (float)track.PoseAt(s).WidthM * 0.5f;
                    float near = half + 5f;
                    if (!FieldFits(context, track, terrain, blocked, s, s1, side, near, ref depth))
                    {
                        open = true;
                        s = s1 + 15.0;
                        continue;
                    }

                    float far = near + depth;
                    Vector3 a = Point(track, s, side * near);
                    Vector3 b = Point(track, s1, side * near);
                    Vector3 c = Point(track, s1, side * far);
                    Vector3 d = Point(track, s, side * far);
                    if (open)
                    {
                        wallM += Edge(context, blocked, solid, foliage, random, a, d, wall, false);
                    }

                    // The road and far edges follow the road's bends, in pieces of about 8 m; the gate is in the middle piece.
                    int pieces = Mathf.Max(1, Mathf.RoundToInt((float)(s1 - s) / 8f));
                    for (int k = 0; k < pieces; k++)
                    {
                        double p0 = s + (s1 - s) * k / pieces;
                        double p1 = s + (s1 - s) * (k + 1) / pieces;
                        wallM += Edge(context, blocked, solid, foliage, random, Point(track, p0, side * near), Point(track, p1, side * near), wall, k == pieces / 2);
                        wallM += Edge(context, blocked, solid, foliage, random, Point(track, p0, side * far), Point(track, p1, side * far), wall, false);
                    }

                    wallM += Edge(context, blocked, solid, foliage, random, b, c, wall, false);
                    Vector3 centre = (a + b + c + d) * 0.25f;
                    centre.y = context.Ground(centre.x, centre.z);
                    if (roll < 0.28 && context.Herds.Count < 18)
                    {
                        context.Herds.Add(centre);
                    }
                    else if (roll < 0.45)
                    {
                        WorldMeshBuilder bales = Tile(solid, centre);
                        bales.Matrix = Matrix4x4.TRS(centre, Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f), Vector3.one);
                        MountainFeatures.HayBales(bales, random);
                        bales.Matrix = Matrix4x4.identity;
                    }

                    count++;
                    open = false;
                    s = s1;
                }
            }

            return count;
        }

        /// <summary>True when a field fits beside the road; its depth shrinks to keep clear of the river (25 m) and other roads.</summary>
        private static bool FieldFits(WorldContext context, RouteTrack track, W2Terrain terrain, WorldFootprints blocked, double s0, double s1, int side, float near, ref float depth)
        {
            // Not over the village: no house, church, hórreo or garden within the field.
            for (int i = 0; i <= 4; i++)
            {
                double s = s0 + (s1 - s0) * i / 4.0;
                foreach (float f in new[] { 0f, 0.5f, 1f })
                {
                    Vector3 p = Point(track, s, side * (near + depth * f));
                    if (!blocked.IsFree(p.x, p.z, 8f, Footprint.Building | Footprint.Street))
                    {
                        return false;
                    }
                }
            }

            for (double s = s0; s <= s1 + 0.1; s += (s1 - s0) * 0.5)
            {
                Vector3 inner = Point(track, s, side * near);
                if (context.NearFork(inner, 45f))
                {
                    return false;
                }

                while (depth >= 30f)
                {
                    Vector3 outer = Point(track, s, side * (near + depth));
                    terrain.RiverAt(outer.x, outer.z, out float toRiver, out _, out _);
                    context.Probe(outer.x, outer.z, out float toRoad);
                    if (toRiver > 25f + W2Terrain.RiverHalfWidthM && toRoad > near + depth * 0.5f)
                    {
                        break;
                    }

                    depth -= 10f;
                }

                if (depth < 30f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>A wall (stones 0.9 to 1.1 m high on the ground) or a hedge (hazel clumps) from a to b; a gate in the middle of a road edge.</summary>
        private static int Edge(WorldContext context, WorldFootprints blocked, Dictionary<(int, int), WorldMeshBuilder> solid, Dictionary<(int, int), WorldMeshBuilder> foliage,
            System.Random random, Vector3 a, Vector3 b, bool wall, bool roadEdge)
        {
            Vector3 along = b - a;
            along.y = 0f;
            float length = along.magnitude;
            if (length < 4f)
            {
                return 0;
            }

            along /= length;
            Quaternion rotation = Quaternion.LookRotation(along, Vector3.up);
            bool gate = roadEdge && length > 6f;
            float gateFrom = gate ? length * 0.5f - 2.2f : float.MaxValue;
            float gateTo = gate ? length * 0.5f + 2.2f : float.MinValue;
            float segment = wall ? 4f : 2.2f;
            TreeKit.FoliageColours(PlantKind.Hazel, out Color dark, out Color light);
            int built = 0;
            for (float d = 0f; d < length; d += segment)
            {
                float d1 = Mathf.Min(length, d + segment);
                float mid = (d + d1) * 0.5f;
                if (mid > gateFrom && mid < gateTo)
                {
                    continue;
                }

                Vector3 p = a + along * mid;
                context.Probe(p.x, p.z, out float toRoad);
                if (toRoad < 4.5f || context.NearFork(p, 35f) || !blocked.IsFree(p.x, p.z, 1f, Footprint.Building | Footprint.Street))
                {
                    continue;
                }

                p.y = context.Ground(p.x, p.z);
                if (wall)
                {
                    float height = 0.9f + (float)random.NextDouble() * 0.25f;
                    float tone = 0.9f + (float)random.NextDouble() * 0.15f;
                    WorldMeshBuilder stones = Tile(solid, p);
                    stones.Box(p + Vector3.up * (height * 0.5f - 0.2f), new Vector3(0.55f, height + 0.2f, d1 - d + 0.08f), rotation, Stone * tone);
                    // Capstones: an uneven top of flat stones set on edge, so the wall reads as dry stone, not as a slab.
                    float length2 = d1 - d;
                    for (float c = -length2 * 0.5f + 0.45f; c < length2 * 0.5f; c += 0.9f + (float)random.NextDouble() * 0.5f)
                    {
                        float capHigh = 0.14f + (float)random.NextDouble() * 0.16f;
                        float tilt = ((float)random.NextDouble() - 0.5f) * 24f;
                        Vector3 cap = p + along * c + Vector3.up * (height + capHigh * 0.35f);
                        stones.Box(cap, new Vector3(0.5f, capHigh, 0.28f + (float)random.NextDouble() * 0.25f), rotation * Quaternion.Euler(tilt, 0f, 0f), Stone * (tone * (0.85f + (float)random.NextDouble() * 0.2f)));
                    }

                    blocked.Mark(p, along, (d1 - d) * 0.5f, 0.8f, Footprint.Open);
                }
                else
                {
                    // A hedge: long low clumps that overlap along the edge, a little uneven in height and line.
                    float high = 0.75f + (float)random.NextDouble() * 0.45f;
                    float wide = 0.65f + (float)random.NextDouble() * 0.25f;
                    WorldMeshBuilder hedge = Tile(foliage, p);
                    hedge.Matrix = Matrix4x4.TRS(p + Vector3.Cross(Vector3.up, along) * (((float)random.NextDouble() - 0.5f) * 0.5f), Quaternion.LookRotation(along, Vector3.up), Vector3.one);
                    hedge.Blob(Vector3.up * (high * 0.85f), new Vector3(wide, high, 1.7f), 8, 5, dark, light, 0.35f, (float)random.NextDouble() * 50f, 0.1f, 0.4f);
                    hedge.Matrix = Matrix4x4.identity;
                    blocked.Mark(p, along, (d1 - d) * 0.5f, 1.4f, Footprint.Open);
                }

                built += Mathf.RoundToInt(d1 - d);
            }

            if (gate && wall)
            {
                // Two stone gateposts and a wooden gate standing open into the field, all off the road.
                Vector3 g0 = a + along * gateFrom;
                Vector3 g1 = a + along * gateTo;
                Vector3 swing = g1 + Vector3.Cross(Vector3.up, along) * 3.6f;
                context.Probe(g0.x, g0.z, out float d0);
                context.Probe(g1.x, g1.z, out float d1);
                context.Probe(swing.x, swing.z, out float d2);
                if (d0 < 4.5f || d1 < 4.5f || d2 < 4.5f)
                {
                    return built;
                }

                foreach (Vector3 g in new[] { g0, g1 })
                {
                    Vector3 post = new Vector3(g.x, context.Ground(g.x, g.z), g.z);
                    Tile(solid, post).Box(post + Vector3.up * 0.6f, new Vector3(0.6f, 1.4f, 0.6f), rotation, Stone * 0.95f);
                }

                Vector3 hinge = new Vector3(g1.x, context.Ground(g1.x, g1.z), g1.z);
                // Into the field: away from the road.
                Vector3 inward = Vector3.Cross(Vector3.up, along);
                context.Probe(hinge.x + inward.x * 3f, hinge.z + inward.z * 3f, out float inside);
                context.Probe(hinge.x - inward.x * 3f, hinge.z - inward.z * 3f, out float outside);
                if (outside > inside)
                {
                    inward = -inward;
                }

                Tile(solid, hinge).Box(hinge + Vector3.up * 0.7f + inward * 1.8f, new Vector3(0.08f, 1.1f, 3.6f), Quaternion.LookRotation(inward, Vector3.up), Wood);
            }

            return built;
        }

        // ---- river and lake -------------------------------------------------------------------------------------------

        /// <summary>Alders in groups along both banks of the river, outside the gravel, away from roads and bridges.</summary>
        private static int Alders(WorldContext context, Transform parent, W2Terrain terrain, WorldFootprints blocked, System.Random random)
        {
            IReadOnlyList<Vector2> river = terrain.River;
            var meshes = new Mesh[4];
            for (int i = 0; i < meshes.Length; i++)
            {
                meshes[i] = TreeKit.Build(PlantKind.Alder, context.Seed % 9973 + 31 * i);
            }

            int count = 0;
            float carried = 0f;
            for (int i = 0; i < river.Count - 1; i++)
            {
                Vector2 p0 = river[i];
                Vector2 p1 = river[i + 1];
                float length = Vector2.Distance(p0, p1);
                Vector2 dir = (p1 - p0) / Mathf.Max(0.01f, length);
                var right = new Vector2(dir.y, -dir.x);
                float d = carried;
                for (; d < length; d += 15f)
                {
                    Vector2 at = p0 + dir * d;
                    foreach (int side in new[] { -1, 1 })
                    {
                        float lateral = 17f + (float)random.NextDouble() * 9f;
                        float scale = 0.85f + (float)random.NextDouble() * 0.35f;
                        float yaw = (float)random.NextDouble() * 360f;
                        int variant = random.Next(meshes.Length);
                        float group = Mathf.PerlinNoise(at.x * 0.006f + side * 3.1f, at.y * 0.006f + 1.7f);
                        if (group < 0.5f)
                        {
                            continue;
                        }

                        Vector2 q = at + right * (side * lateral);
                        float ground = context.Probe(q.x, q.y, out float toRoad);
                        if (toRoad < 12f || context.NearFork(new Vector3(q.x, ground, q.y), 40f) || !blocked.IsFree(q.x, q.y, 2.5f))
                        {
                            continue;
                        }

                        GameObject tree = context.AddMesh(parent, "Alder", meshes[variant], context.Foliage, context.SingleTreeLayer, true);
                        tree.transform.SetPositionAndRotation(new Vector3(q.x, ground - 0.05f, q.y), Quaternion.Euler(0f, yaw, 0f));
                        tree.transform.localScale = Vector3.one * scale;
                        count++;
                    }
                }

                carried = d - length;
            }

            return count;
        }

        /// <summary>Reeds in the shallows and pale stones along the lake's edge, not on the road side.</summary>
        private static int LakeShore(WorldContext context, W2Terrain terrain, System.Random random, Dictionary<(int, int), WorldMeshBuilder> foliage, Dictionary<(int, int), WorldMeshBuilder> solid)
        {
            IReadOnlyList<Vector2> lake = terrain.Lake;
            if (lake.Count < 3)
            {
                return 0;
            }

            Vector2 centre = Vector2.zero;
            foreach (Vector2 p in lake)
            {
                centre += p;
            }

            centre /= lake.Count;
            float water = (float)W2AltaMontana.LakeElevationM;
            TreeKit.FoliageColours(PlantKind.Rock, out Color rockDark, out Color rockLight);
            int count = 0;
            var part = new WorldMeshBuilder();
            for (int i = 0; i < lake.Count; i++)
            {
                Vector2 a = lake[i];
                Vector2 b = lake[(i + 1) % lake.Count];
                float length = Vector2.Distance(a, b);
                for (float d = 0f; d < length; d += 4f)
                {
                    Vector2 edge = Vector2.Lerp(a, b, d / length);
                    Vector2 inward = (centre - edge).normalized;
                    double roll = random.NextDouble();
                    float into = 3f + (float)random.NextDouble() * 6f;
                    float yaw = (float)random.NextDouble() * 360f;
                    int seed = random.Next();
                    context.Probe(edge.x, edge.y, out float toRoad);
                    if (toRoad < 14f)
                    {
                        continue;
                    }

                    if (roll < 0.45 && Mathf.PerlinNoise(edge.x * 0.02f, edge.y * 0.02f) > 0.42f)
                    {
                        // A clump of reeds rooted in the shallows.
                        Vector2 q = edge + inward * into;
                        part.Clear();
                        var partRandom = new System.Random(seed);
                        for (int k = 0; k < 3; k++)
                        {
                            part.Matrix = Matrix4x4.TRS(new Vector3(((float)partRandom.NextDouble() - 0.5f) * 1.2f, 0f, ((float)partRandom.NextDouble() - 0.5f) * 1.2f), Quaternion.identity, new Vector3(1f, 4.2f, 1f));
                            TreeKit.GrassTuft(part, partRandom, 1.6f);
                        }

                        part.Matrix = Matrix4x4.identity;
                        var p = new Vector3(q.x, water - 0.25f, q.y);
                        Tile(foliage, p).Append(part, Matrix4x4.TRS(p, Quaternion.Euler(0f, yaw, 0f), Vector3.one), (float)partRandom.NextDouble() * 6.283f);
                        count++;
                    }
                    else if (roll < 0.62)
                    {
                        Vector2 q = edge + inward * (into * 0.3f);
                        float ground = Mathf.Max(context.Ground(q.x, q.y), water - 0.2f);
                        float r = 0.3f + (float)random.NextDouble() * 0.6f;
                        Tile(solid, new Vector3(q.x, ground, q.y)).Blob(new Vector3(q.x, ground + r * 0.2f, q.y), new Vector3(r * 1.3f, r * 0.6f, r), 7, 4, rockDark, rockLight, 0.3f, (float)random.NextDouble() * 30f);
                        count++;
                    }
                }
            }

            return count;
        }

        // ---- the climbs -----------------------------------------------------------------------------------------------

        /// <summary>Red and white snow poles on both sides of a mountain road above 900 m, every 22 m.</summary>
        private static int SnowPoles(WorldContext context, RouteTrack track, Dictionary<(int, int), WorldMeshBuilder> solid)
        {
            int count = 0;
            for (double s = track.FirstS + 11.0; s < track.LastS - 5.0; s += 22.0)
            {
                RoutePose pose = track.PoseAt(s);
                if (pose.Y < SnowPolesAboveM)
                {
                    continue;
                }

                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                float half = (float)pose.WidthM * 0.5f + 0.9f;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 p = centre + right * (side * half);
                    context.Probe(p.x, p.z, out float toRoad);
                    if (toRoad < half - 0.3f || context.NearFork(p, 25f))
                    {
                        continue;
                    }

                    p.y = context.Ground(p.x, p.z) - 0.1f;
                    WorldMeshBuilder b = Tile(solid, p);
                    for (int k = 0; k < 6; k++)
                    {
                        b.Box(p + Vector3.up * (0.175f + k * 0.35f), new Vector3(0.07f, 0.35f, 0.07f), Quaternion.identity, k % 2 == 0 ? PoleWhite : PoleRed);
                    }

                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// A numbered plate before every hairpin for a rider climbing the road (the climb from Soto counts 11 down to 1, the hard
        /// side 8 down to 1), with the hairpin's height, and a low stone parapet round the outside of the bend. The
        /// hairpins take turns among three plates (on a pole, on two wooden posts, set in a stone pillar) and three parapets (a
        /// wall, stone blocks with white tops, a low wall with a coping), the parapet a step behind the plate, so neighbours differ.
        /// </summary>
        private static int HairpinPlates(WorldContext context, Transform parent, WorldNetwork network, Road road, Dictionary<(int, int), WorldMeshBuilder> solid, ref int parapetM)
        {
            WorldLink link = network.Map.Link(road.LinkId);
            WorldPlace from = network.Map.Place(link.From);
            WorldPlace to = network.Map.Place(link.To);
            RouteTrack track = road.Track;
            // The road climbs along the link from Soto (puertu) and against it from El Molín (baxada).
            bool climbsForward = to.ElevationM > from.ElevationM;
            var apexes = new List<double>();
            var points = new List<Vector2> { new Vector2((float)from.X, (float)from.Z) };
            foreach (WorldCorner corner in link.Corners)
            {
                points.Add(new Vector2((float)corner.X, (float)corner.Z));
            }

            points.Add(new Vector2((float)to.X, (float)to.Z));
            for (int i = 1; i < points.Count - 1; i++)
            {
                Vector2 before = points[i] - points[i - 1];
                Vector2 after = points[i + 1] - points[i];
                if (Vector2.Angle(before, after) >= 120f)
                {
                    apexes.Add(NearestS(track, points[i]));
                }
            }

            apexes.Sort();
            if (!climbsForward)
            {
                apexes.Reverse();
            }

            for (int n = 0; n < apexes.Count; n++)
            {
                int number = apexes.Count - n;
                double apex = apexes[n];
                double at = apex + (climbsForward ? -28.0 : 28.0);
                RoutePose pose = track.PoseAt(at);
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                Vector3 forward = Vector3.Cross(right, Vector3.up);
                Vector3 climb = climbsForward ? forward : -forward;
                Vector3 climbRight = climbsForward ? right : -right;
                Vector3 post = centre + climbRight * ((float)pose.WidthM * 0.5f + 1.6f);
                post.y = context.Ground(post.x, post.z);
                WorldMeshBuilder b = Tile(solid, post);
                Quaternion facing = Quaternion.LookRotation(-climb, Vector3.up);
                Vector3 plate;
                switch (number % 3)
                {
                    case 1:
                        // A wider plate between two wooden posts.
                        foreach (float side in new[] { -0.6f, 0.6f })
                        {
                            Vector3 foot = post + climbRight * side;
                            foot.y = context.Ground(foot.x, foot.z);
                            b.Box(foot + Vector3.up * 0.95f, new Vector3(0.12f, 1.9f + (post.y - foot.y), 0.12f), facing, Wood);
                        }

                        plate = post + Vector3.up * 1.5f;
                        b.Box(plate - climb * 0.08f, new Vector3(1.3f, 0.75f, 0.04f), facing, PlateBlue);
                        b.Box(plate - climb * 0.105f, new Vector3(1.2f, 0.65f, 0.02f), facing, PoleWhite);
                        break;
                    case 2:
                        // Set in the face of a squat stone pillar.
                        b.Box(post + Vector3.up * 0.6f, new Vector3(1.05f, 1.6f, 0.55f), facing, Stone);
                        b.Box(post + Vector3.up * 1.45f, new Vector3(1.15f, 0.1f, 0.65f), facing, Stone * 1.1f);
                        plate = post + Vector3.up * 0.95f - climb * 0.25f;
                        b.Box(plate - climb * 0.04f, new Vector3(0.95f, 0.75f, 0.04f), facing, PlateBlue);
                        b.Box(plate - climb * 0.065f, new Vector3(0.85f, 0.65f, 0.02f), facing, PoleWhite);
                        break;
                    default:
                        // On a steel pole.
                        b.Tube(post, post + Vector3.up * 2.5f, 0.05f, 0.05f, 6, new Color(0.5f, 0.5f, 0.5f), new Color(0.6f, 0.6f, 0.6f));
                        plate = post + Vector3.up * 2.05f;
                        b.Box(plate - climb * 0.06f, new Vector3(0.95f, 0.75f, 0.04f), facing, PlateBlue);
                        b.Box(plate - climb * 0.085f, new Vector3(0.85f, 0.65f, 0.02f), facing, PoleWhite);
                        break;
                }

                float face = number % 3 == 0 ? 0.1f : number % 3 == 1 ? 0.12f : 0.08f;
                int metres = Mathf.RoundToInt((float)track.ElevationAt(apex));
                context.AddText(parent, number.ToString(System.Globalization.CultureInfo.InvariantCulture), plate + Vector3.up * 0.1f - climb * face, -climb, 0.36f, 0.8f, PlateBlue);
                context.AddText(parent, metres.ToString(System.Globalization.CultureInfo.InvariantCulture) + " m", plate - Vector3.up * 0.18f - climb * face, -climb, 0.13f, 0.8f, PlateBlue);
                parapetM += Parapet(context, track, apex, solid, (number + 1) % 3);
            }

            return apexes.Count;
        }

        /// <summary>A low stone parapet of <paramref name="form"/> (see <see cref="WallPiece"/>) on the outside of the bend at a hairpin, 30 m either side of its apex.</summary>
        private static int Parapet(WorldContext context, RouteTrack track, double apex, Dictionary<(int, int), WorldMeshBuilder> solid, int form)
        {
            float turn = Vector3.SignedAngle(Forward(track, apex - 20.0), Forward(track, apex + 20.0), Vector3.up);
            int outside = turn > 0f ? -1 : 1;
            int built = 0;
            for (double s = apex - 30.0; s < apex + 30.0; s += 3.0)
            {
                built += WallPiece(context, track, s, outside, solid, form);
            }

            return built;
        }

        /// <summary>A low stone wall along the lake on the side of the water, where the road runs within 60 m of it.</summary>
        private static int LakeParapet(WorldContext context, RouteTrack track, W2Terrain terrain, Dictionary<(int, int), WorldMeshBuilder> solid)
        {
            int built = 0;
            for (double s = track.FirstS; s < track.LastS; s += 3.0)
            {
                RoutePose pose = track.PoseAt(s);
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                if (terrain.DistanceToLake(centre.x, centre.z) > 60f)
                {
                    continue;
                }

                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                Vector3 probe = centre + right * 20f;
                int lakeSide = terrain.DistanceToLake(probe.x, probe.z) < terrain.DistanceToLake(centre.x, centre.z) ? 1 : -1;
                built += WallPiece(context, track, s, lakeSide, solid);
            }

            return built;
        }

        /// <summary>
        /// 3 m of parapet beside the road: a stone wall (form 0), a stone block with a white top and a gap after it (form 1),
        /// or a lower wall under a paler coping slab (form 2).
        /// </summary>
        private static int WallPiece(WorldContext context, RouteTrack track, double s, int side, Dictionary<(int, int), WorldMeshBuilder> solid, int form = 0)
        {
            RoutePose pose = track.PoseAt(s + 1.5);
            Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
            Vector3 right = RoadRibbonBuilder.RightOf(pose);
            Vector3 p = centre + right * (side * ((float)pose.WidthM * 0.5f + 0.9f));
            context.Probe(p.x, p.z, out float toRoad);
            if (toRoad < (float)pose.WidthM * 0.5f + 0.5f || context.NearFork(p, 25f))
            {
                return 0;
            }

            float ground = context.Ground(p.x, p.z);
            float bottom = Mathf.Min(ground, centre.y) - 0.4f;
            Quaternion along = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up);
            WorldMeshBuilder b = Tile(solid, p);
            switch (form)
            {
                case 1:
                {
                    float top = centre.y + 0.7f;
                    b.Box(new Vector3(p.x, (top - 0.14f + bottom) * 0.5f, p.z), new Vector3(0.5f, top - 0.14f - bottom, 0.9f), along, Stone * 0.95f);
                    b.Box(new Vector3(p.x, top - 0.07f, p.z), new Vector3(0.52f, 0.14f, 0.92f), along, PoleWhite);
                    return 1;
                }

                case 2:
                {
                    float top = centre.y + 0.42f;
                    b.Box(new Vector3(p.x, (top + bottom) * 0.5f, p.z), new Vector3(0.45f, top - bottom, 3.05f), along, Stone * 0.9f);
                    b.Box(new Vector3(p.x, top + 0.05f, p.z), new Vector3(0.62f, 0.1f, 3.05f), along, Stone * 1.15f);
                    return 3;
                }

                default:
                {
                    float top = centre.y + 0.6f;
                    b.Box(new Vector3(p.x, (top + bottom) * 0.5f, p.z), new Vector3(0.45f, top - bottom, 3.05f), along, Stone * 0.97f);
                    return 3;
                }
            }
        }

        // ---- the summit ------------------------------------------------------------------------------------------------

        /// <summary>At Collada la Braña: a stone hut and a white chapel on either side of the road, a viewpoint, bikes and a campervan.</summary>
        private static void Summit(WorldContext context, WorldNetwork network, System.Random random, Dictionary<(int, int), WorldMeshBuilder> solid)
        {
            if (!network.TryGetTrack(WorldNetwork.LinkTrackId(W2AltaMontana.WorldId, "puertu", true), out RouteTrack? climb))
            {
                return;
            }

            RoutePose pose = climb.PoseAt(climb.LastS - 25.0);
            Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
            Vector3 right = RoadRibbonBuilder.RightOf(pose);
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            Place(context, solid, centre + right * 24f - forward * 10f, right, b => MountainFeatures.Hut(b, random));
            Place(context, solid, centre - right * 30f + forward * 6f, -right, MountainFeatures.Chapel);
            Place(context, solid, centre + right * 16f + forward * 22f, right, b => MountainFeatures.Campervan(b, random));

            // The viewpoint: a stone wall with two benches on the lake side, behind the chapel.
            Vector3 view = centre - right * 18f - forward * 30f;
            Place(context, solid, view, -right, b =>
            {
                b.Box(new Vector3(0f, 0.45f, 2.5f), new Vector3(9f, 0.9f, 0.5f), Quaternion.identity, Stone);
                foreach (float x in new[] { -2.5f, 2.5f })
                {
                    b.Box(new Vector3(x, 0.45f, 0.8f), new Vector3(1.8f, 0.08f, 0.45f), Quaternion.identity, Wood);
                    b.Box(new Vector3(x, 0.22f, 0.8f), new Vector3(1.6f, 0.44f, 0.1f), Quaternion.identity, Wood * 0.7f);
                }

                b.Tube(new Vector3(0f, 0f, 1.8f), new Vector3(0f, 1.2f, 1.8f), 0.05f, 0.05f, 6, new Color(0.3f, 0.3f, 0.3f), new Color(0.3f, 0.3f, 0.3f));
                b.Tube(new Vector3(0f, 1.25f, 1.6f), new Vector3(0f, 1.35f, 2.1f), 0.09f, 0.11f, 8, new Color(0.15f, 0.15f, 0.15f), new Color(0.2f, 0.2f, 0.2f));
            });

            // Three bikes leaning on a rail by the hut.
            Place(context, solid, centre + right * 10f - forward * 4f, right, b =>
            {
                b.Box(new Vector3(0f, 0.8f, 0f), new Vector3(4f, 0.06f, 0.06f), Quaternion.identity, Wood);
                foreach (float x in new[] { -1.2f, 0f, 1.2f })
                {
                    Color frame = x < -0.5f ? WorldContext.ZycleRed : x > 0.5f ? new Color(0.15f, 0.3f, 0.65f) : new Color(0.9f, 0.9f, 0.9f);
                    foreach (float z in new[] { -0.55f, 0.55f })
                    {
                        b.Tube(new Vector3(x - 0.02f, 0.35f, z - 0.4f), new Vector3(x + 0.02f, 0.35f, z - 0.4f), 0.34f, 0.34f, 12, new Color(0.08f, 0.08f, 0.08f), new Color(0.08f, 0.08f, 0.08f), 0f, 0f, true, true);
                    }

                    b.Tube(new Vector3(x, 0.35f, -0.95f), new Vector3(x, 0.75f, -0.4f), 0.025f, 0.025f, 5, frame, frame);
                    b.Tube(new Vector3(x, 0.35f, 0.15f), new Vector3(x, 0.75f, -0.4f), 0.025f, 0.025f, 5, frame, frame);
                    b.Tube(new Vector3(x, 0.75f, -0.4f), new Vector3(x, 0.8f, 0.3f), 0.025f, 0.025f, 5, frame, frame);
                }
            });
        }

        private static void Place(WorldContext context, Dictionary<(int, int), WorldMeshBuilder> solid, Vector3 at, Vector3 awayFromRoad, System.Action<WorldMeshBuilder> build)
        {
            at.y = context.Ground(at.x, at.z);
            WorldMeshBuilder b = Tile(solid, at);
            // The pieces face their -z side (doors, fronts) towards the road.
            b.Matrix = Matrix4x4.TRS(at, Quaternion.LookRotation(awayFromRoad, Vector3.up), Vector3.one);
            build(b);
            b.Matrix = Matrix4x4.identity;
        }

        // ---- helpers ---------------------------------------------------------------------------------------------------

        private static Vector3 Point(RouteTrack track, double s, float lateral)
        {
            RoutePose pose = track.PoseAt(s);
            return RoadRibbonBuilder.ToUnity(pose) + RoadRibbonBuilder.RightOf(pose) * lateral;
        }

        private static Vector3 Forward(RouteTrack track, double s)
        {
            return Vector3.Cross(RoadRibbonBuilder.RightOf(track.PoseAt(s)), Vector3.up);
        }

        private static double NearestS(RouteTrack track, Vector2 point)
        {
            double best = double.MaxValue;
            double at = track.FirstS;
            for (int i = 0; i < track.SampleCount; i++)
            {
                RouteSample sample = track.GetSample(i);
                double d = (sample.X - point.x) * (sample.X - point.x) + (sample.Z - point.y) * (sample.Z - point.y);
                if (d < best)
                {
                    best = d;
                    at = sample.S;
                }
            }

            return at;
        }

        private static WorldMeshBuilder Tile(Dictionary<(int, int), WorldMeshBuilder> tiles, Vector3 at)
        {
            var key = (Mathf.FloorToInt(at.x / TileM), Mathf.FloorToInt(at.z / TileM));
            if (!tiles.TryGetValue(key, out WorldMeshBuilder? builder))
            {
                builder = new WorldMeshBuilder();
                tiles.Add(key, builder);
            }

            return builder;
        }

        private static void Emit(WorldContext context, Transform parent, Dictionary<(int, int), WorldMeshBuilder> tiles, Material? material, string name)
        {
            int i = 0;
            foreach (WorldMeshBuilder builder in tiles.Values)
            {
                if (builder.VertexCount > 0)
                {
                    context.AddMesh(parent, name + " " + i++, builder.ToMesh(name), material, context.TreeLayer, true);
                }
            }
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}
