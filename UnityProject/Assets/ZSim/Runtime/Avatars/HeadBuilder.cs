#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// The riding head: the head of <see cref="HeadShape"/>, in metres around the head transform
    /// (the helmets of <see cref="HelmetBuilder"/> are built round the same space), with its neck bent back and down to the
    /// top of the leaning torso. Meshed by casting rays out from inside the head on a grid that is finer in the face; each
    /// look (<see cref="HeadLook.ShapeKey"/>) gets its own mesh, built when first needed and shared: the face shaped, the hair
    /// and cap lifted off the scalp, and the pieces of <see cref="HeadDetails"/> added. Drawn in the kit material.
    /// </summary>
    public static class HeadBuilder
    {
        /// <summary>
        /// The rider's neck: upright under the skull, as the C1 head's (so the helmets' cradles keep their clearance at the
        /// nape), then bent back and down into the leaning torso, about 40Â° off upright.
        /// </summary>
        public static readonly Vector3 NeckTop = new Vector3(0f, -0.07f, -0.027f);
        public static readonly Vector3 NeckBend = new Vector3(0f, -0.11f, -0.034f);
        public static readonly Vector3 NeckBottom = new Vector3(0f, -0.2f, -0.11f);
        public const float NeckRadius = 0.05f;
        private const int Rings = 40;
        private const int Segments = 56;

        // The grid is denser round eye level (rings) and in front (segments): steps of about 4 to 5 mm in the face.
        private const float RingWarp = 0.45f;
        private const float SegmentWarp = 0.5f;

        private static readonly Vector3 Origin = new Vector3(0f, -0.03f, -0.01f);
        private static readonly Dictionary<int, Mesh> Cache = new Dictionary<int, Mesh>();
        private static Vector3[,]? rest;
        private static Vector3[,]? restNormals;

        /// <summary>Head meshes built so far.</summary>
        public static int CachedMeshes => Cache.Count;

        /// <summary>The reference rider's head.</summary>
        public static Mesh Build()
        {
            return Build(HeadLook.For(AvatarConfig.Reference(), Sex.Male, ItemCatalog.BuiltIn));
        }

        /// <summary>The head of a look, built on first use and shared by every rider whose look has the same shape.</summary>
        public static Mesh Build(HeadLook look)
        {
            int key = look.ShapeKey;
            if (Cache.TryGetValue(key, out Mesh? cached) && cached != null)
            {
                return cached;
            }

            Mesh mesh = Head(look).ToMesh("Rider head " + key);
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>Signed distance of the riding head, m (negative inside).</summary>
        public static float Distance(Vector3 p)
        {
            float neck = Mathf.Min(HeadShape.Capsule(p, NeckTop, NeckBend, NeckRadius), HeadShape.Capsule(p, NeckBend, NeckBottom, NeckRadius));
            return HeadShape.SmoothMin(HeadShape.FaceDistance(p), neck, 0.03f);
        }

        /// <summary>The bare head on its grid, for the helmets' clearance checks.</summary>
        public static GearMesh Gear()
        {
            EnsureGrid();
            var mesh = new GearMesh();
            var index = new int[Rings + 1, Segments];
            for (int i = 0; i <= Rings; i++)
            {
                for (int k = 0; k < Segments; k++)
                {
                    index[i, k] = mesh.Vertex(rest![i, k], restNormals![i, k], GearMesh.Own, Color.white, 0.35f, 1f);
                }
            }

            for (int i = 0; i < Rings; i++)
            {
                for (int k = 0; k < Segments; k++)
                {
                    int kn = (k + 1) % Segments;
                    Vector3 facing = mesh.PositionOf(index[i, k]) + mesh.PositionOf(index[i + 1, kn]) - (2f * Origin);
                    mesh.Quad(index[i, k], index[i, kn], index[i + 1, kn], index[i + 1, k], facing);
                }
            }

            return mesh;
        }

        /// <summary>The head of a look before it becomes a mesh.</summary>
        public static HeadMesh Head(HeadLook look)
        {
            EnsureGrid();
            var moved = new Vector3[Rings + 1, Segments];
            var tags = new Color[Rings + 1, Segments];
            for (int i = 0; i <= Rings; i++)
            {
                for (int k = 0; k < Segments; k++)
                {
                    Vector3 p = rest![i, k];
                    Vector3 n = restNormals![i, k];
                    float cap = look.Cap ? HeadDetails.CapCover(p) : 0f;
                    float lift = (HeadDetails.FaceOffset(p, look) * (1f - cap)) + HeadDetails.Lift(p, look);
                    moved[i, k] = p + (n * lift);
                    tags[i, k] = new Color(0f, cap, HeadDetails.Occlusion(p, n), 1f);
                }
            }

            var mesh = new HeadMesh();
            var index = new int[Rings + 1, Segments];
            for (int i = 0; i <= Rings; i++)
            {
                for (int k = 0; k < Segments; k++)
                {
                    Vector3 normal = restNormals![i, k];
                    if (i > 0 && i < Rings)
                    {
                        Vector3 across = moved[i, (k + 1) % Segments] - moved[i, (k + Segments - 1) % Segments];
                        Vector3 down = moved[i + 1, k] - moved[i - 1, k];
                        Vector3 n = Vector3.Cross(across, down);
                        if (n.sqrMagnitude > 1e-16f)
                        {
                            n = n.Unit();
                            normal = Vector3.Dot(n, normal) < 0f ? -n : n;
                        }
                    }

                    index[i, k] = mesh.Vertex(moved[i, k], normal, rest![i, k], RiderKit.Head, tags[i, k]);
                }
            }

            for (int i = 0; i < Rings; i++)
            {
                for (int k = 0; k < Segments; k++)
                {
                    int kn = (k + 1) % Segments;
                    Vector3 facing = rest![i, k] + rest[i + 1, kn] - (2f * Origin);
                    mesh.Quad(index[i, k], index[i, kn], index[i + 1, kn], index[i + 1, k], facing);
                }
            }

            HeadDetails.AddPieces(mesh, look);
            return mesh;
        }

        private static void EnsureGrid()
        {
            if (rest != null)
            {
                return;
            }

            var points = new Vector3[Rings + 1, Segments];
            var normals = new Vector3[Rings + 1, Segments];
            for (int i = 0; i <= Rings; i++)
            {
                float v = i * Mathf.PI / Rings;
                float theta = v + (RingWarp * 0.5f * Mathf.Sin(2f * v));
                for (int k = 0; k < Segments; k++)
                {
                    float u = k * Mathf.PI * 2f / Segments;
                    float phi = u - (SegmentWarp * Mathf.Sin(u));
                    var direction = new Vector3(Mathf.Sin(theta) * Mathf.Sin(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Cos(phi));
                    Vector3 point = Origin + (direction * Exit(direction));
                    points[i, k] = point;
                    normals[i, k] = Normal(point);
                }
            }

            rest = points;
            restNormals = normals;
        }

        /// <summary>Where a ray from <see cref="Origin"/> first leaves the head: sphere-traced, then bisected.</summary>
        private static float Exit(Vector3 direction)
        {
            float r = 0f;
            float previous = 0f;
            while (r < 0.4f)
            {
                float d = Distance(Origin + (direction * r));
                if (d >= 0f)
                {
                    break;
                }

                previous = r;
                r += Mathf.Max(-d * 0.9f, 0.0008f);
            }

            float low = previous;
            float high = r;
            for (int i = 0; i < 18; i++)
            {
                float mid = (low + high) * 0.5f;
                if (Distance(Origin + (direction * mid)) < 0f)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return (low + high) * 0.5f;
        }

        private static Vector3 Normal(Vector3 p)
        {
            const float h = 0.0005f;
            var n = new Vector3(
                Distance(p + new Vector3(h, 0f, 0f)) - Distance(p - new Vector3(h, 0f, 0f)),
                Distance(p + new Vector3(0f, h, 0f)) - Distance(p - new Vector3(0f, h, 0f)),
                Distance(p + new Vector3(0f, 0f, h)) - Distance(p - new Vector3(0f, 0f, h)));
            return n.sqrMagnitude > 1e-20f ? n.Unit() : Vector3.up;
        }
    }
}
