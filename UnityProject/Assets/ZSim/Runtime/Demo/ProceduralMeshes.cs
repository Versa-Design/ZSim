#nullable enable
using UnityEngine;

namespace ZSim.Unity.Demo
{
    /// <summary>Small generated meshes the primitive avatars need and Unity does not ship.</summary>
    public static class ProceduralMeshes
    {
        /// <summary>A torus whose axis is X (so it rolls about the local X axis like the wheel pivots), ring in the YZ plane.</summary>
        public static Mesh Torus(float ringRadius, float tubeRadius, int segments = 40, int sides = 10)
        {
            int ringVerts = sides + 1;
            var vertices = new Vector3[(segments + 1) * ringVerts];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[segments * sides * 6];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var ring = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                for (int j = 0; j <= sides; j++)
                {
                    float b = j / (float)sides * Mathf.PI * 2f;
                    Vector3 n = ring * Mathf.Cos(b) + Vector3.right * Mathf.Sin(b);
                    int v = i * ringVerts + j;
                    vertices[v] = ring * ringRadius + n * tubeRadius;
                    normals[v] = n;
                    uvs[v] = new Vector2(i / (float)segments, j / (float)sides);
                }
            }

            int t = 0;
            for (int i = 0; i < segments; i++)
            {
                for (int j = 0; j < sides; j++)
                {
                    int a = i * ringVerts + j;
                    int b = a + ringVerts;
                    triangles[t++] = a;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b + 1;
                }
            }

            var mesh = new Mesh { name = "Torus" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
