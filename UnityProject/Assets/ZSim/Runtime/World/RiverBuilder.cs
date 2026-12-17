#nullable enable
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Routes;
using ZSim.Unity.Demo;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The waters of W2 Alta Montaña, built once at ride start: the Ríu Mayor's own fine
    /// ground (its bed, gravel banks and the meadows either side, over the coarse ground that sinks beneath it), its water, a
    /// stone bridge wherever a road crosses it, the weir above Soto, and the water of the mountain lake. The river and the lake
    /// are marked on a footprint map so no tree grows in them.
    /// </summary>
    public static class RiverBuilder
    {
        /// <summary>What was built.</summary>
        public sealed class Built
        {
            /// <summary>The river and the lake, marked open: trees and verge plants keep off.</summary>
            public WorldFootprints Water = new WorldFootprints();

            /// <summary>The river's channel ground, to be painted like the rest of the ground.</summary>
            public MeshRenderer? Channel;

            public int Bridges;
        }

        private const float StepM = 6f;

        /// <summary>Lateral offsets of the channel ground's cross-sections, metres from the river's centre line.</summary>
        private static readonly float[] ChannelLateralM = { 0f, 4f, 7f, 9f, 11f, 13f, 16f, 20f, 26f, 34f, 44f, 56f, 70f, 86f, 104f, 122f, 140f };

        private static readonly Color Stone = new Color(0.62f, 0.6f, 0.55f);
        private static readonly Color DarkStone = new Color(0.5f, 0.49f, 0.45f);
        private static readonly Color Foam = new Color(0.9f, 0.93f, 0.94f);

        public static Built Build(WorldContext context, Transform parent, W2Terrain terrain, IReadOnlyList<RouteTrack> roads, Material? sea, Material? ground)
        {
            var built = new Built();
            List<(Vector2 P, Vector2 Dir, float WaterY)> rows = Resample(terrain);
            var channel = new ChannelGrid(rows.Count);
            ChannelRows(context, rows, channel, 0, rows.Count);
            built.Channel = FinishChannel(parent, channel, rows.Count, ground);
            BuildWaters(parent, terrain, rows, sea);
            built.Bridges = BuildStone(context, parent, terrain, roads, rows);
            MarkRiver(built.Water, rows);
            MarkLake(built.Water, terrain);
            return built;
        }

        /// <summary>Channel rows computed between two frames of a stepped build.</summary>
        public const int ChannelRowsPerStep = 64;

        /// <summary>
        /// <see cref="Build"/> in steps: yields its share done (0 to 1) after each part (the channel every
        /// <see cref="ChannelRowsPerStep"/> rows, the water, the bridges and the weir, the footprints) and fills
        /// <paramref name="built"/> with the same waters as <see cref="Build"/>'s.
        /// </summary>
        public static IEnumerator BuildSteps(WorldContext context, Transform parent, W2Terrain terrain, IReadOnlyList<RouteTrack> roads, Material? sea, Material? ground, Built built)
        {
            List<(Vector2 P, Vector2 Dir, float WaterY)> rows = Resample(terrain);
            var channel = new ChannelGrid(rows.Count);
            for (int from = 0; from < rows.Count; from += ChannelRowsPerStep)
            {
                int to = Mathf.Min(rows.Count, from + ChannelRowsPerStep);
                ChannelRows(context, rows, channel, from, to);
                yield return 0.6f * to / rows.Count;
            }

            built.Channel = FinishChannel(parent, channel, rows.Count, ground);
            yield return 0.65f;
            BuildWaters(parent, terrain, rows, sea);
            yield return 0.75f;
            built.Bridges = BuildStone(context, parent, terrain, roads, rows);
            yield return 0.85f;
            MarkRiver(built.Water, rows);
            yield return 0.92f;
            MarkLake(built.Water, terrain);
            yield return 1f;
        }

        /// <summary>The river's and the lake's water.</summary>
        private static void BuildWaters(Transform parent, W2Terrain terrain, List<(Vector2 P, Vector2 Dir, float WaterY)> rows, Material? sea)
        {
            if (sea != null)
            {
                var river = new Material(sea) { name = "River water" };
                Tint(river, new Color(0.11f, 0.25f, 0.22f), new Color(0.28f, 0.44f, 0.37f), 0.03f, 2.5f, 1.6f);
                AddMesh(parent, "RiverWater", BuildRiverWater(rows), river);
                var lake = new Material(sea) { name = "Lake water" };
                Tint(lake, new Color(0.05f, 0.3f, 0.42f), new Color(0.36f, 0.68f, 0.64f), 0.05f, 6f, 0.6f);
                AddMesh(parent, "LakeWater", BuildLakeWater(terrain), lake);
            }
        }

        /// <summary>The bridges and the weir, in one mesh; returns the number of bridges.</summary>
        private static int BuildStone(WorldContext context, Transform parent, W2Terrain terrain, IReadOnlyList<RouteTrack> roads, List<(Vector2 P, Vector2 Dir, float WaterY)> rows)
        {
            var stone = new WorldMeshBuilder();
            int bridges = BuildBridges(terrain, roads, stone);
            BuildWeir(terrain, rows, stone);
            context.AddMesh(parent, "Bridges", stone.ToMesh("Bridges"), context.Solid, context.FarLayer, true);
            return bridges;
        }

        /// <summary>The river, marked open on the footprint map.</summary>
        private static void MarkRiver(WorldFootprints water, List<(Vector2 P, Vector2 Dir, float WaterY)> rows)
        {
            foreach ((Vector2 p, Vector2 dir, float _) in rows)
            {
                water.Mark(new Vector3(p.x, 0f, p.y), new Vector3(dir.x, 0f, dir.y), StepM * 0.6f, W2Terrain.RiverHalfWidthM + 6f, Footprint.Open);
            }
        }

        /// <summary>The lake and 5 m round it, marked open on the footprint map.</summary>
        private static void MarkLake(WorldFootprints water, W2Terrain terrain)
        {
            IReadOnlyList<Vector2> outline = terrain.Lake;
            if (outline.Count >= 3)
            {
                Rect box = Box(outline, 8f);
                for (float z = box.yMin; z <= box.yMax; z += 8f)
                {
                    for (float x = box.xMin; x <= box.xMax; x += 8f)
                    {
                        if (terrain.InLake(x, z) || terrain.DistanceToLake(x, z) < 5f)
                        {
                            water.Mark(new Vector3(x, 0f, z), Vector3.right, 4.5f, 4.5f, Footprint.Open);
                        }
                    }
                }
            }
        }

        /// <summary>The river's centre line every <see cref="StepM"/> metres: point, unit direction downstream, water level.</summary>
        private static List<(Vector2 P, Vector2 Dir, float WaterY)> Resample(W2Terrain terrain)
        {
            IReadOnlyList<Vector2> line = terrain.River;
            IReadOnlyList<float> level = terrain.RiverWaterY;
            var rows = new List<(Vector2, Vector2, float)>();
            float carried = 0f;
            for (int i = 0; i < line.Count - 1; i++)
            {
                Vector2 a = line[i];
                Vector2 b = line[i + 1];
                float length = Vector2.Distance(a, b);
                if (length < 1e-3f)
                {
                    continue;
                }

                Vector2 dir = (b - a) / length;
                float next = carried;
                while (next < length)
                {
                    Vector2 p = Vector2.Lerp(a, b, next / length);
                    rows.Add((p, dir, W2Terrain.LevelAt(p.y)));
                    next += StepM;
                }

                carried = next - length;
            }

            Vector2 last = line[line.Count - 1];
            rows.Add((last, (last - line[line.Count - 2]).normalized, level[level.Count - 1]));
            return rows;
        }

        /// <summary>
        /// The channel ground: cross-sections every 6 m out to 140 m either side, heights from the world's ground (the bed and
        /// banks are cut there). The coarse ground leaves out its triangles over the river (see <see cref="W2Terrain.MeshCover"/>);
        /// where a coarse triangle remains, near the channel's edge, the channel lies 0.25 m under the true height and slopes away
        /// at its edge, so the coarse ground shows there and the two never share a surface (shared near-coplanar ground shadowed
        /// itself into dark patches in the 4-B2 captures by the Soto bridge). It casts no shadow, for the same reason.
        /// </summary>
        private sealed class ChannelGrid
        {
            public readonly Vector3[] Vertices;
            public readonly Vector2[] Uvs;

            public ChannelGrid(int rows)
            {
                Vertices = new Vector3[rows * (ChannelLateralM.Length * 2 - 1)];
                Uvs = new Vector2[Vertices.Length];
            }
        }

        /// <summary>The channel ground's rows <paramref name="fromRow"/> to <paramref name="toRow"/> (exclusive).</summary>
        private static void ChannelRows(WorldContext context, List<(Vector2 P, Vector2 Dir, float WaterY)> rows, ChannelGrid grid, int fromRow, int toRow)
        {
            int half = ChannelLateralM.Length;
            int across = half * 2 - 1;
            Vector3[] vertices = grid.Vertices;
            Vector2[] uvs = grid.Uvs;
            for (int r = fromRow; r < toRow; r++)
            {
                (Vector2 p, Vector2 dir, float _) = rows[r];
                var right = new Vector2(dir.y, -dir.x);
                for (int j = 0; j < across; j++)
                {
                    float lateral = j < half - 1 ? -ChannelLateralM[half - 1 - j] : ChannelLateralM[j - (half - 1)];
                    Vector2 q = p + right * lateral;
                    float y = context.Probe(q.x, q.y, out _);
                    float outward = Mathf.Abs(lateral);
                    float under = Mathf.InverseLerp(W2Terrain.CoreWithinM - 5f, W2Terrain.CoreWithinM + 5f, outward);
                    float edge = Mathf.InverseLerp(W2Terrain.CoveredWithinM - 5f, ChannelLateralM[ChannelLateralM.Length - 1], outward);
                    y += Mathf.Lerp(-0.25f * under, -3f, edge);
                    if (context.RoadProbe != null)
                    {
                        // The rows are up to 18 m apart, so near a road the channel is held well under it.
                        context.RoadProbe(q.x, q.y, out float toRoad, out float roadY);
                        float hold = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 14f, toRoad));
                        y = Mathf.Lerp(y, Mathf.Min(y, roadY - 0.3f), hold);
                    }
                    vertices[r * across + j] = new Vector3(q.x, y, q.y);
                    uvs[r * across + j] = new Vector2(q.x / 18f, q.y / 18f);
                }
            }
        }

        private static MeshRenderer FinishChannel(Transform parent, ChannelGrid grid, int rowCount, Material? material)
        {
            int half = ChannelLateralM.Length;
            int across = half * 2 - 1;
            Vector3[] vertices = grid.Vertices;
            Vector2[] uvs = grid.Uvs;
            var triangles = new int[(rowCount - 1) * (across - 1) * 6];
            int t = 0;
            for (int r = 0; r < rowCount - 1; r++)
            {
                for (int j = 0; j < across - 1; j++)
                {
                    int a = r * across + j;
                    triangles[t++] = a;
                    triangles[t++] = a + across;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + across;
                    triangles[t++] = a + across + 1;
                }
            }

            var mesh = new Mesh { name = "RiverChannel", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return AddMesh(parent, "RiverChannel", mesh, material, ShadowCastingMode.Off);
        }

        /// <summary>The river's water: a ribbon 26 m wide at the water level (its edges hide under the banks).</summary>
        private static Mesh BuildRiverWater(List<(Vector2 P, Vector2 Dir, float WaterY)> rows)
        {
            float[] lateral = { -13f, -6.5f, 0f, 6.5f, 13f };
            var vertices = new Vector3[rows.Count * lateral.Length];
            var uvs = new Vector2[vertices.Length];
            for (int r = 0; r < rows.Count; r++)
            {
                (Vector2 p, Vector2 dir, float waterY) = rows[r];
                var right = new Vector2(dir.y, -dir.x);
                for (int j = 0; j < lateral.Length; j++)
                {
                    Vector2 q = p + right * lateral[j];
                    vertices[r * lateral.Length + j] = new Vector3(q.x, waterY, q.y);
                    uvs[r * lateral.Length + j] = new Vector2(j / (float)(lateral.Length - 1), r * StepM / 26f);
                }
            }

            var triangles = new int[(rows.Count - 1) * (lateral.Length - 1) * 6];
            int t = 0;
            for (int r = 0; r < rows.Count - 1; r++)
            {
                for (int j = 0; j < lateral.Length - 1; j++)
                {
                    int a = r * lateral.Length + j;
                    triangles[t++] = a;
                    triangles[t++] = a + lateral.Length;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + lateral.Length;
                    triangles[t++] = a + lateral.Length + 1;
                }
            }

            return Finish("RiverWater", vertices, uvs, triangles);
        }

        /// <summary>The lake's water: 8 m cells over the lake and a few metres past its edge, at the lake's level.</summary>
        private static Mesh BuildLakeWater(W2Terrain terrain)
        {
            IReadOnlyList<Vector2> outline = terrain.Lake;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            if (outline.Count < 3)
            {
                return Finish("LakeWater", vertices.ToArray(), uvs.ToArray(), triangles.ToArray());
            }

            const float cell = 8f;
            float y = (float)ZSim.Core.Routes.Worlds.W2AltaMontana.LakeElevationM;
            Rect box = Box(outline, 16f);
            int cols = Mathf.CeilToInt(box.width / cell);
            int rowsCount = Mathf.CeilToInt(box.height / cell);
            var index = new Dictionary<int, int>();
            int Corner(int c, int r)
            {
                int key = r * (cols + 1) + c;
                if (!index.TryGetValue(key, out int i))
                {
                    i = vertices.Count;
                    float x = box.xMin + c * cell;
                    float z = box.yMin + r * cell;
                    vertices.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2((x - box.xMin) / box.width, (z - box.yMin) / box.height));
                    index.Add(key, i);
                }

                return i;
            }

            for (int r = 0; r < rowsCount; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    float x = box.xMin + (c + 0.5f) * cell;
                    float z = box.yMin + (r + 0.5f) * cell;
                    if (!terrain.InLake(x, z) && terrain.DistanceToLake(x, z) > 6f)
                    {
                        continue;
                    }

                    int a = Corner(c, r);
                    int b = Corner(c + 1, r);
                    int d = Corner(c, r + 1);
                    int e = Corner(c + 1, r + 1);
                    triangles.AddRange(new[] { a, d, b, b, d, e });
                }
            }

            return Finish("LakeWater", vertices.ToArray(), uvs.ToArray(), triangles.ToArray());
        }

        /// <summary>A stone bridge wherever a road crosses the river: a deck under the road, parapets, an abutment on each bank.</summary>
        private static int BuildBridges(W2Terrain terrain, IReadOnlyList<RouteTrack> roads, WorldMeshBuilder stone)
        {
            IReadOnlyList<Vector2> river = terrain.River;
            int count = 0;
            foreach (RouteTrack road in roads)
            {
                for (int i = 0; i < road.SampleCount - 1; i++)
                {
                    RouteSample a = road.GetSample(i);
                    RouteSample b = road.GetSample(i + 1);
                    if (Mathf.Max((float)a.X, (float)b.X) < -400f || Mathf.Min((float)a.X, (float)b.X) > 800f)
                    {
                        continue;
                    }

                    var p0 = new Vector2((float)a.X, (float)a.Z);
                    var p1 = new Vector2((float)b.X, (float)b.Z);
                    for (int k = 0; k < river.Count - 1; k++)
                    {
                        if (Crosses(p0, p1, river[k], river[k + 1], out float u))
                        {
                            double s = a.S + (b.S - a.S) * u;
                            terrain.RiverAt(Mathf.Lerp(p0.x, p1.x, u), Mathf.Lerp(p0.y, p1.y, u), out _, out float waterY, out _);
                            Bridge(road, s, waterY, stone);
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        private static void Bridge(RouteTrack road, double centreS, float waterY, WorldMeshBuilder stone)
        {
            const float halfSpanM = 17f;
            const float stepM = 2f;
            for (float d = -halfSpanM; d < halfSpanM; d += stepM)
            {
                RoutePose pose = road.PoseAt(centreS + d + stepM * 0.5f);
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                Vector3 forward = Vector3.Cross(right, Vector3.up);
                Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
                float width = (float)pose.WidthM;
                stone.Box(centre - Vector3.up * 0.45f, new Vector3(width + 1.4f, 0.8f, stepM + 0.05f), rotation, DarkStone);
                for (int side = -1; side <= 1; side += 2)
                {
                    stone.Box(centre + right * (side * (width * 0.5f + 0.45f)) + Vector3.up * 0.42f, new Vector3(0.4f, 0.95f, stepM + 0.05f), rotation, Stone);
                }
            }

            for (int end = -1; end <= 1; end += 2)
            {
                RoutePose pose = road.PoseAt(centreS + end * (halfSpanM - 1.5f));
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                Quaternion rotation = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up);
                float bottom = waterY - 1.6f;
                float top = centre.y - 0.6f;
                if (top > bottom)
                {
                    stone.Box(new Vector3(centre.x, (top + bottom) * 0.5f, centre.z), new Vector3((float)pose.WidthM + 1.6f, top - bottom, 3f), rotation, DarkStone);
                }
            }
        }

        /// <summary>The weir above Soto: a stone sill across the river and white water below it.</summary>
        private static void BuildWeir(W2Terrain terrain, List<(Vector2 P, Vector2 Dir, float WaterY)> rows, WorldMeshBuilder stone)
        {
            int best = 0;
            for (int i = 1; i < rows.Count; i++)
            {
                if (Mathf.Abs(rows[i].P.y - W2Terrain.WeirZ) < Mathf.Abs(rows[best].P.y - W2Terrain.WeirZ))
                {
                    best = i;
                }
            }

            (Vector2 p, Vector2 dir, float _) = rows[best];
            float upper = W2Terrain.LevelAt(W2Terrain.WeirZ + 10f);
            float lower = W2Terrain.LevelAt(W2Terrain.WeirZ - 20f);
            Quaternion rotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y), Vector3.up);
            float across = (W2Terrain.RiverHalfWidthM + 4f) * 2f;
            float top = upper - 0.15f;
            float bottom = lower - 1.6f;
            stone.Box(new Vector3(p.x, (top + bottom) * 0.5f, p.y), new Vector3(across, top - bottom, 1.6f), rotation, Stone);
            Vector2 below = p + dir * 3.5f;
            stone.Box(new Vector3(below.x, lower + 0.03f, below.y), new Vector3(across - 4f, 0.06f, 4f), rotation, Foam);
        }

        private static void Tint(Material material, Color deep, Color shallow, float waveHeight, float waveLength, float waveSpeed)
        {
            material.SetColor("_DeepColor", deep);
            material.SetColor("_ShallowColor", shallow);
            material.SetFloat("_WaveHeight", waveHeight);
            material.SetFloat("_WaveLength", waveLength);
            material.SetFloat("_WaveSpeed", waveSpeed);
        }

        private static bool Crosses(Vector2 p0, Vector2 p1, Vector2 q0, Vector2 q1, out float u)
        {
            u = 0f;
            Vector2 r = p1 - p0;
            Vector2 s = q1 - q0;
            float denominator = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(denominator) < 1e-6f)
            {
                return false;
            }

            Vector2 qp = q0 - p0;
            float t = (qp.x * s.y - qp.y * s.x) / denominator;
            float v = (qp.x * r.y - qp.y * r.x) / denominator;
            u = t;
            return t >= 0f && t < 1f && v >= 0f && v < 1f;
        }

        private static Rect Box(IReadOnlyList<Vector2> points, float margin)
        {
            Vector2 min = points[0];
            Vector2 max = points[0];
            foreach (Vector2 p in points)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            return Rect.MinMaxRect(min.x - margin, min.y - margin, max.x + margin, max.y + margin);
        }

        private static Mesh Finish(string name, Vector3[] vertices, Vector2[] uvs, int[] triangles)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static MeshRenderer AddMesh(Transform parent, string name, Mesh mesh, Material? material, ShadowCastingMode shadows = ShadowCastingMode.Off)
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
