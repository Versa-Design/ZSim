#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Confetti at the arches: when the rider rides under one, two fountains of paper rise from the
    /// tops of its legs and flutter down over the road. One small mesh rewritten each frame while pieces are in the
    /// air; nothing runs otherwise.
    /// </summary>
    public sealed class Confetti
    {
        private const int Pieces = 180;
        private const float LifeS = 5.5f;

        private static readonly Color[] Colours =
        {
            WorldContext.ZycleRed, WorldContext.OffWhite, new Color(0.96f, 0.8f, 0.2f), new Color(0.16f, 0.45f, 0.78f), new Color(0.15f, 0.62f, 0.4f), new Color(0.95f, 0.5f, 0.14f),
        };

        private readonly WorldContext context;
        private readonly List<(Vector3 centre, Vector3 right, float halfWidth)> arches = new List<(Vector3, Vector3, float)>();
        private readonly Vector3[] positions = new Vector3[Pieces];
        private readonly Vector3[] velocities = new Vector3[Pieces];
        private readonly float[] phases = new float[Pieces];
        private readonly Vector3[] vertices = new Vector3[Pieces * 4];
        private readonly System.Random random;
        private GameObject? holder;
        private Mesh? mesh;
        private float age = float.MaxValue;
        private int lastArch = -1;
        private float sinceBurst = float.MaxValue;

        public Confetti(WorldContext context)
        {
            this.context = context;
            random = new System.Random(context.Seed + 601);
        }

        public int BurstCount { get; private set; }

        public void Build(Transform parent, IReadOnlyList<RoadsideEvent> events)
        {
            foreach (RoadsideEvent roadsideEvent in events)
            {
                Vector3 centre = context.RoadPoint(roadsideEvent.S, 0f, out _, out Vector3 right, out float width);
                arches.Add((centre, right, width * 0.5f + 1.1f));
            }

            mesh = new Mesh { name = "Confetti" };
            mesh.MarkDynamic();
            var colours = new Color[Pieces * 4];
            var normals = new Vector3[Pieces * 4];
            var triangles = new int[Pieces * 6];
            for (int i = 0; i < Pieces; i++)
            {
                Color colour = Colours[i % Colours.Length];
                colour.a = 0f;
                for (int k = 0; k < 4; k++)
                {
                    colours[i * 4 + k] = colour;
                    normals[i * 4 + k] = Vector3.up;
                }

                triangles[i * 6] = i * 4;
                triangles[i * 6 + 1] = i * 4 + 1;
                triangles[i * 6 + 2] = i * 4 + 2;
                triangles[i * 6 + 3] = i * 4;
                triangles[i * 6 + 4] = i * 4 + 2;
                triangles[i * 6 + 5] = i * 4 + 3;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colours;
            mesh.triangles = triangles;
            holder = context.AddMesh(parent, "Confetti", mesh, context.Sheet, context.NearLayer, false);
            holder.SetActive(false);
        }

        /// <summary>One more arch to fire under (an arch raised during the ride).</summary>
        public void AddArch(in RoadsideEvent roadsideEvent)
        {
            Vector3 centre = context.RoadPoint(roadsideEvent.S, 0f, out _, out Vector3 right, out float width);
            arches.Add((centre, right, width * 0.5f + 1.1f));
        }

        public void Tick(float time, float deltaTime)
        {
            if (mesh == null || holder == null)
            {
                return;
            }

            sinceBurst += deltaTime;
            for (int i = 0; i < arches.Count; i++)
            {
                Vector3 to = arches[i].centre - context.NearestViewer(arches[i].centre).position;
                to.y = 0f;
                // Under the arch; not again for the same arch until another one has fired or a minute has passed.
                if (to.sqrMagnitude < 4.5f * 4.5f && (i != lastArch || sinceBurst > 60f))
                {
                    Burst(i);
                }
            }

            if (age > LifeS)
            {
                if (holder.activeSelf)
                {
                    holder.SetActive(false);
                }

                return;
            }

            age += deltaTime;
            float fade = Mathf.Clamp01((LifeS - age) / 0.8f);
            for (int i = 0; i < Pieces; i++)
            {
                // Paper: thrown up, quickly slowed by the air, then drifting down while it tumbles.
                Vector3 velocity = velocities[i];
                velocity += Vector3.down * (9.81f * deltaTime);
                velocity -= velocity * Mathf.Min(1f, 2.2f * deltaTime);
                velocity.y = Mathf.Max(velocity.y, -1.3f - 0.5f * Mathf.Sin(phases[i]));
                velocities[i] = velocity;
                float t = time * 7f + phases[i];
                positions[i] += (velocity + new Vector3(Mathf.Sin(t * 0.6f), 0f, Mathf.Cos(t * 0.5f)) * 0.6f) * deltaTime;
                float size = 0.055f * fade;
                var u = new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f) * size;
                var w = new Vector3(0f, Mathf.Cos(t * 1.3f + phases[i]), Mathf.Sin(t * 1.3f + phases[i])) * (size * 0.6f);
                Vector3 p = positions[i];
                vertices[i * 4] = p - u - w;
                vertices[i * 4 + 1] = p + u - w;
                vertices[i * 4 + 2] = p + u + w;
                vertices[i * 4 + 3] = p - u + w;
            }

            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }

        private void Burst(int arch)
        {
            lastArch = arch;
            sinceBurst = 0f;
            age = 0f;
            BurstCount++;
            (Vector3 centre, Vector3 right, float halfWidth) = arches[arch];
            for (int i = 0; i < Pieces; i++)
            {
                int side = i % 2 == 0 ? -1 : 1;
                positions[i] = centre + right * (side * halfWidth) + Vector3.up * (5.2f + (float)random.NextDouble() * 0.4f);
                // Up and towards the middle of the road, with a wide spread.
                var spread = new Vector3((float)random.NextDouble() - 0.5f, 0f, (float)random.NextDouble() - 0.5f) * 5f;
                velocities[i] = Vector3.up * (5f + (float)random.NextDouble() * 5f) - right * (side * (2f + (float)random.NextDouble() * 4f)) + spread;
                phases[i] = (float)random.NextDouble() * 6.283f;
            }

            holder!.SetActive(true);
        }
    }
}
