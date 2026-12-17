#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Worlds;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The generated vegetation: the roadside is composed in stretches of a
    /// few hundred metres, each with a character of its own (a pine grove, an orange orchard in rows, an avenue of
    /// cypresses or palms, open meadow with olives; spruce forest, larch and birch, alpine meadow above the
    /// treeline; street trees in town). Trees are single renderers sharing a few meshes per species; grass tufts,
    /// wild flowers, small bushes and stones along the verge are merged into one mesh per stretch of road; beyond
    /// the near band a far layer of simple crowns covers the hills. Deterministic from the seed.
    /// </summary>
    public sealed class WorldVegetation
    {
        private const int VariantsPerKind = 4;
        private const float CoverChunkM = 70f;

        private enum Stretch
        {
            Meadow,
            Grove,
            Orchard,
            Avenue,
        }

        private readonly WorldContext context;
        private readonly Dictionary<PlantKind, Mesh[]> meshes = new Dictionary<PlantKind, Mesh[]>();
        private float clearCentreS = float.NaN;
        private float clearLengthM;
        private float clearFromM;
        private float clearLateralM;

        public WorldVegetation(WorldContext context)
        {
            this.context = context;
        }

        public int TreeCount { get; private set; }

        public int CoverCount { get; private set; }

        public int FarCount { get; private set; }

        /// <summary>Keeps trees out of the near band of a stretch (the village and, in town, the whole street).</summary>
        public void ClearStretch(float centreS, float lengthM, float fromLateralM, float toLateralM)
        {
            clearCentreS = centreS;
            clearLengthM = lengthM;
            clearFromM = fromLateralM;
            clearLateralM = toLateralM;
        }

        public void Build(Transform parent)
        {
            RouteTrack track = context.Track;
            double length = track.LastS - track.FirstS;
            var random = new System.Random(context.Seed + 503);
            float altitudeMin = float.MaxValue;
            float altitudeMax = float.MinValue;
            foreach (RouteSample sample in track.Samples)
            {
                altitudeMin = Mathf.Min(altitudeMin, (float)sample.Y);
                altitudeMax = Mathf.Max(altitudeMax, (float)sample.Y);
            }

            // Above the treeline (the top quarter of a real mountain route) only meadow, stones and flowers. W2's woods stop at
            // about 920 m, where the high pastures and the limestone begin.
            float treeline = Asturian ? AsturianTreelineM : context.Theme == RouteWorldTheme.Mountain && altitudeMax - altitudeMin > 400f ? Mathf.Lerp(altitudeMin, altitudeMax, 0.78f) : float.MaxValue;

            Transform trees = Child(parent, "Trees");
            WorldFootprints? footprints = context.Footprints;
            if (footprints != null)
            {
                // The town plants its own street, courtyard, square and park trees; nothing random grows among the blocks.
                foreach (Planting planting in footprints.Plantings)
                {
                    Plant(trees, planting.Kind, planting.Position, planting.Scale, random.Next(VariantsPerKind), (float)random.NextDouble() * 360f);
                }

                BuildCover(Child(parent, "Verge"), random);
                return;
            }

            float step = 8f * Mathf.Max(1f, (float)(length / 9000.0)) / Mathf.Max(0.3f, context.Density);
            float noiseSeed = (context.Seed % 1000) * 0.137f;
            for (double s = track.FirstS + 4.0; s < track.LastS - 2.0; s += step)
            {
                Vector3 centre = context.RoadPoint(s, 0f, out _, out _, out float width);
                bool aboveTreeline = centre.y > treeline;
                foreach (int side in new[] { -1, 1 })
                {
                    float zone = Mathf.PerlinNoise((float)s / 270f + noiseSeed + side * 31.7f, noiseSeed * 0.7f + side * 5.3f);
                    float character = Mathf.PerlinNoise((float)s / 410f + noiseSeed * 1.9f + side * 11.1f, 4.2f);
                    Stretch stretch = Asturian ? AsturianStretch(zone, aboveTreeline) : StretchOf(zone, aboveTreeline);
                    PlantKind kind = Asturian ? AsturianKind(stretch, character, centre.y) : KindOf(stretch, character);
                    float near = width * 0.5f;
                    switch (stretch)
                    {
                        case Stretch.Avenue:
                        {
                            // A regular row close to the road, a looser second kind behind it.
                            float spacing = kind == PlantKind.Cypress ? 8f : 14f;
                            if (Mathf.Repeat((float)s, spacing * Mathf.Max(1f, step / 8f)) < step)
                            {
                                PlaceTree(trees, random, kind, s, side * (near + 4.4f), 0.92f, 1.08f, 0f);
                            }

                            if (random.NextDouble() < 0.35)
                            {
                                PlaceTree(trees, random, BackgroundKind(character), s + (random.NextDouble() - 0.5) * step, side * (near + 14f + (float)random.NextDouble() * 45f), 0.8f, 1.25f, 3f);
                            }

                            break;
                        }

                        case Stretch.Orchard:
                        {
                            int rows = Mathf.Max(2, Mathf.RoundToInt(6 * context.Density));
                            for (int row = 0; row < rows; row++)
                            {
                                PlaceTree(trees, random, kind, s, side * (near + 8f + row * 6.5f), 0.9f, 1.1f, 0.4f);
                            }

                            break;
                        }

                        case Stretch.Grove:
                        {
                            int count = 1 + random.Next(3);
                            for (int i = 0; i < count; i++)
                            {
                                float lateral = near + 6f + Mathf.Pow((float)random.NextDouble(), 1.3f) * 56f;
                                PlantKind planted = random.NextDouble() < 0.2 ? (Asturian ? AsturianKind(stretch, 1f - character, centre.y) : BackgroundKind(character)) : kind;
                                PlaceTree(trees, random, planted, s + (random.NextDouble() - 0.5) * step, side * lateral, 0.75f, 1.3f, 3f);
                            }

                            if (random.NextDouble() < 0.5)
                            {
                                PlaceTree(trees, random, Asturian ? PlantKind.Hazel : PlantKind.Bush, s + (random.NextDouble() - 0.5) * step, side * (near + 5f + (float)random.NextDouble() * 30f), 0.8f, Asturian ? 1.2f : 1.6f, 2f);
                            }

                            break;
                        }

                        default:
                        {
                            // Rice fields stay open: a rare tree, few bushes.
                            bool open = context.Biome == WorldBiome.Marsh;
                            if (!aboveTreeline && random.NextDouble() < (open ? 0.05 : 0.22))
                            {
                                PlaceTree(trees, random, kind, s + (random.NextDouble() - 0.5) * step, side * (near + 8f + (float)random.NextDouble() * 55f), 0.8f, 1.3f, 3f);
                            }

                            if (random.NextDouble() < (open ? 0.12 : context.Biome == WorldBiome.Hills ? 0.6 : 0.4))
                            {
                                PlantKind low = random.NextDouble() < (aboveTreeline ? 0.7 : 0.25) ? PlantKind.Rock : random.NextDouble() < 0.4 ? PlantKind.FlowerBush : PlantKind.Bush;
                                PlaceTree(trees, random, low, s + (random.NextDouble() - 0.5) * step, side * (near + 4f + (float)random.NextDouble() * 40f), 0.7f, low == PlantKind.Rock ? 2.6f : 1.5f, 2f);
                            }

                            break;
                        }
                    }
                }
            }

            BuildCover(Child(parent, "Verge"), random);
            BuildFar(Child(parent, "FarTrees"), random, treeline);
        }

        /// <summary>W2's woods end at about this height; above it, high pasture with lone beeches, limestone and scree.</summary>
        public const float AsturianTreelineM = 920f;

        /// <summary>True for a road of W2 Alta Montaña, dressed with its Asturian species.</summary>
        private bool Asturian => context.Biome == WorldBiome.Valley || context.Biome == WorldBiome.Mountain;

        /// <summary>W2: the mountain roads run through woods with clearings; the valley roads through pastures with copses.</summary>
        private Stretch AsturianStretch(float zone, bool aboveTreeline)
        {
            if (aboveTreeline)
            {
                return Stretch.Meadow;
            }

            return context.Biome == WorldBiome.Mountain ? (zone < 0.2f ? Stretch.Meadow : Stretch.Grove) : (zone < 0.7f ? Stretch.Meadow : Stretch.Grove);
        }

        /// <summary>
        /// W2's trees by height: chestnut and oak with a few beeches and alders low down, beech woods higher up with some oak and
        /// chestnut; lone chestnuts and oaks in the valley pastures, a lone beech now and then on the high pasture.
        /// </summary>
        private PlantKind AsturianKind(Stretch stretch, float character, float altitude)
        {
            bool low = altitude < 560f;
            if (stretch == Stretch.Meadow)
            {
                return altitude > AsturianTreelineM ? PlantKind.Beech : character < 0.55f ? PlantKind.Chestnut : PlantKind.Oak;
            }

            if (low)
            {
                return character < 0.45f ? PlantKind.Chestnut : character < 0.7f ? PlantKind.Oak : character < 0.9f ? PlantKind.Beech : PlantKind.Alder;
            }

            return character < 0.68f ? PlantKind.Beech : character < 0.84f ? PlantKind.Oak : altitude < 760f ? PlantKind.Chestnut : PlantKind.Beech;
        }

        private Stretch StretchOf(float zone, bool aboveTreeline)
        {
            if (aboveTreeline)
            {
                return Stretch.Meadow;
            }

            // A road of a hand-laid world is dressed by its biome: orange groves in rows, open rice fields with
            // poplar lines, Mediterranean hills of stone pine and olive with scrub between.
            switch (context.Biome)
            {
                case WorldBiome.Groves:
                    return zone < 0.72f ? Stretch.Orchard : Stretch.Grove;
                case WorldBiome.Marsh:
                    return zone < 0.82f ? Stretch.Meadow : Stretch.Avenue;
                case WorldBiome.Hills:
                    return zone < 0.42f ? Stretch.Meadow : Stretch.Grove;
            }

            switch (context.Theme)
            {
                case RouteWorldTheme.Mountain:
                    return zone < 0.36f ? Stretch.Meadow : Stretch.Grove;
                case RouteWorldTheme.City:
                    return zone < 0.72f ? Stretch.Avenue : Stretch.Meadow;
                default:
                    return zone < 0.3f ? Stretch.Meadow : zone < 0.5f ? Stretch.Grove : zone < 0.62f ? Stretch.Orchard : zone < 0.78f ? Stretch.Avenue : Stretch.Grove;
            }
        }

        private PlantKind KindOf(Stretch stretch, float character)
        {
            switch (context.Biome)
            {
                case WorldBiome.Groves:
                    return stretch == Stretch.Orchard ? (character < 0.82f ? PlantKind.OrangeTree : PlantKind.Olive) : character < 0.6f ? PlantKind.Olive : PlantKind.StonePine;
                case WorldBiome.Marsh:
                    return stretch == Stretch.Avenue ? (character < 0.7f ? PlantKind.Poplar : PlantKind.Palm) : PlantKind.Poplar;
                case WorldBiome.Hills:
                    return stretch == Stretch.Meadow ? PlantKind.Olive : character < 0.55f ? PlantKind.StonePine : character < 0.8f ? PlantKind.Olive : PlantKind.Cypress;
            }

            switch (context.Theme)
            {
                case RouteWorldTheme.Mountain:
                    return stretch == Stretch.Meadow ? PlantKind.Birch : character < 0.5f ? PlantKind.Spruce : character < 0.68f ? PlantKind.Larch : PlantKind.Birch;
                case RouteWorldTheme.City:
                    return stretch == Stretch.Avenue ? (character < 0.45f ? PlantKind.Oak : character < 0.7f ? PlantKind.Palm : PlantKind.Cypress) : PlantKind.Oak;
                default:
                    switch (stretch)
                    {
                        case Stretch.Avenue: return character < 0.4f ? PlantKind.Cypress : character < 0.7f ? PlantKind.Palm : PlantKind.Poplar;
                        case Stretch.Orchard: return character < 0.6f ? PlantKind.OrangeTree : PlantKind.Olive;
                        case Stretch.Grove: return character < 0.5f ? PlantKind.StonePine : character < 0.75f ? PlantKind.Oak : PlantKind.Olive;
                        default: return character < 0.6f ? PlantKind.Olive : PlantKind.StonePine;
                    }
            }
        }

        private PlantKind BackgroundKind(float character)
        {
            if (context.Theme == RouteWorldTheme.Mountain)
            {
                return character < 0.5f ? PlantKind.Larch : PlantKind.Spruce;
            }

            return character < 0.5f ? PlantKind.Oak : PlantKind.StonePine;
        }

        private void PlaceTree(Transform parent, System.Random random, PlantKind kind, double s, float lateral, float scaleMin, float scaleMax, float jitterM)
        {
            // Draw the random numbers before any early return so one skipped tree does not reshuffle the rest.
            float jitterX = ((float)random.NextDouble() - 0.5f) * 2f * jitterM;
            float jitterZ = ((float)random.NextDouble() - 0.5f) * 2f * jitterM;
            float scale = Mathf.Lerp(scaleMin, scaleMax, (float)random.NextDouble());
            float yaw = (float)random.NextDouble() * 360f;
            int variant = random.Next(VariantsPerKind);
            if (s < context.Track.FirstS || s > context.Track.LastS)
            {
                return;
            }

            if (!float.IsNaN(clearCentreS) && Math.Abs(s - clearCentreS) < clearLengthM * 0.5 && Mathf.Abs(lateral) < clearLateralM && Mathf.Abs(lateral) > clearFromM)
            {
                return;
            }

            Vector3 p = context.RoadPoint(s, lateral, out _, out _, out float width);
            p.x += jitterX;
            p.z += jitterZ;
            float ground = context.Probe(p.x, p.z, out float distance);
            bool low = kind == PlantKind.Bush || kind == PlantKind.FlowerBush || kind == PlantKind.Rock;
            if (ground < context.ShoreY || distance < width * 0.5f + (low ? 2.2f : 3.4f))
            {
                return;
            }

            // Nothing grows through a generated building or street: the whole crown must have room.
            WorldFootprints? taken = context.Footprints ?? context.Blocked;
            if (taken != null && !taken.IsFree(p.x, p.z, low ? 0.8f : CrownRadius(kind) * scale))
            {
                return;
            }

            p.y = ground - 0.05f;
            Plant(parent, kind, p, scale, variant, yaw);
        }

        private void Plant(Transform parent, PlantKind kind, Vector3 position, float scale, int variant, float yaw)
        {
            bool low = kind == PlantKind.Bush || kind == PlantKind.FlowerBush || kind == PlantKind.Rock;
            Mesh mesh = MeshOf(kind, variant);
            int layer = low ? context.SingleSmallLayer : context.SingleTreeLayer;
            GameObject tree = context.AddMesh(parent, kind.ToString(), mesh, context.Foliage, layer, true);
            tree.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            tree.transform.localScale = Vector3.one * scale;
            TreeCount++;
        }

        /// <summary>About the crown radius of a kind at scale 1, for the footprint test.</summary>
        private static float CrownRadius(PlantKind kind)
        {
            switch (kind)
            {
                case PlantKind.Cypress:
                case PlantKind.Poplar:
                    return 1.5f;
                case PlantKind.OrangeTree:
                case PlantKind.Olive:
                    return 2f;
                case PlantKind.Palm:
                case PlantKind.Spruce:
                case PlantKind.Larch:
                case PlantKind.Birch:
                case PlantKind.Alder:
                    return 3f;
                case PlantKind.Hazel:
                    return 2f;
                default:
                    return 4f;
            }
        }

        private Mesh MeshOf(PlantKind kind, int variant)
        {
            if (!meshes.TryGetValue(kind, out Mesh[] set))
            {
                set = new Mesh[VariantsPerKind];
                for (int i = 0; i < VariantsPerKind; i++)
                {
                    set[i] = TreeKit.Build(kind, context.Seed % 9973 + i);
                }

                meshes[kind] = set;
            }

            return set[variant % VariantsPerKind];
        }

        /// <summary>Grass tufts, wild flowers and stones in the first metres beside the road, one mesh per stretch.</summary>
        private void BuildCover(Transform parent, System.Random random)
        {
            RouteTrack track = context.Track;
            double length = track.LastS - track.FirstS;
            float spacing = 0.75f * Mathf.Max(1f, (float)(length / 5000.0)) / Mathf.Max(0.3f, context.Density);
            var builder = new WorldMeshBuilder();
            var part = new WorldMeshBuilder();
            double chunkEnd = track.FirstS + CoverChunkM;
            int chunk = 0;
            bool city = context.Theme == RouteWorldTheme.City;
            for (double s = track.FirstS + 1.0; s < track.LastS; s += spacing)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    double roll = random.NextDouble();
                    float beyond = 0.7f + Mathf.Pow((float)random.NextDouble(), 1.6f) * (city ? 1.6f : 6.5f);
                    double at = s + (random.NextDouble() - 0.5) * spacing;
                    float scale = 0.8f + (float)random.NextDouble() * 0.6f;
                    float yaw = (float)random.NextDouble() * 360f;
                    int partSeed = random.Next();
                    if (roll < 0.25 || at < track.FirstS || at > track.LastS)
                    {
                        continue;
                    }

                    Vector3 p = context.RoadPoint(at, 0f, out _, out Vector3 right, out float width);
                    p += right * (side * (width * 0.5f + beyond));
                    float ground = context.Probe(p.x, p.z, out float distance);
                    if (ground < context.ShoreY || distance < width * 0.5f + 0.5f || (context.Footprints != null && !context.Footprints.IsFree(p.x, p.z, 0.3f)))
                    {
                        continue;
                    }

                    p.y = ground - 0.02f;
                    part.Clear();
                    var partRandom = new System.Random(partSeed);
                    if (roll < 0.86)
                    {
                        TreeKit.GrassTuft(part, partRandom, scale);
                    }
                    else if (roll < 0.97)
                    {
                        TreeKit.Flower(part, partRandom, scale);
                    }
                    else
                    {
                        TreeKit.FoliageColours(PlantKind.Rock, out Color dark, out Color light);
                        float r = 0.12f + (float)partRandom.NextDouble() * 0.2f;
                        part.Blob(new Vector3(0f, r * 0.3f, 0f), new Vector3(r * 1.3f, r * 0.7f, r), 6, 4, dark, light, 0.3f, (float)partRandom.NextDouble() * 30f);
                    }

                    builder.Append(part, Matrix4x4.TRS(p, Quaternion.Euler(0f, yaw, 0f), Vector3.one), (float)partRandom.NextDouble() * 6.283f);
                    CoverCount++;
                }

                if (s + spacing >= chunkEnd || builder.VertexCount > 50000)
                {
                    EmitCover(parent, builder, ref chunk);
                    chunkEnd = s + CoverChunkM;
                }
            }

            EmitCover(parent, builder, ref chunk);
        }

        private void EmitCover(Transform parent, WorldMeshBuilder builder, ref int chunk)
        {
            if (builder.VertexCount == 0)
            {
                return;
            }

            chunk++;
            context.AddMesh(parent, "Verge " + chunk, builder.ToMesh("Verge " + chunk), context.Foliage, context.NearLayer, false);
            builder.Clear();
        }

        /// <summary>Simple crowns from 70 m out to the hills, in patches of wood, merged per stretch; they close the gap between the roadside trees and the horizon.</summary>
        private void BuildFar(Transform parent, System.Random random, float treeline)
        {
            if (context.Theme == RouteWorldTheme.City || context.Biome == WorldBiome.Marsh || context.Biome == WorldBiome.Town)
            {
                return;
            }

            RouteTrack track = context.Track;
            double length = track.LastS - track.FirstS;
            float step = 12f * Mathf.Max(1f, (float)(length / 7000.0)) / Mathf.Max(0.3f, context.Density);
            float noiseSeed = (context.Seed % 1000) * 0.071f;
            var builder = new WorldMeshBuilder();
            int chunk = 0;
            bool mountain = context.Theme == RouteWorldTheme.Mountain && !Asturian;
            for (double s = track.FirstS; s < track.LastS; s += step)
            {
                Vector3 centre = context.RoadPoint(s, 0f, out _, out Vector3 right, out _);
                foreach (int side in new[] { -1, 1 })
                {
                    for (int k = 0; k < 4; k++)
                    {
                        float lateral = 70f + Mathf.Pow((float)random.NextDouble(), 0.8f) * 470f;
                        float along = ((float)random.NextDouble() - 0.5f) * step;
                        float size = 0.8f + (float)random.NextDouble() * 0.6f;
                        float tone = 0.85f + (float)random.NextDouble() * 0.3f;
                        Vector3 p = centre + right * (side * lateral) + new Vector3(along, 0f, along * 0.5f);
                        float wood = Mathf.PerlinNoise(p.x * 0.0065f + noiseSeed, p.z * 0.0065f + noiseSeed * 1.3f);
                        if (wood < (mountain || Asturian ? 0.36f : 0.47f))
                        {
                            continue;
                        }

                        float ground = context.Probe(p.x, p.z, out float distance);
                        if (ground < context.ShoreY || distance < 62f || ground > treeline || (context.Blocked != null && !context.Blocked.IsFree(p.x, p.z, 4f)))
                        {
                            continue;
                        }

                        float mix = Mathf.PerlinNoise(p.x * 0.011f + 7.7f, p.z * 0.011f + noiseSeed);
                        PlantKind kind = mountain ? (mix < 0.6f ? PlantKind.Spruce : PlantKind.Larch)
                            : Asturian ? (ground > 560f ? (mix < 0.75f ? PlantKind.Beech : PlantKind.Oak) : (mix < 0.55f ? PlantKind.Chestnut : PlantKind.Oak))
                            : (mix < 0.45f ? PlantKind.StonePine : mix < 0.75f ? PlantKind.Oak : PlantKind.Olive);
                        TreeKit.FoliageColours(kind, out Color dark, out Color light);
                        p.y = ground;
                        if (mountain)
                        {
                            float height = TreeKit.TypicalHeight(kind) * size;
                            builder.Cone(p + Vector3.up * (height * 0.12f), Vector3.up, height * 0.2f, height * 0.9f, 6, dark * tone, light * tone, 0f, 0f, false);
                        }
                        else
                        {
                            float height = TreeKit.TypicalHeight(kind) * size * 0.9f;
                            float radius = height * (kind == PlantKind.Olive ? 0.55f : 0.42f);
                            builder.Blob(p + Vector3.up * (height * 0.62f), new Vector3(radius, height * 0.4f, radius), 7, 4, dark * tone, light * tone);
                            builder.Tube(p, p + Vector3.up * (height * 0.4f), 0.18f, 0.14f, 4, dark * 0.6f, dark * 0.6f, 0f, 0f, false, false);
                        }

                        FarCount++;
                    }
                }

                if (builder.VertexCount > 30000)
                {
                    chunk++;
                    context.AddMesh(parent, "Far " + chunk, builder.ToMesh("Far trees " + chunk), context.SolidFar, context.FarLayer, false);
                    builder.Clear();
                }
            }

            if (builder.VertexCount > 0)
            {
                chunk++;
                context.AddMesh(parent, "Far " + chunk, builder.ToMesh("Far trees " + chunk), context.SolidFar, context.FarLayer, false);
            }
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}
