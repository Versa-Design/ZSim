#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Unity.App;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Builds the demo world from a <see cref="RouteTrack"/> with nothing but generated meshes: the road ribbon,
    /// its edge lines and centre dashes, one ground mesh (a rolling land that follows the road, a beach and the sea
    /// bed on the sea side, distant mountains on the land side) and the sea plane. Placeholder for the authored
    /// worlds; runs once at scene start (a 2 km route builds in well under a second).
    /// </summary>
    /// <summary>
    /// What a hand-laid world adds to the generated height field: its own shoreline (with cliffs where the beach is
    /// narrow), basins of still water such as a lagoon, and how much of the rolling hills each place gets (none on rice fields).
    /// </summary>
    public interface IGroundOverlay
    {
        /// <summary>Signed horizontal distance past the shoreline towards the sea (negative on land) and how cliff-like the coast is there (0 to 1).</summary>
        float BeyondShore(float x, float z, out float cliff);

        /// <summary>0 to 1: the share of the rolling hills a place gets.</summary>
        float HillScale(float x, float z);

        /// <summary>True inside a basin: its water level and how far inside its edge the point is, in metres.</summary>
        bool InBasin(float x, float z, out float waterY, out float insideM);

        /// <summary>
        /// The world's own landforms (valley floors, massifs, river beds) on the land the roads give: <paramref name="land"/> is
        /// the height from the roads with <paramref name="hills"/> (the rolling hills already in it) at
        /// <paramref name="distanceToRouteM"/> from the nearest road sample, which is <paramref name="nearestRoad"/>, before the far
        /// mountains. Return <paramref name="land"/> to keep it.
        /// </summary>
        float Relief(float x, float z, float land, float hills, float distanceToRouteM, Vector3 nearestRoad);

        /// <summary>0 to 1: the share of the far mountains a place gets (0 in a valley that runs out through them).</summary>
        float MountainScale(float x, float z);

        /// <summary>
        /// Where the world draws its own fine ground (a river channel) instead of the coarse ground meshes (far grid and road
        /// strips): 0 not covered, 1 covered by the world's own ground, 2 its core (a river bed) that no coarse triangle may span.
        /// A coarse triangle is left out when one of its corners is in a core or all three are covered.
        /// </summary>
        int MeshCover(float x, float z);
    }

    public static class RoadRibbonBuilder
    {
        public const float MarkingHeightM = 0.015f;
        public const float EdgeLineWidthM = 0.12f;
        public const float EdgeLineInsetM = 0.25f;
        public const float CentreDashLengthM = 3f;
        public const float CentreDashGapM = 6f;
        public const float CentreDashWidthM = 0.12f;

        /// <summary>Where the land ends: route centre and radius, the direction of the sea, the shoreline distance, the sea level, the size of the ground.</summary>
        public readonly struct GroundShape
        {
            public GroundShape(IReadOnlyList<RouteSample> samples, Bounds routeBounds, Vector2 seaDirection, float seaLevelY, int seed, RouteWorldTheme theme = RouteWorldTheme.Coast, IGroundOverlay? overlay = null)
            {
                Theme = theme;
                Overlay = overlay;
                HillAmplitudeM = theme == RouteWorldTheme.Mountain ? 42f : theme == RouteWorldTheme.City ? 2.5f : 16f;
                MountainHeightM = theme == RouteWorldTheme.Mountain ? 420f : theme == RouteWorldTheme.City ? 0f : 260f;
                MountainStartM = theme == RouteWorldTheme.Mountain ? 140f : 350f;
                MountainRiseM = theme == RouteWorldTheme.Mountain ? 500f : 700f;
                HasCoast = theme == RouteWorldTheme.Coast;
                Centre = routeBounds.center;
                SeaDirection = seaDirection.sqrMagnitude > 1e-6f ? seaDirection.normalized : Vector2.right;
                float radius = 0f;
                float reach = float.MinValue;
                for (int i = 0; i < samples.Count; i++)
                {
                    float px = (float)samples[i].X - Centre.x;
                    float pz = (float)samples[i].Z - Centre.z;
                    radius = Mathf.Max(radius, Mathf.Sqrt(px * px + pz * pz));
                    reach = Mathf.Max(reach, px * SeaDirection.x + pz * SeaDirection.y);
                }

                RouteRadiusM = radius;
                SeaReachM = reach + 150f;
                HalfSizeM = radius + 1400f;
                SeaLevelY = seaLevelY;
                NoiseOffset = (seed % 977) * 0.013f;

                // Spatial index of the samples (280 m cells, CSR layout) so the height field visits only nearby samples on long routes.
                IndexCellM = 280f;
                IndexOrigin = new Vector2(routeBounds.min.x - 900f, routeBounds.min.z - 900f);
                IndexCols = Mathf.Max(1, Mathf.CeilToInt((routeBounds.size.x + 1800f) / IndexCellM));
                IndexRows = Mathf.Max(1, Mathf.CeilToInt((routeBounds.size.z + 1800f) / IndexCellM));
                var cellOf = new int[samples.Count];
                IndexStart = new int[IndexCols * IndexRows + 1];
                for (int i = 0; i < samples.Count; i++)
                {
                    int cx = Mathf.Clamp((int)(((float)samples[i].X - IndexOrigin.x) / IndexCellM), 0, IndexCols - 1);
                    int cz = Mathf.Clamp((int)(((float)samples[i].Z - IndexOrigin.y) / IndexCellM), 0, IndexRows - 1);
                    cellOf[i] = cz * IndexCols + cx;
                    IndexStart[cellOf[i] + 1]++;
                }

                for (int c = 0; c < IndexCols * IndexRows; c++)
                {
                    IndexStart[c + 1] += IndexStart[c];
                }

                IndexItems = new int[samples.Count];
                var cursor = new int[IndexCols * IndexRows];
                for (int i = 0; i < samples.Count; i++)
                {
                    int cell = cellOf[i];
                    IndexItems[IndexStart[cell] + cursor[cell]] = i;
                    cursor[cell]++;
                }

                int coarseStep = Mathf.Max(1, samples.Count / 150);
                CoarseItems = new int[(samples.Count + coarseStep - 1) / coarseStep];
                for (int i = 0, k = 0; i < samples.Count; i += coarseStep, k++)
                {
                    CoarseItems[k] = i;
                }
            }

            public float IndexCellM { get; }
            public Vector2 IndexOrigin { get; }
            public int IndexCols { get; }
            public int IndexRows { get; }
            public int[] IndexStart { get; }
            public int[] IndexItems { get; }
            /// <summary>Every ~150th sample, for the nearest-sample fallback far from the route.</summary>
            public int[] CoarseItems { get; }
            /// <summary>Routes longer than about 1.6 km across get a road-following terrain strip plus a coarse far grid.</summary>
            public bool IsLongRoute => RouteRadiusM > 800f;

            public Vector3 Centre { get; }
            public Vector2 SeaDirection { get; }
            /// <summary>Farthest route point from the centre.</summary>
            public float RouteRadiusM { get; }
            /// <summary>Nominal distance from the centre to the shoreline, along the sea direction.</summary>
            public float SeaReachM { get; }
            /// <summary>Half the side of the square ground mesh.</summary>
            public float HalfSizeM { get; }
            public float SeaLevelY { get; }
            public float NoiseOffset { get; }
            public RouteWorldTheme Theme { get; }
            /// <summary>Height of the rolling hills beside the road.</summary>
            public float HillAmplitudeM { get; }
            public float MountainHeightM { get; }
            /// <summary>Distance past the route's radius where the mountains start rising, and over which they rise.</summary>
            public float MountainStartM { get; }
            public float MountainRiseM { get; }
            /// <summary>Whether the sea side drops to a beach and the sea bed.</summary>
            public bool HasCoast { get; }
            /// <summary>The hand-laid world's shoreline, basins and flat land; null for a single generated route.</summary>
            public IGroundOverlay? Overlay { get; }
        }

        /// <summary>Road surface: two vertices per sample, UV v along the distance (one repeat per 10 m).</summary>
        public static Mesh BuildRoad(RouteTrack track)
        {
            IReadOnlyList<RouteSample> samples = track.Samples;
            int n = samples.Count;
            var vertices = new Vector3[n * 2];
            var uvs = new Vector2[n * 2];
            var triangles = new int[(n - 1) * 6];
            for (int i = 0; i < n; i++)
            {
                RouteSample sample = samples[i];
                Vector3 centre = ToUnity(sample);
                Vector3 right = RightAt(samples, i);
                float half = (float)sample.WidthM * 0.5f;
                vertices[i * 2] = centre - right * half;
                vertices[i * 2 + 1] = centre + right * half;
                float v = (float)(sample.S / 10.0);
                uvs[i * 2] = new Vector2(0f, v);
                uvs[i * 2 + 1] = new Vector2(1f, v);
            }

            for (int i = 0; i < n - 1; i++)
            {
                int a = i * 2;
                int t = i * 6;
                triangles[t] = a;
                triangles[t + 1] = a + 2;
                triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1;
                triangles[t + 4] = a + 2;
                triangles[t + 5] = a + 3;
            }

            return Finish("Road", vertices, uvs, triangles);
        }

        /// <summary>
        /// True inside one of <paramref name="clear"/> (x, z and radius in x, y, z): where roads meet at a place their
        /// markings stop, so the lines of two roads never cross.
        /// </summary>
        private static bool InClearZone(IReadOnlyList<Vector3>? clear, float x, float z)
        {
            if (clear == null)
            {
                return false;
            }

            for (int i = 0; i < clear.Count; i++)
            {
                float dx = x - clear[i].x;
                float dz = z - clear[i].y;
                if (dx * dx + dz * dz < clear[i].z * clear[i].z)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The two continuous edge lines, as one mesh; none inside <paramref name="clear"/> (see <see cref="InClearZone"/>).</summary>
        public static Mesh BuildEdgeLines(RouteTrack track, IReadOnlyList<Vector3>? clear = null)
        {
            IReadOnlyList<RouteSample> samples = track.Samples;
            int n = samples.Count;
            var vertices = new Vector3[n * 4];
            var uvs = new Vector2[n * 4];
            var triangles = new int[(n - 1) * 12];
            for (int i = 0; i < n; i++)
            {
                RouteSample sample = samples[i];
                Vector3 centre = ToUnity(sample) + Vector3.up * MarkingHeightM;
                Vector3 right = RightAt(samples, i);
                float half = (float)sample.WidthM * 0.5f;
                float outer = half - EdgeLineInsetM;
                float inner = outer - EdgeLineWidthM;
                vertices[i * 4] = centre - right * outer;
                vertices[i * 4 + 1] = centre - right * inner;
                vertices[i * 4 + 2] = centre + right * inner;
                vertices[i * 4 + 3] = centre + right * outer;
                for (int k = 0; k < 4; k++)
                {
                    uvs[i * 4 + k] = new Vector2(k * 0.33f, (float)(sample.S / 10.0));
                }
            }

            int kept = 0;
            for (int i = 0; i < n - 1; i++)
            {
                if (InClearZone(clear, (float)samples[i].X, (float)samples[i].Z) || InClearZone(clear, (float)samples[i + 1].X, (float)samples[i + 1].Z))
                {
                    continue;
                }

                int a = i * 4;
                int t = kept++ * 12;
                triangles[t] = a;
                triangles[t + 1] = a + 4;
                triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1;
                triangles[t + 4] = a + 4;
                triangles[t + 5] = a + 5;
                triangles[t + 6] = a + 2;
                triangles[t + 7] = a + 6;
                triangles[t + 8] = a + 3;
                triangles[t + 9] = a + 3;
                triangles[t + 10] = a + 6;
                triangles[t + 11] = a + 7;
            }

            if (kept < n - 1)
            {
                Array.Resize(ref triangles, kept * 12);
            }

            return Finish("EdgeLines", vertices, uvs, triangles);
        }

        /// <summary>Dashed centre line: one quad every dash period along the route; none inside <paramref name="clear"/>.</summary>
        public static Mesh BuildCentreDashes(RouteTrack track, IReadOnlyList<Vector3>? clear = null)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            double period = CentreDashLengthM + CentreDashGapM;
            float half = CentreDashWidthM * 0.5f;
            for (double s0 = track.FirstS; s0 + CentreDashLengthM <= track.LastS; s0 += period)
            {
                RoutePose a = track.PoseAt(s0);
                RoutePose b = track.PoseAt(s0 + CentreDashLengthM);
                if (InClearZone(clear, (float)a.X, (float)a.Z) || InClearZone(clear, (float)b.X, (float)b.Z))
                {
                    continue;
                }

                Vector3 pa = ToUnity(a) + Vector3.up * MarkingHeightM;
                Vector3 pb = ToUnity(b) + Vector3.up * MarkingHeightM;
                Vector3 ra = RightOf(a);
                Vector3 rb = RightOf(b);
                int baseIndex = vertices.Count;
                vertices.Add(pa - ra * half);
                vertices.Add(pa + ra * half);
                vertices.Add(pb - rb * half);
                vertices.Add(pb + rb * half);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f));
                triangles.Add(baseIndex);
                triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex + 1);
                triangles.Add(baseIndex + 1);
                triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex + 3);
            }

            return Finish("CentreDashes", vertices.ToArray(), uvs.ToArray(), triangles.ToArray());
        }

        /// <summary>
        /// Height of the ground at a point: the road beside the ribbon, rolling hills away from it, mountains rising
        /// from 350 m past the route on the land side, and on the sea side a flat beach that dips under the sea
        /// plane beyond a wavy shoreline.
        /// </summary>
        public static float GroundHeight(IReadOnlyList<RouteSample> samples, float x, float z, in GroundShape shape)
        {
            return GroundHeight(samples, x, z, in shape, out _);
        }

        /// <summary>The height field, also reporting the horizontal distance to the nearest route sample.</summary>
        public static float GroundHeight(IReadOnlyList<RouteSample> samples, float x, float z, in GroundShape shape, out float distanceToRouteM)
        {
            return GroundHeight(samples, x, z, in shape, out distanceToRouteM, out _);
        }

        /// <summary>The height field, also reporting the distance to the nearest route sample and that sample's height.</summary>
        public static float GroundHeight(IReadOnlyList<RouteSample> samples, float x, float z, in GroundShape shape, out float distanceToRouteM, out float nearestRoadY)
        {
            const float sigma = 70f;
            float weightSum = 0f;
            float heightSum = 0f;
            float nearestD2 = float.MaxValue;
            float nearestY = 0f;
            float nearestX = x;
            float nearestZ = z;
            int cx = Mathf.Clamp((int)((x - shape.IndexOrigin.x) / shape.IndexCellM), 0, shape.IndexCols - 1);
            int cz = Mathf.Clamp((int)((z - shape.IndexOrigin.y) / shape.IndexCellM), 0, shape.IndexRows - 1);
            for (int gz = Mathf.Max(0, cz - 1); gz <= Mathf.Min(shape.IndexRows - 1, cz + 1); gz++)
            {
                for (int gx = Mathf.Max(0, cx - 1); gx <= Mathf.Min(shape.IndexCols - 1, cx + 1); gx++)
                {
                    int cell = gz * shape.IndexCols + gx;
                    for (int k = shape.IndexStart[cell]; k < shape.IndexStart[cell + 1]; k++)
                    {
                        RouteSample sample = samples[shape.IndexItems[k]];
                        float dx = x - (float)sample.X;
                        float dz = z - (float)sample.Z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < nearestD2)
                        {
                            nearestD2 = d2;
                            nearestY = (float)sample.Y;
                            nearestX = (float)sample.X;
                            nearestZ = (float)sample.Z;
                        }

                        if (d2 < 4f * sigma * 4f * sigma)
                        {
                            float w = Mathf.Exp(-d2 / (2f * sigma * sigma));
                            weightSum += w;
                            heightSum += w * (float)sample.Y;
                        }
                    }
                }
            }

            if (nearestD2 == float.MaxValue)
            {
                // Nothing within the neighbouring cells: the far terrain follows the nearest of a coarse sample set.
                foreach (int i in shape.CoarseItems)
                {
                    RouteSample sample = samples[i];
                    float dx = x - (float)sample.X;
                    float dz = z - (float)sample.Z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < nearestD2)
                    {
                        nearestD2 = d2;
                        nearestY = (float)sample.Y;
                        nearestX = (float)sample.X;
                        nearestZ = (float)sample.Z;
                    }
                }
            }

            float smooth = weightSum > 1e-6f ? heightSum / weightSum : nearestY;
            float d = Mathf.Sqrt(nearestD2);
            distanceToRouteM = d;
            nearestRoadY = nearestY;
            float o = shape.NoiseOffset;
            float hills = (Mathf.PerlinNoise(x * 0.0045f + 3.7f + o, z * 0.0045f + 9.1f) - 0.5f) * 2f * shape.HillAmplitudeM
                + (Mathf.PerlinNoise(x * 0.016f + 11.3f, z * 0.016f + 7.1f + o) - 0.5f) * 2f * (shape.HillAmplitudeM * 0.19f);
            IGroundOverlay? overlay = shape.Overlay;
            if (overlay != null)
            {
                hills *= overlay.HillScale(x, z);
            }

            // Big hills start further from the road so the shoulders stay rideable and the cameras stay out of the ground.
            float hillNear = shape.HillAmplitudeM > 30f ? 60f : 25f;
            float hillFar = shape.HillAmplitudeM > 30f ? 240f : 140f;
            float hillWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hillNear, hillFar, d));
            float away = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 25f, d));
            float land = Mathf.Lerp(nearestY - 0.08f, smooth - 0.6f + hills * hillWeight, away);
            if (overlay != null)
            {
                land = overlay.Relief(x, z, land, hills * hillWeight * away, d, new Vector3(nearestX, nearestY, nearestZ));
            }

            // Mountains on the land side, rising with the distance from the route centre.
            float px = x - shape.Centre.x;
            float pz = z - shape.Centre.z;
            float r = Mathf.Sqrt(px * px + pz * pz);
            float seaward = r > 1f ? (px * shape.SeaDirection.x + pz * shape.SeaDirection.y) / r : 0f;
            float landward = shape.HasCoast ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0f, seaward)) : 1f;
            float ramp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(shape.RouteRadiusM + shape.MountainStartM, shape.RouteRadiusM + shape.MountainStartM + shape.MountainRiseM, r));
            if (overlay != null && ramp > 0f)
            {
                ramp *= overlay.MountainScale(x, z);
            }

            if (ramp > 0f && landward > 0f && shape.MountainHeightM > 0f)
            {
                float m1 = Mathf.PerlinNoise(x * 0.0011f + o, z * 0.0011f + o * 1.7f);
                float m2 = Mathf.PerlinNoise(x * 0.0045f + 3.1f + o, z * 0.0045f + 17.3f);
                float m3 = Mathf.PerlinNoise(x * 0.012f + 41f, z * 0.012f + 5f + o);
                land += ((0.3f + 0.7f * m1) * shape.MountainHeightM + m2 * shape.MountainHeightM * 0.17f + m3 * 12f) * ramp * landward;
            }

            if (overlay != null)
            {
                return OverlayCoast(x, z, Mathf.Max(land, shape.SeaLevelY + 0.6f), in shape, overlay);
            }

            if (!shape.HasCoast)
            {
                return land;
            }

            // The coast: a low beach before a wavy shoreline, the sea bed beyond it.
            float along = px * -shape.SeaDirection.y + pz * shape.SeaDirection.x;
            float shore = shape.SeaReachM + (Mathf.PerlinNoise(along * 0.0025f + 7.7f + o, 0.37f) - 0.5f) * 60f;
            float beyond = px * shape.SeaDirection.x + pz * shape.SeaDirection.y - shore;
            float beach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-110f, -30f, beyond));
            float beachY = shape.SeaLevelY + 1.2f + (Mathf.PerlinNoise(x * 0.03f + o, z * 0.03f) - 0.5f) * 0.6f;
            float low = Mathf.Lerp(land, beachY, beach);
            float under = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-30f, 50f, beyond));
            return Mathf.Lerp(low, shape.SeaLevelY - 3f, under);
        }

        /// <summary>The hand-laid coast: a beach (or, where <c>cliff</c> is 1, a short drop) before the shoreline, the sea bed beyond, and the basins.</summary>
        private static float OverlayCoast(float x, float z, float land, in GroundShape shape, IGroundOverlay overlay)
        {
            float o = shape.NoiseOffset;
            float beyond = overlay.BeyondShore(x, z, out float cliff) + (Mathf.PerlinNoise(z * 0.0025f + 7.7f + o, 0.37f) - 0.5f) * Mathf.Lerp(50f, 12f, cliff);
            float beach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Lerp(-110f, -26f, cliff), Mathf.Lerp(-30f, -4f, cliff), beyond));
            float beachY = Mathf.Lerp(shape.SeaLevelY + 1.2f + (Mathf.PerlinNoise(x * 0.03f + o, z * 0.03f) - 0.5f) * 0.6f, shape.SeaLevelY - 2.5f, cliff);
            float low = Mathf.Lerp(land, beachY, beach);
            float under = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Lerp(-30f, -4f, cliff), Mathf.Lerp(50f, 18f, cliff), beyond));
            float y = Mathf.Lerp(low, shape.SeaLevelY - 3f, under);
            if (overlay.InBasin(x, z, out float waterY, out float inside))
            {
                y = Mathf.Lerp(y, waterY - 1.4f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 22f, inside)));
            }

            return y;
        }

        /// <summary>
        /// One square ground mesh of cells × cells quads centred on the route, denser near the centre (vertex
        /// spacing grows with the 1.8th power of the distance), heights from <see cref="GroundHeight"/>.
        /// </summary>
        public static Mesh BuildGround(IReadOnlyList<RouteSample> samples, in GroundShape shape, int cells = 220, bool underStrip = false)
        {
            var grid = new GroundGrid(cells, shape.Overlay != null);
            GroundRows(samples, in shape, grid, underStrip, 0, grid.Verts);
            return grid.Finish();
        }

        /// <summary>Rows of the far ground computed between two frames of a stepped build.</summary>
        public const int GroundRowsPerStep = 16;

        /// <summary>Rows of a ground strip computed between two frames of a stepped build.</summary>
        public const int StripRowsPerStep = 64;

        /// <summary>A mesh made by a stepped build, set when its steps are done.</summary>
        public sealed class MeshSlot
        {
            public Mesh? Mesh;
        }

        /// <summary>
        /// <see cref="BuildGround"/> in steps: yields its share done (a float, 0 to 1) every
        /// <see cref="GroundRowsPerStep"/> rows and puts the mesh, the same as <see cref="BuildGround"/>'s, into <paramref name="slot"/>.
        /// </summary>
        public static IEnumerator BuildGroundSteps(IReadOnlyList<RouteSample> samples, GroundShape shape, int cells, bool underStrip, MeshSlot slot)
        {
            var grid = new GroundGrid(cells, shape.Overlay != null);
            for (int from = 0; from < grid.Verts; from += GroundRowsPerStep)
            {
                int to = Math.Min(grid.Verts, from + GroundRowsPerStep);
                GroundRows(samples, in shape, grid, underStrip, from, to);
                yield return to / (float)grid.Verts;
            }

            slot.Mesh = grid.Finish();
        }

        /// <summary>The far ground's vertices while they are computed.</summary>
        private sealed class GroundGrid
        {
            public readonly int Cells;
            public readonly int Verts;
            public readonly Vector3[] Vertices;
            public readonly Vector2[] Uvs;
            public readonly byte[]? Cover;

            public GroundGrid(int cells, bool covered)
            {
                Cells = cells;
                Verts = cells + 1;
                Vertices = new Vector3[Verts * Verts];
                Uvs = new Vector2[Verts * Verts];
                Cover = covered ? new byte[Verts * Verts] : null;
            }

            public Mesh Finish()
            {
                var triangles = new List<int>(Cells * Cells * 6);
                for (int iz = 0; iz < Cells; iz++)
                {
                    for (int ix = 0; ix < Cells; ix++)
                    {
                        int a = iz * Verts + ix;
                        AddTriangle(triangles, Cover, a, a + Verts, a + 1);
                        AddTriangle(triangles, Cover, a + 1, a + Verts, a + Verts + 1);
                    }
                }

                return RoadRibbonBuilder.Finish("Ground", Vertices, Uvs, triangles.ToArray());
            }
        }

        /// <summary>The far ground's rows <paramref name="fromRow"/> to <paramref name="toRow"/> (exclusive).</summary>
        private static void GroundRows(IReadOnlyList<RouteSample> samples, in GroundShape shape, GroundGrid grid, bool underStrip, int fromRow, int toRow)
        {
            int cells = grid.Cells;
            int verts = grid.Verts;
            Vector3[] vertices = grid.Vertices;
            Vector2[] uvs = grid.Uvs;
            byte[]? cover = grid.Cover;
            for (int iz = fromRow; iz < toRow; iz++)
            {
                float z = Graded(iz / (float)cells * 2f - 1f, shape.Centre.z, shape.HalfSizeM);
                for (int ix = 0; ix < verts; ix++)
                {
                    float x = Graded(ix / (float)cells * 2f - 1f, shape.Centre.x, shape.HalfSizeM);
                    float y = GroundHeight(samples, x, z, in shape, out float distance);
                    if (underStrip)
                    {
                        // The coarse far grid stays under the road-following strip within its width.
                        // Deeper close to the road: between stacked hairpins the smoothed height sits well above the lower leg.
                        float deep = Mathf.Lerp(60f, 12f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 220f, distance)));
                        y -= deep * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(330f, 520f, distance)));
                    }

                    if (cover != null)
                    {
                        cover[iz * verts + ix] = (byte)shape.Overlay!.MeshCover(x, z);
                    }

                    vertices[iz * verts + ix] = new Vector3(x, y, z);
                    uvs[iz * verts + ix] = new Vector2(x / 18f, z / 18f);
                }
            }
        }

        /// <summary>A nearer road this much higher or lower than a strip's own road is another leg (a hairpin), not a fork.</summary>
        private const float HairpinLegHeightM = 4f;

        // The columns at 1.2 m lie under the asphalt of every road (5.5 m and wider), so the strip's triangles across the road
        // stay under it at a sag. Between two legs of a hairpin stack D apart, each strip keeps the
        // true height out to about 0.625 D (further out it sinks under the other leg), so a column lies between D / 2 and that
        // for every D from 25 to 170 m (20, 32, 50, 75 added): one of the two strips has a cell at the true height at the
        // middle, where before both ended in cells sloping down to sunk vertices and left a trench.
        private static readonly float[] StripLateralM =
        {
            -330f, -250f, -180f, -130f, -90f, -75f, -60f, -50f, -40f, -32f, -25f, -20f, -15f, -8f, -3.6f, -1.2f,
            1.2f, 3.6f, 8f, 15f, 20f, 25f, 32f, 40f, 50f, 60f, 75f, 90f, 130f, 180f, 250f, 330f,
        };

        /// <summary>On the inside of a bend the strip reaches this fraction of the bend's radius.</summary>
        private const float InsideOfABend = 1f;

        /// <summary>
        /// The bend at sample <paramref name="i"/> over the 12 m or so either side: the side of its inside along
        /// <paramref name="right"/> (+1 or -1; 0 on a straight) and its radius, m (infinite on a straight).
        /// </summary>
        private static float BendAt(IReadOnlyList<RouteSample> samples, int i, Vector3 right, out float radius)
        {
            radius = float.PositiveInfinity;
            int a = Mathf.Max(0, i - 3);
            int b = Mathf.Min(samples.Count - 1, i + 3);
            if (a == i || b == i)
            {
                return 0f;
            }

            var d1 = new Vector2((float)(samples[i].X - samples[a].X), (float)(samples[i].Z - samples[a].Z));
            var d2 = new Vector2((float)(samples[b].X - samples[i].X), (float)(samples[b].Z - samples[i].Z));
            float l1 = d1.magnitude;
            float l2 = d2.magnitude;
            if (l1 < 0.1f || l2 < 0.1f)
            {
                return 0f;
            }

            float angle = Vector2.Angle(d1, d2) * Mathf.Deg2Rad;
            if (angle < 1e-3f)
            {
                return 0f;
            }

            radius = 0.5f * (l1 + l2) / angle;
            Vector2 towards = d2 / l2 - d1 / l1;
            return Mathf.Sign(towards.x * right.x + towards.y * right.z);
        }

        /// <summary>The strip's vertices on the asphalt, and those it sinks under another road, lie this far under it, m.</summary>
        public const float UnderRoadM = 0.3f;

        /// <summary>Within this of a fork plate the roads meet at one height and the strips keep the gentle rule, m.</summary>
        public const float ForkPlateReachM = 15f;

        /// <summary>
        /// A terrain strip that follows the road: one cross-section every other sample, heights from
        /// <see cref="GroundHeight"/> at graded lateral offsets out to 330 m, so long routes keep a fine ground where
        /// it matters. Used with the far grid lowered beneath it.
        /// </summary>
        public static Mesh BuildGroundStrip(IReadOnlyList<RouteSample> samples, in GroundShape shape, int sampleStep = 2)
        {
            return BuildGroundStrip(samples, samples, in shape, sampleStep);
        }

        /// <summary>
        /// The strip along one road (<paramref name="rowSamples"/>, in order) with heights from the samples of every road of the
        /// world (<paramref name="samples"/>, the ones <paramref name="shape"/> indexes), so the strips of a road network meet.
        /// </summary>
        public static Mesh BuildGroundStrip(IReadOnlyList<RouteSample> rowSamples, IReadOnlyList<RouteSample> samples, in GroundShape shape, int sampleStep = 2, bool network = false, IReadOnlyList<Vector3>? forkPlates = null)
        {
            var strip = new StripGrid(rowSamples, sampleStep, shape.Overlay != null);
            StripRows(strip, samples, in shape, network, forkPlates, 0, strip.Rows.Count);
            return FinishStrip(strip, samples, in shape, network, forkPlates);
        }

        /// <summary>
        /// <see cref="BuildGroundStrip(IReadOnlyList{RouteSample}, IReadOnlyList{RouteSample}, in GroundShape, int, bool, IReadOnlyList{Vector3})"/>
        /// in steps: yields its share done (0 to 1) every <see cref="StripRowsPerStep"/> rows and puts the same mesh
        /// into <paramref name="slot"/>.
        /// </summary>
        public static IEnumerator BuildGroundStripSteps(IReadOnlyList<RouteSample> rowSamples, IReadOnlyList<RouteSample> samples, GroundShape shape, int sampleStep, bool network, IReadOnlyList<Vector3>? forkPlates, MeshSlot slot)
        {
            var strip = new StripGrid(rowSamples, sampleStep, shape.Overlay != null);
            int count = strip.Rows.Count;
            for (int from = 0; from < count; from += StripRowsPerStep)
            {
                int to = Math.Min(count, from + StripRowsPerStep);
                StripRows(strip, samples, in shape, network, forkPlates, from, to);
                yield return to / (float)count;
            }

            slot.Mesh = FinishStrip(strip, samples, in shape, network, forkPlates);
        }

        /// <summary>A ground strip's rows and vertices while they are computed.</summary>
        private sealed class StripGrid
        {
            public readonly IReadOnlyList<RouteSample> RowSamples;
            public readonly List<int> Rows = new List<int>();
            public readonly Vector3[] Vertices;
            public readonly Vector2[] Uvs;
            public readonly byte[]? Cover;

            public StripGrid(IReadOnlyList<RouteSample> rowSamples, int sampleStep, bool covered)
            {
                RowSamples = rowSamples;
                int n = rowSamples.Count;
                for (int i = 0; i < n; i += sampleStep)
                {
                    Rows.Add(i);
                }

                if (Rows[Rows.Count - 1] != n - 1)
                {
                    Rows.Add(n - 1);
                }

                int across = StripLateralM.Length;
                Vertices = new Vector3[Rows.Count * across];
                Uvs = new Vector2[Rows.Count * across];
                Cover = covered ? new byte[Rows.Count * across] : null;
            }
        }

        /// <summary>A strip's rows <paramref name="fromRow"/> to <paramref name="toRow"/> (exclusive).</summary>
        private static void StripRows(StripGrid strip, IReadOnlyList<RouteSample> samples, in GroundShape shape, bool network, IReadOnlyList<Vector3>? forkPlates, int fromRow, int toRow)
        {
            IReadOnlyList<RouteSample> rowSamples = strip.RowSamples;
            List<int> rows = strip.Rows;
            Vector3[] vertices = strip.Vertices;
            Vector2[] uvs = strip.Uvs;
            byte[]? cover = strip.Cover;
            int across = StripLateralM.Length;
            for (int r = fromRow; r < toRow; r++)
            {
                int i = rows[r];
                Vector3 centre = ToUnity(rowSamples[i]);
                Vector3 right = RightAt(rowSamples, i);
                float half = (float)rowSamples[i].WidthM * 0.5f;
                float inside = BendAt(rowSamples, i, right, out float radius);
                for (int j = 0; j < across; j++)
                {
                    // On the inside of a bend the strip stops at its centre (its radius); further in, its rows would
                    // cross and fold back over the ground the rows before and after the bend lay. (0.8 of the radius, as planned,
                    // left a hole around the centre of a hairpin: the rows just past the bend reach through the centre only.)
                    float lateral = StripLateralM[j];
                    if (lateral * inside > 0f && Mathf.Abs(lateral) > InsideOfABend * radius)
                    {
                        lateral = Mathf.Sign(lateral) * Mathf.Max(InsideOfABend * radius, half + 1f);
                    }

                    Vector3 p = StripVertex(samples, in shape, centre + right * lateral, Mathf.Abs(lateral), centre.y, half, network, forkPlates);
                    if (cover != null)
                    {
                        cover[r * across + j] = (byte)shape.Overlay!.MeshCover(p.x, p.z);
                    }

                    vertices[r * across + j] = p;
                    uvs[r * across + j] = new Vector2(p.x / 18f, p.z / 18f);
                }
            }
        }

        /// <summary>A strip's triangles and, in a road network, the caps at its ends.</summary>
        private static Mesh FinishStrip(StripGrid strip, IReadOnlyList<RouteSample> samples, in GroundShape shape, bool network, IReadOnlyList<Vector3>? forkPlates)
        {
            IReadOnlyList<RouteSample> rowSamples = strip.RowSamples;
            List<int> rows = strip.Rows;
            Vector3[] vertices = strip.Vertices;
            Vector2[] uvs = strip.Uvs;
            byte[]? cover = strip.Cover;
            int n = rowSamples.Count;
            int across = StripLateralM.Length;
            var triangles = new List<int>((rows.Count - 1) * (across - 1) * 6);
            for (int r = 0; r < rows.Count - 1; r++)
            {
                for (int j = 0; j < across - 1; j++)
                {
                    int a = r * across + j;
                    AddTriangle(triangles, cover, a, a + across, a + 1);
                    AddTriangle(triangles, cover, a + 1, a + across, a + across + 1);
                }
            }

            if (!network || n < 2)
            {
                return Finish("GroundStrip", vertices, uvs, triangles.ToArray());
            }

            // A strip ends square where its road ends at a place, so on the outside of a turn from one road into
            // the next a wedge of the valley had no strip, only the coarse grid sunk under it, seen as a pale hole. Each end
            // gets a fan of half rows turning about the road's end point from the side to straight on, on both sides. A
            // closed loop whose seam runs straight on needs none.
            var capVertices = new List<Vector3>(vertices);
            var capUvs = new List<Vector2>(uvs);
            Vector3 last = ToUnity(rowSamples[n - 1]);
            Vector3 first = ToUnity(rowSamples[0]);
            Vector3 endForward = Vector3.Cross(RightAt(rowSamples, n - 1), Vector3.up);
            Vector3 startForward = Vector3.Cross(RightAt(rowSamples, 0), Vector3.up);
            bool closed = new Vector2(last.x - first.x, last.z - first.z).magnitude < 1f;
            if (!closed || Vector3.Angle(endForward, startForward) > 10f)
            {
                AddCap(capVertices, capUvs, triangles, samples, in shape, last, endForward, (float)rowSamples[n - 1].WidthM * 0.5f, forkPlates);
                AddCap(capVertices, capUvs, triangles, samples, in shape, first, -startForward, (float)rowSamples[0].WidthM * 0.5f, forkPlates);
            }

            return Finish("GroundStrip", capVertices.ToArray(), capUvs.ToArray(), triangles.ToArray());
        }

        /// <summary>Lateral distances of a cap's half rows: the road's end point and the strip's columns on one side.</summary>
        private static readonly float[] CapRadiusM = { 0f, 1.2f, 3.6f, 8f, 15f, 25f, 40f, 60f, 90f, 130f, 180f, 250f, 330f };

        /// <summary>Half rows per quarter of a cap (7.5 degrees apart).</summary>
        private const int CapRows = 12;

        /// <summary>
        /// The fan beyond a strip's end at <paramref name="end"/> going <paramref name="forward"/>: two quarter discs, from
        /// each side round to straight on, with the strip's own height rules. Triangles face up.
        /// </summary>
        private static void AddCap(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, IReadOnlyList<RouteSample> samples, in GroundShape shape, Vector3 end, Vector3 forward, float half, IReadOnlyList<Vector3>? forkPlates)
        {
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            int across = CapRadiusM.Length;
            int baseIndex = vertices.Count;
            var cover = new List<byte>();
            foreach (float side in new[] { 1f, -1f })
            {
                int start = vertices.Count;
                for (int k = 0; k <= CapRows; k++)
                {
                    float angle = k / (float)CapRows * Mathf.PI * 0.5f;
                    Vector3 direction = (right * (side * Mathf.Cos(angle))) + (forward * Mathf.Sin(angle));
                    for (int j = 0; j < across; j++)
                    {
                        Vector3 p = StripVertex(samples, in shape, end + direction * CapRadiusM[j], CapRadiusM[j], end.y, half, true, forkPlates);
                        vertices.Add(p);
                        uvs.Add(new Vector2(p.x / 18f, p.z / 18f));
                        cover.Add(shape.Overlay != null ? (byte)shape.Overlay.MeshCover(p.x, p.z) : (byte)0);
                    }
                }

                for (int k = 0; k < CapRows; k++)
                {
                    for (int j = 1; j < across - 1; j++)
                    {
                        int a = start + k * across + j;
                        AddCapTriangle(vertices, cover, baseIndex, triangles, a, a + across, a + 1);
                        AddCapTriangle(vertices, cover, baseIndex, triangles, a + 1, a + across, a + across + 1);
                    }

                    // The innermost ring: one triangle from the end point.
                    int centre = start + k * across;
                    AddCapTriangle(vertices, cover, baseIndex, triangles, centre, centre + 1, centre + across + 1);
                }
            }
        }

        /// <summary>A cap triangle, wound to face up, unless the world's own ground covers it.</summary>
        private static void AddCapTriangle(List<Vector3> vertices, List<byte> cover, int coverStart, List<int> triangles, int a, int b, int c)
        {
            byte ca = cover[a - coverStart];
            byte cb = cover[b - coverStart];
            byte cc = cover[c - coverStart];
            if (ca == 2 || cb == 2 || cc == 2 || (ca >= 1 && cb >= 1 && cc >= 1))
            {
                return;
            }

            Vector3 pa = vertices[a];
            float turn = ((vertices[b].x - pa.x) * (vertices[c].z - pa.z)) - ((vertices[b].z - pa.z) * (vertices[c].x - pa.x));
            if (Mathf.Abs(turn) < 1e-4f)
            {
                return;
            }

            triangles.Add(a);
            if (turn < 0f)
            {
                // Unity draws the face whose corners turn clockwise seen from above (cross product's y above zero).
                triangles.Add(b);
                triangles.Add(c);
            }
            else
            {
                triangles.Add(c);
                triangles.Add(b);
            }
        }

        /// <summary>
        /// A ground strip's vertex at <paramref name="p"/> (x, z), <paramref name="lateralM"/> from its own road: the ground's
        /// height, under the asphalt of its own road (<paramref name="roadY"/>, <paramref name="half"/> wide each side) and of
        /// any other, and sunk where another leg of the road is nearer.
        /// </summary>
        private static Vector3 StripVertex(IReadOnlyList<RouteSample> samples, in GroundShape shape, Vector3 p, float lateralM, float roadY, float half, bool network, IReadOnlyList<Vector3>? forkPlates)
        {
            p.y = GroundHeight(samples, p.x, p.z, in shape, out float toRoute, out float nearestRoadY);
            if (lateralM <= half)
            {
                // On the row's own asphalt.
                p.y = Mathf.Min(p.y, roadY - UnderRoadM);
            }

            if (toRoute < half)
            {
                // On another road's asphalt (the arms of a fork).
                p.y = Mathf.Min(p.y, nearestRoadY - UnderRoadM);
            }

            // Where another leg of the road (a hairpin above or below, a loop coming back) is nearer than this
            // row's own road, that leg's rows draw the ground: this vertex sinks so it cannot cover their road cut.
            bool otherLegNearer = toRoute < lateralM * 0.6f - 2f;
            if (network)
            {
                // A road network: near a fork the roads meet at one height and their strips overlap at the true
                // height, so only the vertices on or right beside the other road sink, a little, under its ribbon (a
                // deep sink there leaves a trench). Another road at a different height (a hairpin leg above or below)
                // is treated as on a single route: the coarse triangles of this strip would cover its road.
                // Away from the fork plates, a vertex nearer another road at about this road's height goes
                // under that road, however far out: a cell whose corners all stand clear of a road that diverges at a
                // narrow angle used to lie over it.
                if (otherLegNearer && Mathf.Abs(nearestRoadY - roadY) > HairpinLegHeightM)
                {
                    p.y -= 70f;
                }
                else if (otherLegNearer && !NearAny(forkPlates, p, ForkPlateReachM))
                {
                    p.y = Mathf.Min(p.y, nearestRoadY - UnderRoadM);
                }
                else if (toRoute < 9f && lateralM > toRoute + 6f)
                {
                    p.y -= 2.5f;
                }
            }
            else if (otherLegNearer)
            {
                p.y -= 70f;
            }

            return p;
        }

        private static bool NearAny(IReadOnlyList<Vector3>? points, Vector3 p, float reach)
        {
            if (points == null)
            {
                return false;
            }

            for (int i = 0; i < points.Count; i++)
            {
                float dx = points[i].x - p.x;
                float dz = points[i].z - p.z;
                if (dx * dx + dz * dz < reach * reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Adds a ground triangle unless the world's own ground covers it (see <see cref="IGroundOverlay.MeshCover"/>).</summary>
        private static void AddTriangle(List<int> triangles, byte[]? cover, int a, int b, int c)
        {
            if (cover != null && (cover[a] == 2 || cover[b] == 2 || cover[c] == 2 || (cover[a] >= 1 && cover[b] >= 1 && cover[c] >= 1)))
            {
                return;
            }

            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private static float Graded(float u, float centre, float halfSize)
        {
            return centre + Mathf.Sign(u) * Mathf.Pow(Mathf.Abs(u), 1.8f) * halfSize;
        }

        /// <summary>A flat subdivided square for the sea shader's vertex waves.</summary>
        public static Mesh BuildSea(Vector3 centre, float sizeM, float y, int cells = 120)
        {
            int verts = cells + 1;
            var vertices = new Vector3[verts * verts];
            var uvs = new Vector2[verts * verts];
            var triangles = new int[cells * cells * 6];
            for (int iz = 0; iz < verts; iz++)
            {
                for (int ix = 0; ix < verts; ix++)
                {
                    float x = centre.x + (ix / (float)cells - 0.5f) * sizeM;
                    float z = centre.z + (iz / (float)cells - 0.5f) * sizeM;
                    vertices[iz * verts + ix] = new Vector3(x, y, z);
                    uvs[iz * verts + ix] = new Vector2(ix / (float)cells, iz / (float)cells);
                }
            }

            int t = 0;
            for (int iz = 0; iz < cells; iz++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    int a = iz * verts + ix;
                    triangles[t++] = a;
                    triangles[t++] = a + verts;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + verts;
                    triangles[t++] = a + verts + 1;
                }
            }

            Mesh mesh = Finish("Sea", vertices, uvs, triangles);
            mesh.bounds = new Bounds(new Vector3(centre.x, y, centre.z), new Vector3(sizeM, 4f, sizeM));
            return mesh;
        }

        public static Bounds BoundsOf(IReadOnlyList<RouteSample> samples)
        {
            var bounds = new Bounds(ToUnity(samples[0]), Vector3.zero);
            for (int i = 1; i < samples.Count; i++)
            {
                bounds.Encapsulate(ToUnity(samples[i]));
            }

            return bounds;
        }

        /// <summary>Distance from a point to the nearest route sample, in the horizontal plane.</summary>
        public static float DistanceToRoute(IReadOnlyList<RouteSample> samples, float x, float z)
        {
            float best = float.MaxValue;
            for (int i = 0; i < samples.Count; i++)
            {
                float dx = x - (float)samples[i].X;
                float dz = z - (float)samples[i].Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < best)
                {
                    best = d2;
                }
            }

            return Mathf.Sqrt(best);
        }

        public static Vector3 ToUnity(in RouteSample sample)
        {
            return new Vector3((float)sample.X, (float)sample.Y, (float)sample.Z);
        }

        public static Vector3 ToUnity(in RoutePose pose)
        {
            return new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z);
        }

        /// <summary>Unit vector to the right of the direction of travel, in the horizontal plane.</summary>
        public static Vector3 RightOf(in RoutePose pose)
        {
            var forward = new Vector3((float)pose.ForwardX, 0f, (float)pose.ForwardZ);
            if (forward.sqrMagnitude < 1e-8f)
            {
                return Vector3.right;
            }

            return Vector3.Cross(Vector3.up, forward.normalized);
        }

        private static Vector3 RightAt(IReadOnlyList<RouteSample> samples, int i)
        {
            int previous = Math.Max(0, i - 1);
            int next = Math.Min(samples.Count - 1, i + 1);
            Vector3 forward = ToUnity(samples[next]) - ToUnity(samples[previous]);
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-8f)
            {
                return Vector3.right;
            }

            return Vector3.Cross(Vector3.up, forward.normalized);
        }

        private static Mesh Finish(string name, Vector3[] vertices, Vector2[] uvs, int[] triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.indexFormat = vertices.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
