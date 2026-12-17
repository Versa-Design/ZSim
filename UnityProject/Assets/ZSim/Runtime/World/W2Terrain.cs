#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.Demo;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The land of W2 Alta Montaña around its roads (presentation only): a flat valley
    /// floor along the Ríu Mayor with the river's bed cut into it, the massif rising west of the valley between and beyond
    /// the roads (ridges and crags where no road runs), lower hills east of it, the far mountains closing the view except where
    /// the valley runs out north and south, and the mountain lake Llagu la Braña in a bowl on the plateau below the summit, its
    /// water at a fixed level. No sea. Coordinates as the map's: x east, z north, metres.
    /// </summary>
    public sealed class W2Terrain : IGroundOverlay
    {
        /// <summary>The river's course from the head of the valley down past Soto: x, z, and the water level there (a weir by Soto).</summary>
        private static readonly (float X, float Z)[] RiverCourse =
        {
            (650f, 7600f), (560f, 6300f), (470f, 5500f), (450f, 4700f), (390f, 3950f), (360f, 3250f), (380f, 2700f), (330f, 2050f),
            (270f, 1350f), (300f, 650f), (210f, 220f), (140f, -60f), (90f, -650f), (-40f, -1300f), (-260f, -2600f),
        };

        /// <summary>Water level by north coordinate: the river falls about 4 m a kilometre, and 1.5 m at the weir above Soto.</summary>
        private static readonly (float Z, float Y)[] RiverLevel =
        {
            (-2600f, 241.5f), (-1300f, 244.5f), (0f, 247.6f), (WeirZ - 20f, 248.1f), (WeirZ + 10f, 249.6f), (2650f, 258.8f),
            (4700f, 268.5f), (6300f, 286f), (7600f, 296f),
        };

        /// <summary>Where the weir crosses the river, north of the Soto bridge.</summary>
        public const float WeirZ = 350f;

        /// <summary>Half the width of the river's water, metres.</summary>
        public const float RiverHalfWidthM = 9f;

        /// <summary>No coarse ground triangle has a corner within this distance of the river: its bed and banks are the channel's.</summary>
        public const float CoreWithinM = 45f;

        /// <summary>The valley floor is held under the nearest road within this distance of it, m.</summary>
        public const float FloorHoldM = 12f;

        /// <summary>A coarse ground triangle with all three corners within this distance of the river is the channel's too.</summary>
        public const float CoveredWithinM = 130f;

        /// <summary>How far either side of the river its channel ground reaches, metres.</summary>
        public const float ChannelHalfWidthM = 140f;

        private const int RiverSteps = 24;

        /// <summary>How far from a road's centre line the ground stays at the road's height before the hillside begins, metres.</summary>
        private const float HillsideFlatM = 3.6f;
        /// <summary>
        /// Beyond this distance from the river's course only the coarse distance is used: the bed (34 m), the banks (21 m), the
        /// channel ground (140 m) are nearer, and the valley and massif weights are settled by 200 m (one level of 0 or 1).
        /// </summary>
        private const float FarFromRiverM = 200f;
        private const float GridCellM = 50f;
        private const float GridSigmaM = 380f;

        /// <summary>
        /// Another leg of a road (a hairpin above or below) within this distance turns the hillside between the
        /// two into one slope from road to road; it fades out over the next 50 m, m.
        /// </summary>
        public const float OtherLegReachM = 140f;
        private const float LegCellM = 40f;
        private const int LegStep = 2;

        private readonly Vector2[] river;
        private readonly float[] riverY;
        private readonly Vector2[] lake;
        private readonly Rect lakeBox;
        private readonly float[] macro;
        private readonly float[] roadDistance;
        private readonly Vector2 gridOrigin;
        private readonly int gridCols;
        private readonly int gridRows;
        private readonly float[] legX;
        private readonly float[] legY;
        private readonly float[] legZ;
        private readonly float[] legAlong;
        private readonly int[] legLink;
        private readonly int[] legCellStart;
        private readonly int[] legItems;
        private readonly Vector2 legOrigin;
        private readonly int legCols;
        private readonly int legRows;
        private float lastX = float.NaN;
        private float lastZ = float.NaN;
        private float lastDistance;
        private float lastWaterY;
        private float lastSide;

        public W2Terrain(WorldNetwork network)
        {
            river = Dense(RiverCourse, RiverSteps);
            riverY = new float[river.Length];
            for (int i = 0; i < river.Length; i++)
            {
                riverY[i] = LevelAt(river[i].y);
            }

            lake = LakeOutline(network);
            lakeBox = Bounds(lake);

            // The land far from every road: road heights spread smoothly over kilometres (a 50 m grid of Gaussian averages), so
            // no step appears where the nearest road changes.
            var points = new List<Vector3>();
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (LinkGeometry link in network.Links)
            {
                for (int i = 0; i < link.Count; i += 12)
                {
                    var p = new Vector3((float)link.X[i], (float)link.Y[i], (float)link.Z[i]);
                    points.Add(p);
                    minX = Mathf.Min(minX, p.x);
                    maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z);
                    maxZ = Mathf.Max(maxZ, p.z);
                }
            }

            const float margin = 2800f;
            gridOrigin = new Vector2(minX - margin, minZ - margin);
            gridCols = Mathf.CeilToInt((maxX - minX + 2f * margin) / GridCellM) + 1;
            gridRows = Mathf.CeilToInt((maxZ - minZ + 2f * margin) / GridCellM) + 1;
            macro = new float[gridCols * gridRows];
            roadDistance = new float[gridCols * gridRows];
            float inv = 1f / (2f * GridSigmaM * GridSigmaM);
            for (int r = 0; r < gridRows; r++)
            {
                float z = gridOrigin.y + r * GridCellM;
                for (int c = 0; c < gridCols; c++)
                {
                    float x = gridOrigin.x + c * GridCellM;
                    float sum = 0f;
                    float weights = 0f;
                    float nearest = float.MaxValue;
                    float nearestY = 0f;
                    foreach (Vector3 p in points)
                    {
                        float d2 = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                        if (d2 < nearest)
                        {
                            nearest = d2;
                            nearestY = p.y;
                        }

                        if (d2 < 9f * GridSigmaM * GridSigmaM)
                        {
                            float w = Mathf.Exp(-d2 * inv);
                            sum += w * p.y;
                            weights += w;
                        }
                    }

                    roadDistance[r * gridCols + c] = Mathf.Sqrt(nearest);
                    macro[r * gridCols + c] = weights > 1e-4f ? Mathf.Lerp(nearestY, sum / weights, Mathf.Clamp01(weights * 1e4f)) : nearestY;
                }
            }

            // Every road's centre line every ~8 m, in 40 m cells, to find the other leg of a hairpin stack.
            var lx = new List<float>();
            var ly = new List<float>();
            var lz = new List<float>();
            var la = new List<float>();
            var ll = new List<int>();
            for (int k = 0; k < network.Links.Count; k++)
            {
                LinkGeometry link = network.Links[k];
                for (int i = 0; i < link.Count; i += LegStep)
                {
                    lx.Add((float)link.X[i]);
                    ly.Add((float)link.Y[i]);
                    lz.Add((float)link.Z[i]);
                    la.Add((float)link.Along[i]);
                    ll.Add(k);
                }
            }

            legX = lx.ToArray();
            legY = ly.ToArray();
            legZ = lz.ToArray();
            legAlong = la.ToArray();
            legLink = ll.ToArray();
            legOrigin = new Vector2(minX - 200f, minZ - 200f);
            legCols = Mathf.CeilToInt((maxX - minX + 400f) / LegCellM) + 1;
            legRows = Mathf.CeilToInt((maxZ - minZ + 400f) / LegCellM) + 1;
            var counts = new int[legCols * legRows + 1];
            for (int i = 0; i < legX.Length; i++)
            {
                counts[LegCell(legX[i], legZ[i]) + 1]++;
            }

            for (int c = 0; c < legCols * legRows; c++)
            {
                counts[c + 1] += counts[c];
            }

            legCellStart = (int[])counts.Clone();
            legItems = new int[legX.Length];
            for (int i = 0; i < legX.Length; i++)
            {
                legItems[counts[LegCell(legX[i], legZ[i])]++] = i;
            }
        }

        /// <summary>
        /// The nearest point of another leg of a road from (x, z), on the far side of (x, z) from this road (the
        /// angle at (x, z) between the two is over a right angle: the point lies between them) and 1 m or more higher or lower:
        /// another road, or a stretch of this one that is not just ahead or behind (along the road more than 1.25 times the
        /// distance between them, plus 8 m; across a hairpin it is about 1.6 times or more). False when none lies within
        /// <see cref="OtherLegReachM"/> + 50 m.
        /// </summary>
        public bool OtherLeg(float x, float z, Vector3 nearestRoad, out float otherY, out float otherM)
        {
            otherY = 0f;
            otherM = float.MaxValue;
            const int reach = 5;

            // This road's own point: the indexed point nearest the nearest road sample the ground found.
            int nx = Mathf.Clamp((int)((nearestRoad.x - legOrigin.x) / LegCellM), 0, legCols - 1);
            int nz = Mathf.Clamp((int)((nearestRoad.z - legOrigin.y) / LegCellM), 0, legRows - 1);
            int nearest = -1;
            float nearestD2 = float.MaxValue;
            for (int gz = Mathf.Max(0, nz - 1); gz <= Mathf.Min(legRows - 1, nz + 1); gz++)
            {
                for (int gx = Mathf.Max(0, nx - 1); gx <= Mathf.Min(legCols - 1, nx + 1); gx++)
                {
                    int cell = gz * legCols + gx;
                    for (int k = legCellStart[cell]; k < legCellStart[cell + 1]; k++)
                    {
                        int i = legItems[k];
                        float d2 = (legX[i] - nearestRoad.x) * (legX[i] - nearestRoad.x) + (legZ[i] - nearestRoad.z) * (legZ[i] - nearestRoad.z)
                            + (legY[i] - nearestRoad.y) * (legY[i] - nearestRoad.y);
                        if (d2 < nearestD2)
                        {
                            nearestD2 = d2;
                            nearest = i;
                        }
                    }
                }
            }

            if (nearest < 0)
            {
                return false;
            }

            int cx = Mathf.Clamp((int)((x - legOrigin.x) / LegCellM), 0, legCols - 1);
            int cz = Mathf.Clamp((int)((z - legOrigin.y) / LegCellM), 0, legRows - 1);
            float limit = OtherLegReachM + 50f;
            float bestD2 = limit * limit;
            int best = -1;
            for (int gz = Mathf.Max(0, cz - reach); gz <= Mathf.Min(legRows - 1, cz + reach); gz++)
            {
                for (int gx = Mathf.Max(0, cx - reach); gx <= Mathf.Min(legCols - 1, cx + reach); gx++)
                {
                    int cell = gz * legCols + gx;
                    for (int k = legCellStart[cell]; k < legCellStart[cell + 1]; k++)
                    {
                        int i = legItems[k];
                        float d2 = (legX[i] - x) * (legX[i] - x) + (legZ[i] - z) * (legZ[i] - z);
                        if (d2 >= bestD2 || Mathf.Abs(legY[i] - legY[nearest]) < 1f
                            || (nearestRoad.x - x) * (legX[i] - x) + (nearestRoad.z - z) * (legZ[i] - z) > 0f)
                        {
                            continue;
                        }

                        if (legLink[i] == legLink[nearest])
                        {
                            float apart = Mathf.Sqrt((legX[i] - legX[nearest]) * (legX[i] - legX[nearest]) + (legZ[i] - legZ[nearest]) * (legZ[i] - legZ[nearest]));
                            if (Mathf.Abs(legAlong[i] - legAlong[nearest]) < 1.25f * apart + 8f)
                            {
                                continue;
                            }
                        }

                        bestD2 = d2;
                        best = i;
                    }
                }
            }

            if (best < 0)
            {
                return false;
            }

            otherY = legY[best];
            otherM = Mathf.Sqrt(bestD2);
            return true;
        }

        private int LegCell(float x, float z)
        {
            int c = Mathf.Clamp((int)((x - legOrigin.x) / LegCellM), 0, legCols - 1);
            int r = Mathf.Clamp((int)((z - legOrigin.y) / LegCellM), 0, legRows - 1);
            return r * legCols + c;
        }

        /// <summary>The river's centre line, every 30 to 40 m from the head of the valley down past Soto.</summary>
        public IReadOnlyList<Vector2> River => river;

        /// <summary>The water level at each point of <see cref="River"/>.</summary>
        public IReadOnlyList<float> RiverWaterY => riverY;

        /// <summary>The mountain lake's water edge, a closed polygon (x, z).</summary>
        public IReadOnlyList<Vector2> Lake => lake;

        public float BeyondShore(float x, float z, out float cliff)
        {
            cliff = 0f;
            return -100000f;
        }

        public float HillScale(float x, float z)
        {
            RiverAt(x, z, out float toRiver, out _, out _);
            return (1f - ValleyFloor(toRiver)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(40f, 300f, DistanceToLake(x, z)));
        }

        public float MountainScale(float x, float z)
        {
            RiverAt(x, z, out float toRiver, out _, out _);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(250f, 900f, toRiver));
        }

        /// <summary>The river's channel ground covers 130 m either side; no coarse triangle may span its bed and banks (45 m).</summary>
        public int MeshCover(float x, float z)
        {
            RiverAt(x, z, out float toRiver, out _, out _);
            return toRiver < CoreWithinM ? 2 : toRiver < CoveredWithinM ? 1 : 0;
        }

        public bool InBasin(float x, float z, out float waterY, out float insideM)
        {
            waterY = (float)W2AltaMontana.LakeElevationM;
            insideM = 0f;
            if (!lakeBox.Contains(new Vector2(x, z)) || !Inside(lake, x, z))
            {
                return false;
            }

            insideM = Mathf.Sqrt(EdgeDistanceSquared(lake, x, z));
            return true;
        }

        public float Relief(float x, float z, float land, float hills, float distanceToRouteM, Vector3 nearestRoad)
        {
            // The ground's own distance to the nearest road is exact within 280 m and jumps beyond (it looks only at nearby
            // samples there): past 200 m the grid's smooth distance takes over, so nothing that grows with it makes a cliff.
            float d = distanceToRouteM;
            if (d > 200f)
            {
                d = Mathf.Lerp(d, Grid(roadDistance, x, z), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(200f, 270f, d)));
            }

            RiverAt(x, z, out float toRiver, out float waterY, out float side);

            // Far from every road the smooth spread of the road heights replaces the nearest road's height (fully before
            // 280 m, where the ground falls back to the nearest road's height in steps).
            float far = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(150f, 260f, d));
            if (far > 0f)
            {
                land = Mathf.Lerp(land, Grid(macro, x, z) - 0.6f + hills, far);
            }

            // The massif west of the valley and lower hills east of it rise where no road runs: ridges, crags, the spur between
            // the two roads of the pass. Not around the lake, which lies in a flat bowl.
            float distanceToLake = DistanceToLake(x, z);
            float bowl = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(60f, 380f, distanceToLake));
            float massif = side < 0f
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(350f, 900f, toRiver))
                : 0.6f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(350f, 1300f, toRiver));
            float clear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(130f, 650f, d));
            if (massif > 0f && clear > 0f && bowl > 0f)
            {
                float n = Mathf.PerlinNoise(x * 0.0012f + 5.3f, z * 0.0012f + 2.1f);
                float crag = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.004f + 1.7f, z * 0.004f + 8.9f) * 2f - 1f);
                float rise = side < 0f ? 190f + 230f * n : 120f + 200f * n;
                land += massif * clear * bowl * (rise + crag * crag * 45f);
            }

            // The hillside: a mountain road is cut into the slope, not laid on a terrace. Beside it the ground keeps the slope
            // of the land around (the smooth spread's gradient): it rises from the asphalt on the uphill side and falls away on
            // the downhill side over a bank of 8 to 12 m (2.5 m before), after a flat the shoulder's width. Between
            // two legs of a hairpin stack the slope runs from one road to the other (the two blended by distance), a grassy
            // hillside rather than the wall the nearest road alone made where the two met. Not on the valley floor, which stays
            // flat.
            float valley = ValleyFloor(toRiver);
            if (distanceToRouteM < 90f && valley < 1f)
            {
                float gx = (Grid(macro, x + 25f, z) - Grid(macro, x - 25f, z)) / 50f;
                float gz = (Grid(macro, x, z + 25f) - Grid(macro, x, z - 25f)) / 50f;
                float cross = Mathf.Clamp(gx * (x - nearestRoad.x) + gz * (z - nearestRoad.z), -35f, 35f);
                float target = nearestRoad.y + cross;
                float stacked = 0f;
                if (OtherLeg(x, z, nearestRoad, out float otherY, out float otherM))
                {
                    // Between two roads the ground stands neither above both nor below both (the land's slope alone made humps
                    // where two legs close in on a hairpin), and further from the turn it is one slope from road to road. Both
                    // ease in with the height between the legs, so nothing jumps where another leg starts to count.
                    float rise = Mathf.Abs(otherY - nearestRoad.y);
                    float reachWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(OtherLegReachM, OtherLegReachM + 50f, otherM));
                    float legWeight = reachWeight * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 3f, rise));
                    float slack = (1f - legWeight) * 60f;
                    target = Mathf.Clamp(target, Mathf.Min(nearestRoad.y, otherY) - slack, Mathf.Max(nearestRoad.y, otherY) + slack);
                    float between = Mathf.Lerp(nearestRoad.y, otherY, distanceToRouteM / Mathf.Max(1f, distanceToRouteM + otherM));
                    stacked = legWeight;
                    target = Mathf.Lerp(target, between, stacked);
                }

                float bankM = 8f + 4f * Mathf.PerlinNoise(x * 0.02f + 2.3f, z * 0.02f + 6.1f);
                float bank = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HillsideFlatM, HillsideFlatM + bankM, distanceToRouteM));
                float hillside = nearestRoad.y - 0.08f + (target - nearestRoad.y) * bank;
                float near = Mathf.Max(stacked, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, 90f, distanceToRouteM)));
                land = Mathf.Lerp(land, hillside, near * (1f - valley));
            }

            // The valley floor: flat meadows a couple of metres above the river, the roads on it as they are.
            float away = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 25f, d));
            if (valley > 0f)
            {
                float floorY = waterY + 2.4f + (Mathf.PerlinNoise(x * 0.01f + 3.1f, z * 0.01f + 4.7f) - 0.5f) * 0.9f;
                land = Mathf.Lerp(land, floorY, valley * away);

                // A road on the floor runs a little above its meadow, never below it. Within 12 m the floor is held
                // 0.1 m under the nearest road; it rises back to its own height over the next 6 m.
                if (distanceToRouteM < FloorHoldM + 6f)
                {
                    float cap = nearestRoad.y - 0.1f + Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FloorHoldM, FloorHoldM + 6f, distanceToRouteM)) * 6f;
                    land = Mathf.Lerp(land, Mathf.Min(land, cap), valley);
                }
            }

            // The river bed: under the water within its half width, gravel banks rising to the floor (also under the bridges).
            if (toRiver < 34f)
            {
                float bed = Mathf.Lerp(waterY - 1.3f, waterY + 0.35f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RiverHalfWidthM - 3f, RiverHalfWidthM + 2f, toRiver)));
                land = toRiver < RiverHalfWidthM + 2f ? bed : Mathf.Lerp(bed, land, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RiverHalfWidthM + 2f, 34f, toRiver)));
            }

            // The lake's shore: the ground falls from the road to just above the water at the lake's edge (and stays there
            // under the edge, where the basin takes it down), so the water is seen from the road and its mesh's edge stays hidden.
            if (distanceToLake < 40f)
            {
                float shore = InLake(x, z) ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 40f, distanceToLake));
                float offRoad = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 15f, d));
                land = Mathf.Lerp(land, (float)W2AltaMontana.LakeElevationM + 0.6f, shore * offRoad);
            }

            return land;
        }

        /// <summary>0 to 1: a river bank or the lake's shore band, painted as gravel and pebbles.</summary>
        public float Banks(float x, float z)
        {
            RiverAt(x, z, out float toRiver, out _, out _);
            float bank = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f, 21f, toRiver));
            float distanceToLake = DistanceToLake(x, z);
            if (distanceToLake < 30f)
            {
                bank = Mathf.Max(bank, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 26f, Inside(lake, x, z) ? 0f : distanceToLake)));
            }

            return bank;
        }

        /// <summary>The river at a point: horizontal distance to its centre line, the water level there, and the side (-1 west, +1 east).</summary>
        public void RiverAt(float x, float z, out float distance, out float waterY, out float side)
        {
            // One height query asks several times for the same point (relief, hills, mountains, mesh sink): the last answer
            // is kept. The world is built on the main thread only.
            if (x == lastX && z == lastZ)
            {
                distance = lastDistance;
                waterY = lastWaterY;
                side = lastSide;
                return;
            }

            Find(x, z, out distance, out waterY, out side);
            lastX = x;
            lastZ = z;
            lastDistance = distance;
            lastWaterY = waterY;
            lastSide = side;
        }

        private void Find(float x, float z, out float distance, out float waterY, out float side)
        {
            // The nearest stretch between two course points first, then the dense line around it.
            int course = 0;
            float best = float.MaxValue;
            for (int i = 0; i < RiverCourse.Length - 1; i++)
            {
                float d2 = SegmentDistanceSquared(new Vector2(x, z), new Vector2(RiverCourse[i].X, RiverCourse[i].Z), new Vector2(RiverCourse[i + 1].X, RiverCourse[i + 1].Z), out _);
                if (d2 < best)
                {
                    best = d2;
                    course = i;
                }
            }

            if (best > FarFromRiverM * FarFromRiverM)
            {
                // Far from the river only the distance and the side matter, and every weight that uses them is settled: the course is enough.
                Vector2 ca = At(RiverCourse, course);
                Vector2 cb = At(RiverCourse, course + 1);
                distance = Mathf.Sqrt(best);
                waterY = LevelAt(z);
                side = (cb.x - ca.x) * (z - ca.y) - (cb.y - ca.y) * (x - ca.x) > 0f ? 1f : -1f;
                return;
            }

            int from = Mathf.Max(0, (course - 1) * RiverSteps);
            int to = Mathf.Min(river.Length - 1, (course + 2) * RiverSteps);
            best = float.MaxValue;
            int segment = from;
            float t = 0f;
            var p = new Vector2(x, z);
            for (int i = from; i < to; i++)
            {
                float d2 = SegmentDistanceSquared(p, river[i], river[i + 1], out float u);
                if (d2 < best)
                {
                    best = d2;
                    segment = i;
                    t = u;
                }
            }

            distance = Mathf.Sqrt(best);
            waterY = Mathf.Lerp(riverY[segment], riverY[segment + 1], t);
            Vector2 a = river[segment];
            Vector2 b = river[segment + 1];
            // The river runs south: east of it is to its left.
            float cross = (b.x - a.x) * (z - a.y) - (b.y - a.y) * (x - a.x);
            side = cross > 0f ? 1f : -1f;
        }

        /// <summary>The water level by north coordinate (linear between the profile points).</summary>
        public static float LevelAt(float z)
        {
            if (z <= RiverLevel[0].Z)
            {
                return RiverLevel[0].Y;
            }

            for (int i = 0; i < RiverLevel.Length - 1; i++)
            {
                if (z <= RiverLevel[i + 1].Z)
                {
                    return Mathf.Lerp(RiverLevel[i].Y, RiverLevel[i + 1].Y, Mathf.InverseLerp(RiverLevel[i].Z, RiverLevel[i + 1].Z, z));
                }
            }

            return RiverLevel[RiverLevel.Length - 1].Y;
        }

        /// <summary>Horizontal distance to the lake's edge (0 on it; also measured from inside).</summary>
        public float DistanceToLake(float x, float z)
        {
            if (lake.Length < 3)
            {
                return 400f;
            }

            if (x < lakeBox.xMin - 400f || x > lakeBox.xMax + 400f || z < lakeBox.yMin - 400f || z > lakeBox.yMax + 400f)
            {
                return 400f;
            }

            return Mathf.Sqrt(EdgeDistanceSquared(lake, x, z));
        }

        public bool InLake(float x, float z)
        {
            return lakeBox.Contains(new Vector2(x, z)) && Inside(lake, x, z);
        }

        private static float ValleyFloor(float toRiver)
        {
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(260f, 430f, toRiver));
        }

        private float Grid(float[] grid, float x, float z)
        {
            float fx = Mathf.Clamp((x - gridOrigin.x) / GridCellM, 0f, gridCols - 1.001f);
            float fz = Mathf.Clamp((z - gridOrigin.y) / GridCellM, 0f, gridRows - 1.001f);
            int c = (int)fx;
            int r = (int)fz;
            float u = fx - c;
            float v = fz - r;
            int i = r * gridCols + c;
            float bottom = Mathf.Lerp(grid[i], grid[i + 1], u);
            float top = Mathf.Lerp(grid[i + gridCols], grid[i + gridCols + 1], u);
            return Mathf.Lerp(bottom, top, v);
        }

        /// <summary>
        /// The lake's outline: a long oval beside the stretch of the climb that runs along its shore (km 10.25 to 11.35 of the
        /// climb, the shore road of the map of 1 Dec 2026), flat along the road 15 to 40 m off it, rounder on the far side.
        /// </summary>
        private static Vector2[] LakeOutline(WorldNetwork network)
        {
            if (!network.TryGetGeometry("puertu", out LinkGeometry? climb))
            {
                return System.Array.Empty<Vector2>();
            }

            double climbLength = climb.LengthM - W2AltaMontana.FootOfThePassM;
            double shoreA = W2AltaMontana.FootOfThePassM + (10.25 / 12.0 * climbLength);
            double shoreB = W2AltaMontana.FootOfThePassM + (11.35 / 12.0 * climbLength);
            var shore = new List<Vector2>();
            for (int i = 0; i < climb.Count; i++)
            {
                if (climb.Along[i] >= shoreA && climb.Along[i] <= shoreB)
                {
                    shore.Add(new Vector2((float)climb.X[i], (float)climb.Z[i]));
                }
            }

            if (shore.Count < 2)
            {
                return System.Array.Empty<Vector2>();
            }

            Vector2 centre = Vector2.zero;
            foreach (Vector2 p in shore)
            {
                centre += p;
            }

            centre /= shore.Count;
            Vector2 axis = shore[shore.Count - 1] - shore[0];
            float length = axis.magnitude;
            axis /= length;
            var left = new Vector2(-axis.y, axis.x);
            float semiA = length * 0.42f;
            const float semiB = 180f;
            centre += left * (semiB + 36f);
            var outline = new Vector2[28];
            for (int q = 0; q < outline.Length; q++)
            {
                float angle = 2f * Mathf.PI * q / outline.Length;
                float wobble = 1f + 0.07f * Mathf.Sin(3f * angle + 0.6f) + 0.05f * Mathf.Sin(5f * angle + 1.9f);
                float sin = Mathf.Sin(angle);
                float along = Mathf.Cos(angle) * semiA * (sin > 0f ? 1f : wobble);
                float across = sin > 0f ? semiB * Mathf.Pow(sin, 0.3f) : sin * semiB * 1.25f * wobble;
                outline[q] = centre + axis * along - left * across;
            }

            return outline;
        }

        /// <summary>A Catmull-Rom curve through the points, <paramref name="steps"/> pieces between two of them.</summary>
        private static Vector2[] Dense((float X, float Z)[] course, int steps)
        {
            var points = new List<Vector2>();
            int n = course.Length;
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = At(course, Mathf.Max(i - 1, 0));
                Vector2 p1 = At(course, i);
                Vector2 p2 = At(course, i + 1);
                Vector2 p3 = At(course, Mathf.Min(i + 2, n - 1));
                for (int k = 0; k < steps; k++)
                {
                    float t = k / (float)steps;
                    float t2 = t * t;
                    float t3 = t2 * t;
                    points.Add(0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }

            points.Add(At(course, n - 1));
            return points.ToArray();
        }

        private static Vector2 At((float X, float Z)[] course, int i)
        {
            return new Vector2(course[i].X, course[i].Z);
        }

        private static float SegmentDistanceSquared(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            Vector2 ab = b - a;
            t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (a + ab * t - p).sqrMagnitude;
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
            if (polygon.Length < 2)
            {
                return float.MaxValue;
            }

            float best = float.MaxValue;
            var p = new Vector2(x, z);
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                best = Mathf.Min(best, SegmentDistanceSquared(p, polygon[j], polygon[i], out _));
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
