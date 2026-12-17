#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// People at the roadside (spectators with flags at KOMs and finishes): crowds behind the barriers of
    /// every arch, a few in front of the village houses and small groups along the route. Each is a generated body
    /// with two-part arms on shoulder and elbow pivots. Far from the rider they stand and shift their weight; as the
    /// rider approaches they turn to follow, and each cheers in its own way (waving, clapping, a fist in the air,
    /// jumping, a flag, filming) until the rider has passed. Only people near the rider are animated.
    /// </summary>
    public sealed class Spectators
    {
        private const float AnimateRangeM = 170f;
        private const float CheerStartM = 55f;
        private const float CheerFullM = 22f;

        private static readonly Color[] Skins =
        {
            new Color(0.93f, 0.76f, 0.63f), new Color(0.85f, 0.65f, 0.5f), new Color(0.72f, 0.52f, 0.38f), new Color(0.55f, 0.38f, 0.27f), new Color(0.4f, 0.27f, 0.19f),
        };

        private static readonly Color[] Shirts =
        {
            new Color(0.92f, 0.91f, 0.87f), new Color(0.15f, 0.25f, 0.5f), new Color(0.95f, 0.78f, 0.2f), new Color(0.35f, 0.62f, 0.85f), new Color(0.2f, 0.55f, 0.35f),
            new Color(0.93f, 0.5f, 0.16f), new Color(0.88f, 0.5f, 0.62f), new Color(0.5f, 0.52f, 0.56f), new Color(0.1f, 0.55f, 0.6f), new Color(0.45f, 0.3f, 0.62f),
            new Color(0.16f, 0.17f, 0.2f), new Color(0.75f, 0.85f, 0.45f),
        };

        private static readonly Color[] Trousers =
        {
            new Color(0.17f, 0.2f, 0.3f), new Color(0.3f, 0.36f, 0.5f), new Color(0.12f, 0.12f, 0.13f), new Color(0.6f, 0.55f, 0.42f), new Color(0.42f, 0.44f, 0.4f), new Color(0.75f, 0.72f, 0.65f),
        };

        private static readonly Color[] Hairs =
        {
            new Color(0.1f, 0.08f, 0.07f), new Color(0.3f, 0.2f, 0.12f), new Color(0.55f, 0.4f, 0.22f), new Color(0.8f, 0.68f, 0.4f), new Color(0.6f, 0.6f, 0.6f), new Color(0.45f, 0.16f, 0.1f),
        };

        private enum Cheer
        {
            WaveBoth,
            Clap,
            FistPump,
            Jump,
            Flag,
            Film,
        }

        private sealed class Variant
        {
            public Mesh Body = null!;
            public Mesh UpperArm = null!;
            public Mesh Forearm = null!;
            public float ShoulderHalfWidth;
        }

        private struct Person
        {
            public Transform Root;
            public Transform ShoulderL;
            public Transform ShoulderR;
            public Transform ElbowL;
            public Transform ElbowR;
            public Vector3 Position;
            public float RestYawDeg;
            public float YawDeg;
            public float Phase;
            public float Tempo;
            public float Excitement;
            public float Keenness;
            public Cheer Cheer;
            public bool Resting;
        }

        private readonly WorldContext context;
        private readonly List<Variant> variants = new List<Variant>();
        private Person[] people = Array.Empty<Person>();
        private readonly List<Mesh> flagMeshes = new List<Mesh>();
        private Mesh? poleMesh;
        private Mesh? phoneMesh;

        public Spectators(WorldContext context)
        {
            this.context = context;
        }

        public int Count => people.Length;

        /// <param name="spots">Groups at given places (the mountain features' visitors); they come on top of the usual crowd.</param>
        public void Build(Transform parent, IReadOnlyList<RoadsideEvent> events, IReadOnlyList<PeopleSpot>? spots = null)
        {
            var random = new System.Random(context.Seed + 211);
            BuildVariants(random);
            var list = new List<Person>();
            if (spots != null)
            {
                foreach (PeopleSpot spot in spots)
                {
                    for (int i = 0; i < spot.Size; i++)
                    {
                        Place(parent, list, random, spot.S + (random.NextDouble() - 0.5) * spot.SpreadM, spot.Side, spot.BeyondEdgeM + (float)random.NextDouble() * 0.8f);
                    }
                }
            }

            int cap = list.Count + Mathf.RoundToInt(280 * context.Density);
            foreach (RoadsideEvent roadsideEvent in events)
            {
                Crowd(parent, list, random, roadsideEvent.S - roadsideEvent.CrowdBeforeM, roadsideEvent.S + roadsideEvent.CrowdAfterM, roadsideEvent.CrowdPerMetre * context.Density, 1.45f, 2, cap);
            }

            if (!float.IsNaN(context.VillageCentreS))
            {
                Crowd(parent, list, random, context.VillageCentreS - context.VillageLengthM * 0.45f, context.VillageCentreS + context.VillageLengthM * 0.45f, 0.09f * context.Density, 2.4f, 3, cap);
            }

            // Small groups along the way: friends at a gate, a family at a bend. Denser in the city and on the climbs.
            double length = context.Track.LastS - context.Track.FirstS;
            double gap = context.Theme == RouteWorldTheme.City ? 160.0 : context.Theme == RouteWorldTheme.Mountain ? 220.0 : 420.0;
            gap *= Math.Max(1.0, length / 20000.0);
            for (double s = context.Track.FirstS + gap * (0.4 + random.NextDouble() * 0.4); s < context.Track.LastS - 60.0 && list.Count < cap; s += gap * (0.6 + random.NextDouble() * 0.8))
            {
                int size = 2 + random.Next(4);
                int side = random.NextDouble() < 0.5 ? -1 : 1;
                if (context.Repeated(s))
                {
                    continue;
                }

                for (int i = 0; i < size; i++)
                {
                    Place(parent, list, random, s + (random.NextDouble() - 0.5) * size * 1.1, side, 2.0f + (float)random.NextDouble() * 1.6f);
                }
            }

            people = list.ToArray();
        }

        /// <summary>Animates the people near the rider; the others keep their last pose.</summary>
        public void Tick(float time, float deltaTime)
        {
            bool several = context.Viewers.Count > 1;
            Vector3 viewer = context.Viewer.position;
            Vector3 heading = context.Viewer.forward;
            for (int i = 0; i < people.Length; i++)
            {
                ref Person person = ref people[i];
                if (several)
                {
                    // Split screen: everybody cheers the rider nearest to them.
                    Transform nearest = context.NearestViewer(person.Position);
                    viewer = nearest.position;
                    heading = nearest.forward;
                }

                Vector3 to = viewer - person.Position;
                float distance = new Vector2(to.x, to.z).magnitude;
                if (distance > AnimateRangeM)
                {
                    if (!person.Resting)
                    {
                        person.Excitement = 0f;
                        Pose(ref person, time);
                        person.Resting = true;
                    }

                    continue;
                }

                person.Resting = false;
                // Ahead of the rider the cheer builds with the approach; once passed it fades over a few metres.
                bool ahead = Vector3.Dot(-to, heading) > -6f;
                float near = Mathf.InverseLerp(CheerStartM * (0.7f + person.Keenness * 0.6f), CheerFullM, distance);
                float target = ahead ? Mathf.SmoothStep(0f, 1f, near) : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 8f, distance)) * 0.6f;
                target = Mathf.Max(target, 0.12f * person.Keenness);
                person.Excitement = Mathf.MoveTowards(person.Excitement, target, deltaTime * (target > person.Excitement ? 2.2f : 0.7f));

                // Turn to follow the rider when close, back to the road otherwise.
                float lookYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                float wantedYaw = distance < 70f ? lookYaw : person.RestYawDeg;
                person.YawDeg = Mathf.MoveTowardsAngle(person.YawDeg, wantedYaw, deltaTime * 140f);
                Pose(ref person, time);
            }
        }

        private void Pose(ref Person person, float time)
        {
            float e = person.Excitement;
            float t = time * person.Tempo + person.Phase;
            float beat = Mathf.Sin(t * 6.2f);
            float slow = Mathf.Sin(t * 1.1f);

            // Idle: arms down, weight shifting slowly.
            Quaternion shoulderL = Quaternion.Euler(4f * slow, 0f, -7f);
            Quaternion shoulderR = Quaternion.Euler(-4f * slow, 0f, 7f);
            Quaternion elbowL = Quaternion.Euler(-8f, 0f, 0f);
            Quaternion elbowR = Quaternion.Euler(-8f, 0f, 0f);
            Quaternion cheerShoulderL = shoulderL;
            Quaternion cheerShoulderR = shoulderR;
            Quaternion cheerElbowL = elbowL;
            Quaternion cheerElbowR = elbowR;
            float hop = 0f;
            switch (person.Cheer)
            {
                case Cheer.WaveBoth:
                    cheerShoulderL = Quaternion.Euler(0f, 0f, -(150f + 20f * beat));
                    cheerShoulderR = Quaternion.Euler(0f, 0f, 150f - 20f * beat);
                    cheerElbowL = Quaternion.Euler(0f, 0f, 22f + 18f * beat);
                    cheerElbowR = Quaternion.Euler(0f, 0f, -22f + 18f * beat);
                    break;
                case Cheer.Clap:
                {
                    float clap = 0.5f + 0.5f * Mathf.Sin(t * 11f);
                    cheerShoulderL = Quaternion.Euler(-62f, 0f, 27f - 20f * clap);
                    cheerShoulderR = Quaternion.Euler(-62f, 0f, -27f + 20f * clap);
                    cheerElbowL = Quaternion.Euler(-55f, 0f, 0f);
                    cheerElbowR = Quaternion.Euler(-55f, 0f, 0f);
                    break;
                }
                case Cheer.FistPump:
                    cheerShoulderR = Quaternion.Euler(-(135f + 30f * beat), 0f, 12f);
                    cheerElbowR = Quaternion.Euler(-(45f - 35f * beat), 0f, 0f);
                    cheerShoulderL = Quaternion.Euler(-20f, 0f, -14f);
                    cheerElbowL = Quaternion.Euler(-70f, 0f, 0f);
                    break;
                case Cheer.Jump:
                    cheerShoulderL = Quaternion.Euler(0f, 0f, -(165f + 8f * beat));
                    cheerShoulderR = Quaternion.Euler(0f, 0f, 165f + 8f * beat);
                    hop = Mathf.Abs(Mathf.Sin(t * 4.4f)) * 0.2f;
                    break;
                case Cheer.Flag:
                    cheerShoulderR = Quaternion.Euler(-12f * slow, 0f, 158f + 22f * Mathf.Sin(t * 2.6f));
                    cheerElbowR = Quaternion.Euler(0f, 0f, -8f);
                    cheerShoulderL = Quaternion.Euler(-30f, 0f, -20f - 10f * beat);
                    cheerElbowL = Quaternion.Euler(-60f, 0f, 0f);
                    break;
                case Cheer.Film:
                    cheerShoulderR = Quaternion.Euler(-88f, 0f, -6f);
                    cheerElbowR = Quaternion.Euler(-28f, 0f, 0f);
                    cheerShoulderL = Quaternion.Euler(-30f + 20f * beat, 0f, -30f);
                    cheerElbowL = Quaternion.Euler(-80f, 0f, 0f);
                    break;
            }

            // A flag bearer keeps the flag up even when calm; the others raise their arms with the excitement.
            // The arms go up in one movement once the excitement is there: a half-raised pose would hold everybody in a T.
            float raised = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.5f, e));
            float arms = person.Cheer == Cheer.Flag ? Mathf.Max(raised, 0.8f) : raised;
            person.ShoulderL.localRotation = Quaternion.Slerp(shoulderL, cheerShoulderL, arms);
            person.ShoulderR.localRotation = Quaternion.Slerp(shoulderR, cheerShoulderR, arms);
            person.ElbowL.localRotation = Quaternion.Slerp(elbowL, cheerElbowL, arms);
            person.ElbowR.localRotation = Quaternion.Slerp(elbowR, cheerElbowR, arms);
            float bounce = Mathf.Abs(beat) * 0.035f * e;
            person.Root.SetPositionAndRotation(
                person.Position + Vector3.up * (hop * e + bounce),
                Quaternion.Euler(0f, person.YawDeg, 1.6f * slow + 3f * beat * e));
        }

        private void Crowd(Transform parent, List<Person> list, System.Random random, double fromS, double toS, float perMetre, float firstRowM, int rows, int cap)
        {
            if (perMetre <= 0f)
            {
                return;
            }

            foreach (int side in new[] { -1, 1 })
            {
                double s = fromS + random.NextDouble() / perMetre;
                while (s < toS && list.Count < cap)
                {
                    int row = random.Next(rows);
                    Place(parent, list, random, s, side, firstRowM + row * 0.75f + (float)random.NextDouble() * 0.3f);
                    s += (0.35 + random.NextDouble() * 1.3) / perMetre;
                }
            }
        }

        private void Place(Transform parent, List<Person> list, System.Random random, double s, int side, float beyondEdgeM)
        {
            if (!context.Track.IsClosedLoop && (s < context.Track.FirstS + 1.0 || s > context.Track.LastS - 1.0))
            {
                return;
            }

            Vector3 p = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
            p += right * (side * (width * 0.5f + beyondEdgeM));
            float ground = context.Ground(p.x, p.z);
            // Nobody stands where they cannot see the road: on the beach, or more than a metre below the road beside them (a
            // river bank under a bridge, the low side of a bend on a slope).
            if (ground < context.ShoreY || ground < p.y - 1f)
            {
                return;
            }

            // Feet on the ground as built. Where the mesh and the formula part by more than 0.3 m (a bank between
            // two rows of the ground) or on the inside of a tight bend (where the rows fold), nobody stands.
            float surface = context.SurfaceHeight(p.x, p.z);
            if (Mathf.Abs(surface - ground) > 0.3f || InsideTightBend(s, side, forward))
            {
                return;
            }

            p.y = surface;
            Variant variant = variants[random.Next(variants.Count)];
            bool child = random.NextDouble() < 0.12;
            float scale = child ? 0.6f + (float)random.NextDouble() * 0.15f : 0.93f + (float)random.NextDouble() * 0.14f;
            var root = new GameObject("Spectator");
            root.layer = context.NearLayer;
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * scale;
            context.AddMesh(root.transform, "Body", variant.Body, context.Solid, context.NearLayer);
            Transform shoulderL = Pivot(root.transform, "ShoulderL", new Vector3(-variant.ShoulderHalfWidth, 1.4f, 0f));
            Transform shoulderR = Pivot(root.transform, "ShoulderR", new Vector3(variant.ShoulderHalfWidth, 1.4f, 0f));
            context.AddMesh(shoulderL, "Arm", variant.UpperArm, context.Solid, context.NearLayer);
            context.AddMesh(shoulderR, "Arm", variant.UpperArm, context.Solid, context.NearLayer);
            Transform elbowL = Pivot(shoulderL, "ElbowL", new Vector3(0f, -0.29f, 0f));
            Transform elbowR = Pivot(shoulderR, "ElbowR", new Vector3(0f, -0.29f, 0f));
            context.AddMesh(elbowL, "Forearm", variant.Forearm, context.Solid, context.NearLayer);
            context.AddMesh(elbowR, "Forearm", variant.Forearm, context.Solid, context.NearLayer);

            double pick = random.NextDouble();
            Cheer cheer = pick < 0.26 ? Cheer.WaveBoth : pick < 0.5 ? Cheer.Clap : pick < 0.64 ? Cheer.FistPump : pick < 0.78 ? Cheer.Jump : pick < 0.9 ? Cheer.Flag : Cheer.Film;
            if (cheer == Cheer.Flag && flagMeshes.Count > 0 && poleMesh != null)
            {
                context.AddMesh(elbowR, "Pole", poleMesh, context.Solid, context.NearLayer);
                GameObject flag = context.AddMesh(elbowR, "Flag", flagMeshes[random.Next(flagMeshes.Count)], context.Cloth, context.NearLayer, false);
                flag.transform.localPosition = new Vector3(0f, -1.95f, 0f);
            }
            else if (cheer == Cheer.Film && phoneMesh != null)
            {
                context.AddMesh(elbowR, "Phone", phoneMesh, context.Solid, context.NearLayer, false);
            }

            // Facing the road, a little off square.
            Vector3 toRoad = -right * side;
            float yaw = Mathf.Atan2(toRoad.x, toRoad.z) * Mathf.Rad2Deg + (float)(random.NextDouble() - 0.5) * 40f;
            var person = new Person
            {
                Root = root.transform,
                ShoulderL = shoulderL,
                ShoulderR = shoulderR,
                ElbowL = elbowL,
                ElbowR = elbowR,
                Position = p,
                RestYawDeg = yaw,
                YawDeg = yaw,
                Phase = (float)random.NextDouble() * 20f,
                Tempo = 0.85f + (float)random.NextDouble() * 0.4f,
                Keenness = 0.3f + (float)random.NextDouble() * 0.7f,
                Cheer = cheer,
            };
            Pose(ref person, 0f);
            person.Resting = true;
            list.Add(person);
        }

        /// <summary>A bend of under 30 m radius turning towards <paramref name="side"/> (1 right, -1 left) at s.</summary>
        private bool InsideTightBend(double s, int side, Vector3 forward)
        {
            const float ReachM = 12f;
            const float MinRadiusM = 30f;
            context.RoadPoint(s - ReachM, 0f, out Vector3 before, out _, out _);
            context.RoadPoint(s + ReachM, 0f, out Vector3 after, out _, out _);
            float turn = Vector3.SignedAngle(new Vector3(before.x, 0f, before.z), new Vector3(after.x, 0f, after.z), Vector3.up) * Mathf.Deg2Rad;
            bool tight = Mathf.Abs(turn) > 2f * ReachM / MinRadiusM;
            return tight && Mathf.Sign(turn) == side;
        }

        private static Transform Pivot(Transform parent, string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        /// <summary>Sixteen bodies in different clothes, builds and hair, each with its arm meshes; shared by everyone.</summary>
        private void BuildVariants(System.Random random)
        {
            for (int i = 0; i < 16; i++)
            {
                Color skin = Skins[random.Next(Skins.Length)];
                Color shirt = Shirts[i % Shirts.Length];
                Color trousers = Trousers[random.Next(Trousers.Length)];
                Color hair = Hairs[random.Next(Hairs.Length)];
                bool shorts = random.NextDouble() < 0.45;
                bool longSleeves = random.NextDouble() < 0.3;
                bool longHair = random.NextDouble() < 0.4;
                bool cap = !longHair && random.NextDouble() < 0.35;
                float build = 0.9f + (float)random.NextDouble() * 0.28f;
                float shoulders = (longHair ? 0.2f : 0.225f) * (0.94f + (float)random.NextDouble() * 0.12f);
                var variant = new Variant { ShoulderHalfWidth = shoulders + 0.035f };

                var body = new WorldMeshBuilder();
                Color shoe = new Color(0.14f, 0.14f, 0.16f);
                foreach (int side in new[] { -1, 1 })
                {
                    float x = side * 0.095f;
                    body.Blob(new Vector3(x, 0.045f, 0.035f), new Vector3(0.055f, 0.045f, 0.125f), 8, 5, shoe, shoe * 1.3f);
                    if (shorts)
                    {
                        body.Tube(new Vector3(x, 0.07f, 0f), new Vector3(x, 0.5f, 0f), 0.045f, 0.06f, 8, skin * 0.92f, skin, 0f, 0f, false, false);
                        body.Tube(new Vector3(x, 0.47f, 0f), new Vector3(x * 1.05f, 0.9f, 0f), 0.075f * build, 0.092f * build, 8, trousers, trousers, 0f, 0f, true, false);
                    }
                    else
                    {
                        body.Tube(new Vector3(x, 0.07f, 0f), new Vector3(x * 1.05f, 0.9f, 0f), 0.06f * build, 0.092f * build, 8, trousers * 0.9f, trousers, 0f, 0f, true, false);
                    }
                }

                // Torso: hips to shoulders, flattened front to back; a rounded shoulder line; neck, head and hair.
                body.Matrix = Matrix4x4.Scale(new Vector3(1f, 1f, 0.68f));
                body.Tube(new Vector3(0f, 0.84f, 0f), new Vector3(0f, 1.0f, 0f), 0.165f * build, 0.15f * build, 12, trousers, trousers, 0f, 0f, true, false);
                body.Tube(new Vector3(0f, 0.98f, 0f), new Vector3(0f, 1.4f, 0f), 0.155f * build, shoulders, 12, shirt * 0.92f, shirt, 0f, 0f, false, false);
                body.Blob(new Vector3(0f, 1.4f, 0f), new Vector3(shoulders, 0.075f, shoulders * 0.95f), 12, 6, shirt, shirt);
                body.Matrix = Matrix4x4.identity;
                body.Tube(new Vector3(0f, 1.43f, 0f), new Vector3(0f, 1.55f, 0.005f), 0.05f, 0.045f, 8, skin * 0.92f, skin, 0f, 0f, false, false);
                body.Blob(new Vector3(0f, 1.63f, 0.01f), new Vector3(0.097f, 0.118f, 0.108f), 12, 8, skin * 0.95f, skin);
                if (cap)
                {
                    Color capColour = Shirts[random.Next(Shirts.Length)];
                    body.Blob(new Vector3(0f, 1.69f, 0.005f), new Vector3(0.103f, 0.07f, 0.113f), 12, 6, capColour, capColour);
                    body.Box(new Vector3(0f, 1.675f, 0.14f), new Vector3(0.15f, 0.012f, 0.1f), Quaternion.Euler(8f, 0f, 0f), capColour * 0.85f);
                }
                else
                {
                    body.Blob(new Vector3(0f, 1.675f, -0.02f), new Vector3(0.103f, 0.095f, 0.112f), 12, 7, hair * 0.85f, hair);
                    if (longHair)
                    {
                        body.Blob(new Vector3(0f, 1.53f, -0.06f), new Vector3(0.1f, 0.17f, 0.065f), 10, 6, hair * 0.8f, hair);
                    }
                }

                variant.Body = body.ToMesh("Spectator " + i);

                // Arms hang down the -y axis from their pivot.
                var upper = new WorldMeshBuilder();
                Color sleeve = shirt;
                upper.Blob(Vector3.zero, new Vector3(0.062f, 0.062f, 0.062f), 8, 6, sleeve, sleeve);
                if (longSleeves)
                {
                    upper.Tube(Vector3.zero, new Vector3(0f, -0.29f, 0f), 0.055f, 0.046f, 8, sleeve, sleeve * 0.94f, 0f, 0f, false, true);
                }
                else
                {
                    upper.Tube(Vector3.zero, new Vector3(0f, -0.15f, 0f), 0.057f, 0.053f, 8, sleeve, sleeve * 0.94f, 0f, 0f, false, true);
                    upper.Tube(new Vector3(0f, -0.13f, 0f), new Vector3(0f, -0.29f, 0f), 0.045f, 0.042f, 8, skin, skin, 0f, 0f, false, true);
                }

                variant.UpperArm = upper.ToMesh("Upper arm " + i);
                var fore = new WorldMeshBuilder();
                Color foreColour = longSleeves ? sleeve * 0.94f : skin;
                fore.Blob(Vector3.zero, new Vector3(0.045f, 0.045f, 0.045f), 8, 5, foreColour, foreColour);
                fore.Tube(Vector3.zero, new Vector3(0f, -0.25f, 0f), 0.043f, 0.034f, 8, foreColour, foreColour, 0f, 0f, false, true);
                fore.Blob(new Vector3(0f, -0.3f, 0f), new Vector3(0.036f, 0.058f, 0.03f), 8, 5, skin, skin);
                variant.Forearm = fore.ToMesh("Forearm " + i);
                variants.Add(variant);
            }

            // The flag sits on a pole held in the right hand: the pole runs past the hand down the forearm's -y axis, which points up when the arm is raised.
            var pole = new WorldMeshBuilder();
            pole.Tube(new Vector3(0f, -0.22f, 0.03f), new Vector3(0f, -1.95f, 0.03f), 0.012f, 0.01f, 5, new Color(0.75f, 0.72f, 0.65f), new Color(0.75f, 0.72f, 0.65f));
            poleMesh = pole.ToMesh("Flag pole");
            // Plain flags in the event colours (half of them Zycle red), a lighter band at the fly.
            Color[] flagColours = { WorldContext.ZycleRed, WorldContext.ZycleRed, new Color(0.96f, 0.8f, 0.2f), new Color(0.16f, 0.45f, 0.78f), WorldContext.OffWhite, new Color(0.15f, 0.62f, 0.4f) };
            foreach (Color flagColour in flagColours)
            {
                var flag = new WorldMeshBuilder();
                flag.Cloth(new Vector3(0f, 0f, 0.03f), new Vector3(0f, 0f, 0.95f), new Vector3(0f, 0.62f, 0f), 8, flagColour, Color.Lerp(flagColour, Color.white, 0.25f));
                flagMeshes.Add(flag.ToMesh("Flag"));
            }
            var phone = new WorldMeshBuilder();
            phone.Box(new Vector3(0f, -0.36f, 0.01f), new Vector3(0.075f, 0.15f, 0.012f), Quaternion.identity, new Color(0.08f, 0.08f, 0.09f));
            phoneMesh = phone.ToMesh("Phone");
        }
    }
}
