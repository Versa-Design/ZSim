#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Builds the generated world's meshes from a few smooth shapes (tapered tubes, noisy blobs, cones, boxes, cloth
    /// sheets) with what the world shader reads: vertex colour as albedo, colour alpha as the wind weight, uv.x as
    /// the phase of the object and uv.y as the distance along a cloth. Shapes are added in the space of
    /// <see cref="Matrix"/>, so a builder can assemble a whole object or a whole stretch of road furniture.
    /// </summary>
    public sealed class WorldMeshBuilder
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Color> colours = new List<Color>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();

        /// <summary>Applied to everything added from now on.</summary>
        public Matrix4x4 Matrix { get; set; } = Matrix4x4.identity;

        /// <summary>The wind phase written to uv.x of everything added from now on.</summary>
        public float Phase { get; set; }

        public int VertexCount => vertices.Count;

        public void Clear()
        {
            vertices.Clear();
            normals.Clear();
            colours.Clear();
            uvs.Clear();
            triangles.Clear();
            Matrix = Matrix4x4.identity;
            Phase = 0f;
        }

        /// <summary>A tube from a to b with its own radius, colour and wind weight at each end; capped when asked.</summary>
        public void Tube(Vector3 a, Vector3 b, float radiusA, float radiusB, int sides, Color colourA, Color colourB, float swayA = 0f, float swayB = 0f, bool capA = false, bool capB = true)
        {
            Vector3 axis = b - a;
            float length = axis.magnitude;
            if (length < 1e-5f)
            {
                return;
            }

            axis /= length;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(axis, u);
            float slope = (radiusA - radiusB) / length;
            int start = vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = i / (float)sides * Mathf.PI * 2f;
                Vector3 radial = u * Mathf.Cos(angle) + w * Mathf.Sin(angle);
                Vector3 normal = (radial + axis * slope).normalized;
                Add(a + radial * radiusA, normal, colourA, swayA, 0f);
                Add(b + radial * radiusB, normal, colourB, swayB, 0f);
            }

            for (int i = 0; i < sides; i++)
            {
                int k = start + i * 2;
                Triangle(k, k + 2, k + 1);
                Triangle(k + 2, k + 3, k + 1);
            }

            if (capA && radiusA > 1e-4f)
            {
                Disc(a, -axis, u, w, radiusA, sides, colourA, swayA);
            }

            if (capB && radiusB > 1e-4f)
            {
                Disc(b, axis, u, w, radiusB, sides, colourB, swayB);
            }
        }

        /// <summary>A tube through several points (a bent trunk, an arch, a rail) with one radius and colour per point.</summary>
        public void Pipe(IReadOnlyList<Vector3> points, IReadOnlyList<float> radii, int sides, Color colourA, Color colourB, float swayA = 0f, float swayB = 0f)
        {
            int n = points.Count;
            if (n < 2)
            {
                return;
            }

            int start = vertices.Count;
            Vector3 u = Vector3.zero;
            for (int p = 0; p < n; p++)
            {
                Vector3 axis = (points[Mathf.Min(n - 1, p + 1)] - points[Mathf.Max(0, p - 1)]).normalized;
                if (p == 0)
                {
                    u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
                }
                else
                {
                    // Carry the frame along the pipe so it does not twist.
                    u = (u - axis * Vector3.Dot(u, axis)).normalized;
                }

                Vector3 w = Vector3.Cross(axis, u);
                float f = p / (float)(n - 1);
                Color colour = Color.Lerp(colourA, colourB, f);
                float sway = Mathf.Lerp(swayA, swayB, f);
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i / (float)sides * Mathf.PI * 2f;
                    Vector3 radial = u * Mathf.Cos(angle) + w * Mathf.Sin(angle);
                    Add(points[p] + radial * radii[p], radial, colour, sway, 0f);
                }
            }

            int ring = sides + 1;
            for (int p = 0; p < n - 1; p++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int k = start + p * ring + i;
                    Triangle(k, k + 1, k + ring);
                    Triangle(k + 1, k + ring + 1, k + ring);
                }
            }
        }

        /// <summary>
        /// An ellipsoid with a soft noise on its radius (foliage, heads, rocks, bodies): colour runs from the bottom
        /// to the top, the wind weight likewise. <paramref name="lumpiness"/> 0 is a clean ellipsoid.
        /// </summary>
        public void Blob(Vector3 centre, Vector3 radii, int segments, int rings, Color bottom, Color top, float lumpiness = 0f, float seed = 0f, float swayBottom = 0f, float swayTop = 0f)
        {
            int start = vertices.Count;
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float polar = v * Mathf.PI;
                float y = -Mathf.Cos(polar);
                float ringRadius = Mathf.Sin(polar);
                for (int s = 0; s <= segments; s++)
                {
                    float azimuth = (s % segments) / (float)segments * Mathf.PI * 2f;
                    var direction = new Vector3(Mathf.Cos(azimuth) * ringRadius, y, Mathf.Sin(azimuth) * ringRadius);
                    float bump = 1f;
                    if (lumpiness > 0f)
                    {
                        float noise = Mathf.PerlinNoise(direction.x * 1.7f + seed + 13.1f, direction.z * 1.7f + direction.y * 1.3f + seed * 0.37f + 5.7f);
                        bump = 1f + (noise - 0.5f) * 2f * lumpiness;
                    }

                    Vector3 local = Vector3.Scale(direction, radii) * bump;
                    Vector3 normal = new Vector3(direction.x / Mathf.Max(radii.x, 1e-4f), direction.y / Mathf.Max(radii.y, 1e-4f), direction.z / Mathf.Max(radii.z, 1e-4f)).normalized;
                    float height = (y + 1f) * 0.5f;
                    Add(centre + local, normal, Color.Lerp(bottom, top, height), Mathf.Lerp(swayBottom, swayTop, height), 0f);
                }
            }

            int ring = segments + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int k = start + r * ring + s;
                    if (r > 0)
                    {
                        Triangle(k, k + ring, k + 1);
                    }

                    if (r < rings - 1)
                    {
                        Triangle(k + 1, k + ring, k + ring + 1);
                    }
                }
            }
        }

        /// <summary>A cone standing on its base centre along <paramref name="up"/> (conifer tiers, roofs, hats).</summary>
        public void Cone(Vector3 baseCentre, Vector3 up, float radius, float height, int sides, Color baseColour, Color tipColour, float swayBase = 0f, float swayTip = 0f, bool cap = true)
        {
            Tube(baseCentre, baseCentre + up.normalized * height, radius, 0.001f, sides, baseColour, tipColour, swayBase, swayTip, cap, false);
        }

        /// <summary>A box with flat faces.</summary>
        public void Box(Vector3 centre, Vector3 size, Quaternion rotation, Color colour)
        {
            Vector3 h = size * 0.5f;
            Vector3 x = rotation * Vector3.right;
            Vector3 y = rotation * Vector3.up;
            Vector3 z = rotation * Vector3.forward;
            Face(centre + x * h.x, y * h.y, z * h.z, x, colour);
            Face(centre - x * h.x, z * h.z, y * h.y, -x, colour);
            Face(centre + y * h.y, z * h.z, x * h.x, y, colour);
            Face(centre - y * h.y, x * h.x, z * h.z, -y, colour);
            Face(centre + z * h.z, x * h.x, y * h.y, z, colour);
            Face(centre - z * h.z, y * h.y, x * h.x, -z, colour);
        }

        /// <summary>One flat quad (corners in order around it); draw its material two-sided when both faces show.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour, float sway = 0f)
        {
            Vector3 normal = Vector3.Cross(b - a, d - a).normalized;
            int k = vertices.Count;
            Add(a, normal, colour, sway, 0f);
            Add(b, normal, colour, sway, 0f);
            Add(c, normal, colour, sway, 0f);
            Add(d, normal, colour, sway, 0f);
            Triangle(k, k + 1, k + 2);
            Triangle(k, k + 2, k + 3);
        }

        /// <summary>
        /// A cloth sheet from a fixed edge: origin is the fixed edge's lower corner, <paramref name="along"/> runs
        /// away from it and <paramref name="up"/> along it. The flutter weight grows from 0 at the fixed edge to 1 at
        /// the free one, uv.y carries the distance for the travelling wave. <paramref name="taper"/> 1 makes a pennant.
        /// </summary>
        public void Cloth(Vector3 origin, Vector3 along, Vector3 up, int columns, Color colourA, Color colourB, float taper = 0f, int stripes = 0)
        {
            Vector3 normal = Vector3.Cross(up, along).normalized;
            int start = vertices.Count;
            float length = along.magnitude;
            for (int i = 0; i <= columns; i++)
            {
                float f = i / (float)columns;
                Color colour = stripes > 0 ? ((int)(f * stripes * 0.999f) % 2 == 0 ? colourA : colourB) : Color.Lerp(colourA, colourB, f);
                float inset = taper * f * 0.5f;
                AddCloth(origin + along * f + up * inset, normal, colour, f, f * length);
                AddCloth(origin + along * f + up * (1f - inset), normal, colour, f, f * length);
            }

            for (int i = 0; i < columns; i++)
            {
                int k = start + i * 2;
                Triangle(k, k + 1, k + 2);
                Triangle(k + 2, k + 1, k + 3);
            }
        }

        /// <summary>
        /// A body of elliptical cross-sections stacked along y (a torso, a helmet shell): one centre and one pair of
        /// radii (x, z) per section; closed with a point at both ends when the end radii are small.
        /// </summary>
        public void Loft(IReadOnlyList<Vector3> centres, IReadOnlyList<Vector2> radii, int sides, Color colourA, Color colourB)
        {
            int n = centres.Count;
            if (n < 2)
            {
                return;
            }

            int start = vertices.Count;
            for (int p = 0; p < n; p++)
            {
                // Outward normal of the surface of revolution: tilted by how fast the radius changes along y.
                int before = Mathf.Max(0, p - 1);
                int after = Mathf.Min(n - 1, p + 1);
                float dy = Mathf.Max(1e-4f, centres[after].y - centres[before].y);
                float slopeX = (radii[after].x - radii[before].x) / dy;
                float slopeZ = (radii[after].y - radii[before].y) / dy;
                Color colour = Color.Lerp(colourA, colourB, p / (float)(n - 1));
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i / (float)sides * Mathf.PI * 2f;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    var position = centres[p] + new Vector3(cos * radii[p].x, 0f, sin * radii[p].y);
                    var normal = new Vector3(cos * Mathf.Max(radii[p].y, 1e-3f), -(cos * cos * slopeX + sin * sin * slopeZ) * Mathf.Max(radii[p].x, radii[p].y), sin * Mathf.Max(radii[p].x, 1e-3f)).normalized;
                    Add(position, normal, colour, 0f, 0f);
                }
            }

            int ring = sides + 1;
            for (int p = 0; p < n - 1; p++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int k = start + p * ring + i;
                    Triangle(k, k + ring, k + 1);
                    Triangle(k + 1, k + ring, k + ring + 1);
                }
            }
        }

        /// <summary>
        /// A ribbon along a spine (a grass blade, a palm frond): half a width to each side of every point along
        /// <paramref name="side"/>, colour and wind weight running from the first point to the last. One face; draw
        /// it with a two-sided material.
        /// </summary>
        public void Strip(IReadOnlyList<Vector3> spine, IReadOnlyList<float> halfWidths, Vector3 side, Color colourA, Color colourB, float swayA, float swayB)
        {
            int n = spine.Count;
            if (n < 2)
            {
                return;
            }

            int start = vertices.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 along = (spine[Mathf.Min(n - 1, i + 1)] - spine[Mathf.Max(0, i - 1)]).normalized;
                Vector3 normal = Vector3.Cross(along, side).normalized;
                float f = i / (float)(n - 1);
                Color colour = Color.Lerp(colourA, colourB, f);
                float sway = Mathf.Lerp(swayA, swayB, f);
                Add(spine[i] - side * halfWidths[i], normal, colour, sway, 0f);
                Add(spine[i] + side * halfWidths[i], normal, colour, sway, 0f);
            }

            for (int i = 0; i < n - 1; i++)
            {
                int k = start + i * 2;
                Triangle(k, k + 2, k + 1);
                Triangle(k + 1, k + 2, k + 3);
            }
        }

        /// <summary>Appends another builder's geometry through a matrix (instancing a part into a stretch).</summary>
        public void Append(WorldMeshBuilder other, Matrix4x4 matrix, float phase)
        {
            int start = vertices.Count;
            for (int i = 0; i < other.vertices.Count; i++)
            {
                vertices.Add(matrix.MultiplyPoint3x4(other.vertices[i]));
                normals.Add(matrix.MultiplyVector(other.normals[i]).normalized);
                colours.Add(other.colours[i]);
                uvs.Add(new Vector2(phase, other.uvs[i].y));
            }

            for (int i = 0; i < other.triangles.Count; i++)
            {
                triangles.Add(start + other.triangles[i]);
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Disc(Vector3 centre, Vector3 normal, Vector3 u, Vector3 w, float radius, int sides, Color colour, float sway)
        {
            int k = vertices.Count;
            Add(centre, normal, colour, sway, 0f);
            for (int i = 0; i <= sides; i++)
            {
                float angle = i / (float)sides * Mathf.PI * 2f;
                Add(centre + (u * Mathf.Cos(angle) + w * Mathf.Sin(angle)) * radius, normal, colour, sway, 0f);
            }

            bool flip = Vector3.Dot(Vector3.Cross(u, w), normal) < 0f;
            for (int i = 0; i < sides; i++)
            {
                if (flip)
                {
                    Triangle(k, k + 2 + i, k + 1 + i);
                }
                else
                {
                    Triangle(k, k + 1 + i, k + 2 + i);
                }
            }
        }

        private void Face(Vector3 centre, Vector3 a, Vector3 b, Vector3 normal, Color colour)
        {
            int k = vertices.Count;
            Add(centre - a - b, normal, colour, 0f, 0f);
            Add(centre + a - b, normal, colour, 0f, 0f);
            Add(centre + a + b, normal, colour, 0f, 0f);
            Add(centre - a + b, normal, colour, 0f, 0f);
            // a x b points along the normal for every face of Box, so this order faces outwards.
            Triangle(k, k + 1, k + 2);
            Triangle(k, k + 2, k + 3);
        }

        private void Add(Vector3 position, Vector3 normal, Color colour, float sway, float along)
        {
            vertices.Add(Matrix.MultiplyPoint3x4(position));
            normals.Add(Matrix.MultiplyVector(normal).normalized);
            colour.a = sway;
            colours.Add(colour);
            uvs.Add(new Vector2(Phase, along));
        }

        private void AddCloth(Vector3 position, Vector3 normal, Color colour, float weight, float along)
        {
            Add(position, normal, colour, weight, along);
        }

        private void Triangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
    }
}
