#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// The rider's body as one skinned mesh: torso, seat, thighs, calves, upper arms, forearms and hands,
    /// each lofted in the space of the bone that carries it and blended with its neighbour at the knees and elbows, at most
    /// two bones per vertex. The bones are the transforms the avatar's two-bone solve already places (<see cref="BonePaths"/>):
    /// the limb segments are unit capsules scaled to the segment (2 radii wide, half the length tall), so the scale of each
    /// rider's bones carries its own lengths and girths and one mesh per sex and build serves every height. One sub-mesh for
    /// the kit shader: each vertex carries its part and its place along it in uv1, and its place round the part
    /// in uv0 (<see cref="RiderKit"/>); the shader draws the jersey, bib, sleeves, socks and skin from them. The bind pose
    /// is the reference rider (<see cref="BodyMeasures.Reference"/>) at a level crank.
    /// </summary>
    public static class BodyBuilder
    {
        /// <summary>The upper arm's share of the arm from shoulder to wrist (0.31 of 0.63 m): where the forearm starts.</summary>
        private const float UpperArmShare = 0.31f / 0.63f;

        /// <summary>The bones, as paths under the rider's root, in the order of the mesh's bind poses.</summary>
        public static readonly string[] BonePaths =
        {
            "Body/Torso", "Body/Pelvis",
            "Limbs/ShoeL Upper", "Limbs/ShoeL Lower", "Limbs/ShoeR Upper", "Limbs/ShoeR Lower",
            "Limbs/GloveL Upper", "Limbs/GloveL Lower", "Limbs/GloveR Upper", "Limbs/GloveR Lower",
            "Limbs/GloveL", "Limbs/GloveR",
        };

        private const int Torso = 0;
        private const int Pelvis = 1;
        private const int HandL = 10;
        private const int HandR = 11;

        private static readonly Dictionary<(Sex, BodyBuild), Mesh> meshes = new Dictionary<(Sex, BodyBuild), Mesh>();
        private static Matrix4x4[]? bind;

        /// <summary>True once the reference bind pose is known (from the first rider dressed).</summary>
        public static bool HasBindPose => bind != null;

        /// <summary>The bones' matrices in the rider root's space at the reference pose; the first call wins.</summary>
        public static void SetBindPose(Matrix4x4[] bones)
        {
            if (bind == null && bones.Length == BonePaths.Length)
            {
                bind = (Matrix4x4[])bones.Clone();
            }
        }

        /// <summary>The mesh of a sex and build, built on first use (null before the bind pose is known).</summary>
        public static Mesh? Mesh(Sex sex, BodyBuild build)
        {
            if (bind == null)
            {
                return null;
            }

            if (!meshes.TryGetValue((sex, build), out Mesh mesh) || mesh == null)
            {
                mesh = Build(sex, build, bind);
                meshes[(sex, build)] = mesh;
            }

            return mesh;
        }

        /// <summary>Builds a body in the space of the given bind matrices (tests and the review tool may pass their own).</summary>
        public static Mesh Build(Sex sex, BodyBuild build, Matrix4x4[] bones)
        {
            bool female = sex == Sex.Female;
            var data = new Data(bones);

            // The torso: in the torso bone's unit capsule (-y the seat, +y the neck, +z the chest), rings of half widths.
            data.Loft(Torso, TorsoRings(female, build), 20, RiderKit.Torso, _ => 0f, _ => (Torso, Torso, 0f), false);

            // The seat (bib shorts round the pelvis), in the pelvis bone's unit sphere.
            var seat = new List<Ring>();
            for (int i = 0; i <= 10; i++)
            {
                float a = i * Mathf.PI / 10f;
                float r = 0.5f * Mathf.Sin(a);
                seat.Add(new Ring(-0.5f * Mathf.Cos(a), 0f, r * (female ? 1.04f : 1f), r, r));
            }

            data.Loft(Pelvis, seat, 14, RiderKit.Seat, _ => 0f, _ => (Pelvis, Pelvis, 0f), false);

            for (int side = 0; side < 2; side++)
            {
                int thigh = 2 + (side * 2);
                int calf = thigh + 1;
                int upperArm = 6 + (side * 2);
                int forearm = upperArm + 1;
                int hand = side == 0 ? HandL : HandR;

                // Thighs and calves, from the hip (0) to the knee (1) and from the knee to the ankle; the knee is shared.
                data.Loft(thigh, Limb(new[] { -1f, -0.7f, -0.2f, 0.5f, 1f }, new[] { 0.5f, 0.6f, 0.56f, 0.44f, 0.38f }, 0.85f, 0.667f, 0.667f, female ? 1.03f : 1f), 14,
                    RiderKit.Thigh, Along, y => (thigh, calf, 0.5f * Smooth(0.55f, 1.2f, y)), false);
                data.Loft(calf, Limb(new[] { -1f, -0.6f, -0.25f, 0.4f, 1f }, new[] { 0.44f, 0.56f, 0.58f, 0.34f, 0.26f }, 0.9f, 0.5f, 0.5f, 1f), 14,
                    RiderKit.Calf, Along, y => (calf, thigh, 0.5f * Smooth(-0.55f, -1.2f, y)), false);

                // Arms, one part from the shoulder (0) to the wrist (1): the elbow shared, the wrist eased into the hand.
                data.Loft(upperArm, Limb(new[] { -1f, -0.5f, 0.3f, 1f }, new[] { 0.52f, 0.56f, 0.46f, 0.4f }, 1f, 0.62f, 0.62f, 1f), 12,
                    RiderKit.Arm, y => Along(y) * UpperArmShare, y => (upperArm, forearm, 0.5f * Smooth(0.55f, 1.2f, y)), false);
                data.Loft(forearm, Limb(new[] { -1f, -0.5f, 0.3f, 1f }, new[] { 0.46f, 0.5f, 0.38f, 0.32f }, 1f, 0.5f, 0.5f, 1f), 12,
                    RiderKit.Arm, y => UpperArmShare + (Along(y) * (1f - UpperArmShare)),
                    y => y < 0f ? (forearm, upperArm, 0.5f * Smooth(-0.55f, -1.2f, y)) : (forearm, hand, 0.4f * Smooth(0.7f, 1.2f, y)), false);

                // The hand round the hood, in the hand bone's metres (the old glove sphere: 8 × 6 × 10 cm).
                var palm = new List<Ring>();
                for (int i = 0; i <= 8; i++)
                {
                    float a = i * Mathf.PI / 8f;
                    float r = Mathf.Sin(a);
                    palm.Add(new Ring(0.01f - (0.03f * Mathf.Cos(a)), 0f, 0.04f * r, 0.05f * r, 0.05f * r));
                }

                data.Loft(hand, palm, 10, RiderKit.Hand, y => Mathf.Clamp01((y + 0.02f) / 0.06f), _ => (hand, hand, 0f), false);
            }

            return data.ToMesh("Rider body " + (female ? "F" : "M") + " " + build);
        }

        /// <summary>The torso's rings: the reference shape, a female and a heavy variant.</summary>
        private static List<Ring> TorsoRings(bool female, BodyBuild build)
        {
            // y, centre z, half width, half depth to the front, half depth to the back: seat, waist, belly, chest, shoulders,
            // the base of the neck. The back is flatter than the front from the chest up (it was as deep, and
            // the centre sat behind the spine, so the upper back humped out); the shoulder blades widen it a little instead.
            // The front reaches as far as before.
            float[,] keys =
            {
                { -1.08f, 0f, 0.2f, 0.2f, 0.2f },
                { -0.85f, 0f, female ? 0.6f : 0.56f, 0.5f, 0.5f },
                { -0.4f, -0.02f, female ? 0.49f : 0.52f, 0.45f, 0.45f },
                { 0.1f, -0.04f, female ? 0.555f : 0.59f, 0.46f, 0.46f },
                { 0.55f, -0.02f, female ? 0.645f : 0.70f, 0.44f, 0.40f },
                { 0.85f, -0.01f, female ? 0.645f : 0.725f, 0.41f, 0.37f },
                { 1.02f, 0f, 0.5f, 0.36f, 0.34f },
                { 1.1f, 0.04f, 0.18f, 0.16f, 0.16f },
            };

            var rings = new List<Ring>();
            int n = keys.GetLength(0);
            rings.Add(new Ring(-1.12f, 0f, 0f, 0f, 0f));
            for (int k = 0; k < n - 1; k++)
            {
                int steps = k == 0 || k == n - 2 ? 2 : 4;
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    float y = CatmullRom(keys, k, 0, t);
                    float cz = CatmullRom(keys, k, 1, t);
                    float rx = Mathf.Max(0.05f, CatmullRom(keys, k, 2, t));
                    float front = Mathf.Max(0.05f, CatmullRom(keys, k, 3, t));
                    float rz = Mathf.Max(0.05f, CatmullRom(keys, k, 4, t));
                    if (female)
                    {
                        // The bust, on the front of the chest.
                        front += 0.13f * Bump(y, 0.3f, 0.64f);
                    }

                    if (build == BodyBuild.Heavy)
                    {
                        // A belly under the chest.
                        front += 0.1f * Bump(y, -0.55f, 0.15f);
                    }

                    rings.Add(new Ring(y, cz, rx, front, rz));
                }
            }

            rings.Add(new Ring(keys[n - 1, 0], keys[n - 1, 1], keys[n - 1, 2], keys[n - 1, 3], keys[n - 1, 4]));
            rings.Add(new Ring(1.14f, 0.04f, 0f, 0f, 0f));
            return rings;
        }

        /// <summary>A limb in unit capsule space: rings through the radius profile, rounded ends that are round in metres.</summary>
        private static List<Ring> Limb(float[] heights, float[] radii, float flatten, float startAspect, float endAspect, float girth)
        {
            var rings = new List<Ring>();
            const int cap = 4;
            float r0 = radii[0] * girth;
            for (int k = 0; k < cap; k++)
            {
                float a = k * Mathf.PI * 0.5f / cap;
                float r = r0 * Mathf.Sin(a);
                rings.Add(new Ring(heights[0] - (r0 * startAspect * Mathf.Cos(a)), 0f, r * flatten, r, r));
            }

            const int along = 12;
            for (int i = 0; i <= along; i++)
            {
                float y = Mathf.Lerp(heights[0], heights[heights.Length - 1], i / (float)along);
                float r = Profile(heights, radii, y) * girth;
                rings.Add(new Ring(y, 0f, r * flatten, r, r));
            }

            float rn = radii[radii.Length - 1] * girth;
            for (int k = cap - 1; k >= 0; k--)
            {
                float a = k * Mathf.PI * 0.5f / cap;
                float r = rn * Mathf.Sin(a);
                rings.Add(new Ring(heights[heights.Length - 1] + (rn * endAspect * Mathf.Cos(a)), 0f, r * flatten, r, r));
            }

            return rings;
        }

        private static float Profile(float[] heights, float[] radii, float y)
        {
            for (int i = 0; i < heights.Length - 1; i++)
            {
                if (y <= heights[i + 1])
                {
                    float t = Mathf.InverseLerp(heights[i], heights[i + 1], y);
                    return Mathf.Lerp(radii[i], radii[i + 1], t * t * (3f - (2f * t)));
                }
            }

            return radii[radii.Length - 1];
        }

        private static float CatmullRom(float[,] keys, int k, int column, float t)
        {
            int n = keys.GetLength(0);
            float p0 = keys[Math.Max(0, k - 1), column];
            float p1 = keys[k, column];
            float p2 = keys[Math.Min(n - 1, k + 1), column];
            float p3 = keys[Math.Min(n - 1, k + 2), column];
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + ((p2 - p0) * t) + (((2f * p0) - (5f * p1) + (4f * p2) - p3) * t2) + (((3f * p1) - p0 - (3f * p2) + p3) * t3));
        }

        /// <summary>0 outside [a, b], rising smoothly to 1 in the middle.</summary>
        private static float Bump(float y, float a, float b)
        {
            if (y <= a || y >= b)
            {
                return 0f;
            }

            float t = (y - a) / (b - a);
            return Mathf.Sin(t * Mathf.PI) * Mathf.Sin(t * Mathf.PI);
        }

        /// <summary>A unit capsule's height (-1 to 1) as a fraction along the segment.</summary>
        private static float Along(float y)
        {
            return Mathf.Clamp01((y + 1f) * 0.5f);
        }

        /// <summary>Smoothstep from <paramref name="from"/> (0) to <paramref name="to"/> (1), either direction.</summary>
        private static float Smooth(float from, float to, float y)
        {
            float t = Mathf.Clamp01((y - from) / (to - from));
            return t * t * (3f - (2f * t));
        }

        /// <summary>A ring of a loft along y: its centre's z, its half width and its half depth in front and behind.</summary>
        private readonly struct Ring
        {
            public Ring(float y, float centreZ, float halfWidth, float front, float back)
            {
                Y = y;
                CentreZ = centreZ;
                HalfWidth = halfWidth;
                Front = front;
                Back = back;
            }

            public float Y { get; }

            public float CentreZ { get; }

            public float HalfWidth { get; }

            public float Front { get; }

            public float Back { get; }
        }

        private sealed class Data
        {
            private readonly Matrix4x4[] bones;
            private readonly List<Vector3> positions = new List<Vector3>();
            private readonly List<BoneWeight> weights = new List<BoneWeight>();
            private readonly List<Vector3> places = new List<Vector3>();
            private readonly List<Vector2> parts = new List<Vector2>();
            private readonly List<int> triangles = new List<int>();

            public Data(Matrix4x4[] bones)
            {
                this.bones = bones;
            }

            /// <summary>
            /// A closed loft in a bone's space: each ring a ring of vertices (a single vertex where it closes to a point), each
            /// vertex tagged with the kit shader's part and its place along and round it, weighted to its bone and, near a
            /// joint, a neighbour.
            /// </summary>
            public void Loft(int bone, List<Ring> rings, int sides, int part, Func<float, float> along, Func<float, (int Bone, int Other, float OtherWeight)> weight, bool flipFacing)
            {
                Matrix4x4 m = bones[bone];
                var starts = new int[rings.Count];
                for (int r = 0; r < rings.Count; r++)
                {
                    Ring ring = rings[r];
                    (int b, int other, float w) = weight(ring.Y);
                    var tag = new Vector2(part, along(ring.Y));
                    starts[r] = positions.Count;
                    int count = ring.HalfWidth < 1e-5f && ring.Front < 1e-5f ? 1 : sides;
                    for (int i = 0; i < count; i++)
                    {
                        float a = i * Mathf.PI * 2f / sides;
                        float cos = Mathf.Cos(a);
                        float sin = Mathf.Sin(a);
                        float depth = cos >= 0f ? ring.Front : ring.Back;
                        var local = new Vector3(sin * ring.HalfWidth, ring.Y, ring.CentreZ + (cos * depth));
                        positions.Add(m.MultiplyPoint3x4(local));
                        weights.Add(Weight(b, other, w));
                        places.Add(new Vector3(sin, ring.Y, cos));
                        parts.Add(tag);
                    }
                }

                for (int r = 0; r < rings.Count - 1; r++)
                {
                    int a0 = starts[r];
                    int b0 = starts[r + 1];
                    int na = (r + 1 < rings.Count ? starts[r + 1] : positions.Count) - a0;
                    int nb = (r + 2 < rings.Count ? starts[r + 2] : positions.Count) - b0;
                    for (int i = 0; i < sides; i++)
                    {
                        int j = (i + 1) % sides;
                        int p = a0 + (na == 1 ? 0 : i);
                        int q = a0 + (na == 1 ? 0 : j);
                        int s = b0 + (nb == 1 ? 0 : i);
                        int t = b0 + (nb == 1 ? 0 : j);
                        if (na != 1)
                        {
                            Add(p, s, q, flipFacing);
                        }

                        if (nb != 1)
                        {
                            Add(q, s, t, flipFacing);
                        }
                    }
                }
            }

            private void Add(int a, int b, int c, bool flip)
            {
                // Rings run up y and round from +z towards +x, so (a, b, c) = (here, above, next) winds anticlockwise seen
                // from outside: Unity's front faces are clockwise, hence (a, c, b).
                triangles.Add(a);
                triangles.Add(flip ? b : c);
                triangles.Add(flip ? c : b);
            }

            private static BoneWeight Weight(int bone, int other, float w)
            {
                if (other == bone || w <= 0f)
                {
                    return new BoneWeight { boneIndex0 = bone, weight0 = 1f };
                }

                return new BoneWeight { boneIndex0 = bone, weight0 = 1f - w, boneIndex1 = other, weight1 = w };
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (positions.Count > 65000)
                {
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                }

                mesh.SetVertices(positions);
                mesh.boneWeights = weights.ToArray();
                mesh.SetUVs(0, places);
                mesh.SetUVs(1, parts);
                mesh.SetTriangles(triangles, 0);

                var poses = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    poses[i] = bones[i].inverse;
                }

                mesh.bindposes = poses;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
