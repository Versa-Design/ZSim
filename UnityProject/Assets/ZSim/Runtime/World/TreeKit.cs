#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>The plants the generator knows.</summary>
    public enum PlantKind
    {
        StonePine,
        Cypress,
        Olive,
        OrangeTree,
        Palm,
        Oak,
        Poplar,
        Spruce,
        Larch,
        Birch,
        Bush,
        FlowerBush,
        Rock,

        /// <summary>W2: the beech of the Asturian slopes, a tall round crown on a smooth grey trunk.</summary>
        Beech,

        /// <summary>W2: the sweet chestnut of the lower slopes and the valley, a broad crown on a dark trunk.</summary>
        Chestnut,

        /// <summary>W2: the alder of the river banks, a narrow dark crown.</summary>
        Alder,

        /// <summary>W2: hazel, a shrub of many stems in hedges and at the edge of the woods.</summary>
        Hazel,
    }

    /// <summary>
    /// Generated plants in the world's one style: smooth trunks, crowns of soft lumpy volumes with a dark-to-light
    /// gradient, wind weight rising towards the tips. Every mesh stands on the origin, grows along +y in metres at
    /// its natural size and carries trunk and foliage together, so a tree is one renderer with the foliage material.
    /// </summary>
    public static class TreeKit
    {
        private static readonly Color Bark = new Color(0.36f, 0.27f, 0.2f);
        private static readonly Color PaleBark = new Color(0.55f, 0.47f, 0.38f);

        /// <summary>Typical height of a kind, m, for the far layer and the scatter rules.</summary>
        public static float TypicalHeight(PlantKind kind)
        {
            switch (kind)
            {
                case PlantKind.StonePine: return 10f;
                case PlantKind.Cypress: return 11f;
                case PlantKind.Olive: return 4.5f;
                case PlantKind.OrangeTree: return 3.4f;
                case PlantKind.Palm: return 8.5f;
                case PlantKind.Oak: return 8f;
                case PlantKind.Poplar: return 14f;
                case PlantKind.Spruce: return 16f;
                case PlantKind.Larch: return 14f;
                case PlantKind.Birch: return 9f;
                case PlantKind.Bush: return 1.2f;
                case PlantKind.FlowerBush: return 1f;
                case PlantKind.Beech: return 12.5f;
                case PlantKind.Chestnut: return 10f;
                case PlantKind.Alder: return 10f;
                case PlantKind.Hazel: return 4f;
                default: return 1f;
            }
        }

        /// <summary>The foliage colours of a kind (shade and light), also used by the far layer.</summary>
        public static void FoliageColours(PlantKind kind, out Color dark, out Color light)
        {
            switch (kind)
            {
                case PlantKind.StonePine: dark = new Color(0.16f, 0.27f, 0.13f); light = new Color(0.33f, 0.46f, 0.2f); break;
                case PlantKind.Cypress: dark = new Color(0.1f, 0.2f, 0.12f); light = new Color(0.2f, 0.33f, 0.17f); break;
                case PlantKind.Olive: dark = new Color(0.3f, 0.36f, 0.26f); light = new Color(0.54f, 0.6f, 0.43f); break;
                case PlantKind.OrangeTree: dark = new Color(0.12f, 0.27f, 0.1f); light = new Color(0.25f, 0.44f, 0.16f); break;
                case PlantKind.Palm: dark = new Color(0.2f, 0.34f, 0.14f); light = new Color(0.4f, 0.54f, 0.22f); break;
                case PlantKind.Oak: dark = new Color(0.16f, 0.29f, 0.12f); light = new Color(0.36f, 0.5f, 0.2f); break;
                case PlantKind.Poplar: dark = new Color(0.22f, 0.36f, 0.14f); light = new Color(0.45f, 0.58f, 0.24f); break;
                case PlantKind.Spruce: dark = new Color(0.09f, 0.19f, 0.13f); light = new Color(0.19f, 0.32f, 0.2f); break;
                case PlantKind.Larch: dark = new Color(0.2f, 0.32f, 0.14f); light = new Color(0.44f, 0.55f, 0.24f); break;
                case PlantKind.Birch: dark = new Color(0.3f, 0.44f, 0.16f); light = new Color(0.55f, 0.68f, 0.28f); break;
                case PlantKind.FlowerBush: dark = new Color(0.22f, 0.34f, 0.18f); light = new Color(0.4f, 0.5f, 0.3f); break;
                case PlantKind.Rock: dark = new Color(0.4f, 0.38f, 0.35f); light = new Color(0.66f, 0.63f, 0.57f); break;
                case PlantKind.Beech: dark = new Color(0.15f, 0.28f, 0.11f); light = new Color(0.4f, 0.54f, 0.19f); break;
                case PlantKind.Chestnut: dark = new Color(0.13f, 0.25f, 0.09f); light = new Color(0.34f, 0.47f, 0.15f); break;
                case PlantKind.Alder: dark = new Color(0.11f, 0.22f, 0.12f); light = new Color(0.28f, 0.4f, 0.18f); break;
                case PlantKind.Hazel: dark = new Color(0.17f, 0.3f, 0.13f); light = new Color(0.42f, 0.55f, 0.22f); break;
                default: dark = new Color(0.2f, 0.32f, 0.16f); light = new Color(0.38f, 0.5f, 0.26f); break;
            }
        }

        /// <summary>One variant of a kind; the same seed gives the same mesh.</summary>
        public static Mesh Build(PlantKind kind, int seed)
        {
            var random = new System.Random(seed * 7919 + (int)kind * 104729);
            var builder = new WorldMeshBuilder { Phase = (float)random.NextDouble() * 6.283f };
            FoliageColours(kind, out Color dark, out Color light);
            switch (kind)
            {
                case PlantKind.StonePine: StonePine(builder, random, dark, light); break;
                case PlantKind.Cypress: Spindle(builder, random, dark, light, 9f, 13.5f, 0.11f, Bark, 0.9f); break;
                case PlantKind.Poplar: Spindle(builder, random, dark, light, 12f, 17f, 0.13f, PaleBark, 2.6f); break;
                case PlantKind.Olive: Olive(builder, random, dark, light); break;
                case PlantKind.OrangeTree: OrangeTree(builder, random, dark, light); break;
                case PlantKind.Palm: Palm(builder, random, dark, light); break;
                case PlantKind.Oak: Broadleaf(builder, random, dark, light, Bark, 6.5f, 9.5f, 1f); break;
                case PlantKind.Birch: Broadleaf(builder, random, dark, light, new Color(0.86f, 0.85f, 0.8f), 7.5f, 10.5f, 0.6f); break;
                case PlantKind.Spruce: Conifer(builder, random, dark, light, 12f, 19f, 7, 0.24f); break;
                case PlantKind.Larch: Conifer(builder, random, dark, light, 11f, 16f, 5, 0.2f); break;
                case PlantKind.Bush: Bush(builder, random, dark, light, false); break;
                case PlantKind.FlowerBush: Bush(builder, random, dark, light, true); break;
                case PlantKind.Beech: Broadleaf(builder, random, dark, light, new Color(0.58f, 0.57f, 0.53f), 10f, 15f, 1.15f); break;
                case PlantKind.Chestnut: Broadleaf(builder, random, dark, light, Bark * 0.85f, 8f, 12f, 1.35f); break;
                case PlantKind.Alder: Broadleaf(builder, random, dark, light, new Color(0.33f, 0.3f, 0.27f), 8f, 12f, 0.55f); break;
                case PlantKind.Hazel: Hazel(builder, random, dark, light); break;
                default: Rock(builder, random, dark, light); break;
            }

            return builder.ToMesh(kind + " " + seed);
        }

        /// <summary>A tuft of grass blades about 0.4 m tall, for the verge chunks.</summary>
        public static void GrassTuft(WorldMeshBuilder builder, System.Random random, float scale)
        {
            var root = new Color(0.3f, 0.38f, 0.17f);
            bool dry = random.NextDouble() < 0.35;
            Color tip = dry ? new Color(0.72f, 0.66f, 0.38f) : new Color(0.52f, 0.62f, 0.28f);
            int blades = 8 + random.Next(5);
            for (int i = 0; i < blades; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float lean = 0.15f + (float)random.NextDouble() * 0.4f;
                float height = (0.14f + (float)random.NextDouble() * 0.26f) * scale;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var across = new Vector3(-outward.z, 0f, outward.x) * (0.011f * scale);
                Vector3 foot = outward * (0.1f * scale * (float)random.NextDouble());
                Vector3 middle = foot + outward * (lean * height * 0.4f) + Vector3.up * (height * 0.55f);
                Vector3 top = foot + outward * (lean * height) + Vector3.up * height;
                builder.Strip(new[] { foot, middle, top }, new[] { across.magnitude, across.magnitude * 0.7f, 0.004f }, across.normalized, root, tip, 0f, 0.4f);
            }
        }

        /// <summary>A wild flower 0.2 to 0.4 m tall: a stem and a small head in one of the verge colours.</summary>
        public static void Flower(WorldMeshBuilder builder, System.Random random, float scale)
        {
            Color[] heads =
            {
                new Color(0.95f, 0.8f, 0.25f), new Color(0.6f, 0.45f, 0.78f), new Color(0.95f, 0.95f, 0.9f), new Color(0.9f, 0.35f, 0.3f), new Color(0.95f, 0.6f, 0.75f),
            };
            Color head = heads[random.Next(heads.Length)];
            int stems = 2 + random.Next(4);
            for (int i = 0; i < stems; i++)
            {
                float height = (0.2f + (float)random.NextDouble() * 0.22f) * scale;
                var foot = new Vector3(((float)random.NextDouble() - 0.5f) * 0.3f, 0f, ((float)random.NextDouble() - 0.5f) * 0.3f) * scale;
                Vector3 top = foot + new Vector3(((float)random.NextDouble() - 0.5f) * 0.08f, height, ((float)random.NextDouble() - 0.5f) * 0.08f);
                builder.Tube(foot, top, 0.006f, 0.005f, 3, new Color(0.25f, 0.4f, 0.15f), new Color(0.3f, 0.48f, 0.18f), 0f, 0.35f, false, false);
                builder.Blob(top, new Vector3(0.04f, 0.025f, 0.04f) * scale, 6, 3, head * 0.85f, head, 0f, 0f, 0.35f, 0.4f);
            }
        }

        private static void StonePine(WorldMeshBuilder builder, System.Random random, Color dark, Color light)
        {
            float height = 8f + (float)random.NextDouble() * 4f;
            Vector3 top = Trunk(builder, random, height * 0.78f, 0.3f, 0.15f, Bark, 0.9f);
            float spread = 2.6f + (float)random.NextDouble() * 1.2f;
            int clumps = 5 + random.Next(3);
            for (int i = 0; i < clumps; i++)
            {
                float angle = i / (float)clumps * Mathf.PI * 2f + (float)random.NextDouble() * 0.6f;
                float reach = i == 0 ? 0f : spread * (0.45f + (float)random.NextDouble() * 0.35f);
                var centre = top + new Vector3(Mathf.Cos(angle) * reach, height * 0.1f + (float)random.NextDouble() * 0.7f, Mathf.Sin(angle) * reach);
                if (i > 0)
                {
                    builder.Tube(top - Vector3.up * (0.6f + (float)random.NextDouble()), centre - Vector3.up * 0.4f, 0.09f, 0.05f, 5, Bark, Bark * 1.1f, 0.15f, 0.4f, false, false);
                }

                float radius = spread * (0.5f + (float)random.NextDouble() * 0.25f);
                builder.Blob(centre, new Vector3(radius, radius * 0.48f, radius), 13, 8, dark, Tint(light, random), 0.2f, (float)random.NextDouble() * 50f, 0.35f, 0.7f);
            }
        }

        /// <summary>Cypress and poplar: one tall narrow crown almost to the ground.</summary>
        private static void Spindle(WorldMeshBuilder builder, System.Random random, Color dark, Color light, float minHeight, float maxHeight, float slenderness, Color bark, float bareTrunk)
        {
            float height = Mathf.Lerp(minHeight, maxHeight, (float)random.NextDouble());
            float radius = height * slenderness * (0.85f + (float)random.NextDouble() * 0.3f);
            builder.Tube(Vector3.zero, new Vector3(0f, bareTrunk + 1f, 0f), 0.2f, 0.14f, 7, bark * 0.9f, bark, 0f, 0.05f, false, false);
            float crown = height - bareTrunk;
            builder.Blob(new Vector3(0f, bareTrunk + crown * 0.5f, 0f), new Vector3(radius, crown * 0.52f, radius), 13, 11, dark, Tint(light, random), 0.16f, (float)random.NextDouble() * 50f, 0.05f, 1f);
            builder.Blob(new Vector3(radius * 0.25f, bareTrunk + crown * 0.36f, radius * 0.1f), new Vector3(radius * 0.95f, crown * 0.33f, radius * 0.95f), 9, 7, dark, Tint(light, random) * 0.95f, 0.2f, (float)random.NextDouble() * 50f, 0.05f, 0.6f);
        }

        private static void Olive(WorldMeshBuilder builder, System.Random random, Color dark, Color light)
        {
            // A short twisted trunk that splits low, with a wide grey-green crown.
            float height = 3.6f + (float)random.NextDouble() * 1.8f;
            var gnarled = new Color(0.4f, 0.35f, 0.3f);
            int stems = 2 + random.Next(2);
            var crownCentre = new Vector3(0f, height * 0.68f, 0f);
            for (int i = 0; i < stems; i++)
            {
                float angle = i / (float)stems * Mathf.PI * 2f + (float)random.NextDouble();
                var lean = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var points = new List<Vector3>
                {
                    lean * 0.08f,
                    lean * 0.25f + Vector3.up * (height * 0.2f) + Jitter(random, 0.12f),
                    lean * 0.5f + Vector3.up * (height * 0.4f) + Jitter(random, 0.15f),
                    lean * 0.95f + Vector3.up * (height * 0.6f),
                };
                builder.Pipe(points, new[] { 0.2f, 0.16f, 0.12f, 0.06f }, 6, gnarled * 0.85f, gnarled, 0f, 0.2f);
            }

            int clumps = 5 + random.Next(3);
            float radius = height * 0.36f;
            for (int i = 0; i < clumps; i++)
            {
                float angle = i / (float)clumps * Mathf.PI * 2f + (float)random.NextDouble();
                float reach = i == 0 ? 0f : radius * (0.6f + (float)random.NextDouble() * 0.5f);
                var centre = crownCentre + new Vector3(Mathf.Cos(angle) * reach, ((float)random.NextDouble() - 0.3f) * radius * 0.6f, Mathf.Sin(angle) * reach);
                float r = radius * (0.6f + (float)random.NextDouble() * 0.3f);
                builder.Blob(centre, new Vector3(r, r * 0.8f, r), 12, 8, dark, Tint(light, random), 0.2f, (float)random.NextDouble() * 50f, 0.3f, 0.8f);
            }
        }

        private static void OrangeTree(WorldMeshBuilder builder, System.Random random, Color dark, Color light)
        {
            float height = 3f + (float)random.NextDouble() * 0.8f;
            builder.Tube(Vector3.zero, new Vector3(0f, height * 0.45f, 0f), 0.1f, 0.07f, 6, Bark * 0.9f, Bark, 0f, 0.1f, false, false);
            float radius = height * 0.42f;
            var centre = new Vector3(0f, height * 0.62f, 0f);
            float lumpSeed = (float)random.NextDouble() * 50f;
            builder.Blob(centre, new Vector3(radius, radius * 0.9f, radius), 16, 10, dark, Tint(light, random), 0.14f, lumpSeed, 0.2f, 0.6f);
            var fruit = new Color(0.95f, 0.55f, 0.1f);
            int fruits = 10 + random.Next(8);
            for (int i = 0; i < fruits; i++)
            {
                float azimuth = (float)random.NextDouble() * Mathf.PI * 2f;
                float y = (float)random.NextDouble() * 1.3f - 0.75f;
                float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y * 0.6f));
                Vector3 p = centre + new Vector3(Mathf.Cos(azimuth) * ring * radius, y * radius * 0.85f, Mathf.Sin(azimuth) * ring * radius) * 0.99f;
                builder.Blob(p, new Vector3(0.075f, 0.075f, 0.075f), 5, 3, fruit * 0.85f, fruit, 0f, 0f, 0.3f, 0.3f);
            }
        }

        private static void Palm(WorldMeshBuilder builder, System.Random random, Color dark, Color light)
        {
            float height = 6.5f + (float)random.NextDouble() * 4f;
            var trunkColour = new Color(0.45f, 0.38f, 0.29f);
            float bendAngle = (float)random.NextDouble() * Mathf.PI * 2f;
            var bend = new Vector3(Mathf.Cos(bendAngle), 0f, Mathf.Sin(bendAngle)) * (height * (0.04f + (float)random.NextDouble() * 0.1f));
            var points = new List<Vector3>();
            var radii = new List<float>();
            const int rings = 8;
            for (int i = 0; i <= rings; i++)
            {
                float f = i / (float)rings;
                points.Add(new Vector3(0f, f * height, 0f) + bend * (f * f));
                radii.Add(Mathf.Lerp(0.26f, 0.17f, f) * (i == 0 ? 1.3f : 1f) * (i % 2 == 0 ? 1f : 0.93f));
            }

            builder.Pipe(points, radii, 8, trunkColour * 0.8f, trunkColour, 0f, 0.25f);
            Vector3 top = points[rings];
            builder.Blob(top, new Vector3(0.36f, 0.42f, 0.36f), 8, 5, trunkColour * 0.9f, dark, 0f, 0f, 0.25f, 0.3f);
            int fronds = 11 + random.Next(5);
            for (int i = 0; i < fronds; i++)
            {
                float angle = i / (float)fronds * Mathf.PI * 2f + (float)random.NextDouble() * 0.3f;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var side = new Vector3(-outward.z, 0f, outward.x);
                float length = 2.7f + (float)random.NextDouble() * 1f;
                float lift = 0.9f - (i % 3) * 0.45f + (float)random.NextDouble() * 0.3f;
                var spine = new List<Vector3>();
                var widths = new List<float>();
                const int steps = 6;
                for (int k = 0; k <= steps; k++)
                {
                    float f = k / (float)steps;
                    // Up and out, then drooping under its own weight.
                    spine.Add(top + outward * (length * f) + Vector3.up * (lift * length * 0.35f * f - 1.15f * length * 0.5f * f * f + 0.25f));
                    widths.Add(Mathf.Lerp(0.12f, 0.34f, Mathf.Sin(f * Mathf.PI)) * (1f - f * 0.5f));
                }

                builder.Strip(spine, widths, side, dark, Tint(light, random), 0.3f, 1f);
            }
        }

        /// <summary>Oak and birch: a trunk, a few limbs and a rounded crown of clumps.</summary>
        private static void Broadleaf(WorldMeshBuilder builder, System.Random random, Color dark, Color light, Color bark, float minHeight, float maxHeight, float fullness)
        {
            float height = Mathf.Lerp(minHeight, maxHeight, (float)random.NextDouble());
            Vector3 top = Trunk(builder, random, height * 0.5f, 0.12f + 0.16f * fullness, 0.08f + 0.06f * fullness, bark, 0.5f);
            float radius = height * (0.2f + 0.14f * fullness);
            var crownCentre = top + Vector3.up * (height * 0.2f);
            int clumps = 6 + random.Next(4);
            for (int i = 0; i < clumps; i++)
            {
                float angle = i / (float)clumps * Mathf.PI * 2f + (float)random.NextDouble();
                float reach = i == 0 ? 0f : radius * (0.55f + (float)random.NextDouble() * 0.45f);
                float up = i == 0 ? radius * 0.5f : ((float)random.NextDouble() - 0.4f) * radius * 0.9f;
                var centre = crownCentre + new Vector3(Mathf.Cos(angle) * reach, up, Mathf.Sin(angle) * reach);
                if (i > 0 && i % 2 == 0)
                {
                    builder.Tube(top - Vector3.up * 0.5f, centre, 0.07f * fullness + 0.03f, 0.03f, 5, bark, bark, 0.15f, 0.5f, false, false);
                }

                float r = radius * (0.5f + (float)random.NextDouble() * 0.3f) * (0.8f + 0.2f * fullness);
                builder.Blob(centre, new Vector3(r, r * 0.85f, r), 12, 8, dark, Tint(light, random), 0.2f, (float)random.NextDouble() * 50f, 0.35f, 0.9f);
            }
        }

        /// <summary>Spruce and larch: a straight trunk under stacked skirts that narrow to the tip.</summary>
        private static void Conifer(WorldMeshBuilder builder, System.Random random, Color dark, Color light, float minHeight, float maxHeight, int tiers, float girth)
        {
            float height = Mathf.Lerp(minHeight, maxHeight, (float)random.NextDouble());
            builder.Tube(Vector3.zero, new Vector3(0f, height * 0.9f, 0f), 0.24f, 0.04f, 7, Bark * 0.8f, Bark, 0f, 0.5f, false, false);
            float baseRadius = height * girth * (0.85f + (float)random.NextDouble() * 0.3f);
            float bare = height * (0.1f + (float)random.NextDouble() * 0.08f);
            float tierHeight = (height - bare) / tiers;
            for (int i = 0; i < tiers; i++)
            {
                float f = i / (float)tiers;
                float radius = baseRadius * (1f - f * 0.82f);
                float y = bare + i * tierHeight * 0.95f;
                var lean = new Vector3(((float)random.NextDouble() - 0.5f) * 0.12f, 0f, ((float)random.NextDouble() - 0.5f) * 0.12f) * radius;
                builder.Cone(new Vector3(0f, y, 0f) + lean, Vector3.up, radius, tierHeight * 1.75f, 9, dark, Tint(light, random), 0.15f + f * 0.5f, 0.3f + f * 0.7f, true);
            }
        }

        private static void Bush(WorldMeshBuilder builder, System.Random random, Color dark, Color light, bool flowering)
        {
            int clumps = 2 + random.Next(3);
            Color[] blooms = { new Color(0.6f, 0.5f, 0.75f), new Color(0.9f, 0.5f, 0.65f), new Color(0.95f, 0.85f, 0.4f), new Color(0.95f, 0.95f, 0.9f) };
            Color bloom = blooms[random.Next(blooms.Length)];
            for (int i = 0; i < clumps; i++)
            {
                float r = 0.45f + (float)random.NextDouble() * 0.45f;
                var centre = new Vector3(((float)random.NextDouble() - 0.5f) * 0.9f, r * 0.6f, ((float)random.NextDouble() - 0.5f) * 0.9f);
                Color top = flowering ? Color.Lerp(light, bloom, 0.75f) : Tint(light, random);
                builder.Blob(centre, new Vector3(r, r * 0.75f, r), 8, 5, dark, top, 0.25f, (float)random.NextDouble() * 50f, 0.1f, 0.5f);
            }
        }

        /// <summary>Hazel: four to six thin stems fanning out from the ground, small leafy clumps along their upper half.</summary>
        private static void Hazel(WorldMeshBuilder builder, System.Random random, Color dark, Color light)
        {
            float height = 3f + (float)random.NextDouble() * 2f;
            var stem = new Color(0.45f, 0.36f, 0.28f);
            int stems = 4 + random.Next(3);
            for (int i = 0; i < stems; i++)
            {
                float angle = i / (float)stems * Mathf.PI * 2f + (float)random.NextDouble() * 0.8f;
                var lean = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (0.35f + (float)random.NextDouble() * 0.5f);
                Vector3 top = lean * height * 0.45f + Vector3.up * (height * (0.8f + (float)random.NextDouble() * 0.2f));
                builder.Tube(lean * 0.15f, top, 0.05f, 0.02f, 4, stem * 0.85f, stem, 0f, 0.5f, false, false);
                float r = height * (0.2f + (float)random.NextDouble() * 0.08f);
                builder.Blob(Vector3.Lerp(Vector3.zero, top, 0.72f), new Vector3(r, r * 0.9f, r), 9, 6, dark, Tint(light, random), 0.25f, (float)random.NextDouble() * 50f, 0.2f, 0.7f);
            }
        }

        private static void Rock(WorldMeshBuilder builder, System.Random random, Color dark, Color light)
        {
            float r = 0.5f + (float)random.NextDouble() * 0.7f;
            builder.Blob(new Vector3(0f, r * 0.25f, 0f), new Vector3(r * (1f + (float)random.NextDouble() * 0.6f), r * (0.55f + (float)random.NextDouble() * 0.3f), r), 8, 5, dark, light, 0.35f, (float)random.NextDouble() * 50f);
            if (random.NextDouble() < 0.5)
            {
                float r2 = r * 0.5f;
                builder.Blob(new Vector3(r * 0.9f, r2 * 0.3f, r * 0.3f), new Vector3(r2 * 1.2f, r2 * 0.7f, r2), 7, 4, dark, light, 0.35f, (float)random.NextDouble() * 50f);
            }
        }

        /// <summary>A slightly bent, tapering trunk from the origin; returns its top.</summary>
        private static Vector3 Trunk(WorldMeshBuilder builder, System.Random random, float height, float baseRadius, float topRadius, Color bark, float bendM)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            var bend = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (bendM * (float)random.NextDouble());
            var points = new List<Vector3>();
            var radii = new List<float>();
            const int steps = 5;
            for (int i = 0; i <= steps; i++)
            {
                float f = i / (float)steps;
                points.Add(new Vector3(0f, f * height, 0f) + bend * Mathf.Sin(f * Mathf.PI * 0.5f) * f);
                radii.Add(Mathf.Lerp(baseRadius, topRadius, f) * (i == 0 ? 1.35f : 1f));
            }

            builder.Pipe(points, radii, 7, bark * 0.8f, bark, 0f, 0.3f);
            return points[steps];
        }

        private static Color Tint(Color colour, System.Random random)
        {
            float v = 0.9f + (float)random.NextDouble() * 0.2f;
            float warm = ((float)random.NextDouble() - 0.5f) * 0.06f;
            return new Color(colour.r * v + warm, colour.g * v, colour.b * v - warm * 0.5f, 1f);
        }

        private static Vector3 Jitter(System.Random random, float amount)
        {
            return new Vector3(((float)random.NextDouble() - 0.5f) * 2f * amount, 0f, ((float)random.NextDouble() - 0.5f) * 2f * amount);
        }
    }
}
