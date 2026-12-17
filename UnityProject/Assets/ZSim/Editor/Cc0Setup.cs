#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// What the scene builders take from the CC0 packs under Assets/ZSim/ThirdParty when they are imported: URP Lit
    /// materials from the Poly Haven texture sets, the HDRI skybox with its sun direction read from the brightest
    /// pixel, Kenney models by name, and the layers the camera culls by distance. Every method degrades to "not
    /// there" so the procedural world still builds without the packs.
    /// </summary>
    public static class Cc0Setup
    {
        public const string ThirdParty = "Assets/ZSim/ThirdParty";
        public const int VegetationLayer = 8;
        public const int VillageLayer = 9;
        private const string PbrFolder = "Assets/ZSim/Demo/Materials/PBR";

        public readonly struct Sky
        {
            public Sky(Material material, Quaternion sunRotation, Color sunColour, Color horizon, float exposure)
            {
                Material = material;
                SunRotation = sunRotation;
                SunColour = sunColour;
                Horizon = horizon;
                Exposure = exposure;
            }

            public Material Material { get; }

            public Quaternion SunRotation { get; }

            public Color SunColour { get; }

            public Color Horizon { get; }

            public float Exposure { get; }
        }

        /// <summary>A URP Lit material from a Poly Haven texture set (diffuse, nor_gl normal, AO), or null when the set is not imported.</summary>
        public static Material? PbrMaterial(string set, Vector2 tiling, float smoothness)
        {
            string folder = ThirdParty + "/PolyHaven/Textures/" + set;
            Texture2D? diffuse = FindTexture(folder, "_Diffuse_");
            if (diffuse == null)
            {
                return null;
            }

            Texture2D? normal = FindTexture(folder, "_nor_gl_");
            Texture2D? occlusion = FindTexture(folder, "_AO_");
            if (!AssetDatabase.IsValidFolder(PbrFolder))
            {
                AssetDatabase.CreateFolder("Assets/ZSim/Demo/Materials", "PBR");
            }

            Material material = LoadOrCreate(PbrFolder + "/" + set + ".mat", "Universal Render Pipeline/Lit");
            material.SetTexture("_BaseMap", diffuse);
            material.SetColor("_BaseColor", Color.white);
            material.SetTextureScale("_BaseMap", tiling);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }

            if (occlusion != null)
            {
                material.SetTexture("_OcclusionMap", occlusion);
                material.SetFloat("_OcclusionStrength", 1f);
                material.EnableKeyword("_OCCLUSIONMAP");
            }

            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// The Poly Haven HDRI as a Skybox/Panoramic material, with the sun direction and colour from its brightest
        /// pixel, an exposure that brings the upper hemisphere to about unit luminance, and the horizon colour for
        /// the fog. Null when the HDRI is not imported.
        /// </summary>
        public static Sky? Skybox(string hdriName)
        {
            string path = ThirdParty + "/PolyHaven/HDRI/" + hdriName + ".hdr";
            var hdri = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (hdri == null)
            {
                return null;
            }

            Material sky = LoadOrCreate("Assets/ZSim/Demo/Materials/SkyHdri.mat", "Skybox/Panoramic");
            sky.SetTexture("_MainTex", hdri);
            sky.SetFloat("_Rotation", 0f);
            sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));

            int mip = 0;
            while ((hdri.width >> mip) > 512 && mip < hdri.mipmapCount - 1)
            {
                mip++;
            }

            Color[] pixels;
            try
            {
                pixels = hdri.GetPixels(mip);
            }
            catch (UnityException e)
            {
                Debug.LogWarning("HDRI " + hdriName + " is not readable (" + e.Message + "); default sun kept");
                sky.SetFloat("_Exposure", 1f);
                return new Sky(sky, Quaternion.Euler(31f, -142f, 0f), new Color(1f, 0.9f, 0.76f), new Color(0.76f, 0.81f, 0.9f), 1f);
            }

            int w = Mathf.Max(1, hdri.width >> mip);
            int h = Mathf.Max(1, hdri.height >> mip);
            int best = 0;
            float bestLuminance = -1f;
            double upperSum = 0.0;
            int upperCount = 0;
            var horizon = Color.black;
            int horizonCount = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = pixels[y * w + x];
                    float luminance = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    if (luminance > bestLuminance)
                    {
                        bestLuminance = luminance;
                        best = y * w + x;
                    }

                    if (y >= h / 2)
                    {
                        upperSum += Mathf.Min(luminance, 20f);
                        upperCount++;
                    }

                    if (y >= h * 0.5f && y < h * 0.54f)
                    {
                        horizon += c;
                        horizonCount++;
                    }
                }
            }

            // Exposure from the sky away from the sun: pixels over five times the plain mean are the sun and its glow.
            float meanUpper = upperCount > 0 ? (float)(upperSum / upperCount) : 1f;
            double robustSum = 0.0;
            int robustCount = 0;
            for (int y = h / 2; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = pixels[y * w + x];
                    float luminance = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    if (luminance < meanUpper * 5f)
                    {
                        robustSum += luminance;
                        robustCount++;
                    }
                }
            }

            float robustMean = robustCount > 0 ? (float)(robustSum / robustCount) : meanUpper;
            float exposure = Mathf.Clamp(0.55f / Mathf.Max(robustMean, 0.02f), 0.3f, 2f);
            sky.SetFloat("_Exposure", exposure);
            EditorUtility.SetDirty(sky);

            int bx = best % w;
            int by = best / w;
            float u = (bx + 0.5f) / w;
            float v = (by + 0.5f) / h;
            float longitude = (0.5f - u) * Mathf.PI * 2f;
            float latitude = (1f - v) * Mathf.PI;
            var sunDirection = new Vector3(Mathf.Sin(latitude) * Mathf.Cos(longitude), Mathf.Cos(latitude), Mathf.Sin(latitude) * Mathf.Sin(longitude));
            if (sunDirection.y < 0.05f)
            {
                sunDirection.y = 0.05f;
            }

            Quaternion sunRotation = Quaternion.LookRotation(-sunDirection.normalized, Vector3.up);
            Color sunPixel = pixels[best];
            float maxComponent = Mathf.Max(sunPixel.r, Mathf.Max(sunPixel.g, sunPixel.b));
            Color sunColour = maxComponent > 0f ? Color.Lerp(Color.white, sunPixel / maxComponent, 0.6f) : Color.white;
            sunColour.a = 1f;
            // Fog takes the horizon's hue at a brightness the tonemapper leaves light but not white.
            Color horizonColour = horizonCount > 0 ? horizon / horizonCount : new Color(0.76f, 0.81f, 0.9f);
            float horizonMax = Mathf.Max(horizonColour.r, Mathf.Max(horizonColour.g, horizonColour.b));
            horizonColour = horizonMax > 0f ? horizonColour / horizonMax * 0.82f : new Color(0.76f, 0.81f, 0.9f);
            horizonColour = Color.Lerp(horizonColour, new Color(0.78f, 0.8f, 0.86f), 0.35f);
            horizonColour.a = 1f;
            float elevation = Mathf.Asin(Mathf.Clamp(sunDirection.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            float azimuth = Mathf.Atan2(sunDirection.x, sunDirection.z) * Mathf.Rad2Deg;
            Debug.Log("HDRI " + hdriName + ": sun elevation " + elevation.ToString("F1") + " deg, azimuth " + azimuth.ToString("F0") + " deg, luminance " + bestLuminance.ToString("F0")
                + ", upper-hemisphere mean " + meanUpper.ToString("F2") + " (robust " + robustMean.ToString("F2") + "), exposure " + exposure.ToString("F2") + ", horizon " + horizonColour);
            return new Sky(sky, sunRotation, sunColour, horizonColour, exposure);
        }

        /// <summary>Kenney models by file name (without .fbx) from a pack folder under ThirdParty/Kenney; missing ones are skipped with a warning.</summary>
        public static GameObject[] Models(string pack, params string[] names)
        {
            var list = new List<GameObject>();
            foreach (string name in names)
            {
                string path = ThirdParty + "/" + pack + "/Models/" + name + ".fbx";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model != null)
                {
                    list.Add(model);
                }
                else if (AssetDatabase.IsValidFolder(ThirdParty + "/" + pack))
                {
                    Debug.LogWarning("CC0 model missing: " + path);
                }
            }

            return list.ToArray();
        }

        /// <summary>
        /// Natural tones for the Kenney Nature Kit's material names (its own palette is a stylised teal and salmon):
        /// one shared URP Lit material per name under Assets/ZSim/Demo/Materials/Kenney, so the models static-batch well.
        /// </summary>
        public static (string name, Material material)[] KenneyPalette()
        {
            const string folder = "Assets/ZSim/Demo/Materials/Kenney";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder("Assets/ZSim/Demo/Materials", "Kenney");
            }

            (string name, Color colour)[] palette =
            {
                ("grass", new Color(0.36f, 0.56f, 0.26f)), ("leafsGreen", new Color(0.30f, 0.52f, 0.24f)), ("woodBark", new Color(0.40f, 0.29f, 0.19f)),
                ("dirt", new Color(0.48f, 0.37f, 0.25f)), ("_defaultMat", new Color(0.72f, 0.70f, 0.64f)), ("colorPurple", new Color(0.55f, 0.38f, 0.78f)),
                ("colorYellow", new Color(0.95f, 0.75f, 0.25f)), ("colorWhite", new Color(0.95f, 0.95f, 0.90f)), ("colorRed", new Color(0.80f, 0.22f, 0.22f)),
                ("stone", new Color(0.60f, 0.60f, 0.58f)), ("rock", new Color(0.50f, 0.48f, 0.45f)), ("sand", new Color(0.80f, 0.72f, 0.52f)),
                ("leafsDark", new Color(0.22f, 0.42f, 0.22f)), ("leafsFall", new Color(0.78f, 0.50f, 0.20f)), ("woodBarkDark", new Color(0.30f, 0.20f, 0.14f)),
            };
            var result = new (string, Material)[palette.Length];
            for (int i = 0; i < palette.Length; i++)
            {
                Material material = LoadOrCreate(folder + "/" + palette[i].name + ".mat", "Universal Render Pipeline/Lit");
                material.SetColor("_BaseColor", palette[i].colour);
                material.SetFloat("_Smoothness", 0.15f);
                material.SetFloat("_Metallic", 0f);
                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
                result[i] = (palette[i].name, material);
            }

            return result;
        }

        /// <summary>The hero models the demo ride places (the Poly Haven light set; the nettle plant needs its alpha map packed and is left out).</summary>
        public static readonly string[] HeroModelNames = { "island_tree_02", "quiver_tree_01", "boulder_01", "rock_moss_set_01", "namaqualand_boulder_02" };

        /// <summary>
        /// A Poly Haven hero model under ThirdParty/PolyHaven/Models/&lt;model&gt; (copied there by tools/import-cc0-assets.py
        /// --models light) with URP Lit materials built from its textures folder, one per part (leaf, trunk, branches,
        /// or the whole model): the diffuse as base map, the nor_gl PNG as normal map when present, alpha clipping on
        /// both faces when the diffuse carries alpha (leaves), constant smoothness (roughness maps are not packed).
        /// The materials sit next to the model, so nothing committed references the git-ignored folder. Null when
        /// the model is not imported.
        /// </summary>
        public static (GameObject prefab, (string token, Material material)[] parts)? HeroModel(string model)
        {
            string folder = ThirdParty + "/PolyHaven/Models/" + model;
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return null;
            }

            GameObject? prefab = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab != null)
                {
                    break;
                }
            }

            if (prefab == null)
            {
                Debug.LogWarning("hero model " + model + ": no FBX under " + folder);
                return null;
            }

            var parts = new SortedDictionary<string, Dictionary<string, Texture2D>>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (!file.StartsWith(model))
                {
                    continue;
                }

                // <model>_<part>_<map>_2k or <model>_<map>_2k: the size is the last token, the map the one before (nor_gl takes two), the part the rest.
                string[] segments = file.Substring(model.Length).Trim('_').Split('_');
                int mapTokens = segments.Length >= 3 && segments[segments.Length - 3] == "nor" ? 2 : 1;
                int partTokens = segments.Length - 1 - mapTokens;
                if (partTokens < 0)
                {
                    continue;
                }

                string map = string.Join("_", segments, partTokens, mapTokens);
                string part = string.Join("_", segments, 0, partTokens);
                if (map != "diff" && map != "nor_gl" && map != "alpha" && map != "rough")
                {
                    continue;
                }

                if (!parts.TryGetValue(part, out Dictionary<string, Texture2D> maps))
                {
                    maps = new Dictionary<string, Texture2D>();
                    parts[part] = maps;
                }

                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture != null)
                {
                    maps[map] = texture;
                }
            }

            string materialFolder = folder + "/Materials";
            if (!AssetDatabase.IsValidFolder(materialFolder))
            {
                AssetDatabase.CreateFolder(folder, "Materials");
            }

            var result = new List<(string, Material)>();
            foreach (KeyValuePair<string, Dictionary<string, Texture2D>> part in parts)
            {
                if (!part.Value.TryGetValue("diff", out Texture2D diffuse))
                {
                    continue;
                }

                Material material = LoadOrCreate(materialFolder + "/" + model + (part.Key.Length > 0 ? "_" + part.Key : string.Empty) + ".mat", "Universal Render Pipeline/Lit");
                material.SetTexture("_BaseMap", diffuse);
                material.SetColor("_BaseColor", Color.white);
                if (part.Value.TryGetValue("nor_gl", out Texture2D normal))
                {
                    material.SetTexture("_BumpMap", normal);
                    material.SetFloat("_BumpScale", 1f);
                    material.EnableKeyword("_NORMALMAP");
                }

                bool foliage = part.Key.Contains("leaf") || part.Key.Contains("leaves") || part.Key.Contains("twig");
                if (HasAlpha(diffuse))
                {
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", 0.5f);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.SetFloat("_Cull", (float)CullMode.Off);
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                }

                material.SetFloat("_Smoothness", foliage ? 0.25f : 0.12f);
                material.SetFloat("_Metallic", 0f);
                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
                result.Add((part.Key, material));
            }

            return (prefab, result.ToArray());
        }

        /// <summary>Batch helper (-executeMethod): logs what each imported hero model contains, for the wiring and the budget.</summary>
        public static void ReportHeroModels()
        {
            foreach (string model in HeroModelNames)
            {
                (GameObject prefab, (string token, Material material)[] parts)? hero = HeroModel(model);
                if (hero == null)
                {
                    Debug.Log("hero " + model + ": not imported");
                    continue;
                }

                GameObject prefab = hero.Value.prefab;
                int vertices = 0;
                int triangles = 0;
                foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>())
                {
                    Mesh? mesh = filter.sharedMesh;
                    if (mesh == null)
                    {
                        continue;
                    }

                    vertices += mesh.vertexCount;
                    for (int i = 0; i < mesh.subMeshCount; i++)
                    {
                        triangles += (int)(mesh.GetSubMesh(i).indexCount / 3);
                    }
                }

                var names = new List<string>();
                var bounds = new Bounds();
                bool first = true;
                foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>())
                {
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        names.Add(material != null ? material.name : "null");
                    }

                    if (first)
                    {
                        bounds = renderer.bounds;
                        first = false;
                    }
                    else
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }

                var tokens = new List<string>();
                foreach ((string token, Material material) in hero.Value.parts)
                {
                    tokens.Add("'" + token + "' -> " + material.name + (material.IsKeywordEnabled("_ALPHATEST_ON") ? " (cutout)" : string.Empty) + (material.GetTexture("_BumpMap") != null ? " (normal)" : string.Empty));
                }

                Debug.Log("hero " + model + ": " + vertices + " vertices, " + triangles + " triangles, materials [" + string.Join(", ", names) + "], size " + bounds.size.ToString("F1") + " m, parts " + string.Join(", ", tokens));
            }

            AssetDatabase.SaveAssets();
        }

        private static bool HasAlpha(Texture2D texture)
        {
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) as TextureImporter;
            return importer != null && importer.DoesSourceTextureHaveAlpha();
        }

        /// <summary>Names layers 8 and 9 (Vegetation, Village) so the camera can cull them by distance.</summary>
        public static void EnsureLayers()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets.Length == 0)
            {
                return;
            }

            var so = new SerializedObject(assets[0]);
            SerializedProperty layers = so.FindProperty("layers");
            if (layers == null || layers.arraySize < 10)
            {
                return;
            }

            layers.GetArrayElementAtIndex(VegetationLayer).stringValue = "Vegetation";
            layers.GetArrayElementAtIndex(VillageLayer).stringValue = "Village";
            so.ApplyModifiedProperties();
        }

        private static Texture2D? FindTexture(string folder, string token)
        {
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return null;
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains(token))
                {
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
            }

            return null;
        }

        private static Material LoadOrCreate(string path, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            return material;
        }
    }
}
