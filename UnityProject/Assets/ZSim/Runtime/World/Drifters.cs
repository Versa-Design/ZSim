#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The slow movers that give the middle and far distance something alive (three depth layers): hot-air balloons drifting over
    /// the land, sailing boats on the sea of the coast worlds and wind
    /// turbines turning on the far hills.
    /// </summary>
    public sealed class Drifters
    {
        private struct Balloon
        {
            public Transform Root;
            public Vector3 Home;
            public Vector3 Drift;
            public float Phase;
        }

        private struct Boat
        {
            public Transform Root;
            public Vector3 Home;
            public Vector3 Course;
            public float Phase;
            public float RangeM;
        }

        private readonly WorldContext context;
        private readonly List<Balloon> balloons = new List<Balloon>();
        private readonly List<Boat> boats = new List<Boat>();
        private readonly List<(Transform rotor, float degPerS)> rotors = new List<(Transform, float)>();

        public Drifters(WorldContext context)
        {
            this.context = context;
        }

        public int Count => balloons.Count + boats.Count + rotors.Count;

        public void Build(Transform parent)
        {
            var random = new System.Random(context.Seed + 401);
            if (context.Theme != RouteWorldTheme.City)
            {
                BuildBalloons(parent, random, context.Theme == RouteWorldTheme.Mountain ? 3 : 4);
            }
            else
            {
                BuildBalloons(parent, random, 2);
            }

            if (context.HasSea)
            {
                BuildBoats(parent, random, Mathf.Max(3, Mathf.RoundToInt(8 * context.Density)));
            }

            if (context.Theme == RouteWorldTheme.Coast)
            {
                BuildTurbines(parent, random, 5);
            }
        }

        public void Tick(float time, float deltaTime)
        {
            for (int i = 0; i < balloons.Count; i++)
            {
                Balloon balloon = balloons[i];
                // A slow drift there and back over a few minutes, a gentle rise and fall, a slow turn.
                float swing = Mathf.Sin(time * 0.012f + balloon.Phase);
                Vector3 p = balloon.Home + balloon.Drift * swing + Vector3.up * (Mathf.Sin(time * 0.07f + balloon.Phase * 3f) * 12f);
                balloon.Root.SetPositionAndRotation(p, Quaternion.Euler(0f, time * 1.5f + balloon.Phase * 57f, 0f));
            }

            for (int i = 0; i < boats.Count; i++)
            {
                Boat boat = boats[i];
                float along = Mathf.PingPong(time * 1.6f + boat.Phase * 40f, boat.RangeM) - boat.RangeM * 0.5f;
                bool returning = Mathf.Repeat(time * 1.6f + boat.Phase * 40f, boat.RangeM * 2f) > boat.RangeM;
                Vector3 p = boat.Home + boat.Course * along;
                p.y = context.SeaLevelY + Mathf.Sin(time * 0.9f + boat.Phase) * 0.12f;
                Quaternion heading = Quaternion.LookRotation(returning ? -boat.Course : boat.Course, Vector3.up);
                boat.Root.SetPositionAndRotation(p, heading * Quaternion.Euler(Mathf.Sin(time * 0.8f + boat.Phase) * 2.5f, 0f, 9f + Mathf.Sin(time * 0.6f + boat.Phase * 2f) * 4f));
            }

            for (int i = 0; i < rotors.Count; i++)
            {
                rotors[i].rotor.Rotate(0f, 0f, rotors[i].degPerS * deltaTime, Space.Self);
            }
        }

        private void BuildBalloons(Transform parent, System.Random random, int count)
        {
            Color[][] schemes =
            {
                new[] { new Color(0.9f, 0.3f, 0.2f), new Color(0.97f, 0.85f, 0.4f) },
                new[] { new Color(0.2f, 0.5f, 0.8f), new Color(0.94f, 0.93f, 0.9f) },
                new[] { new Color(0.95f, 0.6f, 0.15f), new Color(0.35f, 0.2f, 0.5f) },
                new[] { new Color(0.2f, 0.62f, 0.5f), new Color(0.96f, 0.9f, 0.6f) },
                new[] { new Color(0.85f, 0.25f, 0.45f), new Color(0.98f, 0.95f, 0.92f) },
            };
            var meshes = new List<Mesh>();
            for (int i = 0; i < schemes.Length; i++)
            {
                meshes.Add(BalloonMesh(schemes[i][0], schemes[i][1], 4 + (i % 2) * 2));
            }

            var seaward = new Vector3(context.SeaDirection.x, 0f, context.SeaDirection.y);
            for (int i = 0; i < count; i++)
            {
                // Around the route, over the land: 250 to 900 m beyond the road, 90 to 260 m up.
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                if (context.HasSea && Vector3.Dot(direction, seaward) > 0.2f)
                {
                    direction = -direction;
                }

                float distance = context.RouteRadiusM * (0.5f + (float)random.NextDouble() * 0.5f) + 250f + (float)random.NextDouble() * 650f;
                Vector3 home = context.Centre + direction * distance;
                home.y = Mathf.Max(context.Ground(home.x, home.z), context.Centre.y) + 90f + (float)random.NextDouble() * 170f;
                GameObject balloon = context.AddMesh(parent, "Balloon " + (i + 1), meshes[i % meshes.Count], context.Solid, context.FarLayer, false);
                balloon.transform.localScale = Vector3.one * (0.9f + (float)random.NextDouble() * 0.35f);
                float driftAngle = (float)random.NextDouble() * Mathf.PI * 2f;
                balloons.Add(new Balloon
                {
                    Root = balloon.transform,
                    Home = home,
                    Drift = new Vector3(Mathf.Cos(driftAngle), 0f, Mathf.Sin(driftAngle)) * (120f + (float)random.NextDouble() * 160f),
                    Phase = (float)random.NextDouble() * 6.283f,
                });
            }
        }

        /// <summary>A hot-air balloon about 22 m tall: an envelope of coloured gores, a skirt, ropes and a basket; origin at the basket floor.</summary>
        private static Mesh BalloonMesh(Color a, Color b, int bands)
        {
            var builder = new WorldMeshBuilder();
            const int gores = 16;
            const int rings = 10;
            const float radius = 8.5f;
            var centre = new Vector3(0f, 14f, 0f);
            for (int g = 0; g < gores; g++)
            {
                float a0 = g / (float)gores * Mathf.PI * 2f;
                float a1 = (g + 1) / (float)gores * Mathf.PI * 2f;
                for (int r = 0; r < rings; r++)
                {
                    // The envelope is a sphere on top drawn in to the mouth below (a teardrop).
                    Vector3 p00 = centre + Envelope(a0, r / (float)rings, radius);
                    Vector3 p01 = centre + Envelope(a1, r / (float)rings, radius);
                    Vector3 p10 = centre + Envelope(a0, (r + 1) / (float)rings, radius);
                    Vector3 p11 = centre + Envelope(a1, (r + 1) / (float)rings, radius);
                    bool swap = ((g * bands / gores) + (r * 3 / rings)) % 2 == 0;
                    Color colour = swap ? a : b;
                    if (r == rings - 1)
                    {
                        builder.Quad(p00, p10, p10, p01, colour);
                    }
                    else
                    {
                        builder.Quad(p00, p10, p11, p01, colour);
                    }
                }
            }

            var wicker = new Color(0.5f, 0.36f, 0.2f);
            builder.Tube(new Vector3(0f, 3.6f, 0f), new Vector3(0f, 5.4f, 0f), 1.5f, 2.3f, 12, a * 0.8f, a, 0f, 0f, false, false);
            builder.Box(new Vector3(0f, 0.6f, 0f), new Vector3(1.5f, 1.2f, 1.5f), Quaternion.identity, wicker);
            foreach (Vector3 corner in new[] { new Vector3(0.7f, 1.2f, 0.7f), new Vector3(-0.7f, 1.2f, 0.7f), new Vector3(0.7f, 1.2f, -0.7f), new Vector3(-0.7f, 1.2f, -0.7f) })
            {
                builder.Tube(corner, new Vector3(corner.x * 1.9f, 3.7f, corner.z * 1.9f), 0.03f, 0.03f, 3, wicker * 0.6f, wicker * 0.6f, 0f, 0f, false, false);
            }

            return builder.ToMesh("Balloon");
        }

        private static Vector3 Envelope(float azimuth, float v, float radius)
        {
            // v from 0 (mouth) to 1 (crown).
            float polar = Mathf.Lerp(0.16f, 1f, v) * Mathf.PI;
            float ring = Mathf.Sin(polar);
            float y = -Mathf.Cos(polar);
            float draw = y < 0f ? Mathf.Lerp(1f, 0.62f, -y) : 1f;
            float stretch = y < 0f ? 1.25f : 1f;
            return new Vector3(Mathf.Cos(azimuth) * ring * radius * draw, y * radius * stretch, Mathf.Sin(azimuth) * ring * radius * draw);
        }

        private void BuildBoats(Transform parent, System.Random random, int count)
        {
            var seaward = new Vector3(context.SeaDirection.x, 0f, context.SeaDirection.y);
            var along = new Vector3(-seaward.z, 0f, seaward.x);
            Color[] hulls = { new Color(0.93f, 0.93f, 0.9f), new Color(0.12f, 0.2f, 0.4f), new Color(0.7f, 0.15f, 0.15f), new Color(0.2f, 0.45f, 0.5f) };
            var meshes = new List<(Mesh hull, Mesh sails)>();
            for (int i = 0; i < hulls.Length; i++)
            {
                meshes.Add(BoatMeshes(hulls[i], i % 2 == 0 ? new Color(0.97f, 0.96f, 0.93f) : new Color(0.96f, 0.9f, 0.8f)));
            }

            for (int i = 0; i < count; i++)
            {
                float offshore = context.SeaReachM + 130f + (float)random.NextDouble() * 520f;
                float sideways = ((float)random.NextDouble() - 0.5f) * (context.RouteRadiusM * 2f + 500f);
                Vector3 home = context.Centre + seaward * offshore + along * sideways;
                home.y = context.SeaLevelY;
                (Mesh hull, Mesh sails) = meshes[i % meshes.Count];
                GameObject boat = context.AddMesh(parent, "Boat " + (i + 1), hull, context.Solid, context.FarLayer, false);
                context.AddMesh(boat.transform, "Sails", sails, context.Cloth, context.FarLayer, false);
                boat.transform.localScale = Vector3.one * (0.9f + (float)random.NextDouble() * 0.5f);
                float tack = ((float)random.NextDouble() - 0.5f) * 0.7f;
                boats.Add(new Boat
                {
                    Root = boat.transform,
                    Home = home,
                    Course = (along + seaward * tack).normalized * (random.NextDouble() < 0.5 ? 1f : -1f),
                    Phase = (float)random.NextDouble() * 6.283f,
                    RangeM = 250f + (float)random.NextDouble() * 350f,
                });
            }
        }

        /// <summary>A 9 m sloop along +z: hull and mast as one mesh, mainsail and jib as cloth.</summary>
        private static (Mesh hull, Mesh sails) BoatMeshes(Color hullColour, Color sailColour)
        {
            var hull = new WorldMeshBuilder();
            hull.Blob(new Vector3(0f, 0.25f, 0f), new Vector3(1.35f, 0.75f, 4.6f), 12, 6, hullColour * 0.8f, hullColour);
            hull.Box(new Vector3(0f, 0.95f, -0.6f), new Vector3(1.5f, 0.5f, 2.6f), Quaternion.identity, new Color(0.9f, 0.9f, 0.88f));
            hull.Tube(new Vector3(0f, 0.8f, 0.6f), new Vector3(0f, 12.5f, 0.6f), 0.07f, 0.045f, 6, new Color(0.8f, 0.8f, 0.8f), new Color(0.8f, 0.8f, 0.8f));
            hull.Tube(new Vector3(0f, 1.9f, 0.6f), new Vector3(0f, 1.9f, -3.6f), 0.05f, 0.05f, 5, new Color(0.8f, 0.8f, 0.8f), new Color(0.8f, 0.8f, 0.8f));
            var sails = new WorldMeshBuilder();
            // Mainsail: fixed along the mast, tapering to the top; jib: from the forestay.
            sails.Quad(new Vector3(0f, 2.1f, 0.5f), new Vector3(0f, 12.3f, 0.5f), new Vector3(0f, 12.3f, 0.5f), new Vector3(0.3f, 2.1f, -3.5f), sailColour);
            sails.Quad(new Vector3(0f, 1.3f, 4.3f), new Vector3(0f, 10.5f, 0.75f), new Vector3(0f, 10.5f, 0.75f), new Vector3(0.25f, 1.5f, 1f), sailColour * 0.97f);
            return (hull.ToMesh("Boat"), sails.ToMesh("Sails"));
        }

        private void BuildTurbines(Transform parent, System.Random random, int count)
        {
            var white = new Color(0.93f, 0.93f, 0.92f);
            var tower = new WorldMeshBuilder();
            tower.Tube(Vector3.zero, new Vector3(0f, 78f, 0f), 2.3f, 1.3f, 14, white * 0.92f, white);
            tower.Blob(new Vector3(0f, 79f, 0.6f), new Vector3(1.9f, 1.8f, 4.6f), 10, 6, white * 0.9f, white);
            Mesh towerMesh = tower.ToMesh("Turbine tower");
            var rotor = new WorldMeshBuilder();
            rotor.Blob(Vector3.zero, new Vector3(1.5f, 1.5f, 2f), 10, 6, white, white);
            for (int blade = 0; blade < 3; blade++)
            {
                rotor.Matrix = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, blade * 120f)) * Matrix4x4.Scale(new Vector3(1f, 1f, 0.28f));
                rotor.Tube(new Vector3(0f, 1f, 0f), new Vector3(0f, 14f, 0f), 0.9f, 1.7f, 8, white, white, 0f, 0f, true, false);
                rotor.Tube(new Vector3(0f, 14f, 0f), new Vector3(0f, 41f, 0f), 1.7f, 0.25f, 8, white, white, 0f, 0f, false, true);
            }

            rotor.Matrix = Matrix4x4.identity;
            Mesh rotorMesh = rotor.ToMesh("Turbine rotor");

            // A line along a far ridge on the land side.
            var seaward = new Vector3(context.SeaDirection.x, 0f, context.SeaDirection.y);
            var along = new Vector3(-seaward.z, 0f, seaward.x);
            float distance = context.RouteRadiusM + context.FarHillsStartM + 420f;
            float start = ((float)random.NextDouble() - 0.5f) * 500f;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = context.Centre - seaward * distance + along * (start + (i - (count - 1) * 0.5f) * 190f) + seaward * ((float)random.NextDouble() * 80f);
                p.y = context.Ground(p.x, p.z) - 1f;
                Quaternion facing = Quaternion.LookRotation(seaward, Vector3.up);
                GameObject turbine = context.AddMesh(parent, "Turbine " + (i + 1), towerMesh, context.Solid, context.FarLayer, false);
                turbine.transform.SetPositionAndRotation(p, facing);
                GameObject hub = context.AddMesh(turbine.transform, "Rotor", rotorMesh, context.Solid, context.FarLayer, false);
                hub.transform.localPosition = new Vector3(0f, 79f, 5.6f);
                hub.transform.localRotation = Quaternion.Euler(0f, 0f, (float)random.NextDouble() * 120f);
                rotors.Add((hub.transform, 50f + (float)random.NextDouble() * 14f));
            }
        }
    }
}
