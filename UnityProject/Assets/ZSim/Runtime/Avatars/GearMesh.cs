#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// Collects one piece of rider gear for the ZSim/Rider/Paint shader: per vertex a position, a normal,
    /// its own colour (sRGB), and in uv0 the paint it takes (<see cref="Own"/>, <see cref="Shell"/>, <see cref="Stripe"/>,
    /// <see cref="Band"/>), its smoothness and its baked ambient occlusion. Polygons are added with their own vertices, so
    /// paint edges stay sharp while the normals stay smooth.
    /// </summary>
    public sealed class GearMesh
    {
        public const float Own = 0f;
        public const float Shell = 1f;
        public const float Stripe = 2f;
        public const float Band = 3f;

        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Color> colours = new List<Color>();
        private readonly List<Vector4> paints = new List<Vector4>();
        private readonly List<int> triangles = new List<int>();

        public int VertexCount => positions.Count;

        public int TriangleCount => triangles.Count / 3;

        public Vector3 PositionOf(int index) => positions[index];

        public int Vertex(Vector3 position, Vector3 normal, float paint, Color own, float smoothness, float occlusion)
        {
            positions.Add(position);
            normals.Add(normal.sqrMagnitude > 1e-12f ? normal.Unit() : Vector3.up);
            colours.Add(own);
            paints.Add(new Vector4(paint, smoothness, Mathf.Clamp01(occlusion), 0f));
            return positions.Count - 1;
        }

        /// <summary>A triangle wound so its face looks along <paramref name="facing"/>; degenerate ones are dropped.</summary>
        public void Triangle(int a, int b, int c, Vector3 facing)
        {
            Vector3 normal = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
            if (normal.sqrMagnitude < 1e-14f)
            {
                return;
            }

            triangles.Add(a);
            if (Vector3.Dot(normal, facing) >= 0f)
            {
                triangles.Add(b);
                triangles.Add(c);
            }
            else
            {
                triangles.Add(c);
                triangles.Add(b);
            }
        }

        /// <summary>A convex polygon of vertex indices as a fan, facing <paramref name="facing"/>.</summary>
        public void Polygon(IReadOnlyList<int> corners, Vector3 facing)
        {
            for (int i = 1; i + 1 < corners.Count; i++)
            {
                Triangle(corners[0], corners[i], corners[i + 1], facing);
            }
        }

        /// <summary>A quad a-b-c-d (in order round its edge), facing <paramref name="facing"/>.</summary>
        public void Quad(int a, int b, int c, int d, Vector3 facing)
        {
            Triangle(a, b, c, facing);
            Triangle(a, c, d, facing);
        }

        /// <summary>
        /// A flat strap along <paramref name="path"/>: <paramref name="width"/> across the side given by <paramref name="across"/>
        /// at each point, <paramref name="thickness"/> through; both faces, no edges (they are under 3 mm).
        /// </summary>
        public void Strap(IReadOnlyList<Vector3> path, IReadOnlyList<Vector3> across, float width, float thickness, Color colour, float smoothness, float occlusion)
        {
            int count = path.Count;
            var corners = new Vector3[count, 4];
            var outward = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 tangent = (path[Mathf.Min(i + 1, count - 1)] - path[Mathf.Max(i - 1, 0)]).Unit();
                Vector3 side = Vector3.ProjectOnPlane(across[i], tangent).Unit();
                Vector3 up = Vector3.Cross(tangent, side).Unit();
                outward[i] = up;
                Vector3 halfWidth = side * (width * 0.5f);
                Vector3 halfThick = up * (thickness * 0.5f);
                corners[i, 0] = path[i] - halfWidth + halfThick;
                corners[i, 1] = path[i] + halfWidth + halfThick;
                corners[i, 2] = path[i] + halfWidth - halfThick;
                corners[i, 3] = path[i] - halfWidth - halfThick;
            }

            for (int face = 0; face < 4; face += 2)
            {
                int next = (face + 1) % 4;
                for (int i = 0; i + 1 < count; i++)
                {
                    Vector3 facing = Facing(corners[i, face] + corners[i, next] - (2f * path[i]));
                    int a = Vertex(corners[i, face], facing, Own, colour, smoothness, occlusion);
                    int b = Vertex(corners[i, next], facing, Own, colour, smoothness, occlusion);
                    int c = Vertex(corners[i + 1, next], facing, Own, colour, smoothness, occlusion);
                    int d = Vertex(corners[i + 1, face], facing, Own, colour, smoothness, occlusion);
                    Quad(a, b, c, d, facing);
                }
            }
        }

        /// <summary>
        /// A profile (a closed loop in side/up coordinates, smooth normals) swept along <paramref name="path"/>, with its
        /// side at each point taken from <paramref name="across"/>. An open path gets flat end caps.
        /// </summary>
        public void Sweep(IReadOnlyList<Vector3> path, IReadOnlyList<Vector3> across, IReadOnlyList<Vector2> profile, bool closedPath, float paint, Color colour, float smoothness, float occlusion)
        {
            int count = path.Count;
            int sides = profile.Count;
            var profileNormals = new Vector2[sides];
            for (int k = 0; k < sides; k++)
            {
                Vector2 edge = profile[(k + 1) % sides] - profile[(k + sides - 1) % sides];
                Vector2 normal = new Vector2(edge.y, -edge.x).Unit();
                profileNormals[k] = Vector2.Dot(normal, profile[k]) < 0f ? -normal : normal;
            }

            var rings = new int[count, sides];
            for (int i = 0; i < count; i++)
            {
                Vector3 previous = closedPath ? path[(i + count - 1) % count] : path[Mathf.Max(i - 1, 0)];
                Vector3 next = closedPath ? path[(i + 1) % count] : path[Mathf.Min(i + 1, count - 1)];
                Vector3 tangent = (next - previous).Unit();
                Vector3 side = Vector3.ProjectOnPlane(across[i], tangent).Unit();
                Vector3 up = Vector3.Cross(tangent, side).Unit();
                for (int k = 0; k < sides; k++)
                {
                    Vector3 position = path[i] + (side * profile[k].x) + (up * profile[k].y);
                    Vector3 normal = (side * profileNormals[k].x) + (up * profileNormals[k].y);
                    rings[i, k] = Vertex(position, normal, paint, colour, smoothness, occlusion);
                }
            }

            int segments = closedPath ? count : count - 1;
            for (int i = 0; i < segments; i++)
            {
                int j = (i + 1) % count;
                for (int k = 0; k < sides; k++)
                {
                    int kn = (k + 1) % sides;
                    Vector3 facing = normals[rings[i, k]] + normals[rings[i, kn]];
                    Quad(rings[i, k], rings[i, kn], rings[j, kn], rings[j, k], facing);
                }
            }

            if (closedPath)
            {
                return;
            }

            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : count - 1;
                Vector3 axis = (end == 0 ? path[0] - path[1] : path[count - 1] - path[count - 2]).Unit();
                var cap = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    cap[k] = Vertex(positions[rings[i, k]], axis, paint, colour, smoothness, occlusion);
                }

                Polygon(cap, axis);
            }
        }

        /// <summary>
        /// A thin curved sheet through a grid of points (rows across, columns down), <paramref name="thickness"/> thick,
        /// with both faces and its four edges. <paramref name="outward"/> says which way the front face looks at a point.
        /// </summary>
        public void Sheet(Vector3[,] grid, System.Func<Vector3, Vector3> outward, float thickness, float paint, Color colour, float smoothness, float occlusion)
        {
            int nu = grid.GetLength(0);
            int nt = grid.GetLength(1);
            var normal = new Vector3[nu, nt];
            for (int u = 0; u < nu; u++)
            {
                for (int t = 0; t < nt; t++)
                {
                    Vector3 du = grid[Mathf.Min(u + 1, nu - 1), t] - grid[Mathf.Max(u - 1, 0), t];
                    Vector3 dt = grid[u, Mathf.Min(t + 1, nt - 1)] - grid[u, Mathf.Max(t - 1, 0)];
                    Vector3 n = Vector3.Cross(du, dt).Unit();
                    normal[u, t] = Vector3.Dot(n, outward(grid[u, t])) < 0f ? -n : n;
                }
            }

            var front = new int[nu, nt];
            var back = new int[nu, nt];
            for (int u = 0; u < nu; u++)
            {
                for (int t = 0; t < nt; t++)
                {
                    Vector3 half = normal[u, t] * (thickness * 0.5f);
                    front[u, t] = Vertex(grid[u, t] + half, normal[u, t], paint, colour, smoothness, occlusion);
                    back[u, t] = Vertex(grid[u, t] - half, -normal[u, t], paint, colour, smoothness, occlusion * 0.8f);
                }
            }

            for (int u = 0; u + 1 < nu; u++)
            {
                for (int t = 0; t + 1 < nt; t++)
                {
                    Quad(front[u, t], front[u + 1, t], front[u + 1, t + 1], front[u, t + 1], normal[u, t]);
                    Quad(back[u, t], back[u + 1, t], back[u + 1, t + 1], back[u, t + 1], -normal[u, t]);
                }
            }

            var edge = new List<(int u, int t)>();
            for (int u = 0; u < nu; u++)
            {
                edge.Add((u, 0));
            }

            for (int t = 1; t < nt; t++)
            {
                edge.Add((nu - 1, t));
            }

            for (int u = nu - 2; u >= 0; u--)
            {
                edge.Add((u, nt - 1));
            }

            for (int t = nt - 2; t > 0; t--)
            {
                edge.Add((0, t));
            }

            Vector3 centre = grid[nu / 2, nt / 2];
            for (int i = 0; i < edge.Count; i++)
            {
                (int u0, int t0) = edge[i];
                (int u1, int t1) = edge[(i + 1) % edge.Count];
                Vector3 mid = (grid[u0, t0] + grid[u1, t1]) * 0.5f;
                Vector3 along = grid[u1, t1] - grid[u0, t0];
                Vector3 facing = Vector3.ProjectOnPlane(mid - centre, along);
                facing = Vector3.ProjectOnPlane(facing, normal[u0, t0]).Unit();
                Vector3 h0 = normal[u0, t0] * (thickness * 0.5f);
                Vector3 h1 = normal[u1, t1] * (thickness * 0.5f);
                int a = Vertex(grid[u0, t0] + h0, facing, paint, colour, smoothness, occlusion);
                int b = Vertex(grid[u1, t1] + h1, facing, paint, colour, smoothness, occlusion);
                int c = Vertex(grid[u1, t1] - h1, facing, paint, colour, smoothness, occlusion);
                int d = Vertex(grid[u0, t0] - h0, facing, paint, colour, smoothness, occlusion);
                Quad(a, b, c, d, facing);
            }
        }

        /// <summary>A round tube along <paramref name="path"/> (smooth normals), closed at both ends.</summary>
        public void Tube(IReadOnlyList<Vector3> path, float radius, int sides, float paint, Color colour, float smoothness, float occlusion)
        {
            int count = path.Count;
            var rings = new int[count, sides];
            Vector3 previousSide = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                Vector3 tangent = (path[Mathf.Min(i + 1, count - 1)] - path[Mathf.Max(i - 1, 0)]).Unit();
                Vector3 side = i == 0
                    ? Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right).Unit()
                    : Vector3.ProjectOnPlane(previousSide, tangent).Unit();
                previousSide = side;
                Vector3 up = Vector3.Cross(tangent, side);
                for (int k = 0; k < sides; k++)
                {
                    float angle = k * Mathf.PI * 2f / sides;
                    Vector3 direction = (side * Mathf.Cos(angle)) + (up * Mathf.Sin(angle));
                    rings[i, k] = Vertex(path[i] + (direction * radius), direction, paint, colour, smoothness, occlusion);
                }
            }

            for (int i = 0; i + 1 < count; i++)
            {
                for (int k = 0; k < sides; k++)
                {
                    int next = (k + 1) % sides;
                    Vector3 facing = (positions[rings[i, k]] + positions[rings[i + 1, next]]) * 0.5f - ((path[i] + path[i + 1]) * 0.5f);
                    Quad(rings[i, k], rings[i, next], rings[i + 1, next], rings[i + 1, k], facing);
                }
            }

            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : count - 1;
                Vector3 axis = end == 0 ? path[0] - path[1] : path[count - 1] - path[count - 2];
                axis = axis.Unit();
                int centre = Vertex(path[i], axis, paint, colour, smoothness, occlusion);
                var cap = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    cap[k] = Vertex(positions[rings[i, k]], axis, paint, colour, smoothness, occlusion);
                }

                for (int k = 0; k < sides; k++)
                {
                    Triangle(centre, cap[k], cap[(k + 1) % sides], axis);
                }
            }
        }

        /// <summary>A box with bevel-free flat faces: centre, half sizes and rotation.</summary>
        public void Box(Vector3 centre, Vector3 halfSize, Quaternion rotation, float paint, Color colour, float smoothness, float occlusion)
        {
            Vector3[] axes = { rotation * Vector3.right, rotation * Vector3.up, rotation * Vector3.forward };
            float[] half = { halfSize.x, halfSize.y, halfSize.z };
            for (int axis = 0; axis < 3; axis++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 normal = axes[axis] * sign;
                    Vector3 u = axes[(axis + 1) % 3] * half[(axis + 1) % 3];
                    Vector3 v = axes[(axis + 2) % 3] * half[(axis + 2) % 3];
                    Vector3 faceCentre = centre + (normal * half[axis]);
                    int a = Vertex(faceCentre - u - v, normal, paint, colour, smoothness, occlusion);
                    int b = Vertex(faceCentre + u - v, normal, paint, colour, smoothness, occlusion);
                    int c = Vertex(faceCentre + u + v, normal, paint, colour, smoothness, occlusion);
                    int d = Vertex(faceCentre - u + v, normal, paint, colour, smoothness, occlusion);
                    Quad(a, b, c, d, normal);
                }
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (positions.Count > 65000)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetUVs(0, paints);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 Facing(Vector3 direction)
        {
            return direction.sqrMagnitude > 1e-12f ? direction.Unit() : Vector3.up;
        }
    }

    /// <summary>
    /// Unit vectors that stay correct for tiny inputs: Unity's normalized returns zero below a length of 1e-5, which the
    /// finite differences of millimetre-sized gear fall under.
    /// </summary>
    public static class GearMath
    {
        public static Vector3 Unit(this Vector3 v)
        {
            float length = v.magnitude;
            return length > 1e-12f ? v / length : Vector3.up;
        }

        public static Vector2 Unit(this Vector2 v)
        {
            float length = v.magnitude;
            return length > 1e-12f ? v / length : Vector2.up;
        }
    }
}
