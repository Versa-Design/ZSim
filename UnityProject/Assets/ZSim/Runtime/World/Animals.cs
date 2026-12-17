#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Herds in the meadows (cows in the mountain meadows): small groups of cows and sheep a little
    /// way off the road in the mountain worlds, and a few sheep under the trees of the coast. Generated bodies in the
    /// world's style; some graze, some look up and turn their head slowly towards the rider when he comes near.
    /// </summary>
    public sealed class Animals
    {
        private struct Animal
        {
            public Transform Head;
            public Vector3 Position;
            public float Phase;
            public bool Grazing;
            public float RestPitch;
        }

        private readonly WorldContext context;
        private readonly List<Animal> animals = new List<Animal>();

        public Animals(WorldContext context)
        {
            this.context = context;
        }

        public int Count => animals.Count;

        /// <param name="herds">Extra herd centres (the mountain pastures): a herd of cows each, on top of the usual ones.</param>
        public void Build(Transform parent, IReadOnlyList<Vector3>? herds = null)
        {
            if (context.Theme == RouteWorldTheme.City)
            {
                return;
            }

            var random = new System.Random(context.Seed + 701);
            bool mountain = context.Theme == RouteWorldTheme.Mountain;
            RouteTrack track = context.Track;
            double length = track.LastS - track.FirstS;
            double gap = (mountain ? 650.0 : 900.0) * System.Math.Max(1.0, length / 25000.0) / Mathf.Max(0.3f, context.Density);
            // Asturias (W2): the brown valley and mountain breeds, plain coats from tawny to dark chestnut.
            var cowBodies = context.Asturias
                ? new[] { CowBody(new Color(0.6f, 0.4f, 0.24f), new Color(0.6f, 0.4f, 0.24f)), CowBody(new Color(0.46f, 0.29f, 0.17f), new Color(0.46f, 0.29f, 0.17f)), CowBody(new Color(0.7f, 0.52f, 0.33f), new Color(0.62f, 0.44f, 0.27f)) }
                : new[] { CowBody(new Color(0.42f, 0.27f, 0.17f), new Color(0.9f, 0.88f, 0.82f)), CowBody(new Color(0.88f, 0.85f, 0.78f), new Color(0.2f, 0.17f, 0.15f)), CowBody(new Color(0.62f, 0.52f, 0.4f), new Color(0.62f, 0.52f, 0.4f)) };
            Mesh cowHead = CowHead(new Color(0.42f, 0.3f, 0.22f));
            Mesh sheepBody = SheepBody();
            Mesh sheepHead = SheepHead();
            var centres = new List<(Vector3 Centre, bool Cows, int Herd, float Width, float Spread)>();
            if (herds != null)
            {
                foreach (Vector3 pasture in herds)
                {
                    centres.Add((pasture, true, 4 + random.Next(3), 0f, 8f));
                }
            }

            for (double s = track.FirstS + gap * (0.3 + random.NextDouble() * 0.5); s < track.LastS - 100.0; s += gap * (0.6 + random.NextDouble() * 0.8))
            {
                bool cows = mountain && random.NextDouble() < 0.55;
                int herd = cows ? 4 + random.Next(4) : 5 + random.Next(6);
                int side = random.NextDouble() < 0.5 ? -1 : 1;
                // Mountain herds graze within sight of the road, others further out.
                float lateral = mountain ? 14f + (float)random.NextDouble() * 24f : 22f + (float)random.NextDouble() * 38f;
                if (context.Repeated(s))
                {
                    continue;
                }

                Vector3 centre = context.RoadPoint(s, side * lateral, out _, out _, out float width);
                centres.Add((centre, cows, herd, width, cows ? 14f : 9f));
            }

            foreach ((Vector3 centre, bool cows, int herd, float width, float herdSpread) in centres)
            {
                for (int i = 0; i < herd; i++)
                {
                    float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                    float spread = Mathf.Sqrt((float)random.NextDouble()) * herdSpread;
                    float yaw = (float)random.NextDouble() * 360f;
                    bool grazing = random.NextDouble() < 0.6;
                    float scale = 0.9f + (float)random.NextDouble() * 0.25f;
                    float phase = (float)random.NextDouble() * 20f;
                    int body = random.Next(cowBodies.Length);
                    Vector3 p = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * spread;
                    float ground = context.Probe(p.x, p.z, out float distance);
                    if (ground < context.ShoreY || distance < width * 0.5f + 9f)
                    {
                        continue;
                    }

                    // Not on a slope too steep to stand on.
                    float slope = Mathf.Abs(context.Ground(p.x + 2f, p.z) - ground) + Mathf.Abs(context.Ground(p.x, p.z + 2f) - ground);
                    if (slope > 1.6f)
                    {
                        continue;
                    }

                    // On the ground as built, not the formula, so the hooves meet the grass.
                    p.y = context.SurfaceHeight(p.x, p.z) - 0.03f;
                    GameObject animal = context.AddMesh(parent, cows ? "Cow" : "Sheep", cows ? cowBodies[body] : sheepBody, context.Solid, context.SingleSmallLayer);
                    animal.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
                    animal.transform.localScale = Vector3.one * scale;
                    var neck = new GameObject("Neck");
                    neck.layer = context.SingleSmallLayer;
                    neck.transform.SetParent(animal.transform, false);
                    neck.transform.localPosition = cows ? new Vector3(0f, 1.22f, 0.78f) : new Vector3(0f, 0.62f, 0.4f);
                    context.AddMesh(neck.transform, "Head", cows ? cowHead : sheepHead, context.Solid, context.SingleSmallLayer);
                    float restPitch = grazing ? (cows ? 62f : 58f) : -6f;
                    neck.transform.localRotation = Quaternion.Euler(restPitch, 0f, 0f);
                    animals.Add(new Animal { Head = neck.transform, Position = p, Phase = phase, Grazing = grazing, RestPitch = restPitch });
                }
            }
        }

        /// <summary>Heads move: grazing animals nod as they crop the grass, the others look around and watch the rider pass.</summary>
        public void Tick(float time)
        {
            for (int i = 0; i < animals.Count; i++)
            {
                Animal animal = animals[i];
                Vector3 to = context.NearestViewer(animal.Position).position - animal.Position;
                float distance2 = to.x * to.x + to.z * to.z;
                if (distance2 > 160f * 160f)
                {
                    continue;
                }

                float t = time + animal.Phase;
                if (animal.Grazing && distance2 > 30f * 30f)
                {
                    animal.Head.localRotation = Quaternion.Euler(animal.RestPitch + Mathf.Sin(t * 2.4f) * 4f, Mathf.Sin(t * 0.5f) * 10f, 0f);
                }
                else
                {
                    // Head up; within 45 m it turns towards the rider (as far as a neck goes).
                    Vector3 local = animal.Head.parent.InverseTransformDirection(to);
                    float towards = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -70f, 70f);
                    float yaw = distance2 < 45f * 45f ? towards : Mathf.Sin(t * 0.35f) * 35f;
                    Quaternion wanted = Quaternion.Euler(-6f, yaw, 0f);
                    animal.Head.localRotation = Quaternion.Slerp(animal.Head.localRotation, wanted, 0.04f);
                }
            }
        }

        /// <summary>A cow about 1.4 m at the shoulder, facing +z, with patches of a second colour; the head is a separate mesh on the neck pivot.</summary>
        private static Mesh CowBody(Color coat, Color patch)
        {
            var builder = new WorldMeshBuilder();
            builder.Blob(new Vector3(0f, 1.02f, 0f), new Vector3(0.4f, 0.4f, 0.92f), 12, 8, coat * 0.85f, coat, 0.08f, 2.3f);
            builder.Blob(new Vector3(0.12f, 1.12f, -0.25f), new Vector3(0.33f, 0.33f, 0.42f), 9, 6, patch, patch, 0.12f, 5.1f);
            builder.Blob(new Vector3(-0.14f, 1.0f, 0.35f), new Vector3(0.31f, 0.36f, 0.33f), 9, 6, patch, patch, 0.12f, 8.4f);
            builder.Tube(new Vector3(0f, 1.1f, 0.6f), new Vector3(0f, 1.24f, 0.86f), 0.2f, 0.15f, 8, coat, coat, 0f, 0f, false, false);
            Color leg = coat * 0.8f;
            foreach (float x in new[] { -0.2f, 0.2f })
            {
                foreach (float z in new[] { -0.6f, 0.55f })
                {
                    builder.Tube(new Vector3(x, 0f, z), new Vector3(x, 0.8f, z), 0.055f, 0.085f, 6, new Color(0.2f, 0.18f, 0.16f), leg, 0f, 0f, true, false);
                }
            }

            builder.Tube(new Vector3(0f, 1.25f, -0.88f), new Vector3(0f, 0.45f, -0.98f), 0.025f, 0.02f, 4, leg, leg);
            builder.Blob(new Vector3(0f, 0.68f, -0.1f), new Vector3(0.14f, 0.1f, 0.18f), 6, 4, new Color(0.85f, 0.65f, 0.6f), new Color(0.85f, 0.65f, 0.6f));
            return builder.ToMesh("Cow");
        }

        private static Mesh CowHead(Color coat)
        {
            var builder = new WorldMeshBuilder();
            builder.Blob(new Vector3(0f, 0f, 0.2f), new Vector3(0.15f, 0.17f, 0.27f), 10, 6, coat * 0.9f, coat);
            builder.Blob(new Vector3(0f, -0.05f, 0.42f), new Vector3(0.11f, 0.1f, 0.1f), 8, 5, new Color(0.85f, 0.68f, 0.62f), new Color(0.85f, 0.68f, 0.62f));
            foreach (int side in new[] { -1, 1 })
            {
                builder.Blob(new Vector3(side * 0.19f, 0.07f, 0.08f), new Vector3(0.09f, 0.03f, 0.06f), 6, 4, coat, coat);
                builder.Cone(new Vector3(side * 0.09f, 0.14f, 0.1f), new Vector3(side * 0.6f, 1f, 0f), 0.025f, 0.12f, 5, new Color(0.9f, 0.88f, 0.8f), new Color(0.6f, 0.58f, 0.5f), 0f, 0f, false);
            }

            return builder.ToMesh("Cow head");
        }

        /// <summary>A sheep about 0.7 m at the back, facing +z: a lumpy fleece on four dark legs.</summary>
        private static Mesh SheepBody()
        {
            var builder = new WorldMeshBuilder();
            var wool = new Color(0.9f, 0.88f, 0.8f);
            builder.Blob(new Vector3(0f, 0.55f, 0f), new Vector3(0.28f, 0.27f, 0.46f), 12, 8, wool * 0.82f, wool, 0.16f, 3.3f);
            var leg = new Color(0.2f, 0.18f, 0.16f);
            foreach (float x in new[] { -0.13f, 0.13f })
            {
                foreach (float z in new[] { -0.28f, 0.27f })
                {
                    builder.Tube(new Vector3(x, 0f, z), new Vector3(x, 0.38f, z), 0.028f, 0.04f, 5, leg, leg, 0f, 0f, true, false);
                }
            }

            return builder.ToMesh("Sheep");
        }

        private static Mesh SheepHead()
        {
            var builder = new WorldMeshBuilder();
            var face = new Color(0.22f, 0.2f, 0.18f);
            builder.Blob(new Vector3(0f, 0f, 0.13f), new Vector3(0.085f, 0.095f, 0.15f), 8, 5, face, face * 1.2f);
            foreach (int side in new[] { -1, 1 })
            {
                builder.Blob(new Vector3(side * 0.1f, 0.03f, 0.05f), new Vector3(0.05f, 0.02f, 0.035f), 5, 3, face, face);
            }

            return builder.ToMesh("Sheep head");
        }
    }
}
