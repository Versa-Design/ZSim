#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.Demo;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The land of W1 Costa d'Azahar around its roads (presentation only): the sea to the east behind a shoreline that
    /// follows the coast road (a beach along the Passeig and the coast, cliffs below the headland road), the lagoon of Marjal
    /// as a basin of sea-level water inside its loop, and flat land in the town and on the rice fields.
    /// </summary>
    public sealed class W1Terrain : IGroundOverlay
    {
        /// <summary>The shoreline: north coordinate, east coordinate of the water's edge, and how cliff-like the coast is there.</summary>
        private static readonly (float Z, float X, float Cliff)[] Shore =
        {
            (-9000f, 1800f, 0f), (-5600f, 1760f, 0f), (-4600f, 1660f, 0f), (-3400f, 1620f, 0f), (-2800f, 1150f, 0f), (-2000f, 900f, 0f),
            (-1000f, 700f, 0f), (-400f, 545f, 0f), (300f, 545f, 0f), (700f, 610f, 0f), (1100f, 730f, 0f), (1900f, 930f, 0f),
            (2700f, 650f, 0f), (3300f, 520f, 0.2f), (3700f, 700f, 0.7f), (3950f, 780f, 0.95f), (4600f, 950f, 0.95f), (5000f, 980f, 0.6f),
            (5250f, 1120f, 0.6f), (5400f, 1650f, 0.95f), (5900f, 1690f, 1f), (6050f, 1430f, 0.85f), (6200f, 1010f, 0.1f),
            (6500f, 1030f, 0.3f), (7500f, 1100f, 0.5f), (12000f, 1250f, 0.5f),
        };

        /// <summary>The flat places: centre, radius of full flatness and how far the hills take to come back, metres.</summary>
        private static readonly (float X, float Z, float FlatM, float FadeM)[] Flats =
        {
            (0f, 0f, 650f, 500f),
        };

        /// <summary>The rice fields and the lagoon: a box of flat land (x from, x to, z from, z to) faded over 450 m.</summary>
        private const float MarshWest = -1400f;
        private const float MarshEast = 1800f;
        private const float MarshSouth = -6200f;
        private const float MarshNorth = -700f;
        private const float MarshFadeM = 450f;

        /// <summary>The lagoon's water: the sea level, seen through the basin.</summary>
        public const float LagoonWaterY = 0f;

        /// <summary>How far inside the lagoon road the water starts, metres.</summary>
        public const float LagoonShoreM = 42f;

        private readonly Vector2[] basin;
        private readonly Rect basinBox;

        public W1Terrain(WorldNetwork network)
        {
            var points = new List<Vector2>();
            if (network.TryGetGeometry("lagoon", out LinkGeometry? lagoon))
            {
                var centre = Vector2.zero;
                for (int i = 0; i < lagoon.Count; i++)
                {
                    centre += new Vector2((float)lagoon.X[i], (float)lagoon.Z[i]);
                }

                centre /= lagoon.Count;
                for (int i = 0; i < lagoon.Count - 1; i += 20)
                {
                    var p = new Vector2((float)lagoon.X[i], (float)lagoon.Z[i]);
                    Vector2 inward = centre - p;
                    float length = inward.magnitude;
                    points.Add(length > LagoonShoreM * 2f ? p + inward / length * LagoonShoreM : p);
                }
            }

            basin = points.ToArray();
            basinBox = Bounds(basin);
        }

        /// <summary>The lagoon's water edge, a closed polygon (x, z) running the way the lagoon road does.</summary>
        public IReadOnlyList<Vector2> Basin => basin;

        public float BeyondShore(float x, float z, out float cliff)
        {
            int last = Shore.Length - 1;
            if (z <= Shore[0].Z)
            {
                cliff = Shore[0].Cliff;
                return x - Shore[0].X;
            }

            for (int i = 0; i < last; i++)
            {
                if (z <= Shore[i + 1].Z)
                {
                    float t = Mathf.InverseLerp(Shore[i].Z, Shore[i + 1].Z, z);
                    cliff = Mathf.Lerp(Shore[i].Cliff, Shore[i + 1].Cliff, t);
                    return x - Mathf.Lerp(Shore[i].X, Shore[i + 1].X, t);
                }
            }

            cliff = Shore[last].Cliff;
            return x - Shore[last].X;
        }

        public float HillScale(float x, float z)
        {
            float scale = 1f;
            foreach ((float fx, float fz, float flat, float fade) in Flats)
            {
                float d = Mathf.Sqrt((x - fx) * (x - fx) + (z - fz) * (z - fz));
                scale = Mathf.Min(scale, Mathf.Lerp(0.08f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flat, flat + fade, d))));
            }

            float outside = Mathf.Max(Mathf.Max(MarshWest - x, x - MarshEast), Mathf.Max(MarshSouth - z, z - MarshNorth));
            scale = Mathf.Min(scale, Mathf.Lerp(0f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, MarshFadeM, outside))));
            return scale;
        }

        public bool InBasin(float x, float z, out float waterY, out float insideM)
        {
            waterY = LagoonWaterY;
            insideM = 0f;
            if (basin.Length < 3 || !basinBox.Contains(new Vector2(x, z)) || !Inside(basin, x, z))
            {
                return false;
            }

            insideM = Mathf.Sqrt(EdgeDistanceSquared(basin, x, z));
            return true;
        }

        /// <summary>W1 has no landforms of its own beyond the shore, the flats and the lagoon.</summary>
        public float Relief(float x, float z, float land, float hills, float distanceToRouteM, Vector3 nearestRoad)
        {
            return land;
        }

        public float MountainScale(float x, float z)
        {
            return 1f;
        }

        public int MeshCover(float x, float z)
        {
            return 0;
        }

        /// <summary>True when (x, z) lies on the rice-field land: inside the flat box, outside the lagoon.</summary>
        public bool IsMarshLand(float x, float z)
        {
            return x > MarshWest && x < MarshEast && z > MarshSouth && z < MarshNorth && !InBasin(x, z, out _, out _);
        }

        private static bool Inside(Vector2[] polygon, float x, float z)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[j];
                if ((a.y > z) != (b.y > z) && x < (b.x - a.x) * (z - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        private static float EdgeDistanceSquared(Vector2[] polygon, float x, float z)
        {
            float best = float.MaxValue;
            var p = new Vector2(x, z);
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                Vector2 a = polygon[j];
                Vector2 ab = polygon[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                best = Mathf.Min(best, (a + ab * t - p).sqrMagnitude);
            }

            return best;
        }

        private static Rect Bounds(Vector2[] points)
        {
            if (points.Length == 0)
            {
                return Rect.zero;
            }

            Vector2 min = points[0];
            Vector2 max = points[0];
            foreach (Vector2 p in points)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
