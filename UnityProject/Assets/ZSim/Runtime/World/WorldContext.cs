#nullable enable
using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// What every generator of the living world needs: the route, the theme, the ground height, where the sea is,
    /// the materials of the world shader and the layers the camera culls by distance. Made once per ride by the
    /// ride controller and handed to <see cref="WorldLife"/>.
    /// </summary>
    public sealed class WorldContext
    {
        public const string ShaderResource = "WorldVertexColor";

        /// <summary>The world shader's local keyword that leaves out the see-through fade.</summary>
        public const string NoFadeKeyword = "ZSIM_NO_FADE";
        public static readonly Color ZycleRed = ZSim.Unity.App.UiRuntime.ZycleRed;
        public static readonly Color OffWhite = new Color(0.93f, 0.92f, 0.88f);

        public WorldContext(RouteTrack track, RouteWorldTheme theme, Func<float, float, float> ground, Transform root, Transform viewer, int seed)
        {
            Track = track;
            Theme = theme;
            Ground = ground;
            Root = root;
            Viewer = viewer;
            Seed = seed;
            viewers.Add(viewer);
        }

        private readonly System.Collections.Generic.List<Transform> viewers = new System.Collections.Generic.List<Transform>(4);

        /// <summary>Every rider somebody watches: the player's and, in a split-screen ride, the other riders'.</summary>
        public System.Collections.Generic.IReadOnlyList<Transform> Viewers => viewers;

        /// <summary>Adds the rider of another pane of a split-screen ride.</summary>
        public void AddViewer(Transform viewer)
        {
            if (viewer != null && !viewers.Contains(viewer))
            {
                viewers.Add(viewer);
            }
        }

        /// <summary>The watched rider nearest to a point (horizontal distance): the one people there look at.</summary>
        public Transform NearestViewer(Vector3 point)
        {
            Transform best = viewers[0];
            if (viewers.Count == 1)
            {
                return best;
            }

            float bestDistance = float.MaxValue;
            for (int i = 0; i < viewers.Count; i++)
            {
                Vector3 to = viewers[i].position - point;
                float distance = to.x * to.x + to.z * to.z;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = viewers[i];
                }
            }

            return best;
        }

        /// <summary>The watched riders in turn, for things shared out between them (bird flocks).</summary>
        public Transform ViewerInTurn(int index)
        {
            return viewers[index % viewers.Count];
        }

        /// <summary>Terrain height at a world x, z together with the horizontal distance to the nearest route sample.</summary>
        public delegate float GroundProbe(float x, float z, out float distanceToRouteM);

        public RouteTrack Track { get; }

        public RouteWorldTheme Theme { get; }

        /// <summary>Terrain height at a world x, z.</summary>
        public Func<float, float, float> Ground { get; }

        /// <summary>Height and distance to the road in one query; set by the ride controller (the default knows no distance).</summary>
        public GroundProbe Probe { get; set; } = (float x, float z, out float distance) =>
        {
            distance = float.MaxValue;
            return 0f;
        };

        /// <summary>Terrain height at a world x, z with the distance to the nearest road sample and that sample's height.</summary>
        public delegate float RoadGroundProbe(float x, float z, out float distanceToRouteM, out float nearestRoadY);

        /// <summary>Like <see cref="Probe"/>, also giving the nearest road's height; null when the world has none.</summary>
        public RoadGroundProbe? RoadProbe { get; set; }

        /// <summary>
        /// The ground as built near the roads, while the world is being dressed; null in a world without one
        /// and once the world is built. See <see cref="SurfaceHeight"/>.
        /// </summary>
        public MeshHeights? MeshGround { get; set; }

        /// <summary>
        /// The height of the ground mesh as built at x, z, where people, posts and animals stand: the built ground near the
        /// roads when there is one (its triangles differ from the height formula by up to tens of centimetres on a bank),
        /// else the formula.
        /// </summary>
        public float SurfaceHeight(float x, float z)
        {
            return MeshGround != null && MeshGround.TryHeight(x, z, out float y) ? y : Ground(x, z);
        }

        public Transform Root { get; }

        /// <summary>The player's rider: people look at it, birds stay around it.</summary>
        public Transform Viewer { get; }

        public int Seed { get; }

        /// <summary>Centre of the route's bounds and its radius, for the things placed around the whole route.</summary>
        public Vector3 Centre { get; set; }

        public float RouteRadiusM { get; set; }

        /// <summary>Unit direction towards the sea in the horizontal plane (coast theme), the sea level and how far from the centre the shore is.</summary>
        public Vector2 SeaDirection { get; set; } = Vector2.right;

        public float SeaLevelY { get; set; }

        public float SeaReachM { get; set; }

        public bool HasSea => Theme == RouteWorldTheme.Coast;

        /// <summary>Nothing is placed on ground lower than this (the beach and the sea bed).</summary>
        public float ShoreY { get; set; } = float.MinValue;

        /// <summary>Lowest and highest point of the road, m.</summary>
        public float RouteMinY { get; set; }

        public float RouteMaxY { get; set; }

        /// <summary>Distance past the route's radius where the far hills begin.</summary>
        public float FarHillsStartM { get; set; } = 350f;

        /// <summary>The village stretch (centre and length along the route), NaN when the world has none.</summary>
        public float VillageCentreS { get; set; } = float.NaN;

        public float VillageLengthM { get; set; }

        /// <summary>The stretches of the ridden route in a village of a network world, as route distances (RooDol boards).</summary>
        public System.Collections.Generic.IReadOnlyList<(double FromS, double ToS)> Villages { get; set; } = Array.Empty<(double, double)>();

        /// <summary>Layer of small things, culled by the camera at a few hundred metres, and the layer of landmarks drawn to the horizon.</summary>
        public int NearLayer { get; set; } = 8;

        public int FarLayer { get; set; }

        /// <summary>Layer of the trees, culled further out than the small things.</summary>
        public int TreeLayer { get; set; } = 9;

        /// <summary>
        /// Layer of the single trees (one object each): the ride camera stops drawing them at the tier's tree distance
        /// (<c>RideCulling</c>); the far crowns carry on beyond. Merged meshes never go here, so whatever
        /// Unity measures a layer's distance to, nothing large is cut early.
        /// </summary>
        public int SingleTreeLayer { get; set; } = 10;

        /// <summary>Layer of the single small things (bushes, rocks, animals; one object each), culled at the tier's near distance.</summary>
        public int SingleSmallLayer { get; set; } = 11;

        /// <summary>0.25 to 1: how much of everything is placed (the quality tiers).</summary>
        public float Density { get; set; } = 1f;

        /// <summary>The ground the generated city covers (City theme only, set by <see cref="CityBlocks"/>); null elsewhere.</summary>
        public WorldFootprints? Footprints { get; set; }

        /// <summary>
        /// In a road network world, the town's ground seen from the other roads: trees keep off it, but nothing else of the
        /// town's planting applies (that is <see cref="Footprints"/>, of the town's own context).
        /// </summary>
        public WorldFootprints? Blocked { get; set; }

        /// <summary>
        /// In a hand-laid world, the signed distance past its shoreline (negative on land), so only the ground near the
        /// water is painted as beach; null for a single route, where everything low is shore.
        /// </summary>
        public Func<float, float, float>? ShoreBeyond { get; set; }

        /// <summary>False in a world without snow on its tops: the ground colours stop at scree and rock.</summary>
        public bool Snow { get; set; } = true;

        /// <summary>
        /// Where snow begins, a fixed height in metres (W2: only the highest peaks); NaN keeps the
        /// generated routes' rule (snow some 210 m above the route's highest point).
        /// </summary>
        public float SnowAboveY { get; set; } = float.NaN;

        /// <summary>True in W2 Alta Montaña: Asturian brown cows, and the dressing of <see cref="AsturianDressing"/>.</summary>
        public bool Asturias { get; set; }

        /// <summary>Herd centres laid out by a world's own dressing (W2's fields), added to the herds of the living layer.</summary>
        public System.Collections.Generic.List<Vector3> Herds { get; } = new System.Collections.Generic.List<Vector3>();

        /// <summary>0 to 1: how much a place is a river bank or a lake shore, painted as pebbles and gravel; null where there is none.</summary>
        public Func<float, float, float>? Banks { get; set; }

        /// <summary>
        /// In a road network world, true where the route rides a stretch it already rode earlier (the Gran Fondo passes the town
        /// three times): the living layer is laid once, on the first pass. Null when every stretch is ridden once.
        /// </summary>
        public Func<double, bool>? Repeats { get; set; }

        /// <summary>True when <paramref name="s"/> is on a stretch the route already rode (see <see cref="Repeats"/>).</summary>
        public bool Repeated(double s)
        {
            return Repeats != null && Repeats(WrapS(s));
        }

        /// <summary>True within <paramref name="radiusM"/> of a fork (see <see cref="Forks"/>), horizontally.</summary>
        public bool NearFork(Vector3 point, float radiusM)
        {
            foreach (Vector3 fork in Forks)
            {
                float dx = point.x - fork.x;
                float dz = point.z - fork.z;
                if (dx * dx + dz * dz < radiusM * radiusM)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>In a road network world, where its roads meet (fork plates): nothing stands across a fork; empty elsewhere.</summary>
        public System.Collections.Generic.IReadOnlyList<Vector3> Forks { get; set; } = Array.Empty<Vector3>();

        /// <summary>
        /// In a road network world, every turn a track takes from one link into the next at a place: no guard
        /// rail within two radii of its corner (25 m at least), no arch on its curve. Empty elsewhere.
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<PlaceTurnMark> PlaceTurns { get; set; } = Array.Empty<PlaceTurnMark>();

        /// <summary>Closest a guard rail stands to a place turn's corner, in metres.</summary>
        public const float RailClearOfTurnM = 25f;

        /// <summary>True within two radii (at least <see cref="RailClearOfTurnM"/>) of a place turn's corner, horizontally.</summary>
        public bool NearPlaceTurn(Vector3 point)
        {
            foreach (PlaceTurnMark turn in PlaceTurns)
            {
                float reach = Mathf.Max(RailClearOfTurnM, turn.RadiusM * 2f);
                float dx = point.x - turn.Corner.x;
                float dz = point.z - turn.Corner.z;
                if (dx * dx + dz * dz < reach * reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True on or beside a place turn's curve (within its reach plus 6 m of the corner).</summary>
        public bool OnPlaceTurn(Vector3 point)
        {
            foreach (PlaceTurnMark turn in PlaceTurns)
            {
                float reach = turn.TangentM + 6f;
                float dx = point.x - turn.Corner.x;
                float dz = point.z - turn.Corner.z;
                if (dx * dx + dz * dz < reach * reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The biome of the road this context dresses in a road network world; null for a single route.</summary>
        public ZSim.Core.Routes.Worlds.WorldBiome? Biome { get; set; }

        /// <summary>
        /// A context for another road of the same world: the same ground, sea, viewers, layers and materials, its own track,
        /// theme and biome, and a seed of its own so two roads do not repeat each other.
        /// </summary>
        public WorldContext ForRoad(RouteTrack track, RouteWorldTheme theme, ZSim.Core.Routes.Worlds.WorldBiome biome, int seedOffset)
        {
            var road = new WorldContext(track, theme, Ground, Root, Viewer, Seed + seedOffset)
            {
                Probe = Probe,
                RoadProbe = RoadProbe,
                MeshGround = MeshGround,
                Centre = Centre,
                RouteRadiusM = RouteRadiusM,
                SeaDirection = SeaDirection,
                SeaLevelY = SeaLevelY,
                SeaReachM = SeaReachM,
                ShoreY = ShoreY,
                RouteMinY = RouteMinY,
                RouteMaxY = RouteMaxY,
                FarHillsStartM = FarHillsStartM,
                NearLayer = NearLayer,
                FarLayer = FarLayer,
                TreeLayer = TreeLayer,
                SingleTreeLayer = SingleTreeLayer,
                SingleSmallLayer = SingleSmallLayer,
                Density = Density,
                ShoreBeyond = ShoreBeyond,
                Snow = Snow,
                SnowAboveY = SnowAboveY,
                Asturias = Asturias,
                Banks = Banks,
                Forks = Forks,
                PlaceTurns = PlaceTurns,
                Biome = biome,
                Solid = Solid,
                SolidFar = SolidFar,
                Sheet = Sheet,
                Foliage = Foliage,
                Cloth = Cloth,
                Glow = Glow,
            };
            for (int i = 1; i < viewers.Count; i++)
            {
                road.AddViewer(viewers[i]);
            }

            return road;
        }

        public Material? Solid { get; private set; }

        /// <summary>
        /// Solid without the see-through fade: for what never stands between the camera and its
        /// rider (far crowns, road shoulders), so the GPU keeps its early depth test there; a shader that may discard
        /// pixels loses it on the tablet's Adreno.
        /// </summary>
        public Material? SolidFar { get; private set; }

        /// <summary>Solid, drawn on both faces (thin sheets that do not move).</summary>
        public Material? Sheet { get; private set; }

        /// <summary>Foliage: wind sway by vertex weight, softer light, both faces (blades and fronds are single sheets).</summary>
        public Material? Foliage { get; private set; }

        /// <summary>Flags, bunting and sails: both faces, flutter along the normal.</summary>
        public Material? Cloth { get; private set; }

        /// <summary>Lamps and lantern glass: mostly its own colour whatever the light.</summary>
        public Material? Glow { get; private set; }

        /// <summary>Loads the world shader and makes the materials; false when the shader is missing from the build (nothing is generated then).</summary>
        public bool CreateMaterials()
        {
            if (Solid != null)
            {
                return true;
            }

            Shader? shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null)
            {
                shader = Shader.Find("ZSim/World/VertexColor");
            }

            if (shader == null || !shader.isSupported)
            {
                return false;
            }

            Solid = Make(shader, "World Solid", 0f, 1f, 0f, 0.15f, 0f, CullMode.Back);
            SolidFar = Make(shader, "World Solid Far", 0f, 1f, 0f, 0.15f, 0f, CullMode.Back);
            SolidFar.EnableKeyword(NoFadeKeyword);
            Sheet = Make(shader, "World Sheet", 0f, 1f, 0f, 0.3f, 0f, CullMode.Off);
            Foliage = Make(shader, "World Foliage", 0.16f, 1f, 0f, 0.45f, 0f, CullMode.Off);
            Cloth = Make(shader, "World Cloth", 0f, 1.2f, 0.07f, 0.5f, 0f, CullMode.Off);
            Glow = Make(shader, "World Glow", 0f, 1f, 0f, 0.3f, 0.75f, CullMode.Back);
            return true;
        }

        public static Material Make(Shader shader, string name, float wind, float windSpeed, float flutter, float wrap, float glow, CullMode cull)
        {
            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Wind", wind);
            material.SetFloat("_WindSpeed", windSpeed);
            material.SetFloat("_Flutter", flutter);
            material.SetFloat("_Wrap", wrap);
            material.SetFloat("_Glow", glow);
            material.SetFloat("_Cull", (float)cull);
            return material;
        }

        /// <summary>A point beside the road: the centre line at s moved sideways (positive to the right of travel), on the road's height.</summary>
        public Vector3 RoadPoint(double s, float lateralM, out Vector3 forward, out Vector3 right, out float widthM)
        {
            s = WrapS(s);
            RoutePose pose = Track.PoseAt(s);
            forward = new Vector3((float)pose.ForwardX, 0f, (float)pose.ForwardZ);
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, forward);
            widthM = (float)pose.WidthM;
            return new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z) + right * lateralM;
        }

        /// <summary>A point beside the road, dropped onto the terrain.</summary>
        public Vector3 GroundPoint(double s, float lateralM, out Vector3 forward, out Vector3 right, out float widthM)
        {
            Vector3 p = RoadPoint(s, lateralM, out forward, out right, out widthM);
            p.y = Ground(p.x, p.z);
            return p;
        }

        /// <summary>Keeps a distance inside the route: wrapped on a closed loop, clamped otherwise.</summary>
        public double WrapS(double s)
        {
            double first = Track.FirstS;
            double last = Track.LastS;
            double length = last - first;
            if (length <= 0.0)
            {
                return first;
            }

            if (Track.IsClosedLoop)
            {
                double t = (s - first) % length;
                return first + (t < 0.0 ? t + length : t);
            }

            return Math.Min(last, Math.Max(first, s));
        }

        /// <summary>A mesh object under a parent with one of the world materials.</summary>
        public GameObject AddMesh(Transform parent, string name, Mesh mesh, Material? material, int layer, bool castShadows = true)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            return go;
        }

        /// <summary>World-space text on a board (arch banners, km stones); it faces along <paramref name="facing"/> and is read from that side.</summary>
        public TextMeshPro? AddText(Transform parent, string text, Vector3 position, Vector3 facing, float heightM, float widthM, Color colour)
        {
            if (TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
            {
                return null;
            }

            var go = new GameObject("Text " + text);
            go.layer = NearLayer;
            go.transform.SetParent(parent, false);
            // TextMeshPro text reads from the side its transform's forward points away from.
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-facing, Vector3.up));
            TextMeshPro label = go.AddComponent<TextMeshPro>();
            label.rectTransform.sizeDelta = new Vector2(widthM, heightM * 1.3f);
            label.text = text;
            label.fontSize = heightM * 10f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.color = colour;
            label.enableAutoSizing = true;
            label.fontSizeMin = heightM * 3f;
            label.fontSizeMax = heightM * 10f;
            return label;
        }
    }

    /// <summary>
    /// Heights of some built ground meshes: their triangles in a grid of square cells over x and z, the highest
    /// triangle over a point being the ground seen there. Built once per world from the road strips and the river channel,
    /// for placing what stands near the roads, and dropped afterwards.
    /// </summary>
    public sealed class MeshHeights
    {
        private const float CellM = 24f;

        /// <summary>Triangles wider than this (the far columns of a strip) are left out: nothing is placed that far out, m².</summary>
        private const float MaxAreaM2 = 4000f;

        private readonly Vector3[] corners;
        private readonly int[] start;
        private readonly int[] items;
        private readonly int minX;
        private readonly int minZ;
        private readonly int cols;
        private readonly int rows;

        public MeshHeights(System.Collections.Generic.IReadOnlyList<MeshFilter> meshes)
        {
            var kept = new System.Collections.Generic.List<Vector3>();
            foreach (MeshFilter filter in meshes)
            {
                Mesh mesh = filter.sharedMesh;
                Matrix4x4 m = filter.transform.localToWorldMatrix;
                Vector3[] v = mesh.vertices;
                int[] t = mesh.triangles;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(v[t[i]]);
                    Vector3 b = m.MultiplyPoint3x4(v[t[i + 1]]);
                    Vector3 c = m.MultiplyPoint3x4(v[t[i + 2]]);
                    float area = Mathf.Abs(((b.x - a.x) * (c.z - a.z)) - ((c.x - a.x) * (b.z - a.z))) * 0.5f;
                    if (area > MaxAreaM2 || area < 1e-6f)
                    {
                        continue;
                    }

                    kept.Add(a);
                    kept.Add(b);
                    kept.Add(c);
                }
            }

            corners = kept.ToArray();
            int count = corners.Length / 3;
            float x0 = float.MaxValue;
            float z0 = float.MaxValue;
            float x1 = float.MinValue;
            float z1 = float.MinValue;
            foreach (Vector3 c in corners)
            {
                x0 = Mathf.Min(x0, c.x);
                z0 = Mathf.Min(z0, c.z);
                x1 = Mathf.Max(x1, c.x);
                z1 = Mathf.Max(z1, c.z);
            }

            if (count == 0)
            {
                x0 = z0 = x1 = z1 = 0f;
            }

            minX = Mathf.FloorToInt(x0 / CellM);
            minZ = Mathf.FloorToInt(z0 / CellM);
            cols = Mathf.FloorToInt(x1 / CellM) - minX + 1;
            rows = Mathf.FloorToInt(z1 / CellM) - minZ + 1;
            start = new int[(cols * rows) + 1];
            for (int pass = 0; pass < 2; pass++)
            {
                int[]? cursor = pass == 1 ? new int[cols * rows] : null;
                for (int i = 0; i < count; i++)
                {
                    Cells(i, out int gx0, out int gz0, out int gx1, out int gz1);
                    for (int gz = gz0; gz <= gz1; gz++)
                    {
                        for (int gx = gx0; gx <= gx1; gx++)
                        {
                            int cell = (gz * cols) + gx;
                            if (cursor == null)
                            {
                                start[cell + 1]++;
                            }
                            else
                            {
                                items![start[cell] + cursor[cell]++] = i;
                            }
                        }
                    }
                }

                if (pass == 0)
                {
                    for (int c = 0; c < cols * rows; c++)
                    {
                        start[c + 1] += start[c];
                    }

                    items = new int[start[cols * rows]];
                }
            }

            items ??= Array.Empty<int>();
        }

        /// <summary>Triangles in the lookup.</summary>
        public int Triangles => corners.Length / 3;

        /// <summary>The highest triangle over (x, z); false where none is.</summary>
        public bool TryHeight(float x, float z, out float height)
        {
            height = float.MinValue;
            int gx = Mathf.FloorToInt(x / CellM) - minX;
            int gz = Mathf.FloorToInt(z / CellM) - minZ;
            if (gx < 0 || gz < 0 || gx >= cols || gz >= rows)
            {
                return false;
            }

            int cell = (gz * cols) + gx;
            bool any = false;
            for (int k = start[cell]; k < start[cell + 1]; k++)
            {
                int i = items[k];
                Vector3 a = corners[i * 3];
                Vector3 b = corners[(i * 3) + 1];
                Vector3 c = corners[(i * 3) + 2];
                float d = ((b.z - c.z) * (a.x - c.x)) + ((c.x - b.x) * (a.z - c.z));
                float w1 = (((b.z - c.z) * (x - c.x)) + ((c.x - b.x) * (z - c.z))) / d;
                float w2 = (((c.z - a.z) * (x - c.x)) + ((a.x - c.x) * (z - c.z))) / d;
                float w3 = 1f - w1 - w2;
                if (w1 < -1e-5f || w2 < -1e-5f || w3 < -1e-5f)
                {
                    continue;
                }

                float y = (w1 * a.y) + (w2 * b.y) + (w3 * c.y);
                if (y > height)
                {
                    height = y;
                    any = true;
                }
            }

            return any;
        }

        private void Cells(int i, out int gx0, out int gz0, out int gx1, out int gz1)
        {
            Vector3 a = corners[i * 3];
            Vector3 b = corners[(i * 3) + 1];
            Vector3 c = corners[(i * 3) + 2];
            gx0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / CellM) - minX;
            gx1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / CellM) - minX;
            gz0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / CellM) - minZ;
            gz1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / CellM) - minZ;
        }
    }

    /// <summary>A turn at a place, for the dressing: its corner, the curve's radius and how far from the corner it reaches.</summary>
    public readonly struct PlaceTurnMark
    {
        public PlaceTurnMark(Vector3 corner, float radiusM, float tangentM)
        {
            Corner = corner;
            RadiusM = radiusM;
            TangentM = tangentM;
        }

        public Vector3 Corner { get; }

        public float RadiusM { get; }

        public float TangentM { get; }
    }
}
