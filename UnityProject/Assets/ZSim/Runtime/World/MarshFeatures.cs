#nullable enable
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The rice fields and the lagoon of W1 Costa d'Azahar (presentation only): flat paddies on a tilted grid near the roads,
    /// some flooded and mirroring the sky, some green with young rice, some ripening, with earth banks between them; and reed
    /// beds along the lagoon's edge, swaying in the wind. The lagoon water itself is the sea seen through the terrain's basin.
    /// </summary>
    public static class MarshFeatures
    {
        private const float PaddyLongM = 64f;
        private const float PaddyShortM = 32f;
        private const float BankM = 2.2f;
        private const float GridTurnDeg = 18f;
        private const float RoadClearM = 14f;
        private const float ReachM = 520f;
        private const float ReedStepM = 5.5f;

        private static readonly Color Flooded = new Color(0.44f, 0.58f, 0.6f);
        private static readonly Color YoungRice = new Color(0.47f, 0.64f, 0.25f);
        private static readonly Color Ripening = new Color(0.66f, 0.66f, 0.3f);
        private static readonly Color Bund = new Color(0.55f, 0.47f, 0.33f);
        private const int RiceRows = 8;

        /// <summary>Builds the paddies and the reeds under <paramref name="parent"/>; returns how many paddies were laid.</summary>
        public static int Build(WorldContext context, Transform parent, W1Terrain terrain)
        {
            var root = new GameObject("Marsh");
            root.transform.SetParent(parent, false);
            int paddies = BuildPaddies(context, root.transform, terrain);
            int reeds = BuildReeds(context, root.transform, terrain);
            ZSimRuntime.Log.Info("World", "marsh: " + paddies + " paddies, " + reeds + " reed clumps");
            return paddies;
        }

        private static int BuildPaddies(WorldContext context, Transform parent, W1Terrain terrain)
        {
            var random = new System.Random(context.Seed + 1201);
            float turn = GridTurnDeg * Mathf.Deg2Rad;
            var u = new Vector3(Mathf.Cos(turn), 0f, -Mathf.Sin(turn));
            var v = new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn));
            var tiles = new Tiles(context, parent, "Paddies", context.Sheet, context.FarLayer, 500f);
            int count = 0;
            float noiseSeed = (context.Seed % 1000) * 0.113f;
            float spacingU = PaddyLongM + BankM;
            float spacingV = PaddyShortM + BankM;
            int farOrNear = 0;
            int edge = 0;
            int sloped = 0;
            for (float a = -7000f; a < 7000f; a += spacingU)
            {
                for (float b = -7000f; b < 7000f; b += spacingV)
                {
                    Vector3 centre = u * a + v * b;
                    if (!terrain.IsMarshLand(centre.x, centre.z))
                    {
                        continue;
                    }

                    context.Probe(centre.x, centre.z, out float toRoad);
                    if (toRoad > ReachM || toRoad < RoadClearM + PaddyShortM * 0.5f)
                    {
                        farOrNear++;
                        continue;
                    }

                    Vector3 halfU = u * (PaddyLongM * 0.5f);
                    Vector3 halfV = v * (PaddyShortM * 0.5f);
                    Vector3 c00 = centre - halfU - halfV;
                    Vector3 c01 = centre - halfU + halfV;
                    Vector3 c11 = centre + halfU + halfV;
                    Vector3 c10 = centre + halfU - halfV;
                    float low = float.MaxValue;
                    float high = float.MinValue;
                    bool atEdge = false;
                    foreach (Vector3 corner in new[] { c00, c01, c11, c10, centre })
                    {
                        float y = context.Probe(corner.x, corner.z, out float cornerToRoad);
                        if (!terrain.IsMarshLand(corner.x, corner.z) || cornerToRoad < RoadClearM)
                        {
                            atEdge = true;
                            break;
                        }

                        low = Mathf.Min(low, y);
                        high = Mathf.Max(high, y);
                    }

                    if (atEdge)
                    {
                        edge++;
                        continue;
                    }

                    if (high - low > 1.1f)
                    {
                        sloped++;
                        continue;
                    }

                    float field = Mathf.PerlinNoise(centre.x * 0.0021f + noiseSeed, centre.z * 0.0021f + noiseSeed * 0.6f);
                    Color colour = field < 0.42f ? Flooded : field < 0.7f ? YoungRice : Ripening;
                    float shade = 0.92f + (float)random.NextDouble() * 0.14f;
                    colour = new Color(colour.r * shade, colour.g * shade, colour.b * shade);
                    WorldMeshBuilder builder = tiles.At(centre);
                    float y0 = high + 0.4f;
                    if (colour.b > colour.g * 0.9f)
                    {
                        // Flooded: one sheet of water.
                        builder.Quad(Lift(c00, y0), Lift(c01, y0), Lift(c11, y0), Lift(c10, y0), colour);
                    }
                    else
                    {
                        // Rice in rows along the field, a lighter and a darker row in turn.
                        for (int row = 0; row < RiceRows; row++)
                        {
                            float r0 = row / (float)RiceRows;
                            float r1 = (row + 1) / (float)RiceRows;
                            float tone = row % 2 == 0 ? 0.94f : 1.05f;
                            var rowColour = new Color(colour.r * tone, colour.g * tone, colour.b * tone);
                            builder.Quad(
                                Lift(Vector3.Lerp(c00, c01, r0), y0),
                                Lift(Vector3.Lerp(c00, c01, r1), y0),
                                Lift(Vector3.Lerp(c10, c11, r1), y0),
                                Lift(Vector3.Lerp(c10, c11, r0), y0),
                                rowColour);
                        }
                    }

                    // Earth banks round the field, a hand higher than the water.
                    float bankY = y0 + 0.16f;
                    Bank(builder, c00, c01, v, u, bankY);
                    Bank(builder, c01, c11, u, v, bankY);
                    Bank(builder, c11, c10, -v, u, bankY);
                    Bank(builder, c10, c00, -u, v, bankY);

                    // The banks' outer faces reach down into the ground, so no field floats where the terrain dips.
                    Vector3 o00 = c00 - (u + v) * (BankM * 0.5f);
                    Vector3 o01 = c01 - (u - v) * (BankM * 0.5f);
                    Vector3 o11 = c11 + (u + v) * (BankM * 0.5f);
                    Vector3 o10 = c10 + (u - v) * (BankM * 0.5f);
                    float foot = low - 0.6f;
                    Skirt(builder, o00, o01, bankY, foot);
                    Skirt(builder, o01, o11, bankY, foot);
                    Skirt(builder, o11, o10, bankY, foot);
                    Skirt(builder, o10, o00, bankY, foot);
                    count++;
                }
            }

            ZSimRuntime.Log.Info("World", "paddies skipped: " + farOrNear + " too far from or too near a road, " + edge + " at the edge of the fields or a road, " + sloped + " on a slope");
            tiles.Flush();

            return count;
        }

        private static int BuildReeds(WorldContext context, Transform parent, W1Terrain terrain)
        {
            var edge = terrain.Basin;
            if (edge.Count < 3)
            {
                return 0;
            }

            var random = new System.Random(context.Seed + 1307);
            var tiles = new Tiles(context, parent, "Reeds", context.Foliage, context.TreeLayer, 150f);
            var stem = new Color(0.42f, 0.5f, 0.24f);
            var tip = new Color(0.78f, 0.72f, 0.46f);
            int clumps = 0;
            for (int i = 0; i < edge.Count; i++)
            {
                Vector2 a = edge[i];
                Vector2 b = edge[(i + 1) % edge.Count];
                float length = (b - a).magnitude;
                for (float d = 0f; d < length; d += ReedStepM * (0.6f + (float)random.NextDouble() * 0.8f))
                {
                    if (random.NextDouble() < 0.18)
                    {
                        continue;
                    }

                    Vector2 p = Vector2.Lerp(a, b, d / length);
                    // A little way into the water or onto the bank.
                    Vector2 across = new Vector2(b.y - a.y, a.x - b.x).normalized;
                    p += across * (((float)random.NextDouble() - 0.4f) * 8f);
                    float ground = Mathf.Max(context.Ground(p.x, p.y), W1Terrain.LagoonWaterY - 0.3f);
                    WorldMeshBuilder builder = tiles.At(new Vector3(p.x, 0f, p.y));
                    int blades = 5 + random.Next(4);
                    for (int k = 0; k < blades; k++)
                    {
                        float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                        var foot = new Vector3(p.x + Mathf.Cos(angle) * 0.7f, ground, p.y + Mathf.Sin(angle) * 0.7f);
                        float height = 1.5f + (float)random.NextDouble() * 1.2f;
                        var lean = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (0.15f + (float)random.NextDouble() * 0.3f);
                        var side = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 0.07f;
                        Vector3 top = foot + Vector3.up * height + lean;
                        builder.Quad(foot - side, top - side * 0.2f, top + side * 0.2f, foot + side, Color.Lerp(stem, tip, (float)random.NextDouble() * 0.4f), 0.9f);
                    }

                    clumps++;
                }
            }

            tiles.Flush();

            return clumps;
        }

        /// <summary>A flat earth strip along one edge of a field (from <paramref name="a"/> to <paramref name="b"/>), centred on the edge.</summary>
        private static void Bank(WorldMeshBuilder builder, Vector3 a, Vector3 b, Vector3 along, Vector3 across, float y)
        {
            Vector3 half = across * (BankM * 0.5f);
            Vector3 lengthen = along * (BankM * 0.5f);
            Vector3 p0 = Lift(a - lengthen - half, y);
            Vector3 p1 = Lift(b + lengthen - half, y);
            Vector3 p2 = Lift(b + lengthen + half, y);
            Vector3 p3 = Lift(a - lengthen + half, y);
            // Wound so the strip faces up whichever way the edge runs.
            if (Vector3.Cross(p1 - p0, p3 - p0).y < 0f)
            {
                builder.Quad(p0, p3, p2, p1, Bund);
            }
            else
            {
                builder.Quad(p0, p1, p2, p3, Bund);
            }
        }

        /// <summary>A vertical earth face from <paramref name="top"/> down to <paramref name="foot"/> along an edge (drawn with the two-sided sheet material).</summary>
        private static void Skirt(WorldMeshBuilder builder, Vector3 a, Vector3 b, float top, float foot)
        {
            builder.Quad(Lift(a, foot), Lift(a, top), Lift(b, top), Lift(b, foot), Bund * 0.85f);
        }

        /// <summary>
        /// One mesh per tile. The camera culls a layer by the distance to each renderer's centre (380 m for the tree layer), so
        /// reeds come in small tiles, and the flat fields go on the far layer, drawn to the horizon.
        /// </summary>
        private sealed class Tiles
        {
            private readonly float tileM;
            private readonly int layer;
            private readonly System.Collections.Generic.Dictionary<(int, int), WorldMeshBuilder> builders = new System.Collections.Generic.Dictionary<(int, int), WorldMeshBuilder>();
            private readonly WorldContext context;
            private readonly Transform parent;
            private readonly string name;
            private readonly Material? material;
            private int chunk;

            public Tiles(WorldContext context, Transform parent, string name, Material? material, int layer, float tileM)
            {
                this.layer = layer;
                this.tileM = tileM;
                this.context = context;
                this.parent = parent;
                this.name = name;
                this.material = material;
            }

            public WorldMeshBuilder At(Vector3 point)
            {
                var key = (Mathf.FloorToInt(point.x / tileM), Mathf.FloorToInt(point.z / tileM));
                if (!builders.TryGetValue(key, out WorldMeshBuilder? builder))
                {
                    builder = new WorldMeshBuilder();
                    builders.Add(key, builder);
                }

                if (builder.VertexCount > 60000)
                {
                    Emit(builder);
                }

                return builder;
            }

            public void Flush()
            {
                foreach (WorldMeshBuilder builder in builders.Values)
                {
                    Emit(builder);
                }

                builders.Clear();
            }

            private void Emit(WorldMeshBuilder builder)
            {
                if (builder.VertexCount == 0)
                {
                    return;
                }

                context.AddMesh(parent, name + chunk++, builder.ToMesh(name), material, layer, false);
                builder.Clear();
            }
        }

        private static Vector3 Lift(Vector3 p, float y)
        {
            return new Vector3(p.x, y, p.z);
        }
    }
}
