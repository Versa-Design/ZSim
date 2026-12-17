#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ZSim.Unity.Avatars;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Close-ups of the helmets for review: every helmet on a mannequin head in soft studio
    /// light, from the front, the side, the top, three-quarter front and from above behind, at 0.6 m and at 3 m, one sheet
    /// per helmet, a large three-quarter view of each and a line-up of all eight. Run in batch without -nographics:
    /// Unity.exe -batchmode -quit -projectPath UnityProject -executeMethod ZSim.Unity.Editor.HelmetReview.Capture [-zsimOut dir]
    /// </summary>
    public static class HelmetReview
    {
        private const int Tile = 720;
        private static readonly Vector3 Target = new Vector3(0f, 0.03f, 0f);

        private static readonly (string Name, Vector3 Direction)[] Views =
        {
            ("front", new Vector3(0f, 0.12f, 1f)),
            ("side", new Vector3(1f, 0.08f, 0f)),
            ("top", new Vector3(0f, 1f, 0.3f)),
            ("three-quarter", new Vector3(0.85f, 0.32f, 0.9f)),
            ("rear", new Vector3(-0.55f, 0.65f, -0.9f)),
        };

        public static void Capture()
        {
            float shadowDistance = 0f;
            UniversalRenderPipelineAsset? pipeline = UniversalRenderPipeline.asset;
            try
            {
                if (pipeline != null)
                {
                    shadowDistance = pipeline.shadowDistance;
                }

                Run(pipeline);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (pipeline != null)
                {
                    pipeline.shadowDistance = shadowDistance;
                }
            }
        }

        private static void Run(UniversalRenderPipelineAsset? pipeline)
        {
            string output = OutputFolder();
            Directory.CreateDirectory(output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader shader = Shader.Find("ZSim/Rider/Paint") ?? throw new InvalidOperationException("ZSim/Rider/Paint not found");

            Camera camera = Studio();

            var mannequinMaterial = new Material(shader) { name = "Mannequin" };
            Mesh head = Mannequin();
            var mannequin = Place("Mannequin", head, mannequinMaterial);

            var helmetObject = new GameObject("Helmet");
            var helmetFilter = helmetObject.AddComponent<MeshFilter>();
            var helmetRenderer = helmetObject.AddComponent<MeshRenderer>();
            var lineup = new List<Texture2D>();
            var report = new List<string>();
            foreach (HelmetStyle style in HelmetBuilder.Styles)
            {
                HelmetStats stats = HelmetBuilder.Measure(style);
                Mesh? mesh = HelmetBuilder.Build(style);
                helmetFilter.sharedMesh = mesh;
                helmetRenderer.sharedMaterial = Paint(shader, style);
                string line = style + ": " + stats.Triangles + " triangles, " + stats.Vertices + " vertices, " + stats.Vents + " vents, "
                    + stats.VentEdges + " vent edges, clearance " + (stats.MinClearanceM * 1000f).ToString("0.0") + " mm, size "
                    + (stats.Bounds.size.z * 100f).ToString("0.0") + " x " + (stats.Bounds.size.x * 100f).ToString("0.0") + " x "
                    + (stats.Bounds.size.y * 100f).ToString("0.0") + " cm (L x W x H); " + stats.Breakdown;
                report.Add(line);
                Debug.Log("[ZSim] helmet " + line);

                var sheet = new Texture2D(Tile * Views.Length, Tile * 2, TextureFormat.RGBA32, false);
                for (int row = 0; row < 2; row++)
                {
                    float distance = row == 0 ? 0.6f : 3f;
                    if (pipeline != null)
                    {
                        pipeline.shadowDistance = row == 0 ? 2.5f : 6f;
                    }

                    for (int column = 0; column < Views.Length; column++)
                    {
                        Aim(camera, Views[column].Direction, distance);
                        Texture2D tile = Render(camera, Tile, Tile);
                        sheet.SetPixels(column * Tile, (1 - row) * Tile, Tile, Tile, tile.GetPixels());
                        UnityEngine.Object.DestroyImmediate(tile);
                    }
                }

                sheet.Apply();
                File.WriteAllBytes(Path.Combine(output, Slug(style) + "-sheet.png"), sheet.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(sheet);

                if (pipeline != null)
                {
                    pipeline.shadowDistance = 2.5f;
                }

                Aim(camera, Views[3].Direction, 0.6f);
                Texture2D hero = Render(camera, 1600, 1200);
                File.WriteAllBytes(Path.Combine(output, Slug(style) + "-34.png"), hero.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(hero);
                lineup.Add(Render(camera, 800, 800));
            }

            var all = new Texture2D(800 * 4, 800 * 2, TextureFormat.RGBA32, false);
            for (int i = 0; i < lineup.Count; i++)
            {
                all.SetPixels((i % 4) * 800, (1 - (i / 4)) * 800, 800, 800, lineup[i].GetPixels());
                UnityEngine.Object.DestroyImmediate(lineup[i]);
            }

            all.Apply();
            File.WriteAllBytes(Path.Combine(output, "lineup.png"), all.EncodeToPNG());
            File.WriteAllLines(Path.Combine(output, "helmets.txt"), report);
            UnityEngine.Object.DestroyImmediate(mannequin);
            Debug.Log("[ZSim] helmet review written to " + output);
        }

        /// <summary>The studio of the reviews: a soft sun from the front left, a sky-and-ground ambient, a pale backdrop.</summary>
        internal static Camera Studio()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            sun.shadowNormalBias = 0.2f;
            sun.shadowBias = 0.02f;
            sun.transform.rotation = Quaternion.Euler(48f, -38f, 0f);
            RenderSettings.sun = sun;
            var ambient = new SphericalHarmonicsL2();
            ambient.AddAmbientLight(new Color(0.20f, 0.21f, 0.23f));
            ambient.AddDirectionalLight(Vector3.up, new Color(0.55f, 0.60f, 0.68f), 0.9f);
            ambient.AddDirectionalLight(Vector3.down, new Color(0.30f, 0.27f, 0.23f), 0.45f);
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = ambient;
            RenderSettings.fog = false;

            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.79f, 0.81f, 0.84f);
            camera.fieldOfView = 30f;
            camera.nearClipPlane = 0.02f;
            camera.farClipPlane = 30f;
            camera.gameObject.AddComponent<UniversalAdditionalCameraData>().renderShadows = true;
            return camera;
        }

        private static string OutputFolder()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-zsimOut")
                {
                    return Path.GetFullPath(args[i + 1]);
                }
            }

            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            return Path.Combine(root, "builds", "design", DateTime.Now.ToString("yyyyMMdd-HHmm") + "-helmets");
        }

        private static string Slug(HelmetStyle style) => ((int)style).ToString("00") + "-" + style.ToString().ToLowerInvariant();

        private static void Aim(Camera camera, Vector3 direction, float distance)
        {
            Vector3 from = Target + (direction.normalized * distance);
            camera.transform.position = from;
            Vector3 up = Mathf.Abs(direction.normalized.y) > 0.9f ? Vector3.forward : Vector3.up;
            camera.transform.rotation = Quaternion.LookRotation(Target - from, up);
        }

        internal static Texture2D Render(Camera camera, int width, int height)
        {
            camera.aspect = (float)width / height;
            var large = RenderTexture.GetTemporary(new RenderTextureDescriptor(width * 2, height * 2, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
            var request = new RenderPipeline.StandardRequest { destination = large };
            if (RenderPipeline.SupportsRenderRequest(camera, request))
            {
                RenderPipeline.SubmitRenderRequest(camera, request);
            }
            else
            {
                camera.targetTexture = large;
                camera.Render();
                camera.targetTexture = null;
            }

            var small = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 0) { sRGB = true });
            Graphics.Blit(large, small);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = small;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(large);
            RenderTexture.ReleaseTemporary(small);
            return texture;
        }

        private static Material Paint(Shader shader, HelmetStyle style)
        {
            Color white = new Color(0.94f, 0.94f, 0.93f);
            Color black = new Color(0.07f, 0.07f, 0.08f);
            Color red = new Color(0.78f, 0.07f, 0.12f);
            (Color shell, Color stripe, Color band) = style switch
            {
                HelmetStyle.Climber => (new Color(0.75f, 0.06f, 0.10f), white, white),
                HelmetStyle.Aero => (new Color(0.05f, 0.05f, 0.06f), red, new Color(0.16f, 0.16f, 0.17f)),
                HelmetStyle.TimeTrialLong => (white, red, black),
                HelmetStyle.TimeTrialShort => (red, black, black),
                HelmetStyle.Trail => (new Color(0.33f, 0.36f, 0.22f), new Color(0.85f, 0.45f, 0.10f), black),
                HelmetStyle.Gravel => (new Color(0.66f, 0.62f, 0.53f), new Color(0.90f, 0.45f, 0.10f), new Color(0.20f, 0.20f, 0.21f)),
                _ => (white, red, black),
            };
            var material = new Material(shader) { name = style + " helmet" };
            material.SetColor("_ShellColor", shell);
            material.SetColor("_StripeColor", stripe);
            material.SetColor("_BandColor", band);
            return material;
        }

        private static GameObject Place(string name, Mesh mesh, Material material)
        {
            var target = new GameObject(name);
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            target.AddComponent<MeshRenderer>().sharedMaterial = material;
            return target;
        }

        /// <summary>The mannequin: the head of <see cref="HeadShape"/> with short hair, the neck and the shoulders in a red jersey.</summary>
        private static Mesh Mannequin()
        {
            var mesh = new GearMesh();
            var origin = new Vector3(0f, -0.02f, 0f);
            const int rings = 120;
            const int segments = 160;
            var index = new int[rings + 1, segments];
            for (int i = 0; i <= rings; i++)
            {
                float theta = i * Mathf.PI / rings;
                for (int k = 0; k < segments; k++)
                {
                    float phi = k * Mathf.PI * 2f / segments;
                    var direction = new Vector3(Mathf.Sin(theta) * Mathf.Sin(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Cos(phi));
                    Vector3 point = origin + (direction * Exit(origin, direction));
                    bool hair = Hair(point);
                    Color colour = hair ? new Color(0.10f, 0.075f, 0.06f) : new Color(0.78f, 0.58f, 0.46f);
                    index[i, k] = mesh.Vertex(point, HeadShape.Normal(point), GearMesh.Own, colour, hair ? 0.25f : 0.35f, 1f);
                }
            }

            for (int i = 0; i < rings; i++)
            {
                for (int k = 0; k < segments; k++)
                {
                    int kn = (k + 1) % segments;
                    Vector3 facing = mesh.PositionOf(index[i, k]) - origin;
                    mesh.Quad(index[i, k], index[i, kn], index[i + 1, kn], index[i + 1, k], facing);
                }
            }

            var centre = new Vector3(0f, -0.33f, -0.03f);
            var radii = new Vector3(0.20f, 0.095f, 0.12f);
            var jersey = new Color(0.70f, 0.08f, 0.10f);
            var torso = new int[rings / 2 + 1, segments];
            for (int i = 0; i <= rings / 2; i++)
            {
                float theta = i * Mathf.PI / (rings / 2);
                for (int k = 0; k < segments; k++)
                {
                    float phi = k * Mathf.PI * 2f / segments;
                    var unit = new Vector3(Mathf.Sin(theta) * Mathf.Sin(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Cos(phi));
                    Vector3 point = centre + Vector3.Scale(unit, radii);
                    Vector3 normal = new Vector3(unit.x / radii.x, unit.y / radii.y, unit.z / radii.z);
                    torso[i, k] = mesh.Vertex(point, normal, GearMesh.Own, jersey, 0.2f, 1f);
                }
            }

            for (int i = 0; i < rings / 2; i++)
            {
                for (int k = 0; k < segments; k++)
                {
                    int kn = (k + 1) % segments;
                    mesh.Quad(torso[i, k], torso[i, kn], torso[i + 1, kn], torso[i + 1, k], mesh.PositionOf(torso[i, k]) - centre);
                }
            }

            return mesh.ToMesh("Mannequin");
        }

        /// <summary>The first point where a ray from inside the head leaves it.</summary>
        private static float Exit(Vector3 origin, Vector3 direction)
        {
            float r = 0.005f;
            while (r < 0.45f && HeadShape.Distance(origin + (direction * r)) < 0f)
            {
                r += 0.002f;
            }

            float low = r - 0.002f;
            float high = r;
            for (int i = 0; i < 20; i++)
            {
                float mid = (low + high) * 0.5f;
                if (HeadShape.Distance(origin + (direction * mid)) < 0f)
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

        private static bool Hair(Vector3 p)
        {
            bool ear = Mathf.Abs(p.x) > 0.066f && Mathf.Abs(p.y + 0.005f) < 0.034f && Mathf.Abs(p.z + 0.012f) < 0.024f;
            if (ear)
            {
                return false;
            }

            if (p.y > 0.068f - (0.25f * Mathf.Max(0f, 0.06f - p.z)))
            {
                return p.y > 0.0f;
            }

            if (p.z < -0.03f && p.y > -0.055f)
            {
                return true;
            }

            return Mathf.Abs(p.x) > 0.05f && p.z < 0.045f && p.y > 0.02f;
        }
    }
}
