#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Unity.App;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Vegetation along the route, scattered at scene start and deterministic from the seed. With the Kenney Nature
    /// Kit models assigned it places low-poly trees, bushes, rocks and verge plants in loose clusters and
    /// static-batches them (the camera culls their layer beyond a distance); without them it falls back to the
    /// procedural trees, bushes and rocks from primitives combined into one mesh per material. Roadside posts are
    /// always procedural. Placeholder for the vegetation.
    /// </summary>
    public sealed class DemoVegetation : MonoBehaviour
    {
        [Header("Procedural fallback")]
        [SerializeField] private Material? trunk;
        [SerializeField] private Material? canopyA;
        [SerializeField] private Material? canopyB;
        [SerializeField] private Material? canopyC;
        [SerializeField] private Material? rock;
        [SerializeField] private Material? post;
        [SerializeField] private Material? postBand;

        [Header("Kenney models (used when assigned)")]
        [SerializeField] private GameObject[] treeModels = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] bushModels = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] rockModels = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] plantModels = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] mountainTreeModels = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] mountainRockModels = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] cityTreeModels = Array.Empty<GameObject>();
        [SerializeField] private MaterialOverride[] materialOverrides = Array.Empty<MaterialOverride>();
        [SerializeField] private int modelLayer = 8;
        [SerializeField] private Vector2 treeHeightM = new Vector2(6.5f, 11f);
        [SerializeField] private Vector2 bushHeightM = new Vector2(1f, 2.2f);
        [SerializeField] private Vector2 rockHeightM = new Vector2(0.5f, 2.4f);
        [SerializeField] private Vector2 plantHeightM = new Vector2(0.35f, 0.7f);

        [Header("Layout")]
        [SerializeField] private int seed = 20261016;
        [SerializeField] private float treeSpacingM = 11f;
        [SerializeField] private float vergeM = 9f;
        [SerializeField] private float treeBandM = 42f;
        [SerializeField] private float postSpacingM = 50f;
        [SerializeField] private float plantSpacingM = 6f;

        private readonly List<CombineInstance> trunks = new List<CombineInstance>();
        private readonly List<CombineInstance>[] canopies = { new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>() };
        private readonly List<CombineInstance> rocks = new List<CombineInstance>();
        private readonly List<CombineInstance> posts = new List<CombineInstance>();
        private readonly List<CombineInstance> bands = new List<CombineInstance>();
        private readonly Dictionary<GameObject, float> modelHeights = new Dictionary<GameObject, float>();
        private readonly Dictionary<string, Material> overrides = new Dictionary<string, Material>();
        private readonly HashSet<string> unmatchedMaterials = new HashSet<string>();
        private Transform? modelRoot;
        private float clearCentreS = float.NaN;
        private float clearLengthM;

        /// <summary>A material of the imported models (by name) and the one to draw it with instead; Kenney's stylised palette becomes natural tones this way.</summary>
        [Serializable]
        public struct MaterialOverride
        {
            public string Name;
            public Material? Material;
        }

        public int TreeCount { get; private set; }

        public int ModelCount { get; private set; }

        public bool UsesModels => treeModels.Length > 0;

        /// <summary>When set, only the roadside posts are built: the trees, bushes, rocks and verge plants come from the generated vegetation (ZSim.Unity.World.WorldVegetation).</summary>
        public bool PostsOnly { get; set; }

        /// <summary>Keeps the near band of a stretch of the route free of trees and bushes (the village).</summary>
        public void ClearStretch(float centreS, float lengthM)
        {
            clearCentreS = centreS;
            clearLengthM = lengthM;
        }

        /// <summary>Builds everything under this object; the ground height function keeps the roots on the terrain, nothing grows below the shore height.</summary>
        public void Build(RouteTrack track, Func<float, float, float> groundHeight, float shoreY, RouteWorldTheme theme = RouteWorldTheme.Coast)
        {
            // The theme picks the model sets and the density: pines and rocks in the mountains, sparse street trees in the city.
            GameObject[] trees = theme == RouteWorldTheme.Mountain && mountainTreeModels.Length > 0 ? mountainTreeModels
                : theme == RouteWorldTheme.City && cityTreeModels.Length > 0 ? cityTreeModels : treeModels;
            GameObject[] rocksSet = theme == RouteWorldTheme.Mountain && mountainRockModels.Length > 0 ? mountainRockModels : rockModels;
            GameObject[] bushes = theme == RouteWorldTheme.City ? Array.Empty<GameObject>() : bushModels;
            GameObject[] plants = theme == RouteWorldTheme.City ? Array.Empty<GameObject>() : plantModels;
            float spacing = theme == RouteWorldTheme.Mountain ? treeSpacingM * 0.8f : theme == RouteWorldTheme.City ? treeSpacingM * 2.2f : treeSpacingM;
            float rockChance = theme == RouteWorldTheme.Mountain ? 0.45f : 0.18f;
            Vector2 treeHeights = theme == RouteWorldTheme.Mountain ? new Vector2(9f, 16f) : treeHeightM;
            // Routes longer than 15 km keep the instance budget of a 15 km one: the spacing grows with the length.
            float budget = Mathf.Max(1f, (float)(track.LengthM / 15000.0));
            spacing *= budget;
            float plantSpacing = plantSpacingM * budget;
            var random = new System.Random(seed);
            Mesh sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            Mesh cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            IReadOnlyList<RouteSample> samples = track.Samples;
            if (trees.Length > 0)
            {
                var root = new GameObject("Models");
                root.transform.SetParent(transform, false);
                modelRoot = root.transform;
                overrides.Clear();
                foreach (MaterialOverride entry in materialOverrides)
                {
                    if (!string.IsNullOrEmpty(entry.Name) && entry.Material != null)
                    {
                        overrides[entry.Name] = entry.Material;
                    }
                }
            }

            // Trees and bushes on both sides beyond the verge, in loose clusters.
            for (double s = track.FirstS; s < track.LastS && !PostsOnly; s += spacing)
            {
                RoutePose pose = track.PoseAt(s);
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                bool cleared = !float.IsNaN(clearCentreS) && Math.Abs(s - clearCentreS) < clearLengthM * 0.5;
                for (int side = -1; side <= 1; side += 2)
                {
                    if (random.NextDouble() < 0.25)
                    {
                        continue;
                    }

                    float lateral = vergeM + (float)(random.NextDouble() * treeBandM);
                    if (cleared && lateral < 34f)
                    {
                        continue;
                    }

                    Vector3 p = centre + right * (side * lateral) + new Vector3((float)(random.NextDouble() - 0.5) * 6f, 0f, (float)(random.NextDouble() - 0.5) * 6f);
                    if (RoadRibbonBuilder.DistanceToRoute(samples, p.x, p.z) < vergeM)
                    {
                        continue;
                    }

                    p.y = groundHeight(p.x, p.z);
                    if (p.y < shoreY)
                    {
                        continue;
                    }

                    if (random.NextDouble() < 0.78)
                    {
                        if (trees.Length > 0)
                        {
                            PlaceModel(trees, p, random, treeHeights);
                            TreeCount++;
                        }
                        else
                        {
                            AddTree(p, random, sphere, cylinder);
                        }
                    }
                    else if (trees.Length > 0 && bushes.Length > 0)
                    {
                        PlaceModel(bushes, p, random, bushHeightM);
                    }
                    else if (trees.Length == 0)
                    {
                        AddBush(p, random, sphere);
                    }
                }

                if (random.NextDouble() < rockChance)
                {
                    Vector3 r = centre + right * ((random.NextDouble() < 0.5 ? -1f : 1f) * (vergeM + 1f + (float)random.NextDouble() * 20f));
                    r.y = groundHeight(r.x, r.z);
                    if (r.y >= shoreY)
                    {
                        if (trees.Length > 0 && rocksSet.Length > 0)
                        {
                            PlaceModel(rocksSet, r, random, theme == RouteWorldTheme.Mountain ? new Vector2(1f, 4f) : rockHeightM);
                        }
                        else
                        {
                            AddRock(r, random, sphere);
                        }
                    }
                }
            }

            // Verge plants: grass tufts and flowers just off the shoulder.
            if (trees.Length > 0 && plants.Length > 0 && !PostsOnly)
            {
                for (double s = track.FirstS; s < track.LastS; s += plantSpacing)
                {
                    RoutePose pose = track.PoseAt(s);
                    Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                    Vector3 right = RoadRibbonBuilder.RightOf(pose);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (random.NextDouble() < 0.45)
                        {
                            continue;
                        }

                        float lateral = (float)pose.WidthM * 0.5f + 1.2f + (float)random.NextDouble() * 4f;
                        Vector3 p = centre + right * (side * lateral) + new Vector3((float)(random.NextDouble() - 0.5) * 3f, 0f, (float)(random.NextDouble() - 0.5) * 3f);
                        p.y = groundHeight(p.x, p.z);
                        if (p.y >= shoreY)
                        {
                            PlaceModel(plants, p, random, plantHeightM);
                        }
                    }
                }
            }

            // Roadside posts every 50 m, both sides, just outside the edge line.
            for (double s = track.FirstS; s < track.LastS; s += postSpacingM)
            {
                RoutePose pose = track.PoseAt(s);
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                float half = (float)pose.WidthM * 0.5f + 0.5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 p = centre + right * (side * half);
                    posts.Add(Instance(cylinder, p + Vector3.up * 0.5f, Quaternion.identity, new Vector3(0.08f, 0.5f, 0.08f)));
                    bands.Add(Instance(cylinder, p + Vector3.up * 0.8f, Quaternion.identity, new Vector3(0.085f, 0.06f, 0.085f)));
                }
            }

            Emit("Trunks", trunks, trunk, true);
            Emit("Canopies A", canopies[0], canopyA, true);
            Emit("Canopies B", canopies[1], canopyB, true);
            Emit("Canopies C", canopies[2], canopyC, true);
            Emit("Rocks", rocks, rock, true);
            Emit("Posts", posts, post, false);
            Emit("Post bands", bands, postBand, false);
            if (modelRoot != null)
            {
                StaticBatchingUtility.Combine(modelRoot.gameObject);
            }
        }

        private void PlaceModel(GameObject[] models, Vector3 position, System.Random random, Vector2 heightRange)
        {
            if (models.Length == 0 || modelRoot == null)
            {
                return;
            }

            GameObject prefab = models[random.Next(models.Length)];
            GameObject instance = Instantiate(prefab, modelRoot);
            float height = HeightOf(prefab, instance);
            float target = Mathf.Lerp(heightRange.x, heightRange.y, (float)random.NextDouble());
            float scale = height > 0.01f ? target / height : 1f;
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f));
            instance.transform.localScale = Vector3.one * scale;
            SetLayer(instance.transform, modelLayer);
            ApplyOverrides(instance);
            ModelCount++;
        }

        private void ApplyOverrides(GameObject instance)
        {
            if (overrides.Count == 0)
            {
                return;
            }

            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>())
            {
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material? source = materials[i];
                    if (source == null)
                    {
                        continue;
                    }

                    if (overrides.TryGetValue(source.name, out Material replacement))
                    {
                        materials[i] = replacement;
                        changed = true;
                    }
                    else if (unmatchedMaterials.Add(source.name))
                    {
                        ZSimRuntime.Log.Debug("Demo", "no override for model material " + source.name);
                    }
                }

                if (changed)
                {
                    renderer.sharedMaterials = materials;
                }
            }
        }

        private float HeightOf(GameObject prefab, GameObject instance)
        {
            if (modelHeights.TryGetValue(prefab, out float cached))
            {
                return cached;
            }

            bool first = true;
            var bounds = new Bounds();
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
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

            modelHeights[prefab] = bounds.size.y;
            return bounds.size.y;
        }

        private static void SetLayer(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            foreach (Transform child in root)
            {
                SetLayer(child, layer);
            }
        }

        private void AddTree(Vector3 root, System.Random random, Mesh sphere, Mesh cylinder)
        {
            float scale = 0.8f + (float)random.NextDouble() * 0.7f;
            float trunkHeight = (2.4f + (float)random.NextDouble() * 1.4f) * scale;
            float trunkRadius = 0.13f * scale;
            float yaw = (float)random.NextDouble() * 360f;
            trunks.Add(Instance(cylinder, root + Vector3.up * (trunkHeight * 0.5f), Quaternion.Euler(0f, yaw, 0f), new Vector3(trunkRadius * 2f, trunkHeight * 0.5f, trunkRadius * 2f)));
            int blobs = 2 + random.Next(2);
            int shade = random.Next(3);
            Vector3 top = root + Vector3.up * trunkHeight;
            for (int i = 0; i < blobs; i++)
            {
                float radius = (1.3f + (float)random.NextDouble() * 1.1f) * scale;
                Vector3 offset = new Vector3((float)(random.NextDouble() - 0.5) * 1.6f, (float)random.NextDouble() * 1.3f + radius * 0.5f, (float)(random.NextDouble() - 0.5) * 1.6f) * scale;
                canopies[(shade + i) % 3].Add(Instance(sphere, top + offset, Quaternion.Euler(0f, yaw, 0f), new Vector3(radius * 2f, radius * 1.7f, radius * 2f)));
            }

            TreeCount++;
        }

        private void AddBush(Vector3 root, System.Random random, Mesh sphere)
        {
            float radius = 0.5f + (float)random.NextDouble() * 0.6f;
            int shade = random.Next(3);
            canopies[shade].Add(Instance(sphere, root + Vector3.up * (radius * 0.55f), Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f), new Vector3(radius * 2.2f, radius * 1.3f, radius * 2f)));
        }

        private void AddRock(Vector3 root, System.Random random, Mesh sphere)
        {
            float size = 0.5f + (float)random.NextDouble() * 1.1f;
            rocks.Add(Instance(sphere, root + Vector3.up * (size * 0.15f), Quaternion.Euler((float)random.NextDouble() * 20f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 20f), new Vector3(size * 1.4f, size * 0.6f, size)));
        }

        private static CombineInstance Instance(Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            return new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(position, rotation, scale) };
        }

        private void Emit(string name, List<CombineInstance> instances, Material? material, bool castShadows)
        {
            if (instances.Count == 0)
            {
                return;
            }

            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(instances.ToArray(), true, true, false);
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }
    }
}
