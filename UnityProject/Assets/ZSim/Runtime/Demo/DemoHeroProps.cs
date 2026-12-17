#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Hero props: a capped number of realistic CC0 models (Poly Haven trees and rocks) as accents a few metres off
    /// the road, deterministic from the seed, each under a LODGroup: the model up close, a camera-facing impostor
    /// (a snapshot of the model baked into a render texture on the first frame) in the middle distance, nothing
    /// beyond. The Kenney models remain the mass vegetation (DemoVegetation). Nothing is placed without models.
    /// </summary>
    public sealed class DemoHeroProps : MonoBehaviour
    {
        /// <summary>One hero model: the imported prefab, the materials to draw it with (matched by name token against the imported materials), what it is and where it belongs.</summary>
        [Serializable]
        public struct HeroModel
        {
            public string Name;
            public GameObject? Prefab;
            public DemoVegetation.MaterialOverride[] Materials;
            public bool IsTree;
            public bool Coast;
            public bool Mountain;
            public bool City;
            public float ScaleMin;
            public float ScaleMax;
            /// <summary>At most this many per route (0: no cap); the heaviest meshes stay rare.</summary>
            public int MaxCount;
            /// <summary>Screen height (fraction) below which the impostor replaces the model; 0 takes the component's default.</summary>
            public float ScreenHeight;
        }

        private const int BakeLayer = 30;

        [SerializeField] private HeroModel[] models = Array.Empty<HeroModel>();
        [SerializeField] private int seed = 20261016;
        [SerializeField] private int layer = 8;
        [SerializeField] private int treeCount = 12;
        [SerializeField] private int rockCount = 10;
        [SerializeField] private float minLateralM = 6f;
        [SerializeField] private float maxLateralM = 25f;
        [SerializeField] private float modelScreenHeight = 0.09f;
        [SerializeField] private float cullScreenHeight = 0.025f;
        [SerializeField] private int impostorSize = 512;
        [SerializeField] private Material? impostorMaterial;

        private readonly List<Transform> billboards = new List<Transform>();
        private readonly Dictionary<int, Impostor> impostors = new Dictionary<int, Impostor>();
        private readonly Dictionary<int, Bounds> prefabBounds = new Dictionary<int, Bounds>();
        private readonly Dictionary<int, int> placedPerModel = new Dictionary<int, int>();
        private float clearCentreS = float.NaN;
        private float clearLengthM;
        private Camera? mainCamera;

        private sealed class Impostor
        {
            public Material? Material;
            public Bounds Bounds;
            public readonly List<MeshRenderer> Quads = new List<MeshRenderer>();
        }

        public int PlacedCount { get; private set; }

        public int TreeCount { get; private set; }

        public int RockCount { get; private set; }

        public int ImpostorCount { get; private set; }

        public bool HasModels
        {
            get
            {
                foreach (HeroModel model in models)
                {
                    if (model.Prefab != null)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Keeps a stretch of the route (the village) free of hero props.</summary>
        public void ClearStretch(float centreS, float lengthM)
        {
            clearCentreS = centreS;
            clearLengthM = lengthM;
        }

        /// <summary>Places the trees and rocks allowed by the theme along the whole route, then bakes the impostors over the next frames.</summary>
        public void Build(RouteTrack track, Func<float, float, float> groundHeight, float shoreY, Vector2 seaDirection, RouteWorldTheme theme)
        {
            var trees = new List<int>();
            var rocks = new List<int>();
            for (int i = 0; i < models.Length; i++)
            {
                HeroModel model = models[i];
                bool allowed = theme == RouteWorldTheme.Coast ? model.Coast : theme == RouteWorldTheme.Mountain ? model.Mountain : model.City;
                if (model.Prefab != null && allowed)
                {
                    (model.IsTree ? trees : rocks).Add(i);
                    prefabBounds[i] = LocalBounds(model.Prefab);
                    placedPerModel[i] = 0;
                }
            }

            if (trees.Count == 0 && rocks.Count == 0)
            {
                return;
            }

            var random = new System.Random(seed + 7);
            IReadOnlyList<RouteSample> samples = track.Samples;
            Place(track, samples, groundHeight, shoreY, seaDirection, theme, trees, treeCount, random, true);
            Place(track, samples, groundHeight, shoreY, seaDirection, theme, rocks, rockCount, random, false);
            if (PlacedCount > 0)
            {
                StartCoroutine(BakeImpostors());
            }
        }

        private void LateUpdate()
        {
            if (billboards.Count == 0)
            {
                return;
            }

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
                if (mainCamera == null)
                {
                    return;
                }
            }

            Vector3 eye = mainCamera.transform.position;
            foreach (Transform quad in billboards)
            {
                Vector3 away = quad.position - eye;
                away.y = 0f;
                if (away.sqrMagnitude > 0.01f)
                {
                    quad.rotation = Quaternion.LookRotation(away);
                }
            }
        }

        private void Place(RouteTrack track, IReadOnlyList<RouteSample> samples, Func<float, float, float> groundHeight, float shoreY, Vector2 seaDirection, RouteWorldTheme theme,
            List<int> set, int count, System.Random random, bool tree)
        {
            if (set.Count == 0 || count <= 0)
            {
                return;
            }

            double length = track.LastS - track.FirstS;
            for (int k = 0; k < count; k++)
            {
                // Spread along the whole route with some jitter, so the accents keep coming.
                double s = track.FirstS + length * (k + 0.2 + random.NextDouble() * 0.6) / count;
                if (!float.IsNaN(clearCentreS) && Math.Abs(s - clearCentreS) < clearLengthM * 0.5)
                {
                    continue;
                }

                RoutePose pose = track.PoseAt(s);
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                int preferred = random.NextDouble() < 0.5 ? -1 : 1;
                if (theme == RouteWorldTheme.Coast)
                {
                    // The land side, away from the sea.
                    preferred = Vector2.Dot(new Vector2(right.x, right.z), seaDirection) > 0f ? -1 : 1;
                }

                // The model first (those under their cap), so its footprint can push wide sets further out.
                int index = -1;
                for (int pick = 0; pick < 4 && index < 0; pick++)
                {
                    int candidate = set[random.Next(set.Count)];
                    if (models[candidate].MaxCount <= 0 || placedPerModel[candidate] < models[candidate].MaxCount)
                    {
                        index = candidate;
                    }
                }

                if (index < 0)
                {
                    continue;
                }

                HeroModel model = models[index];
                float scale = Mathf.Lerp(model.ScaleMin, model.ScaleMax, (float)random.NextDouble());
                Bounds footprint = prefabBounds[index];
                float halfExtent = Mathf.Max(footprint.extents.x, footprint.extents.z) * scale;
                float halfRoad = (float)pose.WidthM * 0.5f;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    int side = attempt == 0 ? preferred : -preferred;
                    float lateral = halfRoad + minLateralM + halfExtent + (float)random.NextDouble() * (maxLateralM - minLateralM);
                    Vector3 p = centre + right * (side * lateral);
                    p.y = groundHeight(p.x, p.z);
                    if (p.y < shoreY || RoadRibbonBuilder.DistanceToRoute(samples, p.x, p.z) < halfRoad + minLateralM + halfExtent - 1f)
                    {
                        continue;
                    }

                    Spawn(index, p, (float)random.NextDouble() * 360f, scale);
                    placedPerModel[index]++;
                    if (tree)
                    {
                        TreeCount++;
                    }
                    else
                    {
                        RockCount++;
                    }

                    break;
                }
            }
        }

        private void Spawn(int index, Vector3 position, float yawDeg, float scale)
        {
            HeroModel model = models[index];
            var root = new GameObject(model.Name);
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDeg, 0f));
            root.transform.localScale = Vector3.one * Mathf.Max(0.05f, scale);
            root.layer = layer;
            GameObject instance = Instantiate(model.Prefab!, root.transform);
            instance.name = "Model";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            ApplyMaterials(instance, model.Materials);
            SetLayer(instance.transform, layer);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            foreach (Renderer renderer in renderers)
            {
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }

            Impostor impostor = GetImpostor(index, instance);
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Impostor";
            Collider? collider = quad.GetComponent<Collider>();
            if (collider != null)
            {
                Destroy(collider);
            }

            quad.layer = layer;
            quad.transform.SetParent(root.transform, false);
            Bounds bounds = impostor.Bounds;
            float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) * 1.02f;
            quad.transform.localPosition = bounds.center;
            quad.transform.localScale = new Vector3(size, size, 1f);
            MeshRenderer quadRenderer = quad.GetComponent<MeshRenderer>();
            quadRenderer.sharedMaterial = impostor.Material != null ? impostor.Material : impostorMaterial;
            quadRenderer.shadowCastingMode = ShadowCastingMode.Off;
            quadRenderer.enabled = false;
            impostor.Quads.Add(quadRenderer);
            billboards.Add(quad.transform);

            LODGroup lod = root.AddComponent<LODGroup>();
            float switchHeight = model.ScreenHeight > 0f ? model.ScreenHeight : modelScreenHeight;
            lod.SetLODs(new[] { new LOD(switchHeight, renderers), new LOD(cullScreenHeight, new Renderer[] { quadRenderer }) });
            lod.RecalculateBounds();
            PlacedCount++;
        }

        private Impostor GetImpostor(int index, GameObject instance)
        {
            if (impostors.TryGetValue(index, out Impostor existing))
            {
                return existing;
            }

            var impostor = new Impostor { Bounds = prefabBounds.TryGetValue(index, out Bounds known) ? known : LocalBounds(instance) };
            if (impostorMaterial != null)
            {
                impostor.Material = new Material(impostorMaterial) { name = "Impostor " + models[index].Name };
            }

            impostors[index] = impostor;
            return impostor;
        }

        /// <summary>Renders each model once, front on, into a square render texture with a transparent background; the quads switch on as their texture lands.</summary>
        private IEnumerator BakeImpostors()
        {
            yield return null;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || impostorMaterial == null)
            {
                ZSimRuntime.Log.Info("Demo", "hero props: " + PlacedCount + " placed, impostors skipped (no graphics device or material)");
                yield break;
            }

            var cameraObject = new GameObject("HeroImpostorCamera");
            cameraObject.transform.SetParent(transform, false);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.cullingMask = 1 << BakeLayer;
            camera.nearClipPlane = 0.5f;
            camera.farClipPlane = 600f;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.useOcclusionCulling = false;
            // The pipeline's defaults for an extra camera: no post-processing, no anti-aliasing (the runtime assembly has no URP reference to set them).
            Vector3 bakeSpot = transform.position + new Vector3(0f, 4000f, 0f);
            foreach (KeyValuePair<int, Impostor> pair in impostors)
            {
                HeroModel model = models[pair.Key];
                if (model.Prefab == null || pair.Value.Material == null)
                {
                    continue;
                }

                GameObject subject = Instantiate(model.Prefab, bakeSpot, Quaternion.identity);
                ApplyMaterials(subject, model.Materials);
                SetLayer(subject.transform, BakeLayer);
                Bounds bounds = pair.Value.Bounds;
                Vector3 centre = bakeSpot + bounds.center;
                float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) * 1.02f;
                var texture = new RenderTexture(impostorSize, impostorSize, 24, RenderTextureFormat.ARGB32) { name = "Impostor " + model.Name, useMipMap = true, autoGenerateMips = true };
                camera.orthographicSize = size * 0.5f;
                camera.transform.SetPositionAndRotation(centre - Vector3.forward * (size + 20f), Quaternion.identity);
                camera.targetTexture = texture;
                camera.Render();
                camera.targetTexture = null;
                Destroy(subject);
                pair.Value.Material.mainTexture = texture;
                foreach (MeshRenderer quad in pair.Value.Quads)
                {
                    quad.enabled = true;
                }

                ImpostorCount++;
                yield return null;
            }

            Destroy(cameraObject);
            ZSimRuntime.Log.Info("Demo", "hero props: " + PlacedCount + " placed (" + TreeCount + " trees, " + RockCount + " rocks), " + ImpostorCount + " impostors baked at " + impostorSize + " px");
        }

        /// <summary>The imported materials are replaced by name: the override whose token is the longest match on the material name wins; an empty token is the default.</summary>
        private static void ApplyMaterials(GameObject instance, DemoVegetation.MaterialOverride[]? overrides)
        {
            if (overrides == null || overrides.Length == 0)
            {
                return;
            }

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    string name = materials[i] != null ? materials[i].name.ToLowerInvariant() : string.Empty;
                    Material? best = null;
                    int bestLength = -1;
                    foreach (DemoVegetation.MaterialOverride entry in overrides)
                    {
                        if (entry.Material == null)
                        {
                            continue;
                        }

                        string token = (entry.Name ?? string.Empty).ToLowerInvariant();
                        if ((token.Length == 0 || name.Contains(token)) && token.Length > bestLength)
                        {
                            best = entry.Material;
                            bestLength = token.Length;
                        }
                    }

                    if (best != null)
                    {
                        materials[i] = best;
                        changed = true;
                    }
                }

                if (changed)
                {
                    renderer.sharedMaterials = materials;
                }
            }
        }

        /// <summary>Bounds of the model's meshes in the instance's own space (scale 1), from the mesh bounds, so compressed meshes need no readback.</summary>
        private static Bounds LocalBounds(GameObject instance)
        {
            var bounds = new Bounds();
            bool first = true;
            Matrix4x4 toInstance = instance.transform.worldToLocalMatrix;
            foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Matrix4x4 m = toInstance * filter.transform.localToWorldMatrix;
                Bounds mesh = filter.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = new Vector3((c & 1) == 0 ? mesh.min.x : mesh.max.x, (c & 2) == 0 ? mesh.min.y : mesh.max.y, (c & 4) == 0 ? mesh.min.z : mesh.max.z);
                    Vector3 p = m.MultiplyPoint3x4(corner);
                    if (first)
                    {
                        bounds = new Bounds(p, Vector3.zero);
                        first = false;
                    }
                    else
                    {
                        bounds.Encapsulate(p);
                    }
                }
            }

            return bounds;
        }

        private static void SetLayer(Transform root, int value)
        {
            root.gameObject.layer = value;
            foreach (Transform child in root)
            {
                SetLayer(child, value);
            }
        }
    }
}
