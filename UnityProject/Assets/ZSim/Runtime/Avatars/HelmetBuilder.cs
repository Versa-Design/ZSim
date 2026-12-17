#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.Avatars
{
    /// <summary>What a built helmet measures (for the tests and the review sheet).</summary>
    public struct HelmetStats
    {
        public int Triangles;
        public int Vertices;
        public int Vents;
        public int VentEdges;

        /// <summary>The smallest gap between the inside of the helmet and the head, metres.</summary>
        public float MinClearanceM;

        public Bounds Bounds;

        /// <summary>Triangles per part, for the review report.</summary>
        public string Breakdown;
    }

    /// <summary>
    /// Builds the helmets in code for the ZSim/Rider/Paint shader: a shell lofted between a rim curve and
    /// a crown curve and held a set clearance off the skull, cut through by vents whose walls show the pale foam through
    /// the shell's thickness; the inner foam surface, the rim, a contrasting lower band and stripes (material colours, so one mesh
    /// serves every colourway); straps to a buckle under the chin, the retention cradle and its dial; a visor or a peak.
    /// Ambient occlusion is baked per vertex. Metres round the head transform: x right, y up, z forward.
    /// </summary>
    public static class HelmetBuilder
    {
        public static readonly HelmetStyle[] Styles =
        {
            HelmetStyle.Road,
            HelmetStyle.Climber,
            HelmetStyle.Aero,
            HelmetStyle.TimeTrialLong,
            HelmetStyle.TimeTrialShort,
            HelmetStyle.Trail,
            HelmetStyle.Gravel,
            HelmetStyle.Hairnet,
        };

        public static readonly Color Foam = new Color(0.86f, 0.85f, 0.81f);
        public static readonly Color Webbing = new Color(0.06f, 0.06f, 0.07f);
        public static readonly Color Plastic = new Color(0.10f, 0.10f, 0.11f);
        public static readonly Color Leather = new Color(0.42f, 0.267f, 0.137f);
        public static readonly Color Smoke = new Color(0.08f, 0.09f, 0.11f);
        public static readonly Color Metal = new Color(0.74f, 0.74f, 0.76f);

        private static readonly Dictionary<HelmetStyle, Mesh> Cache = new Dictionary<HelmetStyle, Mesh>();

        /// <summary>The style of a catalogue helmet id; unknown ids get the road helmet.</summary>
        public static HelmetStyle StyleFor(string? itemId)
        {
            switch (itemId)
            {
                case "helmet_none":
                    return HelmetStyle.None;
                case "helmet_climber":
                    return HelmetStyle.Climber;
                case "helmet_aero":
                    return HelmetStyle.Aero;
                case "helmet_tt_long":
                    return HelmetStyle.TimeTrialLong;
                case "helmet_tt_short":
                    return HelmetStyle.TimeTrialShort;
                case "helmet_trail":
                    return HelmetStyle.Trail;
                case "helmet_gravel":
                    return HelmetStyle.Gravel;
                case "helmet_hairnet":
                    return HelmetStyle.Hairnet;
                default:
                    return HelmetStyle.Road;
            }
        }

        /// <summary>The helmet's mesh, built once per style and shared; null for none.</summary>
        public static Mesh? Build(HelmetStyle style)
        {
            if (style == HelmetStyle.None)
            {
                return null;
            }

            if (Cache.TryGetValue(style, out Mesh? cached) && cached != null)
            {
                return cached;
            }

            Mesh mesh = Gear(style, out _).ToMesh(style + " helmet");
            Cache[style] = mesh;
            return mesh;
        }

        public static HelmetStats Measure(HelmetStyle style)
        {
            Gear(style, out HelmetStats stats);
            return stats;
        }

        /// <summary>Builds the helmet's geometry afresh.</summary>
        public static GearMesh Gear(HelmetStyle style, out HelmetStats stats)
        {
            var mesh = new GearMesh();
            stats = default;
            if (style == HelmetStyle.Hairnet)
            {
                stats.MinClearanceM = Hairnet(mesh);
            }
            else if (style != HelmetStyle.None)
            {
                var shell = new ShellBuilder(HelmetShapes.For(style), mesh);
                shell.Build();
                stats.Vents = shell.Spec.Vents.Count;
                stats.VentEdges = shell.VentEdges;
                stats.MinClearanceM = shell.MinClearance();
                stats.Breakdown = shell.Breakdown;
            }

            stats.Triangles = mesh.TriangleCount;
            stats.Vertices = mesh.VertexCount;
            if (mesh.VertexCount > 0)
            {
                var bounds = new Bounds(mesh.PositionOf(0), Vector3.zero);
                for (int i = 1; i < mesh.VertexCount; i++)
                {
                    bounds.Encapsulate(mesh.PositionOf(i));
                }

                stats.Bounds = bounds;
            }

            return mesh;
        }

        private static float Smooth(float from, float to, float x)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, x));
        }

        private static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        /// <summary>Points along a Catmull-Rom curve through <paramref name="guides"/>, <paramref name="steps"/> per span.</summary>
        private static List<Vector3> Curve(IReadOnlyList<Vector3> guides, int steps)
        {
            var points = new List<Vector3>();
            int n = guides.Count - 1;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = i > 0 ? guides[i - 1] : (2f * guides[0]) - guides[1];
                Vector3 p1 = guides[i];
                Vector3 p2 = guides[i + 1];
                Vector3 p3 = i + 2 <= n ? guides[i + 2] : (2f * guides[n]) - guides[n - 1];
                for (int s = 0; s < steps; s++)
                {
                    points.Add(CatmullRom(p0, p1, p2, p3, (float)s / steps));
                }
            }

            points.Add(guides[n]);
            return points;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float f)
        {
            float f2 = f * f;
            float f3 = f2 * f;
            return 0.5f * ((2f * p1) + ((p2 - p0) * f) + (((2f * p0) - (5f * p1) + (4f * p2) - p3) * f2) + ((-p0 + (3f * p1) - (3f * p2) + p3) * f3));
        }

        /// <summary>A strap lying on the head: from <paramref name="anchor"/> (inside the helmet) through the guides, which are projected onto the skin.</summary>
        private static void SkinStrap(GearMesh mesh, Vector3? anchor, IReadOnlyList<Vector3> guides, float width, float thickness, Color colour, float smoothness, float occlusion, bool mirror)
        {
            var all = new List<Vector3>();
            if (anchor.HasValue)
            {
                all.Add(anchor.Value);
            }

            all.AddRange(guides);
            List<Vector3> path = Curve(all, 4);
            float lift = 0.0015f + (thickness * 0.5f);
            for (int i = anchor.HasValue ? 1 : 0; i < path.Count; i++)
            {
                path[i] = HeadShape.Project(path[i], lift);
            }

            var across = new List<Vector3>(path.Count);
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 tangent = path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)];
                across.Add(Vector3.Cross(HeadShape.Normal(path[i]), tangent));
            }

            mesh.Strap(path, across, width, thickness, colour, smoothness, occlusion);
            if (!mirror)
            {
                return;
            }

            var mirrored = new List<Vector3>(path.Count);
            var mirroredAcross = new List<Vector3>(path.Count);
            for (int i = 0; i < path.Count; i++)
            {
                mirrored.Add(Mirror(path[i]));
                mirroredAcross.Add(Mirror(across[i]));
            }

            mesh.Strap(mirrored, mirroredAcross, width, thickness, colour, smoothness, occlusion);
        }

        /// <summary>A small plastic or metal box lying on the skin at <paramref name="guide"/>, long along <paramref name="along"/>.</summary>
        private static void SkinBox(GearMesh mesh, Vector3 guide, Vector3 along, Vector3 halfSize, Color colour, float smoothness)
        {
            Vector3 centre = HeadShape.Project(guide, 0.0015f + halfSize.z);
            Vector3 normal = HeadShape.Normal(centre);
            Vector3 up = Vector3.ProjectOnPlane(along, normal).Unit();
            mesh.Box(centre, halfSize, Quaternion.LookRotation(normal, up), GearMesh.Own, colour, smoothness, 0.85f);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The classic leather hairnet: padded strips over the skull, a headband and a thin chin strap.

        private const float HairnetLift = 0.0075f;

        private static float Hairnet(GearMesh mesh)
        {
            float minClearance = float.MaxValue;
            Vector2[] band = Pad(0.026f, 0.007f);
            Vector2[] strip = Pad(0.020f, 0.006f);

            var ring = new List<Vector3>();
            var ringAcross = new List<Vector3>();
            const int ringSteps = 56;
            for (int k = 0; k < ringSteps; k++)
            {
                float azimuth = k * Mathf.PI * 2f / ringSteps;
                Vector3 point = SkullAt(azimuth, BandHeight(azimuth), HairnetLift + 0.002f);
                ring.Add(point);
                ringAcross.Add(Vector3.up);
                minClearance = Mathf.Min(minClearance, HeadShape.Distance(point) - 0.0035f);
            }

            mesh.Sweep(ring, ringAcross, band, true, GearMesh.Own, Leather, 0.42f, 0.85f);

            float[] spreads = { 0f, 0.36f, -0.36f, 0.72f, -0.72f };
            foreach (float spread in spreads)
            {
                var path = new List<Vector3>();
                var across = new List<Vector3>();
                const int steps = 36;
                for (int s = 0; s <= steps; s++)
                {
                    float t = s * Mathf.PI / steps;
                    var direction = new Vector3(Mathf.Sin(spread) * Mathf.Sin(t), Mathf.Cos(spread) * Mathf.Sin(t), Mathf.Cos(t));
                    Vector3 point = HeadShape.SkullCentre + (direction * (HeadShape.SkullRadius(direction) + HairnetLift));
                    float azimuth = Mathf.Atan2(point.x, point.z);
                    if (point.y < BandHeight(azimuth) - 0.004f)
                    {
                        continue;
                    }

                    path.Add(point);
                    minClearance = Mathf.Min(minClearance, HeadShape.Distance(point) - 0.003f);
                }

                for (int i = 0; i < path.Count; i++)
                {
                    Vector3 tangent = path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)];
                    across.Add(Vector3.Cross(HeadShape.Normal(path[i]), tangent));
                }

                if (path.Count > 2)
                {
                    mesh.Sweep(path, across, strip, false, GearMesh.Own, Leather, 0.45f, 0.9f);
                }
            }

            var darkLeather = new Color(0.30f, 0.19f, 0.10f);
            Vector3 anchor = SkullAt(1.38f, BandHeight(1.38f) - 0.008f, HairnetLift);
            SkinStrap(mesh, null, new[] { anchor, new Vector3(0.071f, -0.03f, 0.03f), new Vector3(0.058f, -0.08f, 0.03f), new Vector3(0.026f, -0.102f, 0.046f), new Vector3(0f, -0.106f, 0.05f) }, 0.011f, 0.0022f, darkLeather, 0.4f, 0.85f, true);
            SkinBox(mesh, new Vector3(0.066f, -0.07f, 0.03f), Vector3.down, new Vector3(0.008f, 0.011f, 0.0018f), Metal, 0.85f);
            return minClearance;
        }

        /// <summary>The hairnet's headband height round the head: on the brow at the front, lower at the nape.</summary>
        private static float BandHeight(float azimuth)
        {
            float front = (1f + Mathf.Cos(azimuth)) * 0.5f;
            return Mathf.Lerp(0.030f, 0.050f, front);
        }

        /// <summary>A point <paramref name="lift"/> off the skull at an azimuth (0 forward, π/2 right) and a height.</summary>
        private static Vector3 SkullAt(float azimuth, float height, float lift)
        {
            float low = -1.2f;
            float high = 1.5f;
            Vector3 point = Vector3.zero;
            for (int i = 0; i < 30; i++)
            {
                float elevation = (low + high) * 0.5f;
                var direction = new Vector3(Mathf.Sin(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation), Mathf.Cos(azimuth) * Mathf.Cos(elevation));
                point = HeadShape.SkullCentre + (direction * (HeadShape.SkullRadius(direction) + lift));
                if (point.y < height)
                {
                    low = elevation;
                }
                else
                {
                    high = elevation;
                }
            }

            return point;
        }

        /// <summary>A padded rounded-rectangle cross section.</summary>
        private static Vector2[] Pad(float width, float height)
        {
            const int count = 10;
            var profile = new Vector2[count];
            for (int k = 0; k < count; k++)
            {
                float angle = (k + 0.5f) * Mathf.PI * 2f / count;
                float c = Mathf.Cos(angle);
                float s = Mathf.Sin(angle);
                profile[k] = new Vector2(width * 0.5f * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.45f), height * 0.5f * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.6f));
            }

            return profile;
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The shell over parameters a (−1 left rim, 0 crown line, 1 right rim) and b (0 brow pole, 1 tail pole). Vents,
        /// stripes and the band are drawn in a chart of arc lengths (u across from the crown line, v front to back), so
        /// their sizes are in metres wherever they sit.
        /// </summary>
        private sealed class ShellBuilder
        {
            private const int TableA = 64;
            private const int TableB = 128;
            private const int GridA = 24;
            private const int GridB = 32;
            private const int Sub = 2;
            private const int RimSteps = GridB * Sub;

            public readonly HelmetSpec Spec;
            public int VentEdges;

            private readonly GearMesh mesh;
            private readonly float[,] tableU = new float[TableA + 1, TableB + 1];
            private readonly float[,] tableV = new float[TableA + 1, TableB + 1];
            private readonly Vector2[] vent0;
            private readonly Vector2[] vent1;
            private readonly float[] ventR0;
            private readonly float[] ventR1;
            private readonly Vector2[] stripe0;
            private readonly Vector2[] stripe1;
            private readonly float[] stripeR0;
            private readonly float[] stripeR1;
            private readonly Func<Vector2, float> ventField;
            private readonly Func<Vector2, float> bandField;
            private readonly Func<Vector2, float> stripeField;

            private readonly List<Vector2> keep = new List<Vector2>();
            private readonly List<bool> cuts = new List<bool>();
            private readonly List<Vector2> scrap = new List<Vector2>();
            private readonly List<Vector2> bandPart = new List<Vector2>();
            private readonly List<Vector2> rest = new List<Vector2>();
            private readonly List<Vector2> stripePart = new List<Vector2>();
            private readonly List<Vector2> shellPart = new List<Vector2>();
            private readonly List<Vector2> triangle = new List<Vector2>(16);
            private readonly List<int> corners = new List<int>(8);
            private readonly Dictionary<(int, int, int), int> shared = new Dictionary<(int, int, int), int>();

            public ShellBuilder(HelmetSpec spec, GearMesh mesh)
            {
                Spec = spec;
                this.mesh = mesh;
                var grid = new Vector3[TableA + 1, TableB + 1];
                for (int i = 0; i <= TableA; i++)
                {
                    for (int j = 0; j <= TableB; j++)
                    {
                        grid[i, j] = Point(-1f + (2f * i / TableA), (float)j / TableB);
                    }
                }

                int middle = TableA / 2;
                for (int j = 0; j <= TableB; j++)
                {
                    tableU[middle, j] = 0f;
                    for (int i = middle + 1; i <= TableA; i++)
                    {
                        tableU[i, j] = tableU[i - 1, j] + (grid[i, j] - grid[i - 1, j]).magnitude;
                    }

                    for (int i = middle - 1; i >= 0; i--)
                    {
                        tableU[i, j] = tableU[i + 1, j] - (grid[i, j] - grid[i + 1, j]).magnitude;
                    }
                }

                for (int i = 0; i <= TableA; i++)
                {
                    tableV[i, 0] = 0f;
                    for (int j = 1; j <= TableB; j++)
                    {
                        tableV[i, j] = tableV[i, j - 1] + (grid[i, j] - grid[i, j - 1]).magnitude;
                    }
                }

                ToChart(spec.Vents, out vent0, out vent1, out ventR0, out ventR1);
                ToChart(spec.Stripes, out stripe0, out stripe1, out stripeR0, out stripeR1);
                ventField = Vent;
                bandField = Band;
                stripeField = Stripe;
            }

            public void Build()
            {
                var parts = new System.Text.StringBuilder();
                int before = 0;
                void Part(string name)
                {
                    parts.Append(parts.Length > 0 ? ", " : string.Empty).Append(name).Append(' ').Append(mesh.TriangleCount - before);
                    before = mesh.TriangleCount;
                }

                Outer();
                Part("outer");
                Inner();
                Part("inner");
                RimWalls();
                Part("rim");
                if (Spec.Visor)
                {
                    Visor();
                    Part("visor");
                }

                if (Spec.Peak)
                {
                    Peak();
                    Part("peak");
                }

                Straps();
                Part("straps");
                if (Spec.Cradle)
                {
                    Cradle();
                    Part("cradle");
                }

                Breakdown = parts.ToString();
            }

            public string Breakdown = string.Empty;

            /// <summary>The smallest gap between the inner foam surface and the head.</summary>
            public float MinClearance()
            {
                float min = float.MaxValue;
                for (int i = 0; i <= 40; i++)
                {
                    for (int j = 0; j <= 40; j++)
                    {
                        float a = -1f + (i / 20f);
                        float b = j / 40f;
                        Vector3 inner = InnerPoint(a, b);
                        min = Mathf.Min(min, HeadShape.Distance(inner));
                    }
                }

                return min;
            }

            // --------------------------------------------------------------------------------------------------------
            // Surface.

            private Vector3 Guide(float a, float b)
            {
                Vector3 rim = Spline(Spec.Rim, b);
                Vector3 crown = Spline(Spec.Crown, b);
                var middle = new Vector3(0f, rim.y, rim.z);
                Vector3 up = crown - middle;
                float theta = a * Mathf.PI * 0.5f;
                float s = Mathf.Sin(theta);
                float c = Mathf.Cos(theta);
                float e = 2f / Spec.Exponent;
                float fullness = 2f * Mathf.Abs(s) * Mathf.Abs(c);
                float sx = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), e) * (1f + (Spec.Bulge * fullness * fullness));
                float sy = Mathf.Pow(Mathf.Abs(c), e);
                return middle + new Vector3(rim.x * sx, 0f, 0f) + (up * sy);
            }

            /// <summary>The outer surface: the lofted guide, but never closer to the skull than the clearance.</summary>
            public Vector3 Point(float a, float b)
            {
                Vector3 guide = Guide(a, b);
                Vector3 offset = guide - HeadShape.SkullCentre;
                float length = offset.magnitude;
                if (length < 1e-6f)
                {
                    return guide;
                }

                Vector3 direction = offset / length;
                float hug = HeadShape.SkullRadius(direction) + Spec.Offset + (Spec.OffsetTop * Mathf.Max(0f, direction.y));
                float tail = Smooth(Spec.TailFrom, Spec.TailTo, b);
                float loft = length * Mathf.Lerp(0.85f, 1f, tail);
                float radius = -HeadShape.SmoothMin(-hug, -loft, 0.01f);
                return HeadShape.SkullCentre + (direction * radius);
            }

            public Vector3 Normal(float a, float b)
            {
                const float h = 0.002f;
                float bb = Mathf.Clamp(b, 0.004f, 0.996f);
                Vector3 alongA = Point(Mathf.Min(a + h, 1f), bb) - Point(Mathf.Max(a - h, -1f), bb);
                Vector3 alongB = Point(a, Mathf.Min(bb + h, 1f)) - Point(a, Mathf.Max(bb - h, 0f));
                Vector3 n = Vector3.Cross(alongA, alongB);
                return n.sqrMagnitude > 1e-20f ? n.Unit() : Vector3.up;
            }

            private float Thickness(Vector3 normal, float b)
            {
                float t = Spec.Thickness + (Spec.ThicknessTop * Mathf.Max(0f, normal.y));
                return t * Mathf.Lerp(1f, Spec.TailThickness, Smooth(Spec.TailFrom, Spec.TailTo, b));
            }

            private Vector3 InnerPoint(float a, float b)
            {
                Vector3 n = Normal(a, b);
                return Point(a, b) - (n * Thickness(n, b));
            }

            private static Vector3 Spline(Vector3[] knots, float t)
            {
                int n = knots.Length - 1;
                float s = Mathf.Clamp01(t) * n;
                int i = Mathf.Min((int)s, n - 1);
                Vector3 p0 = i > 0 ? knots[i - 1] : (2f * knots[0]) - knots[1];
                Vector3 p3 = i + 2 <= n ? knots[i + 2] : (2f * knots[n]) - knots[n - 1];
                return CatmullRom(p0, knots[i], knots[i + 1], p3, s - i);
            }

            // --------------------------------------------------------------------------------------------------------
            // Chart and fields (metres; negative inside).

            private Vector2 Chart(Vector2 p)
            {
                float fa = (Mathf.Clamp(p.x, -1f, 1f) + 1f) * 0.5f * TableA;
                float fb = Mathf.Clamp01(p.y) * TableB;
                int ia = Mathf.Min((int)fa, TableA - 1);
                int ib = Mathf.Min((int)fb, TableB - 1);
                float ta = fa - ia;
                float tb = fb - ib;
                float u = Mathf.Lerp(Mathf.Lerp(tableU[ia, ib], tableU[ia + 1, ib], ta), Mathf.Lerp(tableU[ia, ib + 1], tableU[ia + 1, ib + 1], ta), tb);
                float v = Mathf.Lerp(Mathf.Lerp(tableV[ia, ib], tableV[ia + 1, ib], ta), Mathf.Lerp(tableV[ia, ib + 1], tableV[ia + 1, ib + 1], ta), tb);
                return new Vector2(u, v);
            }

            private float RimU(float b)
            {
                float fb = Mathf.Clamp01(b) * TableB;
                int ib = Mathf.Min((int)fb, TableB - 1);
                return Mathf.Lerp(tableU[TableA, ib], tableU[TableA, ib + 1], fb - ib);
            }

            private float LengthV(float a)
            {
                float fa = (Mathf.Clamp(a, -1f, 1f) + 1f) * 0.5f * TableA;
                int ia = Mathf.Min((int)fa, TableA - 1);
                return Mathf.Lerp(tableV[ia, TableB], tableV[ia + 1, TableB], fa - ia);
            }

            /// <summary>The parameter a at arc length <paramref name="u"/> across, at <paramref name="b"/>.</summary>
            private float AOf(float u, float b)
            {
                float low = -1f;
                float high = 1f;
                for (int i = 0; i < 30; i++)
                {
                    float mid = (low + high) * 0.5f;
                    if (Chart(new Vector2(mid, b)).x < u)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                return (low + high) * 0.5f;
            }

            private void ToChart(List<ShellCapsule> capsules, out Vector2[] from, out Vector2[] to, out float[] r0, out float[] r1)
            {
                from = new Vector2[capsules.Count];
                to = new Vector2[capsules.Count];
                r0 = new float[capsules.Count];
                r1 = new float[capsules.Count];
                for (int i = 0; i < capsules.Count; i++)
                {
                    ShellCapsule c = capsules[i];
                    from[i] = new Vector2(c.U0, Chart(new Vector2(AOf(c.U0, c.B0), c.B0)).y);
                    to[i] = new Vector2(c.U1, Chart(new Vector2(AOf(c.U1, c.B1), c.B1)).y);
                    r0[i] = c.R0;
                    r1[i] = c.R1;
                }
            }

            private static float Capsules(Vector2 p, Vector2[] from, Vector2[] to, float[] r0, float[] r1)
            {
                float d = 1f;
                for (int i = 0; i < from.Length; i++)
                {
                    Vector2 ab = to[i] - from[i];
                    float t = Mathf.Clamp01(Vector2.Dot(p - from[i], ab) / Mathf.Max(ab.sqrMagnitude, 1e-12f));
                    float distance = (p - (from[i] + (ab * t))).magnitude - Mathf.Lerp(r0[i], r1[i], t);
                    d = Mathf.Min(d, distance);
                }

                return d;
            }

            private float Vent(Vector2 p) => vent0.Length == 0 ? 1f : Capsules(Chart(p), vent0, vent1, ventR0, ventR1);

            private float Stripe(Vector2 p) => stripe0.Length == 0 ? 1f : Capsules(Chart(p), stripe0, stripe1, stripeR0, stripeR1);

            private float Band(Vector2 p)
            {
                Vector2 chart = Chart(p);
                float toRim = RimU(p.y) - Mathf.Abs(chart.x);
                float toPole = Mathf.Min(chart.y, LengthV(p.x) - chart.y);
                return Mathf.Min(toRim, toPole) - Spec.Band;
            }

            private float PaintAt(Vector2 p)
            {
                if (Band(p) < 0f)
                {
                    return GearMesh.Band;
                }

                return Stripe(p) < 0f ? GearMesh.Stripe : GearMesh.Shell;
            }

            private float Smoothness(float paint) => paint == GearMesh.Band ? Spec.BandSmoothness : Spec.ShellSmoothness;

            // --------------------------------------------------------------------------------------------------------
            // Outer surface, vent walls and the inner foam.

            /// <summary>
            /// The outer shell on a coarse grid, each coarse cell near a vent or stripe split into Sub × Sub. A coarse cell
            /// next to a split one takes the split points on that edge, and every cell on the rim takes them too, so no
            /// edge has a T-junction and the rim walls meet the shell vertex for vertex.
            /// </summary>
            private void Outer()
            {
                var fine = new bool[GridA, GridB];
                for (int j = 0; j < GridB; j++)
                {
                    for (int i = 0; i < GridA; i++)
                    {
                        float a0 = -1f + (2f * i / GridA);
                        float a1 = -1f + (2f * (i + 1) / GridA);
                        float b0 = (float)j / GridB;
                        float b1 = (float)(j + 1) / GridB;
                        fine[i, j] = Near(ventField, vent0.Length, a0, a1, b0, b1) || Near(stripeField, stripe0.Length, a0, a1, b0, b1);
                    }
                }

                for (int j = 0; j < GridB; j++)
                {
                    for (int i = 0; i < GridA; i++)
                    {
                        float a0 = -1f + (2f * i / GridA);
                        float a1 = -1f + (2f * (i + 1) / GridA);
                        float b0 = (float)j / GridB;
                        float b1 = (float)(j + 1) / GridB;
                        if (!fine[i, j])
                        {
                            int bottom = j > 0 && fine[i, j - 1] ? Sub : 1;
                            int top = j + 1 < GridB && fine[i, j + 1] ? Sub : 1;
                            int left = i == 0 || fine[i - 1, j] ? Sub : 1;
                            int right = i + 1 == GridA || fine[i + 1, j] ? Sub : 1;
                            Cell(a0, a1, b0, b1, bottom, right, top, left, true);
                            continue;
                        }

                        for (int sj = 0; sj < Sub; sj++)
                        {
                            for (int si = 0; si < Sub; si++)
                            {
                                Cell(
                                    Mathf.Lerp(a0, a1, (float)si / Sub),
                                    Mathf.Lerp(a0, a1, (float)(si + 1) / Sub),
                                    Mathf.Lerp(b0, b1, (float)sj / Sub),
                                    Mathf.Lerp(b0, b1, (float)(sj + 1) / Sub),
                                    1,
                                    1,
                                    1,
                                    1,
                                    true);
                            }
                        }
                    }
                }
            }

            /// <summary>The inner foam on a coarser grid, its rim edges split to meet the rim walls.</summary>
            private void Inner()
            {
                const int na = GridA / 2;
                const int nb = GridB / 2;
                const int rim = RimSteps / nb;
                for (int j = 0; j < nb; j++)
                {
                    for (int i = 0; i < na; i++)
                    {
                        Cell(-1f + (2f * i / na), -1f + (2f * (i + 1) / na), (float)j / nb, (float)(j + 1) / nb, 1, i + 1 == na ? rim : 1, 1, i == 0 ? rim : 1, false);
                    }
                }
            }

            /// <summary>Whether a contour of the field crosses the cell, or a feature smaller than the cell sits inside it.</summary>
            private bool Near(Func<Vector2, float> field, int count, float a0, float a1, float b0, float b1)
            {
                if (count == 0)
                {
                    return false;
                }

                float across = (Chart(new Vector2(a1, (b0 + b1) * 0.5f)) - Chart(new Vector2(a0, (b0 + b1) * 0.5f))).magnitude;
                float along = (Chart(new Vector2((a0 + a1) * 0.5f, b1)) - Chart(new Vector2((a0 + a1) * 0.5f, b0))).magnitude;
                float size = Mathf.Max(across, along);
                bool? inside = null;
                float near = float.MaxValue;
                for (int v = 0; v <= 2; v++)
                {
                    for (int u = 0; u <= 2; u++)
                    {
                        float f = field(new Vector2(Mathf.Lerp(a0, a1, u * 0.5f), Mathf.Lerp(b0, b1, v * 0.5f)));
                        if (inside.HasValue && inside.Value != (f < 0f))
                        {
                            return true;
                        }

                        inside = f < 0f;
                        near = Mathf.Min(near, Mathf.Abs(f));
                    }
                }

                return near < size * 0.3f;
            }

            /// <summary>
            /// One grid cell, clipped whole (one contour segment per cut cell), with its edges split into the given number of
            /// pieces (bottom, right, top, left); its corners are listed mirrored on the left half so the helmet is symmetric.
            /// </summary>
            private void Cell(float a0, float a1, float b0, float b1, int bottom, int right, int top, int left, bool outer)
            {
                triangle.Clear();
                triangle.Add(new Vector2(a0, b0));
                for (int k = 1; k < bottom; k++)
                {
                    triangle.Add(new Vector2(Mathf.Lerp(a0, a1, (float)k / bottom), b0));
                }

                triangle.Add(new Vector2(a1, b0));
                for (int k = 1; k < right; k++)
                {
                    triangle.Add(new Vector2(a1, Mathf.Lerp(b0, b1, (float)k / right)));
                }

                triangle.Add(new Vector2(a1, b1));
                for (int k = 1; k < top; k++)
                {
                    triangle.Add(new Vector2(Mathf.Lerp(a1, a0, (float)k / top), b1));
                }

                triangle.Add(new Vector2(a0, b1));
                for (int k = 1; k < left; k++)
                {
                    triangle.Add(new Vector2(a0, Mathf.Lerp(b1, b0, (float)k / left)));
                }

                if (a0 + a1 < 0f)
                {
                    // The mirror image of the right half's order: clockwise from the corner nearest the crown line.
                    triangle.Reverse();
                    int start = triangle.IndexOf(new Vector2(a1, b0));
                    for (int k = 0; k < start; k++)
                    {
                        triangle.Add(triangle[0]);
                        triangle.RemoveAt(0);
                    }
                }

                Piece(outer);
            }

            private void Piece(bool outer)
            {
                if (vent0.Length > 0)
                {
                    Split(triangle, ventField, scrap, keep, cuts);
                }
                else
                {
                    keep.Clear();
                    keep.AddRange(triangle);
                    cuts.Clear();
                    for (int i = 0; i < triangle.Count; i++)
                    {
                        cuts.Add(false);
                    }
                }

                if (keep.Count < 3)
                {
                    return;
                }

                if (!outer)
                {
                    EmitInner(keep);
                    return;
                }

                for (int i = 0; i < keep.Count; i++)
                {
                    int next = (i + 1) % keep.Count;
                    if (cuts[i] && cuts[next])
                    {
                        Wall(keep[i], keep[next]);
                    }
                }

                Split(keep, bandField, bandPart, rest, null);
                EmitOuter(bandPart, GearMesh.Band);
                if (stripe0.Length > 0)
                {
                    Split(rest, stripeField, stripePart, shellPart, null);
                    EmitOuter(stripePart, GearMesh.Stripe);
                    EmitOuter(shellPart, GearMesh.Shell);
                }
                else
                {
                    EmitOuter(rest, GearMesh.Shell);
                }
            }

            /// <summary>
            /// Splits a convex polygon by the sign of a field: <paramref name="below"/> gets the negative part, <paramref name="above"/>
            /// the rest; <paramref name="aboveCuts"/> marks the points of <paramref name="above"/> that lie on the contour.
            /// </summary>
            private static void Split(List<Vector2> polygon, Func<Vector2, float> field, List<Vector2> below, List<Vector2> above, List<bool>? aboveCuts)
            {
                below.Clear();
                above.Clear();
                aboveCuts?.Clear();
                int n = polygon.Count;
                if (n == 0)
                {
                    return;
                }

                Span<float> values = stackalloc float[n];
                for (int i = 0; i < n; i++)
                {
                    values[i] = field(polygon[i]);
                }

                for (int i = 0; i < n; i++)
                {
                    int next = (i + 1) % n;
                    bool inside = values[i] < 0f;
                    if (inside)
                    {
                        below.Add(polygon[i]);
                    }
                    else
                    {
                        above.Add(polygon[i]);
                        aboveCuts?.Add(false);
                    }

                    if (inside != (values[next] < 0f))
                    {
                        Vector2 crossing = Crossing(polygon[i], polygon[next], field);
                        below.Add(crossing);
                        above.Add(crossing);
                        aboveCuts?.Add(true);
                    }
                }
            }

            /// <summary>Where the field changes sign along an edge; the same answer whichever way round the edge is given.</summary>
            private static Vector2 Crossing(Vector2 p, Vector2 q, Func<Vector2, float> field)
            {
                if (p.x > q.x || (p.x == q.x && p.y > q.y))
                {
                    (p, q) = (q, p);
                }

                bool fromInside = field(p) < 0f;
                Vector2 low = p;
                Vector2 high = q;
                for (int i = 0; i < 18; i++)
                {
                    Vector2 mid = (low + high) * 0.5f;
                    if ((field(mid) < 0f) == fromInside)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                return (low + high) * 0.5f;
            }

            private float OuterOcclusion(Vector2 p)
            {
                if (vent0.Length == 0)
                {
                    return 1f;
                }

                return 1f - (0.32f * Mathf.Exp(-Mathf.Max(Vent(p), 0f) / 0.0045f));
            }

            /// <summary>A vertex shared by every polygon that meets at this parameter point with the same paint and part.</summary>
            private bool Cached(Vector2 p, int part, out int index, out (int, int, int) key)
            {
                key = (Mathf.RoundToInt(p.x * 1e6f), Mathf.RoundToInt(p.y * 1e6f), part);
                return shared.TryGetValue(key, out index);
            }

            private void EmitOuter(List<Vector2> polygon, float paint)
            {
                if (polygon.Count < 3)
                {
                    return;
                }

                corners.Clear();
                Vector3 facing = Vector3.zero;
                float smoothness = Smoothness(paint);
                foreach (Vector2 p in polygon)
                {
                    Vector3 normal = Normal(p.x, p.y);
                    facing += normal;
                    if (!Cached(p, (int)paint, out int index, out var key))
                    {
                        index = mesh.Vertex(Point(p.x, p.y), normal, paint, Color.white, smoothness, OuterOcclusion(p));
                        shared[key] = index;
                    }

                    corners.Add(index);
                }

                mesh.Polygon(corners, facing);
            }

            private void EmitInner(List<Vector2> polygon)
            {
                corners.Clear();
                Vector3 facing = Vector3.zero;
                foreach (Vector2 p in polygon)
                {
                    Vector3 normal = Normal(p.x, p.y);
                    facing -= normal;
                    if (!Cached(p, 10, out int index, out var key))
                    {
                        Vector3 inner = Point(p.x, p.y) - (normal * Thickness(normal, p.y));
                        index = mesh.Vertex(inner, -normal, GearMesh.Own, Foam, 0.1f, 0.45f);
                        shared[key] = index;
                    }

                    corners.Add(index);
                }

                mesh.Polygon(corners, facing);
            }

            /// <summary>The wall of a vent along one contour segment: foam from the shell's edge down to the inner surface.</summary>
            private void Wall(Vector2 p, Vector2 q)
            {
                VentEdges++;
                int first = WallVertices(p, out Vector3 sideP);
                int second = WallVertices(q, out Vector3 sideQ);
                Vector3 facing = sideP + sideQ;
                mesh.Quad(first, second, second + 1, first + 1, facing);
            }

            /// <summary>The two wall vertices at a contour point (top and bottom), made once.</summary>
            private int WallVertices(Vector2 p, out Vector3 side)
            {
                bool known = Cached(p, 20, out int first, out var key);
                WallPoints(p, out Vector3 outer, out Vector3 inner, out side);
                if (known)
                {
                    return first;
                }

                first = mesh.Vertex(outer, side, GearMesh.Own, Foam, 0.12f, 0.78f);
                mesh.Vertex(inner, side, GearMesh.Own, Foam, 0.12f, 0.3f);
                shared[key] = first;
                return first;
            }

            private void WallPoints(Vector2 p, out Vector3 outer, out Vector3 inner, out Vector3 side)
            {
                Vector3 normal = Normal(p.x, p.y);
                outer = Point(p.x, p.y);
                inner = outer - (normal * Thickness(normal, p.y));
                const float h = 0.0015f;
                var gradient = new Vector2(
                    Vent(new Vector2(p.x + h, p.y)) - Vent(new Vector2(p.x - h, p.y)),
                    Vent(new Vector2(p.x, p.y + h)) - Vent(new Vector2(p.x, p.y - h)));
                Vector2 into = -gradient.Unit() * 0.004f;
                Vector3 step = Point(p.x + into.x, p.y + into.y) - outer;
                side = Vector3.ProjectOnPlane(step, normal).Unit();
            }

            /// <summary>The lower edge all round: the foam from the shell's edge up to the inner surface.</summary>
            private void RimWalls()
            {
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    float a = sideIndex == 0 ? 1f : -1f;
                    for (int k = 0; k < RimSteps; k++)
                    {
                        RimQuad(a, (float)k / RimSteps, a, (float)(k + 1) / RimSteps);
                    }
                }
            }

            private void RimQuad(float a0, float b0, float a1, float b1)
            {
                RimPoints(a0, b0, out Vector3 outer0, out Vector3 inner0, out Vector3 side0);
                RimPoints(a1, b1, out Vector3 outer1, out Vector3 inner1, out Vector3 side1);
                Vector3 facing = side0 + side1;
                int a = mesh.Vertex(outer0, side0, GearMesh.Own, Foam, 0.12f, 0.7f);
                int b = mesh.Vertex(outer1, side1, GearMesh.Own, Foam, 0.12f, 0.7f);
                int c = mesh.Vertex(inner1, side1, GearMesh.Own, Foam, 0.12f, 0.35f);
                int d = mesh.Vertex(inner0, side0, GearMesh.Own, Foam, 0.12f, 0.35f);
                mesh.Quad(a, b, c, d, facing);
            }

            private void RimPoints(float a, float b, out Vector3 outer, out Vector3 inner, out Vector3 side)
            {
                Vector3 normal = Normal(a, b);
                outer = Point(a, b);
                inner = outer - (normal * Thickness(normal, b));
                Vector3 away = outer - Point(a * 0.985f, b);
                if (b < 0.02f || b > 0.98f)
                {
                    away += (outer - Point(a, b < 0.5f ? b + 0.01f : b - 0.01f)) * 0.5f;
                }

                side = Vector3.ProjectOnPlane(away, normal).Unit();
            }

            // --------------------------------------------------------------------------------------------------------
            // Visor, peak, straps and the retention cradle.

            /// <summary>A smoked visor hanging from the brow rim, bulging forward clear of the nose, with a frame along its top.</summary>
            private void Visor()
            {
                const int across = 21;
                const int down = 6;
                const float reach = 0.27f;
                var grid = new Vector3[across, down];
                var top = new List<Vector3>(across);
                for (int u = 0; u < across; u++)
                {
                    float x = -1f + (2f * u / (across - 1));
                    float a = x >= 0f ? 1f : -1f;
                    float b = Mathf.Abs(x) * reach;
                    Vector3 edge = Point(a, b) + (Normal(a, b) * 0.002f);
                    top.Add(edge);
                    var outward = new Vector3(edge.x, 0f, edge.z + 0.01f);
                    outward = outward.Unit();
                    float drop = 0.074f * (1f - (0.5f * x * x));
                    for (int t = 0; t < down; t++)
                    {
                        float f = (float)t / (down - 1);
                        float bulge = 0.02f * (1f - ((1f - f) * (1f - f)));
                        grid[u, t] = edge + (Vector3.down * (drop * f)) + (outward * bulge);
                    }
                }

                mesh.Sheet(grid, p => new Vector3(p.x, 0f, p.z + 0.01f), 0.002f, GearMesh.Own, Smoke, 0.96f, 1f);
                mesh.Tube(top, 0.0028f, 6, GearMesh.Band, Color.white, Spec.BandSmoothness, 0.85f);
            }

            /// <summary>A peak over the brow, tilted 12° down, deepest in the middle.</summary>
            private void Peak()
            {
                const int across = 17;
                const int down = 5;
                const float reach = 0.22f;
                var grid = new Vector3[across, down];
                float tilt = 14f * Mathf.Deg2Rad;
                for (int u = 0; u < across; u++)
                {
                    float x = -1f + (2f * u / (across - 1));
                    float a = (x >= 0f ? 1f : -1f) * 0.92f;
                    float b = Mathf.Abs(x) * reach;
                    Vector3 root = Point(a, b) + (Normal(a, b) * 0.002f) + new Vector3(0f, 0.004f, 0f);
                    var outward = new Vector3(root.x, 0f, root.z + 0.01f);
                    outward = outward.Unit();
                    Vector3 direction = (outward * Mathf.Cos(tilt)) + (Vector3.down * Mathf.Sin(tilt));
                    float depth = 0.010f + (0.038f * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(x * Mathf.PI * 0.5f)), 0.8f));
                    for (int t = 0; t < down; t++)
                    {
                        float f = (float)t / (down - 1);
                        grid[u, t] = root + (direction * (depth * f)) + (Vector3.down * (0.006f * f * f));
                    }
                }

                mesh.Sheet(grid, _ => Vector3.up, 0.003f, GearMesh.Band, Color.white, Spec.BandSmoothness, 0.95f);
            }

            /// <summary>Front and rear straps from inside the rim to a splitter under each ear, then under the jaw to the buckle.</summary>
            private void Straps()
            {
                var splitter = new Vector3(0.071f, -0.056f, 0.004f);
                Vector3 front = InnerPoint(0.97f, Spec.StrapFront);
                Vector3 rear = InnerPoint(0.97f, Spec.StrapRear);
                SkinStrap(mesh, front, new[] { Vector3.Lerp(front, splitter, 0.5f), splitter }, 0.014f, 0.0015f, Webbing, 0.25f, 0.8f, true);
                SkinStrap(mesh, rear, new[] { Vector3.Lerp(rear, splitter, 0.5f), splitter }, 0.014f, 0.0015f, Webbing, 0.25f, 0.8f, true);
                SkinStrap(mesh, null, new[] { splitter, new Vector3(0.058f, -0.082f, 0.028f), new Vector3(0.026f, -0.102f, 0.044f), new Vector3(0.012f, -0.106f, 0.049f) }, 0.014f, 0.0015f, Webbing, 0.25f, 0.8f, true);
                SkinBox(mesh, splitter, Vector3.down, new Vector3(0.0065f, 0.011f, 0.0025f), Plastic, 0.5f);
                SkinBox(mesh, Mirror(splitter), Vector3.down, new Vector3(0.0065f, 0.011f, 0.0025f), Plastic, 0.5f);
                SkinBox(mesh, new Vector3(0f, -0.107f, 0.05f), Vector3.forward, new Vector3(0.016f, 0.0095f, 0.004f), Plastic, 0.45f);
            }

            /// <summary>The retention cradle round the back of the head under the shell, with its dial at the nape.</summary>
            private void Cradle()
            {
                Vector3 anchor = InnerPoint(0.97f, Mathf.Min(Spec.StrapRear + 0.08f, 0.8f));
                var right = new[] { new Vector3(0.072f, -0.016f, -0.072f), new Vector3(0.044f, -0.036f, -0.097f) };
                var centre = new Vector3(0f, -0.045f, -0.106f);
                var guides = new List<Vector3> { Mirror(anchor), Mirror(right[0]), Mirror(right[1]), centre, right[1], right[0], anchor };
                List<Vector3> path = Curve(guides, 4);
                for (int i = 1; i < path.Count - 1; i++)
                {
                    path[i] = HeadShape.Project(path[i], 0.004f);
                }

                var across = new List<Vector3>(path.Count);
                for (int i = 0; i < path.Count; i++)
                {
                    Vector3 tangent = path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)];
                    across.Add(Vector3.Cross(HeadShape.Normal(path[i]), tangent));
                }

                mesh.Strap(path, across, 0.011f, 0.003f, Plastic, 0.45f, 0.8f);
                Vector3 dial = HeadShape.Project(centre, 0.0055f);
                Vector3 normal = HeadShape.Normal(dial);
                mesh.Tube(new[] { dial - (normal * 0.001f), dial + (normal * 0.009f) }, 0.016f, 16, GearMesh.Own, Plastic, 0.55f, 0.85f);
                mesh.Tube(new[] { dial + (normal * 0.009f), dial + (normal * 0.0115f) }, 0.011f, 16, GearMesh.Own, new Color(0.22f, 0.22f, 0.23f), 0.6f, 0.9f);
            }
        }
    }
}
