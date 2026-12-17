#nullable enable
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The look of the terrain: the
    /// ground meshes get a vertex colour that says what grows where, drawn by the ground shader over a detail
    /// texture, and the road gets a gravel shoulder on both sides that covers the seam between asphalt and terrain.
    /// </summary>
    public static class WorldGround
    {
        public const string ShaderResource = "WorldGround";

        /// <summary>The ground material from the detail texture of the scene's ground material; null when the shader is not in the build.</summary>
        public static Material? MakeMaterial(Texture? detail)
        {
            Shader? shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null || !shader.isSupported)
            {
                return null;
            }

            var material = new Material(shader) { name = "World Ground" };
            if (detail != null)
            {
                material.SetTexture("_BaseMap", detail);
            }
            else
            {
                material.SetFloat("_Detail", 0f);
            }

            return material;
        }

        /// <summary>Writes the vertex colours of a ground mesh from its heights and normals.</summary>
        public static void Paint(Mesh mesh, WorldContext context)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            var colours = new Color[vertices.Length];
            PaintRange(vertices, normals, colours, context, 0, vertices.Length);
            mesh.colors = colours;
        }

        /// <summary>Vertices painted between two frames of a stepped build.</summary>
        public const int PaintVerticesPerStep = 16384;

        /// <summary>
        /// <see cref="Paint"/> in steps: yields its share done (0 to 1) every <see cref="PaintVerticesPerStep"/>
        /// vertices; the colours are the same as <see cref="Paint"/>'s and are set on the mesh at the end.
        /// </summary>
        public static IEnumerator PaintSteps(Mesh mesh, WorldContext context)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            var colours = new Color[vertices.Length];
            for (int from = 0; from < vertices.Length; from += PaintVerticesPerStep)
            {
                int to = Mathf.Min(vertices.Length, from + PaintVerticesPerStep);
                PaintRange(vertices, normals, colours, context, from, to);
                yield return to / (float)vertices.Length;
            }

            mesh.colors = colours;
        }

        /// <summary>The colours of vertices <paramref name="from"/> to <paramref name="to"/> (exclusive).</summary>
        private static void PaintRange(Vector3[] vertices, Vector3[] normals, Color[] colours, WorldContext context, int from, int to)
        {
            float o = (context.Seed % 977) * 0.021f;
            RouteWorldTheme theme = context.Theme;
            var lush = theme == RouteWorldTheme.Mountain ? new Color(0.33f, 0.47f, 0.22f) : new Color(0.41f, 0.5f, 0.24f);
            var dry = theme == RouteWorldTheme.Mountain ? new Color(0.52f, 0.62f, 0.28f) : new Color(0.68f, 0.64f, 0.36f);
            var soil = new Color(0.58f, 0.37f, 0.24f);
            var rock = theme == RouteWorldTheme.Mountain ? new Color(0.56f, 0.56f, 0.55f) : new Color(0.66f, 0.61f, 0.52f);
            var scree = new Color(0.64f, 0.63f, 0.6f);
            var snow = new Color(0.93f, 0.95f, 0.97f);
            var sand = new Color(0.87f, 0.8f, 0.62f);
            var wetSand = new Color(0.62f, 0.6f, 0.47f);
            var pebbles = new Color(0.7f, 0.68f, 0.62f);
            float low = context.RouteMinY;
            float high = context.RouteMaxY;
            float range = Mathf.Max(1f, high - low);
            bool alpine = theme == RouteWorldTheme.Mountain;
            for (int i = from; i < to; i++)
            {
                Vector3 p = vertices[i];
                float n1 = Mathf.PerlinNoise(p.x / 95f + o, p.z / 95f + o * 1.3f);
                float n2 = Mathf.PerlinNoise(p.x / 31f + 7.1f, p.z / 31f + o);
                float n3 = Mathf.PerlinNoise(p.x / 230f + 3.3f + o, p.z / 230f + 9.9f);
                Color colour = Color.Lerp(lush, dry, Ramp(0.3f, 0.66f, n1 * 0.65f + n2 * 0.35f));
                if (theme == RouteWorldTheme.Coast)
                {
                    // Red soil shows through in patches (terra rossa).
                    colour = Color.Lerp(colour, soil, Ramp(0.6f, 0.74f, n3) * 0.75f);
                }

                // Height: alpine meadow, then scree and snow in the mountains; drier, paler hills behind the coast.
                float above = p.y - high;
                if (alpine)
                {
                    float up = Mathf.InverseLerp(low + range * 0.6f, high + 60f, p.y);
                    colour = Color.Lerp(colour, dry, Ramp(0f, 1f, up) * 0.7f);
                    colour = Color.Lerp(colour, scree, Ramp(40f, 190f, above + (n2 - 0.5f) * 80f));
                    if (context.Snow && float.IsNaN(context.SnowAboveY))
                    {
                        colour = Color.Lerp(colour, snow, Ramp(210f, 290f, above + (n1 - 0.5f) * 120f));
                    }
                }
                else if (above > 30f)
                {
                    colour = Color.Lerp(colour, Color.Lerp(dry, rock, 0.45f), Ramp(30f, 180f, above) * 0.7f);
                }

                // Steep ground is bare rock.
                float steep = 1f - (i < normals.Length ? normals[i].y : 1f);
                colour = Color.Lerp(colour, rock * (0.85f + n2 * 0.3f), Ramp(0.1f, 0.3f, steep));
                if (context.Snow && !float.IsNaN(context.SnowAboveY))
                {
                    // Patches on the highest tops from a fixed height, ragged at their edge, none on steep rock.
                    float drift = (n1 - 0.5f) * 110f + (n2 - 0.5f) * 40f;
                    colour = Color.Lerp(colour, snow, Ramp(context.SnowAboveY, context.SnowAboveY + 100f, p.y + drift) * (1f - Ramp(0.45f, 0.7f, steep)));
                }
                if (context.Banks != null)
                {
                    // River banks and lake shores: pale gravel and limestone pebbles.
                    float bank = context.Banks(p.x, p.z);
                    if (bank > 0f)
                    {
                        colour = Color.Lerp(colour, pebbles * (0.9f + n2 * 0.2f), bank);
                    }
                }

                if (context.HasSea)
                {
                    float overSea = p.y - context.SeaLevelY;
                    // In a hand-laid world low land far from the sea (rice fields, the lagoon) is not beach.
                    if (context.ShoreBeyond == null)
                    {
                        colour = Color.Lerp(sand, colour, Ramp(2.4f, 4.6f, overSea + (n2 - 0.5f) * 1.2f));
                    }
                    else
                    {
                        // A hand-laid coast: the beach is the band before the waterline, below the road (the Passeig's sand),
                        // and low land far from the sea (rice fields, the lagoon) is not beach.
                        float beachBand = Ramp(-125f, -95f, context.ShoreBeyond(p.x, p.z) + (n2 - 0.5f) * 14f);
                        colour = Color.Lerp(colour, sand * (0.96f + n1 * 0.08f), beachBand * (1f - Ramp(3.6f, 6f, overSea)));
                    }

                    colour = Color.Lerp(wetSand, colour, Ramp(-0.4f, 0.7f, overSea));
                }

                colour.a = 0f;
                colours[i] = colour;
            }
        }

        /// <summary>0 below <paramref name="from"/>, 1 above <paramref name="to"/>, a smooth step between (Mathf.SmoothStep interpolates two values instead).</summary>
        private static float Ramp(float from, float to, float x)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, x));
        }

        /// <summary>
        /// Gravel shoulders: on each side a strip from just under the asphalt edge out 1.2 m, then down into the
        /// terrain, so the road never shows a gap or a hard seam against the ground. <paramref name="width"/> scales the strip
        /// (W2's mountain roads have about half a metre of gravel, 0.45).
        /// </summary>
        public static Mesh BuildShoulders(RouteTrack track, int seed, float width = 1f)
        {
            IReadOnlyList<RouteSample> samples = track.Samples;
            int n = samples.Count;
            var vertices = new List<Vector3>(n * 6);
            var normals = new List<Vector3>(n * 6);
            var colours = new List<Color>(n * 6);
            var triangles = new List<int>((n - 1) * 24);
            var gravel = new Color(0.76f, 0.71f, 0.6f);
            var dirt = new Color(0.68f, 0.61f, 0.46f);
            var bank = new Color(0.58f, 0.55f, 0.34f);
            float o = (seed % 541) * 0.03f;
            for (int i = 0; i < n; i++)
            {
                RouteSample sample = samples[i];
                var centre = new Vector3((float)sample.X, (float)sample.Y, (float)sample.Z);
                var a = samples[Mathf.Max(0, i - 1)];
                var b = samples[Mathf.Min(n - 1, i + 1)];
                var forward = new Vector3((float)(b.X - a.X), 0f, (float)(b.Z - a.Z));
                Vector3 right = forward.sqrMagnitude > 1e-8f ? Vector3.Cross(Vector3.up, forward.normalized) : Vector3.right;
                float half = (float)sample.WidthM * 0.5f;
                float wobble = Mathf.PerlinNoise((float)sample.S * 0.07f + o, 0.5f);
                foreach (int side in new[] { -1, 1 })
                {
                    float reach = (0.55f + 0.45f * Mathf.PerlinNoise((float)sample.S * 0.11f + o + side * 3.7f, 2.1f)) * width;
                    Color tone = Color.Lerp(gravel, dirt, wobble * 0.6f);
                    vertices.Add(centre + right * (side * (half - 0.3f)) + Vector3.down * 0.012f);
                    vertices.Add(centre + right * (side * (half + reach)) + Vector3.down * 0.045f);
                    vertices.Add(centre + right * (side * (half + reach + 0.9f * Mathf.Max(width, 0.6f))) + Vector3.down * 0.75f);
                    normals.Add(Vector3.up);
                    normals.Add(Vector3.up);
                    normals.Add((Vector3.up + right * side).normalized);
                    colours.Add(tone);
                    colours.Add(Color.Lerp(tone, dirt, 0.5f));
                    colours.Add(bank);
                }
            }

            for (int i = 0; i < n - 1; i++)
            {
                int k = i * 6;
                // Left side (k..k+2): the rows run outwards to the left; right side (k+3..k+5) to the right.
                for (int row = 0; row < 2; row++)
                {
                    int l = k + row;
                    triangles.Add(l);
                    triangles.Add(l + 1);
                    triangles.Add(l + 6);
                    triangles.Add(l + 1);
                    triangles.Add(l + 7);
                    triangles.Add(l + 6);
                    int r = k + 3 + row;
                    triangles.Add(r);
                    triangles.Add(r + 6);
                    triangles.Add(r + 1);
                    triangles.Add(r + 1);
                    triangles.Add(r + 6);
                    triangles.Add(r + 7);
                }
            }

            var mesh = new Mesh { name = "Shoulders" };
            mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
