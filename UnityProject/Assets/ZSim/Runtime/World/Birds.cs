#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Birds around the rider: gulls wheeling over the coast, flocks of small birds that cross the road
    /// inland and in town, and a raptor soaring high in the mountains. A flock circles an anchor ahead of the rider
    /// and, once the rider has left it behind, starts again further up the road, far enough away that it is not
    /// seen appearing. Each bird is a body with two wings on pivots, flapped here.
    /// </summary>
    public sealed class Birds
    {
        private enum Kind
        {
            Gull,
            Small,
            Raptor,
        }

        private sealed class Flock
        {
            public Kind Kind;
            public Vector3 Anchor;
            public Vector3 Drift;
            public float RadiusM;
            public float HeightM;
            public int First;
            public int Count;
        }

        private struct Bird
        {
            public Transform Root;
            public Transform WingL;
            public Transform WingR;
            public float Phase;
            public float OrbitRadius;
            public float OrbitSpeed;
            public float HeightOffset;
            public float FlapHz;
            public float Size;
        }

        private readonly WorldContext context;
        private readonly List<Flock> flocks = new List<Flock>();
        private Bird[] birds = Array.Empty<Bird>();
        private System.Random random = new System.Random(1);

        public Birds(WorldContext context)
        {
            this.context = context;
        }

        public int Count => birds.Length;

        public void Build(Transform parent)
        {
            random = new System.Random(context.Seed + 307);
            var list = new List<Bird>();
            var white = new Color(0.95f, 0.95f, 0.93f);
            var grey = new Color(0.62f, 0.65f, 0.7f);
            var dark = new Color(0.16f, 0.15f, 0.15f);
            var brown = new Color(0.36f, 0.26f, 0.17f);
            Mesh gullBody = BodyMesh(white, grey, new Color(0.95f, 0.7f, 0.2f));
            Mesh gullWing = WingMesh(white, grey, dark);
            Mesh smallBody = BodyMesh(dark * 1.3f, dark, dark);
            Mesh smallWing = WingMesh(dark * 1.2f, dark, dark);
            Mesh raptorBody = BodyMesh(brown, brown * 0.8f, new Color(0.9f, 0.75f, 0.3f));
            Mesh raptorWing = WingMesh(brown * 1.1f, brown * 0.8f, dark);

            int scale = Mathf.Max(1, Mathf.RoundToInt(2 * context.Density));
            if (context.Theme == RouteWorldTheme.Coast)
            {
                AddFlock(parent, list, Kind.Gull, 8, gullBody, gullWing, 1.45f);
                for (int i = 1; i < scale; i++)
                {
                    AddFlock(parent, list, Kind.Gull, 5, gullBody, gullWing, 1.45f);
                }

                AddFlock(parent, list, Kind.Small, 14, smallBody, smallWing, 0.42f);
            }
            else if (context.Theme == RouteWorldTheme.Mountain)
            {
                AddFlock(parent, list, Kind.Raptor, 1, raptorBody, raptorWing, 2.0f);
                AddFlock(parent, list, Kind.Raptor, 2, raptorBody, raptorWing, 1.7f);
                AddFlock(parent, list, Kind.Small, 12, smallBody, smallWing, 0.42f);
            }
            else
            {
                for (int i = 0; i < 1 + scale; i++)
                {
                    AddFlock(parent, list, Kind.Small, 12, smallBody, smallWing, 0.42f);
                }
            }

            birds = list.ToArray();
            foreach (Flock flock in flocks)
            {
                Restart(flock, true);
            }
        }

        public void Tick(float time, float deltaTime)
        {
            int turn = 0;
            foreach (Flock flock in flocks)
            {
                // Split screen: the flocks are shared out between the riders, each staying around its own.
                Transform rider = context.ViewerInTurn(turn++);
                Vector3 viewer = rider.position;
                Vector3 heading = rider.forward;
                flock.Anchor += flock.Drift * deltaTime;
                Vector3 to = flock.Anchor - viewer;
                to.y = 0f;
                float ahead = Vector3.Dot(to, heading);
                if (ahead < -60f || to.sqrMagnitude > 290f * 290f)
                {
                    Restart(flock, false, rider);
                }

                for (int i = flock.First; i < flock.First + flock.Count; i++)
                {
                    ref Bird bird = ref birds[i];
                    float a = time * bird.OrbitSpeed + bird.Phase;
                    // A wobbling circle around the anchor; the bird looks along its path and banks into the turn.
                    float radius = bird.OrbitRadius * (1f + 0.25f * Mathf.Sin(a * 0.37f + bird.Phase));
                    var offset = new Vector3(Mathf.Cos(a) * radius, bird.HeightOffset + Mathf.Sin(a * 0.6f + bird.Phase * 2f) * flock.HeightM * 0.12f, Mathf.Sin(a) * radius * 0.8f);
                    Vector3 position = flock.Anchor + offset;
                    var tangent = new Vector3(-Mathf.Sin(a), 0.1f * Mathf.Cos(a * 0.6f + bird.Phase * 2f), Mathf.Cos(a) * 0.8f) * Mathf.Sign(bird.OrbitSpeed);
                    tangent += flock.Drift * 0.05f;
                    float bank = -Mathf.Sign(bird.OrbitSpeed) * Mathf.Clamp(22f * Mathf.Abs(bird.OrbitSpeed) * 2f, 8f, 32f);
                    bird.Root.SetPositionAndRotation(position, Quaternion.LookRotation(tangent.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, bank));

                    float flap;
                    if (flock.Kind == Kind.Raptor)
                    {
                        flap = 8f + 3f * Mathf.Sin(time * 0.7f + bird.Phase);
                    }
                    else if (flock.Kind == Kind.Gull)
                    {
                        // A few beats, then a glide on set wings.
                        float cycle = Mathf.Repeat(time * 0.22f + bird.Phase, 1f);
                        float beating = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.4f, cycle));
                        flap = Mathf.Lerp(6f, Mathf.Sin(time * bird.FlapHz * 6.283f + bird.Phase) * 32f + 4f, beating);
                    }
                    else
                    {
                        flap = Mathf.Sin(time * bird.FlapHz * 6.283f + bird.Phase) * 48f;
                    }

                    bird.WingL.localRotation = Quaternion.Euler(0f, 0f, -flap);
                    bird.WingR.localRotation = Quaternion.Euler(0f, 0f, flap);
                }
            }
        }

        /// <summary>Moves a flock to a new place ahead of the rider (anywhere around the rider the first time).</summary>
        private void Restart(Flock flock, bool first, Transform? around = null)
        {
            Transform rider = around != null ? around : context.Viewer;
            Vector3 viewer = rider.position;
            Vector3 heading = rider.forward;
            heading.y = 0f;
            heading = heading.sqrMagnitude > 1e-4f ? heading.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, heading);
            float ahead = first ? 35f + (float)random.NextDouble() * 110f : 170f + (float)random.NextDouble() * 60f;
            float across = ((float)random.NextDouble() - 0.5f) * (flock.Kind == Kind.Raptor ? 220f : 50f);
            if (flock.Kind == Kind.Gull && context.HasSea)
            {
                // Gulls keep to the sea side of the road.
                var seaward = new Vector3(context.SeaDirection.x, 0f, context.SeaDirection.y);
                across = Mathf.Sign(Vector3.Dot(side, seaward)) * (4f + (float)random.NextDouble() * 38f);
            }

            Vector3 anchor = viewer + heading * ahead + side * across;
            float ground = Mathf.Max(context.Ground(anchor.x, anchor.z), context.HasSea ? context.SeaLevelY : float.MinValue);
            anchor.y = Mathf.Max(ground, viewer.y - 5f) + flock.HeightM;
            flock.Anchor = anchor;
            float speed = flock.Kind == Kind.Small ? 4.5f : flock.Kind == Kind.Gull ? 1.5f : 0.6f;
            float angle = (float)random.NextDouble() * 6.283f;
            flock.Drift = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * speed;
        }

        private void AddFlock(Transform parent, List<Bird> list, Kind kind, int count, Mesh body, Mesh wing, float wingspanM)
        {
            var flock = new Flock
            {
                Kind = kind,
                First = list.Count,
                Count = count,
                RadiusM = kind == Kind.Raptor ? 45f : kind == Kind.Gull ? 16f : 8f,
                HeightM = kind == Kind.Raptor ? 60f : kind == Kind.Gull ? 9f + (float)random.NextDouble() * 8f : 5f + (float)random.NextDouble() * 5f,
            };
            float direction = random.NextDouble() < 0.5 ? -1f : 1f;
            for (int i = 0; i < count; i++)
            {
                float size = wingspanM * (0.88f + (float)random.NextDouble() * 0.24f);
                var root = new GameObject(kind + " " + (list.Count + 1));
                root.layer = context.FarLayer;
                root.transform.SetParent(parent, false);
                root.transform.localScale = Vector3.one * size;
                context.AddMesh(root.transform, "Body", body, context.Solid, context.FarLayer, false);
                var left = new GameObject("WingL");
                left.transform.SetParent(root.transform, false);
                left.transform.localPosition = new Vector3(-0.035f, 0.01f, 0.02f);
                GameObject leftMesh = context.AddMesh(left.transform, "Wing", wing, context.Sheet, context.FarLayer, false);
                leftMesh.transform.localScale = new Vector3(-1f, 1f, 1f);
                var right = new GameObject("WingR");
                right.transform.SetParent(root.transform, false);
                right.transform.localPosition = new Vector3(0.035f, 0.01f, 0.02f);
                context.AddMesh(right.transform, "Wing", wing, context.Sheet, context.FarLayer, false);

                // Angular speed from the bird's air speed over its own circle.
                float orbit = flock.RadiusM * (0.45f + (float)random.NextDouble() * 0.75f);
                float airSpeed = kind == Kind.Small ? 9f + (float)random.NextDouble() * 3f : kind == Kind.Gull ? 7f + (float)random.NextDouble() * 3f : 9f;
                list.Add(new Bird
                {
                    Root = root.transform,
                    WingL = left.transform,
                    WingR = right.transform,
                    Phase = (float)random.NextDouble() * 6.283f,
                    OrbitRadius = orbit,
                    OrbitSpeed = direction * airSpeed / orbit,
                    HeightOffset = ((float)random.NextDouble() - 0.5f) * flock.HeightM * 0.35f,
                    FlapHz = kind == Kind.Small ? 5.5f + (float)random.NextDouble() * 2f : 2.6f + (float)random.NextDouble() * 0.6f,
                    Size = size,
                });
            }

            flocks.Add(flock);
        }

        /// <summary>A bird one wingspan unit wide: the body lies along +z, about 0.42 long.</summary>
        private static Mesh BodyMesh(Color top, Color belly, Color beak)
        {
            var builder = new WorldMeshBuilder();
            builder.Blob(new Vector3(0f, 0f, 0f), new Vector3(0.05f, 0.045f, 0.16f), 8, 6, belly, top);
            builder.Blob(new Vector3(0f, 0.012f, 0.16f), new Vector3(0.034f, 0.032f, 0.04f), 8, 5, top, top);
            builder.Cone(new Vector3(0f, 0.008f, 0.19f), Vector3.forward, 0.012f, 0.045f, 5, beak, beak, 0f, 0f, false);
            builder.Quad(new Vector3(-0.035f, 0.005f, -0.13f), new Vector3(-0.05f, 0.005f, -0.25f), new Vector3(0.05f, 0.005f, -0.25f), new Vector3(0.035f, 0.005f, -0.13f), top);
            return builder.ToMesh("Bird body");
        }

        /// <summary>The right wing from its root at the origin out along +x (half a unit), swept and pointed; drawn on both faces.</summary>
        private static Mesh WingMesh(Color inner, Color outer, Color tip)
        {
            var builder = new WorldMeshBuilder();
            builder.Quad(new Vector3(0f, 0f, 0.07f), new Vector3(0f, 0f, -0.07f), new Vector3(0.22f, 0.012f, -0.075f), new Vector3(0.24f, 0.012f, 0.055f), inner);
            builder.Quad(new Vector3(0.24f, 0.012f, 0.055f), new Vector3(0.22f, 0.012f, -0.075f), new Vector3(0.4f, 0f, -0.1f), new Vector3(0.4f, 0f, 0f), outer);
            builder.Quad(new Vector3(0.4f, 0f, 0f), new Vector3(0.4f, 0f, -0.1f), new Vector3(0.5f, -0.012f, -0.115f), new Vector3(0.49f, -0.012f, -0.09f), tip);
            return builder.ToMesh("Bird wing");
        }
    }
}
