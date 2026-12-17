#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The town of a City route (taller and more buildings, a town laid out like a real one, sidewalks). The route is the main
    /// street, with sidewalks, kerbs, lamps and orange trees in tree pits. Cross
    /// streets leave it every 80 to 140 m on both sides and a back street runs parallel about 50 m behind it, so the
    /// ground on each side is cut into two rows of blocks. Every block is a perimeter block (the Spanish manzana):
    /// buildings on its four sides facing their streets, around a courtyard with a few trees. Now and then a block on
    /// the main street is a square with a fountain or a small park. The outer row is taller and gives the skyline.
    /// Everything is marked on <see cref="WorldFootprints"/>, so nothing overlaps the road, another street or another
    /// building where the route bends or loops, and the vegetation keeps out of it. The meshes are merged per 250 m
    /// of route so whole stretches are culled together; only the main street gets dressed fronts.
    /// </summary>
    public static class CityBlocks
    {
        private const float MainWalkM = 3.6f;
        private const float KerbM = 0.15f;
        private const float LaneM = 3.5f;
        private const float WalkM = 2.6f;
        private const float HalfStreetM = LaneM + WalkM;
        private const float AsphaltLiftM = 0.07f;
        private const float GroundFloorM = 3.8f;
        private const float FloorM = 3.1f;
        private const double ChunkM = 250.0;

        private static readonly Color[] Walls =
        {
            new Color(0.95f, 0.93f, 0.88f), new Color(0.93f, 0.86f, 0.72f), new Color(0.88f, 0.72f, 0.5f), new Color(0.96f, 0.88f, 0.62f),
            new Color(0.91f, 0.7f, 0.6f), new Color(0.82f, 0.58f, 0.45f), new Color(0.78f, 0.84f, 0.86f), new Color(0.97f, 0.95f, 0.92f),
        };

        private static readonly Color[] Shutters =
        {
            new Color(0.2f, 0.42f, 0.3f), new Color(0.22f, 0.36f, 0.55f), new Color(0.45f, 0.3f, 0.2f), new Color(0.6f, 0.62f, 0.6f),
        };

        private static readonly Color[] Awnings =
        {
            new Color(0.78f, 0.12f, 0.16f), new Color(0.15f, 0.45f, 0.35f), new Color(0.2f, 0.3f, 0.55f), new Color(0.9f, 0.62f, 0.15f), new Color(0.92f, 0.9f, 0.85f),
        };

        private static readonly PlantKind[] CourtyardTrees = { PlantKind.Oak, PlantKind.StonePine, PlantKind.Palm, PlantKind.OrangeTree, PlantKind.Cypress };
        private static readonly PlantKind[] ParkTrees = { PlantKind.Oak, PlantKind.StonePine, PlantKind.Palm, PlantKind.Cypress, PlantKind.Oak };

        private static readonly Color Glass = new Color(0.17f, 0.21f, 0.27f);
        private static readonly Color ShopGlass = new Color(0.22f, 0.27f, 0.3f);
        private static readonly Color Door = new Color(0.3f, 0.2f, 0.14f);
        private static readonly Color Iron = new Color(0.17f, 0.17f, 0.19f);
        private static readonly Color Tile = new Color(0.72f, 0.36f, 0.24f);
        private static readonly Color Stone = new Color(0.8f, 0.77f, 0.7f);
        private static readonly Color Paving = new Color(0.72f, 0.69f, 0.64f);
        private static readonly Color Water = new Color(0.35f, 0.6f, 0.7f);
        private static readonly Color Asphalt = new Color(0.25f, 0.25f, 0.27f);
        private static readonly Color Kerb = new Color(0.6f, 0.58f, 0.55f);
        private static readonly Color Walk = new Color(0.74f, 0.71f, 0.66f);
        private static readonly Color Zebra = new Color(0.93f, 0.93f, 0.9f);
        private static readonly Color Pit = new Color(0.34f, 0.27f, 0.2f);
        private static readonly Color Lawn = new Color(0.38f, 0.55f, 0.25f);
        private static readonly Color Hedge = new Color(0.2f, 0.36f, 0.16f);
        private static readonly Color Bench = new Color(0.45f, 0.32f, 0.2f);
        private static readonly Color LampGlass = new Color(0.98f, 0.92f, 0.7f);

        private enum Detail
        {
            /// <summary>Main street: shop or door, windows, shutters, balconies.</summary>
            Full,

            /// <summary>Cross streets near the main street: shop or door, windows.</summary>
            Street,

            /// <summary>Everything else: windows and a door.</summary>
            Back,
        }

        private enum BlockUse
        {
            Buildings,
            Square,
            Park,
        }

        /// <summary>Builds the town along the whole route; returns the number of buildings.</summary>
        public static int Build(WorldContext context, Transform parent, IReadOnlyList<ZSim.Core.Routes.RouteTrack>? crossing = null)
        {
            if (context.Theme != RouteWorldTheme.City)
            {
                return 0;
            }

            var town = new Town(context, new System.Random(context.Seed + 907));
            context.Footprints = town.Map;
            if (crossing != null)
            {
                // In a road network the roads that leave the town (W1's coast, grove and marsh roads) keep their way out clear.
                Bounds area = BoundsOf(context.Track);
                area.Expand(new Vector3(500f, 2000f, 500f));
                foreach (ZSim.Core.Routes.RouteTrack road in crossing)
                {
                    for (double s = road.FirstS; s <= road.LastS; s += 2.0)
                    {
                        ZSim.Core.Routes.RoutePose pose = road.PoseAt(s);
                        var centre = new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z);
                        if (area.Contains(centre))
                        {
                            town.Map.Mark(centre, new Vector3((float)pose.ForwardX, 0f, (float)pose.ForwardZ), 1.3f, (float)pose.WidthM * 0.5f + MainWalkM, Footprint.Road);
                        }
                    }
                }
            }

            town.Lay();
            town.Flush(parent);
            return town.Buildings;
        }

        private static Bounds BoundsOf(ZSim.Core.Routes.RouteTrack track)
        {
            ZSim.Core.Routes.RouteSample first = track.GetSample(0);
            var bounds = new Bounds(new Vector3((float)first.X, (float)first.Y, (float)first.Z), Vector3.zero);
            foreach (ZSim.Core.Routes.RouteSample sample in track.Samples)
            {
                bounds.Encapsulate(new Vector3((float)sample.X, (float)sample.Y, (float)sample.Z));
            }

            return bounds;
        }

        /// <summary>A quad turned so its front faces <paramref name="facing"/> (the world shader culls back faces).</summary>
        private static void Face(WorldMeshBuilder builder, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour, Vector3 facing)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), facing) < 0f)
            {
                builder.Quad(d, c, b, a, colour);
            }
            else
            {
                builder.Quad(a, b, c, d, colour);
            }
        }

        /// <summary>A quad on a plane of constant z facing -z (towards the street) in a building's frame.</summary>
        private static void FrontQuad(WorldMeshBuilder builder, float x0, float x1, float y0, float y1, float z, Color colour)
        {
            builder.Quad(new Vector3(x1, y0, z), new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), colour);
        }

        /// <summary>A quad on the side wall x = <paramref name="x"/> of a building's frame, facing away from its centre.</summary>
        private static void SideQuad(WorldMeshBuilder builder, float x, float z0, float z1, float y0, float y1, Color colour)
        {
            Face(builder, new Vector3(x, y0, z0), new Vector3(x, y0, z1), new Vector3(x, y1, z1), new Vector3(x, y1, z0), colour, new Vector3(Mathf.Sign(x), 0f, 0f));
        }

        /// <summary>A tiled gable roof with its ridge along the street and the two gable ends in the wall colour.</summary>
        private static void GableRoof(WorldMeshBuilder builder, float x0, float x1, float eave, float depth, float rise, Color wall)
        {
            const float overhang = 0.4f;
            float ridge = eave + rise;
            float middle = depth * 0.5f;
            builder.Quad(new Vector3(x1 + overhang, eave - 0.15f, -overhang), new Vector3(x0 - overhang, eave - 0.15f, -overhang), new Vector3(x0 - overhang, ridge, middle), new Vector3(x1 + overhang, ridge, middle), Tile);
            builder.Quad(new Vector3(x0 - overhang, eave - 0.15f, depth + overhang), new Vector3(x1 + overhang, eave - 0.15f, depth + overhang), new Vector3(x1 + overhang, ridge, middle), new Vector3(x0 - overhang, ridge, middle), Tile);
            builder.Quad(new Vector3(x1, eave, depth), new Vector3(x1, eave, 0f), new Vector3(x1, ridge, middle), new Vector3(x1, ridge, middle), wall);
            builder.Quad(new Vector3(x0, eave, 0f), new Vector3(x0, eave, depth), new Vector3(x0, ridge, middle), new Vector3(x0, ridge, middle), wall);
        }

        /// <summary>A street lamp standing at <paramref name="foot"/> with its arm over the street.</summary>
        private static void Lamp(WorldMeshBuilder builder, Vector3 foot, Vector3 towardStreet)
        {
            builder.Matrix = Matrix4x4.identity;
            Vector3 top = foot + Vector3.up * 5.2f;
            Vector3 arm = top + towardStreet * 1.1f;
            builder.Tube(foot, top, 0.08f, 0.06f, 6, Iron, Iron);
            builder.Tube(top, arm, 0.05f, 0.05f, 5, Iron, Iron);
            builder.Box(arm - Vector3.up * 0.2f, new Vector3(0.45f, 0.35f, 0.45f), Quaternion.LookRotation(towardStreet), LampGlass);
        }

        private sealed class Chunk
        {
            /// <summary>Main-street buildings: never culled by distance, they make the town's silhouette.</summary>
            public readonly WorldMeshBuilder Bodies = new WorldMeshBuilder();

            /// <summary>Every other building, culled with the trees.</summary>
            public readonly WorldMeshBuilder Inner = new WorldMeshBuilder();

            public readonly WorldMeshBuilder Details = new WorldMeshBuilder();

            /// <summary>Streets, sidewalks, squares and parks.</summary>
            public readonly WorldMeshBuilder Ground = new WorldMeshBuilder();
        }

        private sealed class Town
        {
            private readonly WorldContext context;
            private readonly System.Random random;
            private readonly Dictionary<int, Chunk> chunks = new Dictionary<int, Chunk>();
            private readonly List<double> cross = new List<double>();
            private readonly List<float>[] crossEnd = { new List<float>(), new List<float>() };
            private readonly float[] innerDepth = new float[2];
            private readonly float[] outerDepth = new float[2];
            private readonly double first;
            private readonly double last;
            private readonly bool full;

            public Town(WorldContext context, System.Random random)
            {
                this.context = context;
                this.random = random;
                first = context.Track.FirstS + 12.0;
                last = context.Track.LastS - 12.0;
                full = context.Density >= 1f;
            }

            public WorldFootprints Map { get; } = new WorldFootprints();

            public int Buildings { get; private set; }

            public void Lay()
            {
                for (int i = 0; i < 2; i++)
                {
                    innerDepth[i] = 40f + (float)random.NextDouble() * 8f;
                    outerDepth[i] = 34f + (float)random.NextDouble() * 8f;
                }

                // Cross streets at the same places on both sides, so they meet at proper crossroads.
                for (double s = first + 20.0 + random.NextDouble() * 30.0; s < last - 40.0; s += 2.0 * HalfStreetM + 70.0 + random.NextDouble() * 60.0)
                {
                    cross.Add(s);
                }

                // Streets first (the road band, then the cross and back streets), the blocks fill what is left.
                for (double s = context.Track.FirstS; s <= context.Track.LastS; s += 2.0)
                {
                    Vector3 road = context.RoadPoint(s, 0f, out Vector3 forward, out _, out float width);
                    Map.Mark(road, forward, 1.3f, width * 0.5f + MainWalkM, Footprint.Road);
                }

                for (int i = 0; i < 2; i++)
                {
                    for (int k = 0; k < cross.Count; k++)
                    {
                        crossEnd[i].Add(CrossStreet(i, k));
                    }
                }

                for (int i = 0; i < 2; i++)
                {
                    BackStreet(i);
                    MainSidewalk(i);
                }

                Blocks();
            }

            public void Flush(Transform parent)
            {
                var keys = new List<int>(chunks.Keys);
                keys.Sort();
                foreach (int key in keys)
                {
                    Chunk chunk = chunks[key];
                    Emit(parent, "City " + key, chunk.Bodies, context.FarLayer, true);
                    Emit(parent, "City inner " + key, chunk.Inner, context.TreeLayer, true);
                    Emit(parent, "City details " + key, chunk.Details, context.TreeLayer, false);
                    Emit(parent, "City streets " + key, chunk.Ground, context.TreeLayer, false);
                }
            }

            private void Emit(Transform parent, string name, WorldMeshBuilder builder, int layer, bool shadows)
            {
                if (builder.VertexCount > 0)
                {
                    context.AddMesh(parent, name, builder.ToMesh(name), context.Solid, layer, shadows);
                    builder.Clear();
                }
            }

            private Chunk ChunkAt(double s)
            {
                int key = (int)System.Math.Floor((s - context.Track.FirstS) / ChunkM);
                if (!chunks.TryGetValue(key, out Chunk chunk))
                {
                    chunk = new Chunk();
                    chunks[key] = chunk;
                }

                return chunk;
            }

            private static int SideOf(int index)
            {
                return index == 0 ? -1 : 1;
            }

            /// <summary>Lateral distance of a side's back street centre line from the road edge.</summary>
            private float BackStreetFromEdge(int index)
            {
                return MainWalkM + innerDepth[index] + HalfStreetM;
            }

            /// <summary>True when no other stretch of the route comes closer to the point than its own lateral distance.</summary>
            private bool Clear(Vector3 point, float lateralM)
            {
                context.Probe(point.x, point.z, out float distance);
                return distance >= lateralM - 1.5f;
            }

            private Vector3 OnGround(Vector3 point, float lift)
            {
                point.y = context.Ground(point.x, point.z) + lift;
                return point;
            }

            /// <summary>A cross street from the road edge straight out to the town's edge; returns how far it reaches (0: none).</summary>
            private float CrossStreet(int index, int k)
            {
                int side = SideOf(index);
                double s = cross[k];
                Vector3 origin = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
                Vector3 outward = right * side;
                float edge = width * 0.5f;
                float a0 = edge + MainWalkM;
                float back = edge + BackStreetFromEdge(index);
                float end = back + HalfStreetM + (full ? outerDepth[index] : 14f);
                float reached = a0;
                if (NearSea(origin + outward * (edge + back), width))
                {
                    // No street out across a seafront.
                    return 0f;
                }

                for (float l = a0; l < end - 0.01f; l += 4f)
                {
                    float l1 = Mathf.Min(l + 4f, end);
                    Vector3 centre = origin + outward * ((l + l1) * 0.5f);
                    if (Map.Overlaps(centre, outward, (l1 - l) * 0.5f, HalfStreetM, Footprint.Road | Footprint.Building) || !Clear(centre, l))
                    {
                        break;
                    }

                    reached = l1;
                }

                if (reached < a0 + 10f)
                {
                    return 0f;
                }

                Map.Mark(origin + outward * ((edge + reached) * 0.5f), outward, (reached - edge) * 0.5f, HalfStreetM, Footprint.Street);

                // Sections across the street: the road edge, the end of the main sidewalk, every 4 m, and the back street's lanes.
                var laterals = new List<float> { edge, a0 };
                for (float l = a0 + 4f; l < reached; l += 4f)
                {
                    laterals.Add(l);
                }

                foreach (float l in new[] { back - LaneM, back + LaneM, reached })
                {
                    if (l > a0 && l <= reached)
                    {
                        laterals.Add(l);
                    }
                }

                laterals.Sort();
                Chunk chunk = ChunkAt(s);
                WorldMeshBuilder g = chunk.Ground;
                g.Matrix = Matrix4x4.identity;
                Vector3 previous = Vector3.zero;
                for (int j = 0; j < laterals.Count; j++)
                {
                    float l = laterals[j];
                    Vector3 centre = origin + outward * l;
                    centre = j == 0 ? centre + Vector3.up * 0.005f : OnGround(centre, AsphaltLiftM);
                    if (j > 0 && l - laterals[j - 1] > 0.05f)
                    {
                        float middle = (l + laterals[j - 1]) * 0.5f;
                        bool walks = laterals[j - 1] >= a0 - 0.01f && Mathf.Abs(middle - back) > LaneM;
                        Segment(g, previous, forward, centre, forward, walks);
                    }

                    previous = centre;
                }

                // A zebra crossing over the mouth, where the main sidewalk crosses it.
                Vector3 y0 = origin + outward * edge + Vector3.up * 0.005f;
                Vector3 y1 = OnGround(origin + outward * a0, AsphaltLiftM);
                for (float q = -3f; q <= 3.01f; q += 1f)
                {
                    Vector3 a = Vector3.Lerp(y0, y1, 0.15f) + forward * (q - 0.25f) + Vector3.up * 0.012f;
                    Vector3 b = Vector3.Lerp(y0, y1, 0.85f) + forward * (q - 0.25f) + Vector3.up * 0.012f;
                    Face(g, a, b, b + forward * 0.5f, a + forward * 0.5f, Zebra, Vector3.up);
                }

                return reached;
            }

            /// <summary>
            /// One piece of a generated street between two centre-line points: asphalt, and when <paramref name="walks"/>
            /// a sidewalk on each side with its kerb and an outer skirt. The across vectors point across the street.
            /// </summary>
            private static void Segment(WorldMeshBuilder g, Vector3 a, Vector3 acrossA, Vector3 b, Vector3 acrossB, bool walks)
            {
                Face(g, a - acrossA * LaneM, a + acrossA * LaneM, b + acrossB * LaneM, b - acrossB * LaneM, Asphalt, Vector3.up);
                if (!walks)
                {
                    return;
                }

                Vector3 kerb = Vector3.up * KerbM;
                foreach (float sign in new[] { -1f, 1f })
                {
                    Vector3 innerA = a + acrossA * (sign * LaneM);
                    Vector3 innerB = b + acrossB * (sign * LaneM);
                    Vector3 outerA = a + acrossA * (sign * HalfStreetM);
                    Vector3 outerB = b + acrossB * (sign * HalfStreetM);
                    Face(g, innerA + kerb, outerA + kerb, outerB + kerb, innerB + kerb, Walk, Vector3.up);
                    Face(g, innerA - Vector3.up * 0.03f, innerB - Vector3.up * 0.03f, innerB + kerb, innerA + kerb, Kerb, acrossA * -sign);
                    Face(g, outerA + kerb, outerB + kerb, outerB - Vector3.up * 0.6f, outerA - Vector3.up * 0.6f, Walk * 0.9f, acrossA * sign);
                }
            }

            /// <summary>The street parallel to the route behind the first row of blocks, in 4 m pieces where there is room.</summary>
            private void BackStreet(int index)
            {
                int side = SideOf(index);
                float fromEdge = BackStreetFromEdge(index);
                var samples = new List<double>();
                for (double s = first; s < last; s += 4.0)
                {
                    samples.Add(s);
                }

                foreach (double s in cross)
                {
                    samples.Add(s - LaneM);
                    samples.Add(s + LaneM);
                }

                samples.Sort();
                bool havePrevious = false;
                Vector3 previous = Vector3.zero;
                Vector3 previousAcross = Vector3.zero;
                double previousS = 0.0;
                double nextLamp = first + random.NextDouble() * 16.0;
                foreach (double s in samples)
                {
                    Vector3 road = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
                    float lateral = width * 0.5f + fromEdge;
                    Vector3 across = right * side;
                    Vector3 centre = road + across * lateral;
                    bool ok = !Map.Overlaps(centre, forward, 2.2f, HalfStreetM, Footprint.Road | Footprint.Building, 0.3f) && Clear(centre, lateral - HalfStreetM) && !NearSea(centre, width);
                    if (!ok)
                    {
                        havePrevious = false;
                        continue;
                    }

                    Map.Mark(centre, forward, 2.2f, HalfStreetM, Footprint.Street);
                    centre = OnGround(centre, AsphaltLiftM + 0.004f);
                    if (havePrevious && s - previousS > 0.05 && s - previousS < 6.0)
                    {
                        double middle = (s + previousS) * 0.5;
                        bool walks = !InCross(middle, index, LaneM);
                        Segment(ChunkAt(previousS).Ground, previous, previousAcross, centre, across, walks);
                        if (walks && s >= nextLamp)
                        {
                            float sign = ((int)(s / 32.0) & 1) == 0 ? -1f : 1f;
                            Lamp(ChunkAt(s).Details, centre + across * (sign * (LaneM + 0.45f)) + Vector3.up * KerbM, across * -sign);
                            nextLamp = s + 32.0;
                        }
                    }

                    havePrevious = true;
                    previous = centre;
                    previousAcross = across;
                    previousS = s;
                }
            }

            /// <summary>True when <paramref name="s"/> lies on a cross street of the side (its asphalt plus a margin).</summary>
            private bool InCross(double s, int index, float halfM)
            {
                for (int k = 0; k < cross.Count; k++)
                {
                    if (crossEnd[index][k] > 0f && System.Math.Abs(s - cross[k]) < halfM)
                    {
                        return true;
                    }
                }

                return false;
            }

            /// <summary>The main street's sidewalk on one side: kerb, paving, lamps and orange trees in tree pits.</summary>
            private void MainSidewalk(int index)
            {
                int side = SideOf(index);
                var samples = new List<double>();
                for (double s = context.Track.FirstS; s <= context.Track.LastS; s += 2.0)
                {
                    samples.Add(s);
                }

                for (int k = 0; k < cross.Count; k++)
                {
                    if (crossEnd[index][k] > 0f)
                    {
                        samples.Add(cross[k] - LaneM);
                        samples.Add(cross[k] + LaneM);
                    }
                }

                samples.Sort();
                Vector3 kerb = Vector3.up * KerbM;
                bool havePrevious = false;
                Vector3 previousInner = Vector3.zero;
                Vector3 previousOuter = Vector3.zero;
                Vector3 previousOut = Vector3.zero;
                double previousS = 0.0;
                float noiseSeed = (context.Seed % 997) * 0.13f + index * 17.3f;
                double nextLamp = context.Track.FirstS + (index == 0 ? 0.0 : 14.0);
                double nextTree = context.Track.FirstS + 4.0 + index * 3.0;
                foreach (double s in samples)
                {
                    Vector3 road = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
                    float edge = width * 0.5f;
                    Vector3 outward = right * side;
                    Vector3 inner = road + outward * edge + Vector3.up * -0.04f;
                    Vector3 outer = road + outward * (edge + MainWalkM) + Vector3.up * -0.04f;
                    if (!Clear(road + outward * (edge + MainWalkM * 0.5f), edge + MainWalkM * 0.5f + 0.5f))
                    {
                        havePrevious = false;
                        continue;
                    }

                    if (havePrevious && s - previousS > 0.05 && s - previousS < 3.0 && !InCross((s + previousS) * 0.5, index, LaneM))
                    {
                        WorldMeshBuilder g = ChunkAt(previousS).Ground;
                        g.Matrix = Matrix4x4.identity;
                        Face(g, previousInner + kerb, previousOuter + kerb, outer + kerb, inner + kerb, Walk, Vector3.up);
                        Face(g, previousInner - Vector3.up * 0.06f, inner - Vector3.up * 0.06f, inner + kerb, previousInner + kerb, Kerb, -outward);
                        Face(g, previousOuter + kerb, outer + kerb, outer - Vector3.up * 0.8f, previousOuter - Vector3.up * 0.8f, Walk * 0.9f, previousOut);
                    }

                    if (s >= nextLamp && !InCross(s, index, LaneM + 1.5f))
                    {
                        Lamp(ChunkAt(s).Details, road + outward * (edge + 0.5f) + kerb, -outward);
                        nextLamp = s + 28.0;
                    }
                    else if (s >= nextTree)
                    {
                        // Orange trees line the street in stretches (Valencia's streets), clear of lamps and crossings.
                        bool lined = Mathf.PerlinNoise((float)s / 380f + noiseSeed, 0.37f) > 0.38f;
                        if (lined && System.Math.Abs(s - nextLamp) > 3.0 && System.Math.Abs(s - (nextLamp - 28.0)) > 3.0 && !InCross(s, index, LaneM + 2.5f))
                        {
                            Vector3 pit = road + outward * (edge + 1.25f) + kerb;
                            Vector3 alongPit = forward * 0.6f;
                            Vector3 acrossPit = outward * 0.6f;
                            WorldMeshBuilder g = ChunkAt(s).Ground;
                            g.Matrix = Matrix4x4.identity;
                            Vector3 lift = Vector3.up * 0.006f;
                            Face(g, pit - alongPit - acrossPit + lift, pit + alongPit - acrossPit + lift, pit + alongPit + acrossPit + lift, pit - alongPit + acrossPit + lift, Pit, Vector3.up);
                            Map.Plant(pit, PlantKind.OrangeTree, 0.85f + (float)random.NextDouble() * 0.25f);
                        }

                        nextTree = s + 8.0 + random.NextDouble() * 2.0;
                    }

                    havePrevious = true;
                    previousInner = inner;
                    previousOuter = outer;
                    previousOut = outward;
                    previousS = s;
                }
            }

            private void Blocks()
            {
                var bounds = new List<double> { first - HalfStreetM };
                bounds.AddRange(cross);
                bounds.Add(last + HalfStreetM);
                var nextSquare = new[] { first + 300.0 + random.NextDouble() * 500.0, first + 700.0 + random.NextDouble() * 500.0 };
                var nextPark = new[] { first + 900.0 + random.NextDouble() * 700.0, first + 500.0 + random.NextDouble() * 900.0 };
                for (int k = 0; k + 1 < bounds.Count; k++)
                {
                    double sa = bounds[k] + HalfStreetM + 0.4;
                    double sb = bounds[k + 1] - HalfStreetM - 0.4;
                    if (sb - sa < 24.0)
                    {
                        continue;
                    }

                    for (int i = 0; i < 2; i++)
                    {
                        BlockUse use = BlockUse.Buildings;
                        if (sb - sa >= 50.0 && sa >= nextSquare[i])
                        {
                            use = BlockUse.Square;
                            nextSquare[i] = sb + 900.0 + random.NextDouble() * 700.0;
                        }
                        else if (sb - sa >= 50.0 && sa >= nextPark[i])
                        {
                            use = BlockUse.Park;
                            nextPark[i] = sb + 1100.0 + random.NextDouble() * 900.0;
                        }

                        Block(i, sa, sb, 0, use);
                        Block(i, sa, sb, 1, BlockUse.Buildings);
                    }
                }
            }

            /// <summary>
            /// One block of a side between two cross streets: ring 0 between the main street and the back street, ring 1
            /// behind the back street. Rows face the four streets around a courtyard; a square or a park opens ring 0 to
            /// the main street.
            /// </summary>
            private void Block(int index, double sa, double sb, int ring, BlockUse use)
            {
                bool outer = ring == 1;
                float near = outer ? BackStreetFromEdge(index) + HalfStreetM : MainWalkM;
                float far = near + (outer ? outerDepth[index] : innerDepth[index]);
                if (NearSea(context.RoadPoint((sa + sb) * 0.5, SideOf(index) * (near + far) * 0.5f, out _, out _, out float roadWidth), roadWidth))
                {
                    // A seafront keeps its beach (W1's Passeig): no block between the road and the water.
                    return;
                }
                float frontDepth = 11f + (float)random.NextDouble() * 2.5f;
                float backDepth = 11f + (float)random.NextDouble() * 2.5f;
                float sideDepth = 10.5f + (float)random.NextDouble() * 2f;
                int floors = Floors((sa + sb) * 0.5, outer);

                if (!outer && use == BlockUse.Buildings)
                {
                    Row(index, sa, sb, near, frontDepth, true, floors, Detail.Full, true, 8f, 15f);
                }
                else if (outer)
                {
                    Row(index, sa, sb, near, frontDepth, true, floors, Detail.Back, false, 11f, 19f);
                }

                if (outer && !full)
                {
                    return;
                }

                Row(index, sa, sb, far, backDepth, false, floors + (outer ? 2 : 0), Detail.Back, false, 11f, 19f);
                float from = near + (use == BlockUse.Buildings ? frontDepth : 0f);
                float to = far - backDepth;
                Detail sideDetail = outer ? Detail.Back : Detail.Street;
                SideRow(index, sa, from, to, true, sideDepth, floors, sideDetail);
                SideRow(index, sb, from, to, false, sideDepth, floors, sideDetail);

                if (use == BlockUse.Buildings)
                {
                    if (!outer)
                    {
                        Courtyard(index, sa + sideDepth + 2.0, sb - sideDepth - 2.0, from + 2f, to - 2f);
                    }

                    return;
                }

                Open(index, sa + sideDepth + 0.5, sb - sideDepth - 0.5, near, to - 0.5f, use);
            }

            /// <summary>Floors above the ground floor by district (a slow wave along the route, taller in the centre); the outer row adds one.</summary>
            private int Floors(double s, bool outer)
            {
                double u = (s - context.Track.FirstS) / 1000.0;
                double wave = 0.5 + 0.3 * System.Math.Sin(u * 1.3 + context.Seed * 0.01) + 0.2 * System.Math.Sin(u * 3.7 + 1.0);
                int floors = 1 + (int)System.Math.Round(wave * 4.0) + random.Next(-1, 2) + (outer ? 1 : 0);
                return Mathf.Clamp(floors, 1, 7);
            }

            /// <summary>
            /// A row of buildings along the route at <paramref name="lateralFromEdge"/> beyond the road edge, from
            /// <paramref name="sa"/> to <paramref name="sb"/>. <paramref name="facesRoute"/>: the row's street is on the
            /// route side (the building reaches away from it); otherwise the street is behind and the building reaches back.
            /// </summary>
            private void Row(int index, double sa, double sb, float lateralFromEdge, float depth, bool facesRoute, int floors, Detail detail, bool skyline, float minWidth, float maxWidth)
            {
                int side = SideOf(index);
                double cursor = sa;
                bool firstOne = true;
                while (cursor < sb - 5.0)
                {
                    float w = minWidth + (float)random.NextDouble() * (maxWidth - minWidth);
                    bool lastOne = sb - (cursor + w) < 7.0;
                    if (lastOne)
                    {
                        w = (float)(sb - cursor);
                    }

                    double centreS = cursor + w * 0.5;
                    Vector3 road = context.RoadPoint(centreS, 0f, out Vector3 forward, out Vector3 right, out float width);
                    float lateral = width * 0.5f + lateralFromEdge;
                    Vector3 front = road + right * (side * lateral);
                    Vector3 a = context.RoadPoint(cursor, side * lateral, out _, out _, out _);
                    Vector3 b = context.RoadPoint(cursor + w, side * lateral, out _, out _, out _);
                    float chord = new Vector2(b.x - a.x, b.z - a.z).magnitude;
                    Vector3 outward = right * (facesRoute ? side : -side);
                    float streetY = facesRoute && lateralFromEdge <= MainWalkM + 0.01f ? road.y + KerbM : context.Ground(front.x, front.z) + AsphaltLiftM + KerbM;
                    int corner = firstOne ? -1 : lastOne ? 1 : 0;
                    Building(centreS, front, outward, Mathf.Max(4f, chord), depth, Mathf.Clamp(floors + random.Next(-1, 2), 1, 8), detail, skyline, streetY, corner == 0 ? (Vector3?)null : forward * corner);
                    firstOne = false;
                    cursor += w;
                }
            }

            /// <summary>A row facing a cross street: the block's edge at <paramref name="edgeS"/>, from one lateral distance to another.</summary>
            private void SideRow(int index, double edgeS, float from, float to, bool streetBefore, float depth, int floors, Detail detail)
            {
                if (to - from < 8f)
                {
                    return;
                }

                int side = SideOf(index);
                Vector3 road = context.RoadPoint(edgeS, 0f, out Vector3 forward, out Vector3 right, out float width);
                float edge = width * 0.5f;
                Vector3 outward = forward * (streetBefore ? 1f : -1f);
                float cursor = from;
                while (cursor < to - 5f)
                {
                    float w = 9f + (float)random.NextDouble() * 6f;
                    if (to - (cursor + w) < 7f)
                    {
                        w = to - cursor;
                    }

                    Vector3 front = road + right * (side * (edge + cursor + w * 0.5f));
                    float streetY = context.Ground(front.x, front.z) + AsphaltLiftM + KerbM;
                    Building(edgeS, front, outward, w, depth, Mathf.Clamp(floors + random.Next(-1, 2), 1, 8), detail, false, streetY, null);
                    cursor += w;
                }
            }

            /// <summary>
            /// One building whose front is centred at <paramref name="front"/> and reaches <paramref name="depth"/> along
            /// <paramref name="outward"/> (away from its street). False when its ground is taken. <paramref name="corner"/>
            /// points to a cross street beside it: that side wall gets windows too.
            /// </summary>
            /// <summary>True in a hand-laid world where the point is within reach of the shoreline (a seafront stays open).</summary>
            private bool NearSea(Vector3 point, float roadWidthM)
            {
                return context.ShoreBeyond != null && context.ShoreBeyond(point.x, point.z) > -150f - roadWidthM;
            }

            private bool Building(double s, Vector3 front, Vector3 outward, float width, float depth, int floors, Detail detail, bool skyline, float streetY, Vector3? corner)
            {
                Vector3 x = Vector3.Cross(Vector3.up, outward).normalized;
                Vector3 centre = front + outward * (depth * 0.5f);
                if (NearSea(centre, 0f))
                {
                    return false;
                }

                if (Map.Overlaps(centre, x, width * 0.5f, depth * 0.5f, Footprint.Road | Footprint.Street | Footprint.Building | Footprint.Open))
                {
                    return false;
                }

                Map.Mark(centre, x, width * 0.5f, depth * 0.5f, Footprint.Building);
                Vector3 halfX = x * (width * 0.5f);
                Vector3 deep = outward * depth;
                float baseY = streetY;
                foreach (Vector3 p in new[] { front - halfX, front + halfX, front - halfX + deep, front + halfX + deep })
                {
                    baseY = Mathf.Min(baseY, context.Ground(p.x, p.z));
                }

                baseY -= 0.05f;
                Chunk chunk = ChunkAt(s);
                WorldMeshBuilder bodies = skyline ? chunk.Bodies : chunk.Inner;
                WorldMeshBuilder details = chunk.Details;
                float street = streetY - baseY;
                float height = street + GroundFloorM + floors * FloorM;
                Color wall = Walls[random.Next(Walls.Length)];
                bool gable = random.NextDouble() < (floors <= 3 ? 0.6 : 0.3);

                // Local frame: x along the street, y up from the base, z away from the street; the front is z = 0, facing -z.
                Matrix4x4 frame = Matrix4x4.TRS(new Vector3(front.x, baseY, front.z), Quaternion.LookRotation(outward, Vector3.up), Vector3.one);
                bodies.Matrix = frame;
                details.Matrix = frame;
                float x0 = -width * 0.5f;
                float x1 = width * 0.5f;
                bodies.Box(new Vector3(0f, (height - 2.5f) * 0.5f, depth * 0.5f), new Vector3(width, height + 2.5f, depth), Quaternion.identity, wall);
                if (gable)
                {
                    GableRoof(bodies, x0, x1, height, depth, 1.6f + Mathf.Min(width, depth) * 0.06f, wall);
                }
                else
                {
                    bodies.Box(new Vector3(0f, height + 0.18f, -0.05f), new Vector3(width + 0.3f, 0.36f, 0.5f), Quaternion.identity, Stone);
                    if (random.NextDouble() < 0.4 && width > 6f)
                    {
                        bodies.Box(new Vector3(x0 + 2f + (float)random.NextDouble() * (width - 4f), height + 1.1f, depth * 0.6f), new Vector3(2.4f, 2.2f, 2.4f), Quaternion.identity, wall * 0.92f);
                    }
                }

                // Ground floor: a shop front (with an awning on the main street) or a door between two windows.
                float g0 = street;
                bodies.Box(new Vector3(0f, g0 + GroundFloorM - 0.1f, -0.06f), new Vector3(width, 0.22f, 0.16f), Quaternion.identity, Stone);
                if (detail != Detail.Back && random.NextDouble() < 0.6 && width > 5f)
                {
                    float shop = width - 1.6f;
                    FrontQuad(details, -shop * 0.5f, shop * 0.5f, g0 + 0.35f, g0 + 2.9f, -0.03f, ShopGlass);
                    if (detail == Detail.Full && random.NextDouble() < 0.75)
                    {
                        details.Box(new Vector3(0f, g0 + 3.05f, -0.75f), new Vector3(shop + 0.2f, 0.07f, 1.6f), Quaternion.Euler(-18f, 0f, 0f), Awnings[random.Next(Awnings.Length)]);
                    }
                }
                else
                {
                    FrontQuad(details, -0.7f, 0.7f, g0, g0 + 2.6f, -0.03f, Door);
                    if (detail != Detail.Back && width > 6f)
                    {
                        FrontQuad(details, x0 + 1.2f, x0 + 2.4f, g0 + 1.0f, g0 + 2.6f, -0.03f, Glass);
                        FrontQuad(details, x1 - 2.4f, x1 - 1.2f, g0 + 1.0f, g0 + 2.6f, -0.03f, Glass);
                    }
                }

                // Upper floors: a row of windows each; on the main street shutters on some buildings, balconies on others.
                int windows = Mathf.Max(1, Mathf.FloorToInt(width / 3.1f));
                float pitch = width / windows;
                bool shutters = detail == Detail.Full && random.NextDouble() < 0.55;
                Color shutter = Shutters[random.Next(Shutters.Length)];
                bool balconies = detail == Detail.Full && random.NextDouble() < 0.45;
                int cornerSide = corner.HasValue ? (Vector3.Dot(x, corner.Value) > 0f ? 1 : -1) : 0;
                int sideWindows = Mathf.Max(1, Mathf.FloorToInt((depth - 1f) / 3.1f));
                float sidePitch = (depth - 1f) / sideWindows;
                for (int f = 0; f < floors; f++)
                {
                    float y = g0 + GroundFloorM + f * FloorM;
                    for (int w = 0; w < windows; w++)
                    {
                        float cx = x0 + pitch * (w + 0.5f);
                        FrontQuad(details, cx - 0.55f, cx + 0.55f, y + 0.75f, y + 2.35f, -0.03f, Glass);
                        if (shutters)
                        {
                            FrontQuad(details, cx - 1.05f, cx - 0.6f, y + 0.75f, y + 2.35f, -0.04f, shutter);
                            FrontQuad(details, cx + 0.6f, cx + 1.05f, y + 0.75f, y + 2.35f, -0.04f, shutter);
                        }

                        if (balconies && (w & 1) == (f & 1))
                        {
                            details.Box(new Vector3(cx, y + 0.12f, -0.45f), new Vector3(1.9f, 0.16f, 0.9f), Quaternion.identity, Stone);
                            details.Box(new Vector3(cx, y + 0.68f, -0.88f), new Vector3(1.9f, 0.95f, 0.05f), Quaternion.identity, Iron);
                        }
                    }

                    if (cornerSide != 0)
                    {
                        float sx = cornerSide * (width * 0.5f + 0.03f);
                        for (int w = 0; w < sideWindows; w++)
                        {
                            float cz = 0.5f + sidePitch * (w + 0.5f);
                            SideQuad(details, sx, cz - 0.55f, cz + 0.55f, y + 0.75f, y + 2.35f, Glass);
                        }
                    }
                }

                bodies.Matrix = Matrix4x4.identity;
                details.Matrix = Matrix4x4.identity;
                Buildings++;
                return true;
            }

            /// <summary>A few trees in a ring-0 courtyard; they show over the low roofs.</summary>
            private void Courtyard(int index, double sa, double sb, float from, float to)
            {
                if (sb - sa < 10.0 || to - from < 8f)
                {
                    return;
                }

                int side = SideOf(index);
                int count = random.Next(0, 3);
                for (int n = 0; n < count; n++)
                {
                    double s = sa + random.NextDouble() * (sb - sa);
                    float lateralFromEdge = from + (float)random.NextDouble() * (to - from);
                    Vector3 p = context.RoadPoint(s, 0f, out _, out Vector3 right, out float width) + right * (side * (width * 0.5f + lateralFromEdge));
                    if (Map.IsFree(p.x, p.z, 3.2f, Footprint.Road | Footprint.Street | Footprint.Building))
                    {
                        p.y = context.Ground(p.x, p.z);
                        Map.Plant(p, CourtyardTrees[random.Next(CourtyardTrees.Length)], 0.75f + (float)random.NextDouble() * 0.35f);
                    }
                }
            }

            /// <summary>A square (paving, a fountain, benches, palms) or a park (lawn, hedges, paths, trees) open to the main street.</summary>
            private void Open(int index, double sa, double sb, float from, float to, BlockUse use)
            {
                if (sb - sa < 16.0 || to - from < 12f)
                {
                    return;
                }

                int side = SideOf(index);
                double sm = (sa + sb) * 0.5;
                Vector3 road = context.RoadPoint(sm, 0f, out Vector3 forward, out Vector3 right, out float width);
                Vector3 outward = right * side;
                float edge = width * 0.5f;
                Vector3 centre = road + outward * (edge + (from + to) * 0.5f);
                float halfLength = (float)(sb - sa) * 0.5f;
                float halfDepth = (to - from) * 0.5f;
                if (Map.Overlaps(centre, forward, halfLength, halfDepth, Footprint.Road | Footprint.Street | Footprint.Building, 1.0f) || !Clear(centre, edge + from + halfDepth))
                {
                    return;
                }

                Map.Mark(centre, forward, halfLength, halfDepth, Footprint.Open);
                float top = road.y + KerbM;
                Chunk chunk = ChunkAt(sm);
                WorldMeshBuilder g = chunk.Ground;
                WorldMeshBuilder d = chunk.Details;
                Matrix4x4 frame = Matrix4x4.TRS(new Vector3(centre.x, top, centre.z), Quaternion.LookRotation(outward, Vector3.up), Vector3.one);
                g.Matrix = frame;
                d.Matrix = frame;

                // Local frame: x along the street, z away from it, the main street's sidewalk at z = -halfDepth.
                if (use == BlockUse.Square)
                {
                    g.Box(new Vector3(0f, -0.4f, 0f), new Vector3(halfLength * 2f, 0.8f, halfDepth * 2f), Quaternion.identity, Paving);
                    d.Tube(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.55f, 0f), 2.6f, 2.6f, 16, Stone, Stone);
                    d.Tube(new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0.56f, 0f), 2.35f, 2.35f, 16, Water, Water);
                    d.Tube(new Vector3(0f, 0.5f, 0f), new Vector3(0f, 2.2f, 0f), 0.3f, 0.18f, 8, Stone, Stone);
                    d.Blob(new Vector3(0f, 2.3f, 0f), new Vector3(0.7f, 0.25f, 0.7f), 8, 4, Stone, Stone);
                    foreach (Vector2 bench in new[] { new Vector2(-5.5f, 0f), new Vector2(5.5f, 0f), new Vector2(0f, -5.5f), new Vector2(0f, 5.5f) })
                    {
                        bool turned = bench.x != 0f;
                        d.Box(new Vector3(bench.x, 0.45f, bench.y), turned ? new Vector3(0.5f, 0.1f, 1.8f) : new Vector3(1.8f, 0.1f, 0.5f), Quaternion.identity, Bench);
                        d.Box(new Vector3(bench.x, 0.22f, bench.y), turned ? new Vector3(0.12f, 0.44f, 1.6f) : new Vector3(1.6f, 0.44f, 0.12f), Quaternion.identity, Iron);
                    }

                    foreach (Vector2 palm in new[] { new Vector2(-8f, -6f), new Vector2(8f, -6f), new Vector2(-8f, 6f), new Vector2(8f, 6f) })
                    {
                        if (Mathf.Abs(palm.x) < halfLength - 2f && Mathf.Abs(palm.y) < halfDepth - 2f)
                        {
                            Map.Plant(frame.MultiplyPoint3x4(new Vector3(palm.x, 0f, palm.y)), PlantKind.Palm, 0.85f + (float)random.NextDouble() * 0.25f);
                        }
                    }

                    for (float px = -halfLength + 3f; px <= halfLength - 3f; px += 7f)
                    {
                        if (Mathf.Abs(px) > 10f)
                        {
                            Map.Plant(frame.MultiplyPoint3x4(new Vector3(px, 0f, halfDepth - 2.5f)), PlantKind.OrangeTree, 0.9f + (float)random.NextDouble() * 0.2f);
                        }
                    }
                }
                else
                {
                    g.Box(new Vector3(0f, -0.45f, 0f), new Vector3(halfLength * 2f, 0.8f, halfDepth * 2f), Quaternion.identity, Lawn);
                    g.Box(new Vector3(0f, -0.4f, 0f), new Vector3(2.6f, 0.8f, halfDepth * 2f), Quaternion.identity, Paving);
                    g.Box(new Vector3(0f, -0.4f, 0f), new Vector3(halfLength * 2f, 0.8f, 2.6f), Quaternion.identity, Paving);

                    // A low hedge round the lawn with gaps for the paths.
                    foreach (float sz in new[] { -1f, 1f })
                    {
                        float z = sz * (halfDepth - 0.4f);
                        d.Box(new Vector3(-(halfLength + 1.3f) * 0.5f, 0.35f, z), new Vector3(halfLength - 1.3f, 0.75f, 0.6f), Quaternion.identity, Hedge);
                        d.Box(new Vector3((halfLength + 1.3f) * 0.5f, 0.35f, z), new Vector3(halfLength - 1.3f, 0.75f, 0.6f), Quaternion.identity, Hedge);
                    }

                    for (int n = 0; n < 4; n++)
                    {
                        float bx = (n < 2 ? -1f : 1f) * (2.4f + 0.8f);
                        float bz = (n % 2 == 0 ? -1f : 1f) * Mathf.Min(6f, halfDepth * 0.5f);
                        d.Box(new Vector3(bx, 0.45f, bz), new Vector3(0.5f, 0.1f, 1.8f), Quaternion.identity, Bench);
                        d.Box(new Vector3(bx, 0.22f, bz), new Vector3(0.12f, 0.44f, 1.6f), Quaternion.identity, Iron);
                    }

                    int trees = 5 + random.Next(6);
                    for (int n = 0; n < trees; n++)
                    {
                        float px = ((float)random.NextDouble() * 2f - 1f) * (halfLength - 3f);
                        float pz = ((float)random.NextDouble() * 2f - 1f) * (halfDepth - 3f);
                        if (Mathf.Abs(px) < 3.5f || Mathf.Abs(pz) < 3.5f)
                        {
                            continue;
                        }

                        Map.Plant(frame.MultiplyPoint3x4(new Vector3(px, -0.05f, pz)), ParkTrees[random.Next(ParkTrees.Length)], 0.75f + (float)random.NextDouble() * 0.4f);
                    }
                }

                g.Matrix = Matrix4x4.identity;
                d.Matrix = Matrix4x4.identity;
            }
        }
    }
}
