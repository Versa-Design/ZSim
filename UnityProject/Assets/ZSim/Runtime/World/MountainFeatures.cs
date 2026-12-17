#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>A group of people for <see cref="Spectators"/>: where along the road, which side, how far beyond its edge, how many.</summary>
    public readonly struct PeopleSpot
    {
        public PeopleSpot(double s, int side, float beyondEdgeM, int size, float spreadM)
        {
            S = s;
            Side = side;
            BeyondEdgeM = beyondEdgeM;
            Size = size;
            SpreadM = spreadM;
        }

        public double S { get; }

        public int Side { get; }

        public float BeyondEdgeM { get; }

        public int Size { get; }

        /// <summary>How far along the road the group spreads.</summary>
        public float SpreadM { get; }
    }

    /// <summary>
    /// Things to look at on a mountain route, within sight of the road and not crowded: every 180 to 300 m one of a stone hut with
    /// a bench, a picnic table with a family, a campervan with fans,
    /// hikers by a trail sign, a white chapel with a bell tower, boulders, a fenced pasture with cows, round hay
    /// bales. More people along the last three kilometres of every climb. People and herds are handed to
    /// <see cref="Spectators"/> and <see cref="Animals"/>; the structures are one mesh in the world shader.
    /// </summary>
    public static class MountainFeatures
    {
        private enum Kind
        {
            Hut,
            Picnic,
            Campervan,
            Hikers,
            Chapel,
            Boulders,
            Pasture,
            HayBales,
        }

        private static readonly Color StoneWall = new Color(0.62f, 0.6f, 0.56f);
        private static readonly Color Slate = new Color(0.3f, 0.31f, 0.34f);
        private static readonly Color Wood = new Color(0.47f, 0.33f, 0.2f);
        private static readonly Color DarkWood = new Color(0.3f, 0.21f, 0.14f);
        private static readonly Color WhiteWash = new Color(0.95f, 0.94f, 0.9f);
        private static readonly Color Tile = new Color(0.68f, 0.34f, 0.22f);
        private static readonly Color Glass = new Color(0.17f, 0.21f, 0.27f);
        private static readonly Color Rock = new Color(0.55f, 0.54f, 0.52f);
        private static readonly Color RockLight = new Color(0.68f, 0.67f, 0.64f);
        private static readonly Color Straw = new Color(0.84f, 0.72f, 0.42f);
        private static readonly Color Tyre = new Color(0.08f, 0.08f, 0.09f);
        private static readonly Color Gravel = new Color(0.6f, 0.58f, 0.53f);
        private static readonly Color TrailYellow = new Color(0.95f, 0.78f, 0.12f);

        /// <summary>Builds the features; fills the people and herd spots; returns the number of features placed.</summary>
        public static int Build(WorldContext context, Transform parent, IReadOnlyList<RoadsideEvent> events, List<PeopleSpot> people, List<Vector3> herds)
        {
            if (context.Theme != RouteWorldTheme.Mountain)
            {
                return 0;
            }

            var random = new System.Random(context.Seed + 1303);
            var builder = new WorldMeshBuilder();
            var bag = new List<Kind>();
            int count = 0;
            double first = context.Track.FirstS + 250.0;
            double last = context.Track.LastS - 150.0;
            double gap = 1.0 / Mathf.Max(0.5f, context.Density);
            for (double s = first + random.NextDouble() * 200.0; s < last; s += (180.0 + random.NextDouble() * 120.0) * gap)
            {
                if (bag.Count == 0)
                {
                    bag.AddRange((Kind[])System.Enum.GetValues(typeof(Kind)));
                    for (int i = bag.Count - 1; i > 0; i--)
                    {
                        int j = random.Next(i + 1);
                        (bag[i], bag[j]) = (bag[j], bag[i]);
                    }
                }

                Kind kind = bag[bag.Count - 1];
                bag.RemoveAt(bag.Count - 1);
                int side = random.NextDouble() < 0.5 ? -1 : 1;
                if (Place(context, builder, kind, s, side, random, people, herds) || Place(context, builder, kind, s, -side, random, people, herds))
                {
                    count++;
                }
            }

            ClimbCrowds(context, events, random, people);
            if (builder.VertexCount > 0)
            {
                context.AddMesh(parent, "Mountain features", builder.ToMesh("Mountain features"), context.Solid, context.TreeLayer);
            }

            return count;
        }

        /// <summary>Small groups every 70 to 120 m along the 3 km before every climb's arch, both sides.</summary>
        private static void ClimbCrowds(WorldContext context, IReadOnlyList<RoadsideEvent> events, System.Random random, List<PeopleSpot> people)
        {
            foreach (RoadsideEvent roadsideEvent in events)
            {
                if (roadsideEvent.Label != "KOM" && roadsideEvent.Label != "SUMMIT")
                {
                    continue;
                }

                double from = System.Math.Max(context.Track.FirstS + 50.0, roadsideEvent.S - 3000.0);
                double to = roadsideEvent.S - roadsideEvent.CrowdBeforeM - 20.0;
                for (double s = from + random.NextDouble() * 80.0; s < to; s += (70.0 + random.NextDouble() * 50.0) / Mathf.Max(0.5f, context.Density))
                {
                    people.Add(new PeopleSpot(s, random.NextDouble() < 0.5 ? -1 : 1, 1.8f + (float)random.NextDouble() * 1.2f, 3 + random.Next(3), 5f));
                }
            }
        }

        private static bool Place(WorldContext context, WorldMeshBuilder builder, Kind kind, double s, int side, System.Random random, List<PeopleSpot> people, List<Vector3> herds)
        {
            float beyond;
            float radius;
            switch (kind)
            {
                case Kind.Hut: beyond = 13f + (float)random.NextDouble() * 6f; radius = 6f; break;
                case Kind.Picnic: beyond = 6f + (float)random.NextDouble() * 3f; radius = 3f; break;
                case Kind.Campervan: beyond = 5.5f + (float)random.NextDouble() * 2f; radius = 5f; break;
                case Kind.Hikers: beyond = 2.6f; radius = 1f; break;
                case Kind.Chapel: beyond = 18f + (float)random.NextDouble() * 8f; radius = 7f; break;
                case Kind.Boulders: beyond = 6f + (float)random.NextDouble() * 8f; radius = 5f; break;
                case Kind.Pasture: beyond = 14f + (float)random.NextDouble() * 10f; radius = 14f; break;
                default: beyond = 8f + (float)random.NextDouble() * 7f; radius = 6f; break;
            }

            Vector3 road = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float roadWidth);
            Vector3 outward = right * side;
            Vector3 centre = road + outward * (roadWidth * 0.5f + beyond + radius);
            if (kind == Kind.Hikers)
            {
                centre = road + outward * (roadWidth * 0.5f + beyond);
            }

            // Clear of every stretch of road and on ground flat enough to stand on.
            float keep = roadWidth * 0.5f + (kind == Kind.Hikers ? 1.5f : 2.5f);
            foreach (Vector3 probe in new[] { centre, centre + forward * radius, centre - forward * radius, centre - outward * radius, centre + outward * radius })
            {
                context.Probe(probe.x, probe.z, out float distance);
                if (distance < keep)
                {
                    return false;
                }
            }

            float y = context.Ground(centre.x, centre.z);
            float slope = Mathf.Abs(context.Ground(centre.x + forward.x * radius, centre.z + forward.z * radius) - context.Ground(centre.x - forward.x * radius, centre.z - forward.z * radius))
                + Mathf.Abs(context.Ground(centre.x + outward.x * radius, centre.z + outward.z * radius) - context.Ground(centre.x - outward.x * radius, centre.z - outward.z * radius));
            // A pasture's fence follows the ground post by post, but its field must still be gentle.
            float steepest = kind == Kind.Pasture ? radius * 0.25f : radius * 0.9f;
            if (kind != Kind.Hikers && kind != Kind.Boulders && slope > steepest)
            {
                return false;
            }

            // Local frame: x along the road, z away from it, the feature's front faces the road (-z).
            builder.Matrix = Matrix4x4.TRS(new Vector3(centre.x, y, centre.z), Quaternion.LookRotation(outward, Vector3.up), Vector3.one);
            switch (kind)
            {
                case Kind.Hut:
                    Hut(builder, random);
                    people.Add(new PeopleSpot(s, side, beyond - 1.5f, 2, 3f));
                    break;
                case Kind.Picnic:
                    Picnic(builder);
                    people.Add(new PeopleSpot(s, side, beyond + radius - 1.2f, 3 + random.Next(2), 3f));
                    break;
                case Kind.Campervan:
                    Campervan(builder, random);
                    people.Add(new PeopleSpot(s, side, Mathf.Max(1.8f, beyond + 1.5f), 3 + random.Next(3), 7f));
                    break;
                case Kind.Hikers:
                    TrailSign(builder);
                    people.Add(new PeopleSpot(s + 3.0, side, beyond + 0.6f, 3, 5f));
                    break;
                case Kind.Chapel:
                    Chapel(builder);
                    break;
                case Kind.Boulders:
                    Boulders(builder, random);
                    break;
                case Kind.Pasture:
                    Pasture(builder, radius, context, y);
                    herds.Add(new Vector3(centre.x, y, centre.z));
                    break;
                default:
                    HayBales(builder, random);
                    break;
            }

            builder.Matrix = Matrix4x4.identity;
            return true;
        }

        internal static void Hut(WorldMeshBuilder b, System.Random random)
        {
            b.Box(new Vector3(0f, 1.2f, 0f), new Vector3(7f, 3.4f, 5.5f), Quaternion.identity, StoneWall);
            Gable(b, -3.5f, 3.5f, 2.9f, -2.75f, 2.75f, 1.8f, Slate, StoneWall);
            b.Box(new Vector3(2.2f, 4.6f, 1.2f), new Vector3(0.7f, 1.6f, 0.7f), Quaternion.identity, StoneWall * 0.9f);
            Front(b, -0.55f, 0.55f, 0f, 2.1f, -2.78f, DarkWood);
            Front(b, -2.6f, -1.6f, 1.0f, 1.9f, -2.78f, Glass);
            Front(b, 1.6f, 2.6f, 1.0f, 1.9f, -2.78f, Glass);
            b.Box(new Vector3(-2f, 0.45f, -3.4f), new Vector3(2f, 0.1f, 0.45f), Quaternion.identity, Wood);
            b.Box(new Vector3(-2f, 0.22f, -3.4f), new Vector3(1.8f, 0.44f, 0.12f), Quaternion.identity, DarkWood);
            if (random.NextDouble() < 0.6)
            {
                // A woodpile against the side wall.
                for (int i = 0; i < 6; i++)
                {
                    b.Tube(new Vector3(3.75f, 0.2f + (i / 3) * 0.32f, -1.8f + (i % 3) * 0.35f), new Vector3(4.6f, 0.2f + (i / 3) * 0.32f, -1.8f + (i % 3) * 0.35f), 0.16f, 0.16f, 6, Wood, Wood, 0f, 0f, true, true);
                }
            }
        }

        private static void Picnic(WorldMeshBuilder b)
        {
            b.Box(new Vector3(0f, 0.75f, 0f), new Vector3(2.2f, 0.08f, 0.9f), Quaternion.identity, Wood);
            b.Box(new Vector3(0f, 0.45f, -0.8f), new Vector3(2.2f, 0.07f, 0.35f), Quaternion.identity, Wood);
            b.Box(new Vector3(0f, 0.45f, 0.8f), new Vector3(2.2f, 0.07f, 0.35f), Quaternion.identity, Wood);
            foreach (float x in new[] { -0.9f, 0.9f })
            {
                b.Box(new Vector3(x, 0.37f, 0f), new Vector3(0.1f, 0.74f, 1.9f), Quaternion.identity, DarkWood);
            }

            // A checked cloth and a basket.
            b.Box(new Vector3(-0.3f, 0.8f, 0f), new Vector3(0.9f, 0.01f, 0.7f), Quaternion.identity, new Color(0.85f, 0.15f, 0.18f));
            b.Box(new Vector3(0.5f, 0.92f, 0.05f), new Vector3(0.4f, 0.25f, 0.3f), Quaternion.identity, Straw);
        }

        internal static void Campervan(WorldMeshBuilder b, System.Random random)
        {
            Color stripe = random.NextDouble() < 0.5 ? new Color(0.15f, 0.45f, 0.7f) : new Color(0.8f, 0.2f, 0.2f);
            b.Box(new Vector3(0f, -0.05f, 0f), new Vector3(9f, 0.1f, 5f), Quaternion.identity, Gravel);
            b.Box(new Vector3(0f, 1.55f, 0f), new Vector3(6.2f, 2.3f, 2.3f), Quaternion.identity, WhiteWash);
            b.Box(new Vector3(0f, 1.25f, -1.16f), new Vector3(6.2f, 0.25f, 0.04f), Quaternion.identity, stripe);
            b.Box(new Vector3(3.3f, 1.2f, 0f), new Vector3(0.6f, 1.6f, 2.2f), Quaternion.identity, WhiteWash);
            Front(b, -2.4f, -0.6f, 1.75f, 2.35f, -1.17f, Glass);
            Front(b, 0.6f, 1.6f, 0.5f, 2.3f, -1.17f, Glass * 1.2f);
            foreach (float x in new[] { -2f, 2.2f })
            {
                foreach (float z in new[] { -1.15f, 1.15f })
                {
                    b.Tube(new Vector3(x, 0.38f, z - 0.12f), new Vector3(x, 0.38f, z + 0.12f), 0.38f, 0.38f, 10, Tyre, Tyre, 0f, 0f, true, true);
                }
            }

            // Awning out towards the road, two camping chairs and a flagpole.
            b.Box(new Vector3(-1.2f, 2.45f, -2.2f), new Vector3(3.6f, 0.05f, 2.1f), Quaternion.Euler(-10f, 0f, 0f), stripe);
            foreach (float x in new[] { -2.4f, -0.4f })
            {
                b.Box(new Vector3(x, 0.45f, -2.6f), new Vector3(0.55f, 0.06f, 0.5f), Quaternion.identity, stripe);
                b.Box(new Vector3(x, 0.75f, -2.38f), new Vector3(0.55f, 0.55f, 0.05f), Quaternion.identity, stripe);
            }

            b.Tube(new Vector3(-3.6f, 0f, -2f), new Vector3(-3.6f, 4.5f, -2f), 0.04f, 0.03f, 5, Tyre, Tyre);
            b.Box(new Vector3(-3.1f, 4.1f, -2f), new Vector3(1f, 0.65f, 0.03f), Quaternion.identity, random.NextDouble() < 0.5 ? TrailYellow : WorldContext.ZycleRed);
        }

        private static void TrailSign(WorldMeshBuilder b)
        {
            b.Tube(Vector3.zero, new Vector3(0f, 2.1f, 0f), 0.06f, 0.06f, 6, Wood, Wood);
            b.Box(new Vector3(0.35f, 1.85f, 0f), new Vector3(0.8f, 0.2f, 0.04f), Quaternion.Euler(0f, 0f, 4f), TrailYellow);
            b.Box(new Vector3(-0.35f, 1.55f, 0f), new Vector3(0.8f, 0.2f, 0.04f), Quaternion.Euler(0f, 0f, -4f), TrailYellow);
        }

        internal static void Chapel(WorldMeshBuilder b)
        {
            b.Box(new Vector3(0f, 1.6f, 0f), new Vector3(5.5f, 4.2f, 8f), Quaternion.Euler(0f, 90f, 0f), WhiteWash);
            Gable(b, -4f, 4f, 3.7f, -2.75f, 2.75f, 2f, Tile, WhiteWash);
            b.Box(new Vector3(-4.6f, 3f, 0f), new Vector3(1.8f, 6.6f, 1.8f), Quaternion.identity, WhiteWash);
            b.Cone(new Vector3(-4.6f, 6.3f, 0f), Vector3.up, 1.35f, 1.8f, 4, Tile, Tile);
            b.Box(new Vector3(-4.6f, 5.2f, -0.91f), new Vector3(0.6f, 0.9f, 0.02f), Quaternion.identity, Glass);
            Front(b, -0.6f, 0.6f, 0f, 2.4f, -2.77f, DarkWood);
            b.Tube(new Vector3(3.6f, 5.5f, 0f), new Vector3(3.6f, 6.5f, 0f), 0.05f, 0.05f, 4, DarkWood, DarkWood);
            b.Box(new Vector3(3.6f, 6.15f, 0f), new Vector3(0.08f, 0.08f, 0.6f), Quaternion.identity, DarkWood);
        }

        private static void Boulders(WorldMeshBuilder b, System.Random random)
        {
            int n = 3 + random.Next(4);
            for (int i = 0; i < n; i++)
            {
                float size = 0.7f + (float)random.NextDouble() * 1.6f;
                var at = new Vector3(((float)random.NextDouble() - 0.5f) * 8f, size * 0.3f, ((float)random.NextDouble() - 0.5f) * 8f);
                b.Blob(at, new Vector3(size * 1.2f, size * 0.8f, size), 9, 6, Rock, RockLight, 0.35f, (float)random.NextDouble() * 10f);
            }
        }

        /// <summary>Tests: where each fence post's foot stands, in world space, when set (null in a ride).</summary>
        public static List<Vector3>? PostFeetForTests { get; set; }

        /// <summary>
        /// A fenced field: posts every 3 m or so, each standing on the ground as built at its own place, and two rails from
        /// post to post between their heights (the fence used to be one flat frame at the centre's height). A gate
        /// in the side facing the road.
        /// </summary>
        private static void Pasture(WorldMeshBuilder b, float radius, WorldContext context, float baseY)
        {
            float hx = radius;
            float hz = radius * 0.7f;
            var corners = new[] { new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz), new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz) };
            Matrix4x4 toWorld = b.Matrix;
            Vector3 OnGround(Vector3 local)
            {
                Vector3 world = toWorld.MultiplyPoint3x4(local);
                float ground = context.SurfaceHeight(world.x, world.z);
                PostFeetForTests?.Add(new Vector3(world.x, ground, world.z));
                return new Vector3(local.x, ground - baseY, local.z);
            }

            for (int c = 0; c < 4; c++)
            {
                Vector3 a = corners[c];
                Vector3 d = corners[(c + 1) % 4];
                int posts = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, d) / 3f));
                Vector3 previous = Vector3.zero;
                for (int p = 0; p <= posts; p++)
                {
                    float t = p / (float)posts;
                    Vector3 at = OnGround(Vector3.Lerp(a, d, t));
                    b.Tube(at - Vector3.up * 0.3f, at + Vector3.up * 1.15f, 0.07f, 0.06f, 5, Wood, Wood);
                    if (p > 0)
                    {
                        // The gate: a gap in the rail on the side facing the road.
                        bool gate = c == 0 && t > 0.4f && t - (1f / posts) < 0.6f;
                        if (!gate)
                        {
                            Rails(b, previous, at);
                        }
                    }

                    previous = at;
                }
            }
        }

        private static void Rails(WorldMeshBuilder b, Vector3 from, Vector3 to)
        {
            b.Tube(from + Vector3.up * 0.55f, to + Vector3.up * 0.55f, 0.045f, 0.045f, 4, Wood, Wood);
            b.Tube(from + Vector3.up * 1.0f, to + Vector3.up * 1.0f, 0.045f, 0.045f, 4, Wood, Wood);
        }

        internal static void HayBales(WorldMeshBuilder b, System.Random random)
        {
            int n = 3 + random.Next(4);
            for (int i = 0; i < n; i++)
            {
                var at = new Vector3(((float)random.NextDouble() - 0.5f) * 10f, 0.72f, ((float)random.NextDouble() - 0.5f) * 8f);
                Quaternion turn = Quaternion.Euler(0f, (float)random.NextDouble() * 180f, 0f);
                Vector3 axis = turn * Vector3.right * 0.6f;
                b.Tube(at - axis, at + axis, 0.75f, 0.75f, 12, Straw, Straw * 0.92f, 0f, 0f, true, true);
            }
        }

        /// <summary>A quad at constant z facing -z (the road).</summary>
        internal static void Front(WorldMeshBuilder b, float x0, float x1, float y0, float y1, float z, Color colour)
        {
            b.Quad(new Vector3(x1, y0, z), new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), colour);
        }

        /// <summary>A gable roof over x0..x1 and z0..z1 with its ridge along x, eaves at <paramref name="eave"/>.</summary>
        internal static void Gable(WorldMeshBuilder b, float x0, float x1, float eave, float z0, float z1, float rise, Color roof, Color wall)
        {
            const float o = 0.35f;
            float ridge = eave + rise;
            float middle = (z0 + z1) * 0.5f;
            b.Quad(new Vector3(x1 + o, eave - 0.12f, z0 - o), new Vector3(x0 - o, eave - 0.12f, z0 - o), new Vector3(x0 - o, ridge, middle), new Vector3(x1 + o, ridge, middle), roof);
            b.Quad(new Vector3(x0 - o, eave - 0.12f, z1 + o), new Vector3(x1 + o, eave - 0.12f, z1 + o), new Vector3(x1 + o, ridge, middle), new Vector3(x0 - o, ridge, middle), roof);
            b.Quad(new Vector3(x1, eave, z1), new Vector3(x1, eave, z0), new Vector3(x1, ridge, middle), new Vector3(x1, ridge, middle), wall);
            b.Quad(new Vector3(x0, eave, z0), new Vector3(x0, eave, z1), new Vector3(x0, ridge, middle), new Vector3(x0, ridge, middle), wall);
        }
    }
}
