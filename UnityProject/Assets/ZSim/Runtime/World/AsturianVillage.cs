#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.Demo;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The village of Soto in W2 Alta Montaña, built once at ride start:
    /// stone and rendered houses of two or three storeys with red tile roofs and a wooden balcony under the eaves, some with a
    /// walled garden behind, along the village street where the pass road leaves Soto, along the river road north and along the
    /// east bank by the bridge, set back and turned a little each, and along five narrow lanes that leave the roads at a slant
    /// and wind away from them (a village, not houses along a road); a small square with a
    /// fountain and the church with its bell gable at the fork; hórreos (granaries on four stone pillars with capstones under a
    /// pyramid roof) and paneras behind the houses, a few by the road with their house behind; a village sign at each way in.
    /// Everything goes through the footprint map, so nothing stands on a road, a fork, the river or another building, and the
    /// fields and trees built after it keep off. Merged into one mesh per 200 m tile.
    /// </summary>
    public static class AsturianVillage
    {
        private const float TileM = 200f;

        private static readonly Color[] Walls =
        {
            new Color(0.66f, 0.62f, 0.55f), new Color(0.6f, 0.56f, 0.5f), new Color(0.9f, 0.86f, 0.77f), new Color(0.85f, 0.75f, 0.58f),
            new Color(0.93f, 0.91f, 0.86f),
        };

        private static readonly Color RoofTile = new Color(0.64f, 0.31f, 0.23f);
        private static readonly Color Wood = new Color(0.36f, 0.24f, 0.15f);
        private static readonly Color Glass = new Color(0.16f, 0.19f, 0.24f);
        private static readonly Color Frame = new Color(0.92f, 0.9f, 0.85f);
        private static readonly Color Stone = new Color(0.62f, 0.6f, 0.55f);
        private static readonly Color Paving = new Color(0.7f, 0.68f, 0.63f);
        private static readonly Color WhiteWash = new Color(0.95f, 0.94f, 0.9f);
        private static readonly Color Bronze = new Color(0.36f, 0.3f, 0.18f);

        /// <summary>A line houses face: a stretch of a road or a lane, its centre points (on the ground) and its half width.</summary>
        private sealed class Line
        {
            private readonly List<Vector3> points;
            private readonly float[] distance;

            public Line(List<Vector3> points, float half)
            {
                this.points = points;
                Half = half;
                distance = new float[points.Count];
                for (int i = 1; i < points.Count; i++)
                {
                    Vector3 step = points[i] - points[i - 1];
                    step.y = 0f;
                    distance[i] = distance[i - 1] + step.magnitude;
                }
            }

            public float Half { get; }

            public float Length => distance[distance.Length - 1];

            /// <summary>The point <paramref name="d"/> metres along the line and its horizontal direction there.</summary>
            public void At(float d, out Vector3 point, out Vector3 forward)
            {
                int i = 1;
                while (i < points.Count - 1 && distance[i] < d)
                {
                    i++;
                }

                float span = Mathf.Max(1e-3f, distance[i] - distance[i - 1]);
                point = Vector3.Lerp(points[i - 1], points[i], Mathf.Clamp01((d - distance[i - 1]) / span));
                forward = points[i] - points[i - 1];
                forward.y = 0f;
                forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            }

            /// <summary>A stretch of a road, every 4 m from <paramref name="from"/> to <paramref name="to"/> metres along it.</summary>
            public static Line Along(RouteTrack track, double from, double to)
            {
                var list = new List<Vector3>();
                for (double s = from; s <= to; s += 4.0)
                {
                    list.Add(RoadRibbonBuilder.ToUnity(track.PoseAt(s)));
                }

                return new Line(list, (float)track.PoseAt((from + to) * 0.5).WidthM * 0.5f);
            }
        }

        /// <summary>Builds the village; returns a line for the log.</summary>
        public static string Build(WorldContext context, Transform parent, WorldNetwork network, W2Terrain terrain, WorldFootprints blocked)
        {
            if (!network.TryGetTrack(WorldNetwork.LinkTrackId(W2AltaMontana.WorldId, "puertu", true), out RouteTrack? street)
                || !network.TryGetTrack(WorldNetwork.LinkTrackId(W2AltaMontana.WorldId, "rio", true), out RouteTrack? north)
                || !network.TryGetTrack(WorldNetwork.LinkTrackId(W2AltaMontana.WorldId, "ribera", true), out RouteTrack? east))
            {
                return "no village";
            }

            var random = new System.Random(context.Seed + 7717);
            var tiles = new Dictionary<(int, int), WorldMeshBuilder>();

            // The square and the church first, on the north side of the village street just past the fork.
            Square(context, street, blocked, tiles);

            var lines = new List<(Line Line, int Sides, bool Road)>
            {
                (Line.Along(street, street.FirstS + 30.0, street.FirstS + 330.0), 0, true),
                (Line.Along(north, north.FirstS + 40.0, north.FirstS + 230.0), -1, true),
                (Line.Along(east, east.LastS - 240.0, east.LastS - 30.0), 1, true),
            };

            // The lanes before the houses, so the houses keep off them and face them.
            int lanes = 0;
            foreach ((RouteTrack track, double at, int side) in new[] { (street, 115.0, 1), (street, 165.0, -1), (street, 235.0, 1), (street, 290.0, -1), (north, 125.0, -1) })
            {
                Line? lane = Lane(context, terrain, blocked, tiles, random, track, track.FirstS + at, side);
                if (lane != null)
                {
                    lines.Add((lane, 0, false));
                    lanes++;
                }
            }

            var behind = new List<(Vector3 Centre, Vector3 Away, Vector3 Along)>();
            int houses = 0;
            int byRoad = 0;
            foreach ((Line line, int sides, bool road) in lines)
            {
                houses += Houses(context, terrain, blocked, tiles, random, line, sides, road, behind, ref byRoad);
            }

            int granaries = byRoad + Granaries(context, blocked, tiles, random, behind, 11 - byRoad);
            Sign(context, parent, street, street.FirstS + 345.0, -1, tiles);
            Sign(context, parent, north, north.FirstS + 245.0, -1, tiles);
            Sign(context, parent, east, east.LastS - 265.0, 1, tiles);

            int chunk = 0;
            foreach (WorldMeshBuilder builder in tiles.Values)
            {
                if (builder.VertexCount > 0)
                {
                    context.AddMesh(parent, "Soto " + chunk++, builder.ToMesh("Soto"), context.Solid, context.FarLayer, true);
                }
            }

            return "Soto: " + houses + " houses, " + lanes + " lanes, " + granaries + " hórreos and paneras (" + byRoad + " by the road), a church and a square";
        }

        // ---- the square and the church ------------------------------------------------------------------------------------

        private static void Square(WorldContext context, RouteTrack street, WorldFootprints blocked, Dictionary<(int, int), WorldMeshBuilder> tiles)
        {
            const double at = 75.0;
            RoutePose pose = street.PoseAt(street.FirstS + at);
            Vector3 road = RoadRibbonBuilder.ToUnity(pose);
            Vector3 right = RoadRibbonBuilder.RightOf(pose);
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            float half = (float)pose.WidthM * 0.5f;

            // The paved square, 28 m along the street and 20 m deep, with a fountain and two benches.
            Vector3 square = road + right * (half + 1.5f + 10f);
            square.y = context.Ground(square.x, square.z);
            Quaternion facing = Quaternion.LookRotation(right, Vector3.up);
            WorldMeshBuilder b = Tile(tiles, square);
            b.Box(square + Vector3.up * 0.04f, new Vector3(28f, 0.3f, 20f), facing, Paving);
            b.Tube(square, square + Vector3.up * 0.65f, 1.4f, 1.4f, 14, Stone, Stone, 0f, 0f, true, true);
            b.Tube(square + Vector3.up * 0.65f, square + Vector3.up * 0.7f, 1.1f, 1.1f, 14, new Color(0.3f, 0.45f, 0.5f), new Color(0.3f, 0.45f, 0.5f), 0f, 0f, false, true);
            b.Tube(square, square + Vector3.up * 1.9f, 0.22f, 0.16f, 8, Stone, Stone * 1.05f);
            b.Blob(square + Vector3.up * 2f, new Vector3(0.35f, 0.25f, 0.35f), 8, 5, Stone, Stone * 1.05f);
            foreach (float x in new[] { -9f, 9f })
            {
                Vector3 bench = square + forward * x + right * 3f;
                b.Box(bench + Vector3.up * 0.45f, new Vector3(0.45f, 0.08f, 1.8f), Quaternion.LookRotation(forward, Vector3.up), Wood);
                b.Box(bench + Vector3.up * 0.22f, new Vector3(0.4f, 0.44f, 0.12f), Quaternion.LookRotation(forward, Vector3.up), Stone);
            }

            blocked.Mark(square, forward, 14.5f, 10.5f, Footprint.Open);

            // The church behind the square: a whitewashed nave with a tile roof, its bell gable over the front facing the square.
            Vector3 church = square + right * 19f;
            church.y = MinGround(context, church, forward, right, 5f, 9f) - 0.3f;
            WorldMeshBuilder c = Tile(tiles, church);
            c.Matrix = Matrix4x4.TRS(church, Quaternion.LookRotation(right, Vector3.up), Vector3.one);
            const float width = 9f;
            const float length = 17f;
            const float eave = 7f;
            c.Box(new Vector3(0f, eave * 0.5f, 0f), new Vector3(width, eave, length), Quaternion.identity, WhiteWash);
            RidgeRoof(c, width, length, eave, 2.6f, RoofTile, WhiteWash);
            // The bell gable (espadaña): a wall rising over the front with two arches, two bells and a cross.
            float top = eave + 2.6f;
            c.Box(new Vector3(0f, top + 1.6f, -length * 0.5f + 0.35f), new Vector3(3.6f, 3.6f, 0.7f), Quaternion.identity, Stone * 1.08f);
            c.Box(new Vector3(0f, top + 3.6f, -length * 0.5f + 0.35f), new Vector3(1.4f, 0.6f, 0.7f), Quaternion.identity, Stone * 1.08f);
            foreach (float x in new[] { -0.8f, 0.8f })
            {
                MountainFeatures.Front(c, x - 0.45f, x + 0.45f, top + 0.7f, top + 2.3f, -length * 0.5f - 0.01f, Glass * 0.7f);
                c.Blob(new Vector3(x, top + 1.3f, -length * 0.5f + 0.35f), new Vector3(0.32f, 0.38f, 0.32f), 8, 5, Bronze * 0.8f, Bronze);
            }

            c.Box(new Vector3(0f, top + 4.4f, -length * 0.5f + 0.35f), new Vector3(0.12f, 1f, 0.12f), Quaternion.identity, Wood);
            c.Box(new Vector3(0f, top + 4.6f, -length * 0.5f + 0.35f), new Vector3(0.6f, 0.12f, 0.12f), Quaternion.identity, Wood);
            // The door under a small porch roof, two narrow windows on each side.
            MountainFeatures.Front(c, -0.9f, 0.9f, 0f, 3f, -length * 0.5f - 0.01f, Wood);
            c.Box(new Vector3(0f, 3.4f, -length * 0.5f - 0.7f), new Vector3(3f, 0.15f, 1.5f), Quaternion.Euler(-12f, 0f, 0f), RoofTile);
            for (float z = -length * 0.5f + 3f; z < length * 0.5f - 2f; z += 3.5f)
            {
                c.Quad(new Vector3(width * 0.5f + 0.01f, 3.5f, z + 0.35f), new Vector3(width * 0.5f + 0.01f, 3.5f, z - 0.35f), new Vector3(width * 0.5f + 0.01f, 5.5f, z - 0.35f), new Vector3(width * 0.5f + 0.01f, 5.5f, z + 0.35f), Glass);
                c.Quad(new Vector3(-width * 0.5f - 0.01f, 3.5f, z - 0.35f), new Vector3(-width * 0.5f - 0.01f, 3.5f, z + 0.35f), new Vector3(-width * 0.5f - 0.01f, 5.5f, z + 0.35f), new Vector3(-width * 0.5f - 0.01f, 5.5f, z - 0.35f), Glass);
            }

            c.Matrix = Matrix4x4.identity;
            blocked.Mark(church, right, length * 0.5f + 1f, width * 0.5f + 1f, Footprint.Building);
        }

        // ---- houses -------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Houses along a line (a road or a lane), on one or both sides, some in terraces, each set back and turned a little; on a
        /// road now and then a hórreo by the road with its house behind. Each is checked against roads, forks, the river and the
        /// footprint map.
        /// </summary>
        private static int Houses(WorldContext context, W2Terrain terrain, WorldFootprints blocked, Dictionary<(int, int), WorldMeshBuilder> tiles, System.Random random,
            Line line, int sides, bool road, List<(Vector3 Centre, Vector3 Away, Vector3 Along)> behind, ref int byRoad)
        {
            int count = 0;
            foreach (int side in new[] { -1, 1 })
            {
                if (sides != 0 && sides != side)
                {
                    continue;
                }

                float d = (float)random.NextDouble() * 8f;
                while (d < line.Length - 6f)
                {
                    float width = 8f + (float)random.NextDouble() * 4f;
                    float depth = 7f + (float)random.NextDouble() * 3f;
                    float storeys = random.NextDouble() < 0.8 ? 2f : 3f;
                    Color wall = Walls[random.Next(Walls.Length)];
                    bool balcony = random.NextDouble() < 0.7;
                    bool garden = random.NextDouble() < 0.45;
                    float gap = random.NextDouble() < 0.3 ? 0.3f : 4f + (float)random.NextDouble() * (road ? 12f : 8f);
                    float setback = road ? 2.5f + (float)random.NextDouble() * 4f : 1f + (float)random.NextDouble() * 1.5f;
                    float turn = ((float)random.NextDouble() - 0.5f) * (road ? 12f : 20f);
                    bool granaryFirst = road && byRoad < 4 && random.NextDouble() < 0.2;
                    line.At(d + width * 0.5f, out Vector3 at, out Vector3 forward);
                    d += width + gap;
                    Vector3 right = Vector3.Cross(Vector3.up, forward) * side;
                    float front = line.Half + setback;
                    if (granaryFirst)
                    {
                        // A hórreo by the road, its house behind it.
                        Vector3 g = at + right * (line.Half + 3.5f + 2.6f);
                        Vector3 gAlong = Vector3.Cross(Vector3.up, right);
                        if (Fits(context, terrain, blocked, g, gAlong, right, 3.2f, 3.2f, line.Half + 3.5f))
                        {
                            g.y = MinGround(context, g, gAlong, right, 2.6f, 2.6f) - 0.1f;
                            WorldMeshBuilder gb = Tile(tiles, g);
                            gb.Matrix = Matrix4x4.TRS(g, Quaternion.LookRotation(right, Vector3.up) * Quaternion.Euler(0f, turn, 0f), Vector3.one);
                            Granary(gb, false);
                            gb.Matrix = Matrix4x4.identity;
                            blocked.Mark(g, gAlong, 3.1f, 3.1f, Footprint.Building);
                            byRoad++;
                            front = line.Half + 3.5f + 5.2f + 4f;
                        }
                    }

                    Quaternion rotation = Quaternion.LookRotation(right, Vector3.up) * Quaternion.Euler(0f, turn, 0f);
                    Vector3 away = rotation * Vector3.forward;
                    Vector3 along = rotation * Vector3.right;
                    Vector3 centre = at + right * front + away * (depth * 0.5f);
                    if (!Fits(context, terrain, blocked, centre, along, away, width * 0.5f, depth * 0.5f, road ? front : 0f))
                    {
                        continue;
                    }

                    float baseY = MinGround(context, centre, along, away, width * 0.5f, depth * 0.5f) - 0.25f;
                    float topY = MaxGround(context, centre, along, away, width * 0.5f, depth * 0.5f);
                    if (topY - baseY > 2.6f)
                    {
                        continue;
                    }

                    centre.y = baseY;
                    WorldMeshBuilder b = Tile(tiles, centre);
                    b.Matrix = Matrix4x4.TRS(centre, rotation, Vector3.one);
                    House(b, random, width, depth, storeys, wall, balcony);
                    if (garden)
                    {
                        Garden(b, random, width, depth);
                    }

                    b.Matrix = Matrix4x4.identity;
                    blocked.Mark(centre, along, width * 0.5f + 0.3f, depth * 0.5f + 0.3f, Footprint.Building);
                    if (garden)
                    {
                        blocked.Mark(centre + away * (depth * 0.5f + 4f), along, width * 0.5f, 4f, Footprint.Open);
                    }

                    behind.Add((centre + away * (depth * 0.5f + (garden ? 8f : 0f)), away, along));
                    count++;
                }
            }

            return count;
        }

        // ---- lanes ----------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A narrow paved lane (4 m) leaving a road at a slant (35 to 60 degrees off it, never square) and winding away from it for
        /// 50 to 150 m; it stops before another road, the river, a fork or a building. Not a road a rider can take: its houses face it.
        /// </summary>
        private static Line? Lane(WorldContext context, W2Terrain terrain, WorldFootprints blocked, Dictionary<(int, int), WorldMeshBuilder> tiles, System.Random random,
            RouteTrack track, double s, int side)
        {
            const float half = 2f;
            const float step = 6f;
            RoutePose pose = track.PoseAt(s);
            Vector3 road = RoadRibbonBuilder.ToUnity(pose);
            Vector3 right = RoadRibbonBuilder.RightOf(pose) * side;
            Vector3 along = Vector3.Cross(RoadRibbonBuilder.RightOf(pose), Vector3.up) * (random.NextDouble() < 0.5 ? 1f : -1f);
            float slant = (35f + (float)random.NextDouble() * 25f) * Mathf.Deg2Rad;
            Vector3 dir = (right * Mathf.Sin(slant) + along * Mathf.Cos(slant)).normalized;
            float length = 90f + (float)random.NextDouble() * 60f;
            Vector3 p = road + right * ((float)pose.WidthM * 0.5f - 0.2f);
            var points = new List<Vector3> { p };
            float travelled = 0f;
            while (travelled < length)
            {
                if (travelled > 0f && Mathf.Repeat(travelled, 30f) < step)
                {
                    // A bend now and then, always still leading away from the road.
                    Vector3 bent = Quaternion.Euler(0f, ((float)random.NextDouble() - 0.5f) * 40f, 0f) * dir;
                    if (Vector3.Dot(bent, right) > 0.35f)
                    {
                        dir = bent;
                    }
                }

                Vector3 q = p + dir * step;
                context.Probe(q.x, q.z, out float toRoad);
                terrain.RiverAt(q.x, q.z, out float toRiver, out _, out _);
                if ((travelled > 15f && toRoad < 9f) || toRiver < 32f || (travelled > 10f && context.NearFork(q, 20f))
                    || (travelled > 6f && blocked.Overlaps(q, dir, step * 0.5f + 0.5f, half + 1f, Footprint.Building | Footprint.Street | Footprint.Open, 0f)))
                {
                    break;
                }

                q.y = context.Ground(q.x, q.z);
                points.Add(q);
                p = q;
                travelled += step;
            }

            if (travelled < 48f)
            {
                return null;
            }

            var paving = new Color(0.6f, 0.57f, 0.51f);
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector3 a = points[i];
                Vector3 b = points[i + 1];
                Vector3 segment = b - a;
                segment.y = 0f;
                Vector3 n = Vector3.Cross(Vector3.up, segment.normalized) * half;
                float ya = i == 0 ? road.y - 0.02f : a.y + 0.06f;
                float yb = b.y + 0.06f;
                Vector3 la = new Vector3(a.x - n.x, ya, a.z - n.z);
                Vector3 ra = new Vector3(a.x + n.x, ya, a.z + n.z);
                Vector3 lb = new Vector3(b.x - n.x, yb, b.z - n.z);
                Vector3 rb = new Vector3(b.x + n.x, yb, b.z + n.z);
                Tile(tiles, a).Quad(la, lb, rb, ra, paving * (0.95f + (i % 3) * 0.03f));
                blocked.Mark((a + b) * 0.5f, segment.normalized, segment.magnitude * 0.5f + 0.5f, half + 0.6f, Footprint.Street);
            }

            return new Line(points, half);
        }

        /// <summary>
        /// One house in its own frame:        /// <summary>
        /// One house in its own frame: the front (doors and balcony) on the -z side facing the road, the ridge along x. Ground floor
        /// 3 m, upper floors 2.8 m; a wooden balcony across the upper front of most houses, windows with pale frames, a chimney.
        /// </summary>
        private static void House(WorldMeshBuilder b, System.Random random, float width, float depth, float storeys, Color wall, bool balcony)
        {
            float eave = 3f + (storeys - 1f) * 2.8f + 0.25f;
            b.Box(new Vector3(0f, eave * 0.5f, 0f), new Vector3(width, eave, depth), Quaternion.identity, wall);
            // A darker stone plinth and stone quoins at the corners, as on the rendered houses of the region.
            b.Box(new Vector3(0f, 0.4f, 0f), new Vector3(width + 0.08f, 0.8f, depth + 0.08f), Quaternion.identity, Stone * 0.85f);
            foreach (float cx in new[] { -1f, 1f })
            {
                foreach (float cz in new[] { -1f, 1f })
                {
                    b.Box(new Vector3(cx * (width * 0.5f - 0.22f), eave * 0.5f, cz * (depth * 0.5f - 0.22f)), new Vector3(0.5f, eave, 0.5f), Quaternion.identity, Stone * 0.95f);
                }
            }

            float rise = 1.9f + (float)random.NextDouble() * 0.6f;
            Color roof = RoofTile * (0.9f + (float)random.NextDouble() * 0.15f);
            HouseRoof(b, width, depth, eave, rise, roof, wall);
            float z = -depth * 0.5f - 0.01f;
            float door = ((float)random.NextDouble() - 0.5f) * (width - 3f);
            MountainFeatures.Front(b, door - 0.55f, door + 0.55f, 0.25f, 2.45f, z, Wood);
            int bays = Mathf.Max(2, Mathf.RoundToInt(width / 3.2f));
            for (int floor = 0; floor < storeys; floor++)
            {
                float y0 = floor == 0 ? 1.1f : 3.25f + (floor - 1) * 2.8f + 0.6f;
                for (int bay = 0; bay < bays; bay++)
                {
                    float x = -width * 0.5f + (bay + 0.5f) * width / bays;
                    if (floor == 0 && Mathf.Abs(x - door) < 1.2f)
                    {
                        continue;
                    }

                    float w = floor == 0 ? 0.55f : 0.6f;
                    float h = floor == 0 ? 1.1f : 1.6f;
                    MountainFeatures.Front(b, x - w - 0.1f, x + w + 0.1f, y0 - 0.1f, y0 + h + 0.1f, z - 0.005f, Frame);
                    MountainFeatures.Front(b, x - w, x + w, y0, y0 + h, z - 0.01f, Glass);
                }

                // Windows at the back too, so the houses read from the climb above.
                for (int bay = 0; bay < bays - 1; bay++)
                {
                    float x = -width * 0.5f + (bay + 1f) * width / bays;
                    b.Quad(new Vector3(x - 0.5f, y0, depth * 0.5f + 0.01f), new Vector3(x + 0.5f, y0, depth * 0.5f + 0.01f), new Vector3(x + 0.5f, y0 + 1.2f, depth * 0.5f + 0.01f), new Vector3(x - 0.5f, y0 + 1.2f, depth * 0.5f + 0.01f), Glass);
                }
            }

            if (balcony)
            {
                // The corredor: a wooden gallery across the top floor, under the roof, which carries on over it at the same
                // slope (posts must hold something up). Floor, rail and balusters, posts up to the roof.
                float y = eave - 2.9f;
                float length = width - 1f;
                float front = -depth * 0.5f;
                float slope = (rise + 0.12f) / (depth * 0.5f + 0.35f);
                float roofFrom = front - 0.35f;
                float roofTo = front - 1.55f;
                float yFrom = eave - 0.12f;
                float yTo = yFrom - slope * (roofFrom - roofTo);
                float slab = Mathf.Sqrt((roofFrom - roofTo) * (roofFrom - roofTo) + (yFrom - yTo) * (yFrom - yTo));
                Quaternion tilt = Quaternion.Euler(-Mathf.Atan(slope) * Mathf.Rad2Deg, 0f, 0f);
                b.Box(new Vector3(0f, (yFrom + yTo) * 0.5f + 0.04f, (roofFrom + roofTo) * 0.5f), new Vector3(length + 0.6f, 0.12f, slab + 0.1f), tilt, roof);
                b.Box(new Vector3(0f, y, front - 0.6f), new Vector3(length, 0.14f, 1.2f), Quaternion.identity, Wood);
                b.Box(new Vector3(0f, y + 1f, front - 1.15f), new Vector3(length, 0.08f, 0.08f), Quaternion.identity, Wood * 1.15f);
                for (float x = -length * 0.5f; x <= length * 0.5f + 0.01f; x += 0.45f)
                {
                    b.Box(new Vector3(x, y + 0.5f, front - 1.15f), new Vector3(0.05f, 0.95f, 0.05f), Quaternion.identity, Wood * 1.1f);
                }

                float postZ = front - 1.15f;
                float postTop = yFrom - slope * (roofFrom - postZ) - 0.04f;
                int spans = Mathf.Max(1, Mathf.RoundToInt(length / 2.6f));
                for (int k = 0; k <= spans; k++)
                {
                    float x = -length * 0.5f + length * k / spans;
                    b.Box(new Vector3(x, (y + postTop) * 0.5f, postZ), new Vector3(0.14f, postTop - y, 0.14f), Quaternion.identity, Wood);
                }

                // The beam under the roof's edge that the posts carry.
                b.Box(new Vector3(0f, postTop - 0.08f, postZ), new Vector3(length + 0.2f, 0.16f, 0.16f), Quaternion.identity, Wood * 0.9f);
            }

            b.Box(new Vector3(width * 0.3f, eave + 2f, depth * 0.15f), new Vector3(0.6f, 1.6f, 0.6f), Quaternion.identity, Stone);
        }

        /// <summary>A garden behind the house: a low stone wall round 8 m of ground and a vegetable patch.</summary>
        private static void Garden(WorldMeshBuilder b, System.Random random, float width, float depth)
        {
            float z0 = depth * 0.5f;
            float z1 = z0 + 8f;
            float x = width * 0.5f;
            b.Box(new Vector3(0f, 0.55f, z1), new Vector3(width, 0.8f, 0.4f), Quaternion.identity, Stone);
            b.Box(new Vector3(-x, 0.55f, (z0 + z1) * 0.5f), new Vector3(0.4f, 0.8f, 8f), Quaternion.identity, Stone);
            b.Box(new Vector3(x, 0.55f, (z0 + z1) * 0.5f), new Vector3(0.4f, 0.8f, 8f), Quaternion.identity, Stone);
            for (float r = z0 + 1.5f; r < z1 - 1f; r += 1.2f)
            {
                b.Box(new Vector3(0f, 0.3f, r), new Vector3(width - 2f, 0.18f, 0.5f), Quaternion.identity, new Color(0.3f, 0.45f + (float)random.NextDouble() * 0.1f, 0.18f));
            }
        }

        // ---- hórreos and paneras ------------------------------------------------------------------------------------------

        /// <summary>Hórreos behind some houses and a panera or two (the bigger, longer kind with six pillars).</summary>
        private static int Granaries(WorldContext context, WorldFootprints blocked, Dictionary<(int, int), WorldMeshBuilder> tiles, System.Random random,
            List<(Vector3 Centre, Vector3 Away, Vector3 Along)> behind, int cap)
        {
            int horreos = 0;
            int paneras = 0;
            foreach ((Vector3 back, Vector3 away, Vector3 along) in behind)
            {
                if (horreos + paneras >= cap)
                {
                    break;
                }

                bool panera = paneras < 2 && random.NextDouble() < 0.15;
                double roll = random.NextDouble();
                float off = 6f + (float)random.NextDouble() * 4f;
                float slide = ((float)random.NextDouble() - 0.5f) * 6f;
                if (!panera && roll > 0.4)
                {
                    continue;
                }

                float halfX = panera ? 3.6f : 2.6f;
                float halfZ = panera ? 2.6f : 2.6f;
                Vector3 at = back + away * (off + halfZ) + along * slide;
                context.Probe(at.x, at.z, out float toRoad);
                if (toRoad < 12f || context.NearFork(at, 25f) || blocked.Overlaps(at, along, halfX + 1f, halfZ + 1f, Footprint.Building | Footprint.Street | Footprint.Open, 0f))
                {
                    continue;
                }

                at.y = MinGround(context, at, along, away, halfX, halfZ) - 0.1f;
                WorldMeshBuilder b = Tile(tiles, at);
                b.Matrix = Matrix4x4.TRS(at, Quaternion.LookRotation(away, Vector3.up), Vector3.one);
                Granary(b, panera);
                b.Matrix = Matrix4x4.identity;
                blocked.Mark(at, along, halfX + 0.5f, halfZ + 0.5f, Footprint.Building);
                if (panera)
                {
                    paneras++;
                }
                else
                {
                    horreos++;
                }
            }

            return horreos + paneras;
        }

        /// <summary>
        /// A hórreo (4.2 m square) or a panera (6.4 × 4.2 m): stone pillars on bases with round flat capstones, a wooden chamber,
        /// a tile roof with wide eaves (a pyramid on the hórreo, a short ridge on the panera).
        /// </summary>
        private static void Granary(WorldMeshBuilder b, bool panera)
        {
            float halfX = panera ? 3.2f : 2.1f;
            const float halfZ = 2.1f;
            var stone = new Color(0.64f, 0.62f, 0.57f);
            float[] xs = panera ? new[] { -halfX + 0.5f, 0f, halfX - 0.5f } : new[] { -halfX + 0.5f, halfX - 0.5f };
            foreach (float x in xs)
            {
                foreach (float z in new[] { -halfZ + 0.5f, halfZ - 0.5f })
                {
                    b.Box(new Vector3(x, 0.15f, z), new Vector3(0.7f, 0.3f, 0.7f), Quaternion.identity, stone * 0.95f);
                    b.Tube(new Vector3(x, 0.3f, z), new Vector3(x, 1.75f, z), 0.24f, 0.17f, 6, stone, stone);
                    b.Tube(new Vector3(x, 1.75f, z), new Vector3(x, 1.92f, z), 0.48f, 0.48f, 10, stone * 1.05f, stone * 1.05f, 0f, 0f, true, true);
                }
            }

            b.Box(new Vector3(0f, 2.05f, 0f), new Vector3(halfX * 2f + 0.3f, 0.2f, halfZ * 2f + 0.3f), Quaternion.identity, Wood * 0.9f);
            b.Box(new Vector3(0f, 3.1f, 0f), new Vector3(halfX * 2f, 1.9f, halfZ * 2f), Quaternion.identity, Wood);
            // The boards of the chamber walls show as darker stripes.
            for (float x = -halfX + 0.4f; x < halfX; x += 0.4f)
            {
                b.Box(new Vector3(x, 3.1f, -halfZ - 0.01f), new Vector3(0.04f, 1.9f, 0.02f), Quaternion.identity, Wood * 0.75f);
            }

            float eave = 4.05f;
            float overhang = 0.8f;
            float ex = halfX + overhang;
            float ez = halfZ + overhang;
            float rise = 1.9f;
            float ridge = panera ? halfX - halfZ : 0f;
            var a = new Vector3(-ex, eave, -ez);
            var c1 = new Vector3(ex, eave, -ez);
            var c2 = new Vector3(ex, eave, ez);
            var d = new Vector3(-ex, eave, ez);
            var r0 = new Vector3(-ridge, eave + rise, 0f);
            var r1 = new Vector3(ridge, eave + rise, 0f);
            TwoSided(b, c1, a, r0, r1, RoofTile, Wood * 0.8f);
            TwoSided(b, d, c2, r1, r0, RoofTile, Wood * 0.8f);
            TwoSided(b, a, d, r0, r0, RoofTile * 0.95f, Wood * 0.8f);
            TwoSided(b, c2, c1, r1, r1, RoofTile * 0.95f, Wood * 0.8f);
            // A stone step block beside it (the stairs stop short of the chamber against the rats).
            b.Box(new Vector3(halfX + 1.1f, 0.55f, 0f), new Vector3(1f, 1.1f, 1.3f), Quaternion.identity, stone * 0.9f);
        }

        // ---- signs ---------------------------------------------------------------------------------------------------------

        /// <summary>A white village sign with a black border and the name, on the right of a rider coming into the village.</summary>
        private static void Sign(WorldContext context, Transform parent, RouteTrack track, double s, int towardsVillage, Dictionary<(int, int), WorldMeshBuilder> tiles)
        {
            if (s < track.FirstS || s > track.LastS)
            {
                return;
            }

            RoutePose pose = track.PoseAt(s);
            Vector3 road = RoadRibbonBuilder.ToUnity(pose);
            Vector3 right = RoadRibbonBuilder.RightOf(pose);
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            // A rider coming into the village rides along `towardsVillage` × forward; the sign stands on that rider's right.
            Vector3 coming = forward * towardsVillage;
            Vector3 riderRight = right * towardsVillage;
            Vector3 post = road + riderRight * ((float)pose.WidthM * 0.5f + 1.5f);
            post.y = context.Ground(post.x, post.z);
            WorldMeshBuilder b = Tile(tiles, post);
            Quaternion facing = Quaternion.LookRotation(-coming, Vector3.up);
            b.Tube(post, post + Vector3.up * 2.4f, 0.04f, 0.04f, 6, new Color(0.55f, 0.55f, 0.55f), new Color(0.6f, 0.6f, 0.6f));
            b.Box(post + Vector3.up * 2.05f - coming * 0.05f, new Vector3(1.4f, 0.6f, 0.04f), facing, new Color(0.1f, 0.1f, 0.1f));
            b.Box(post + Vector3.up * 2.05f - coming * 0.075f, new Vector3(1.3f, 0.5f, 0.02f), facing, Frame);
            context.AddText(parent, "Soto", post + Vector3.up * 2.05f - coming * 0.09f, -coming, 0.32f, 1.2f, new Color(0.08f, 0.08f, 0.08f));
        }

        // ---- helpers ---------------------------------------------------------------------------------------------------------

        /// <summary>A building fits where its ground and a margin are free, no road crosses it, it is clear of forks and the river.</summary>
        private static bool Fits(WorldContext context, W2Terrain terrain, WorldFootprints blocked, Vector3 centre, Vector3 along, Vector3 away, float halfAlong, float halfAway, float front)
        {
            if (context.NearFork(centre, 22f) || blocked.Overlaps(centre, along, halfAlong + 0.5f, halfAway + 0.5f, Footprint.Building | Footprint.Street | Footprint.Open, 0f))
            {
                return false;
            }

            terrain.RiverAt(centre.x, centre.z, out float toRiver, out _, out _);
            if (toRiver < W2Terrain.RiverHalfWidthM + 14f + halfAway)
            {
                return false;
            }

            // No other road under it: every corner is at least as far from a road as the front wall is from this one (a house on
            // a lane, front 0: at least 5 m from any road).
            float clear = front > 0f ? front - 1.5f : 5f;
            foreach (float a in new[] { -1f, 1f })
            {
                foreach (float w in new[] { -1f, 1f })
                {
                    Vector3 corner = centre + along * (a * halfAlong) + away * (w * halfAway);
                    context.Probe(corner.x, corner.z, out float toRoad);
                    if (toRoad < clear)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static float MinGround(WorldContext context, Vector3 centre, Vector3 along, Vector3 away, float halfAlong, float halfAway)
        {
            float low = float.MaxValue;
            foreach (float a in new[] { -1f, 0f, 1f })
            {
                foreach (float w in new[] { -1f, 0f, 1f })
                {
                    Vector3 p = centre + along * (a * halfAlong) + away * (w * halfAway);
                    low = Mathf.Min(low, context.Ground(p.x, p.z));
                }
            }

            return low;
        }

        private static float MaxGround(WorldContext context, Vector3 centre, Vector3 along, Vector3 away, float halfAlong, float halfAway)
        {
            float high = float.MinValue;
            foreach (float a in new[] { -1f, 0f, 1f })
            {
                foreach (float w in new[] { -1f, 0f, 1f })
                {
                    Vector3 p = centre + along * (a * halfAlong) + away * (w * halfAway);
                    high = Mathf.Max(high, context.Ground(p.x, p.z));
                }
            }

            return high;
        }

        /// <summary>
        /// A gable roof with its ridge along x (a house), eaves at <paramref name="eave"/>: both slopes drawn on both sides (tiles
        /// above, dark timber under the eaves), so a rider below the eaves sees the roof (one-sided slopes vanished from there).
        /// </summary>
        private static void HouseRoof(WorldMeshBuilder b, float width, float depth, float eave, float rise, Color roof, Color wall)
        {
            const float o = 0.35f;
            float x0 = -width * 0.5f;
            float x1 = width * 0.5f;
            float z0 = -depth * 0.5f;
            float z1 = depth * 0.5f;
            float ridge = eave + rise;
            Color under = Wood * 0.8f;
            TwoSided(b, new Vector3(x1 + o, eave - 0.12f, z0 - o), new Vector3(x0 - o, eave - 0.12f, z0 - o), new Vector3(x0 - o, ridge, 0f), new Vector3(x1 + o, ridge, 0f), roof, under);
            TwoSided(b, new Vector3(x0 - o, eave - 0.12f, z1 + o), new Vector3(x1 + o, eave - 0.12f, z1 + o), new Vector3(x1 + o, ridge, 0f), new Vector3(x0 - o, ridge, 0f), roof, under);
            b.Quad(new Vector3(x1, eave, z1), new Vector3(x1, eave, z0), new Vector3(x1, ridge, 0f), new Vector3(x1, ridge, 0f), wall);
            b.Quad(new Vector3(x0, eave, z0), new Vector3(x0, eave, z1), new Vector3(x0, ridge, 0f), new Vector3(x0, ridge, 0f), wall);
        }

        /// <summary>A quad seen from both sides: <paramref name="top"/> on its face, <paramref name="under"/> on its back.</summary>
        private static void TwoSided(WorldMeshBuilder b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color top, Color under)
        {
            b.Quad(p0, p1, p2, p3, top);
            b.Quad(p3, p2, p1, p0, under);
        }

        /// <summary>A gable roof with its ridge along z (the church's nave), eaves at <paramref name="eave"/>, gable walls at both ends.</summary>
        private static void RidgeRoof(WorldMeshBuilder b, float width, float length, float eave, float rise, Color roof, Color wall)
        {
            const float o = 0.4f;
            float x = width * 0.5f + o;
            float z = length * 0.5f + o;
            float ridge = eave + rise;
            TwoSided(b, new Vector3(-x, eave - 0.15f, -z), new Vector3(-x, eave - 0.15f, z), new Vector3(0f, ridge, z), new Vector3(0f, ridge, -z), roof, Wood * 0.8f);
            TwoSided(b, new Vector3(x, eave - 0.15f, z), new Vector3(x, eave - 0.15f, -z), new Vector3(0f, ridge, -z), new Vector3(0f, ridge, z), roof, Wood * 0.8f);
            float wx = width * 0.5f;
            float wz = length * 0.5f;
            b.Quad(new Vector3(wx, eave, -wz), new Vector3(-wx, eave, -wz), new Vector3(0f, ridge, -wz), new Vector3(0f, ridge, -wz), wall);
            b.Quad(new Vector3(-wx, eave, wz), new Vector3(wx, eave, wz), new Vector3(0f, ridge, wz), new Vector3(0f, ridge, wz), wall);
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
    }
}
