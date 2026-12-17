#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using ZSim.Core.Quality;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Creates the skeleton assets: one QualityTierAsset, one URP renderer and one URP
    /// pipeline asset per tier, a Unity quality level per tier named after it, and the benchmark
    /// scene stub with six fixed camera positions. Idempotent: running it again updates the assets in place.
    /// Menu ZSim > M0 Setup, or batch mode with -executeMethod ZSim.Unity.Editor.M0Setup.CreateAll.
    /// </summary>
    public static class M0Setup
    {
        private const string SettingsFolder = "Assets/ZSim/Settings/Quality";
        private const string ScenesFolder = "Assets/ZSim/Scenes";
        private const string BenchmarkScenePath = ScenesFolder + "/Benchmark.unity";

        [MenuItem("ZSim/M0 Setup/Create All")]
        public static void CreateAll()
        {
            ConfigurePlayerSettings();
            CreateQualityTiers();
            CreateBenchmarkScene();
            AssetDatabase.SaveAssets();
            Debug.Log("ZSim M0 setup done: quality levels [" + string.Join(", ", QualitySettings.names) + "], current "
                + QualitySettings.names[QualitySettings.GetQualityLevel()] + ", scene " + BenchmarkScenePath);
        }

        [MenuItem("ZSim/M0 Setup/Create Quality Tiers")]
        public static void CreateQualityTiers()
        {
            EnsureFolder(SettingsFolder);
            var pipelines = new UniversalRenderPipelineAsset[QualityTierCatalog.All.Length];
            for (int i = 0; i < QualityTierCatalog.All.Length; i++)
            {
                QualityTierSettings budget = QualityTierCatalog.All[i];
                string name = budget.Tier.ToString();

                QualityTierAsset tier = LoadOrCreate<QualityTierAsset>(SettingsFolder + "/" + name + ".asset");
                tier.CopyFrom(budget);
                EditorUtility.SetDirty(tier);

                UniversalRendererData renderer = LoadOrCreate<UniversalRendererData>(SettingsFolder + "/" + name + "_Renderer.asset");
                string pipelinePath = SettingsFolder + "/" + name + "_RPAsset.asset";
                var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
                if (pipeline == null)
                {
                    pipeline = UniversalRenderPipelineAsset.Create(renderer);
                    AssetDatabase.CreateAsset(pipeline, pipelinePath);
                }

                ApplyBudget(pipeline, budget);
                EditorUtility.SetDirty(pipeline);
                if (budget.ScreenSpaceAmbientOcclusion)
                {
                    EnsureScreenSpaceAmbientOcclusion(renderer);
                }

                pipelines[i] = pipeline;
            }

            ConfigureQualityLevels(pipelines);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The part budget that URP settings express directly; the rest (draw distance, vegetation, crowd, water) is read
        /// by the systems that own it.</summary>
        private static void ApplyBudget(UniversalRenderPipelineAsset pipeline, in QualityTierSettings budget)
        {
            // The upscaler (STP on Ultra) belongs to the dynamic-resolution work; the
            // enum API is obsolete from 6000.3 and the upscaler-name API sits behind a define, so this leaves the default.
            bool pcTier = budget.Tier >= QualityTier.High;
            pipeline.renderScale = budget.MaxRenderScale;
            pipeline.shadowCascadeCount = budget.ShadowCascades;
            pipeline.mainLightShadowmapResolution = budget.ShadowResolution;
            pipeline.shadowDistance = budget.ShadowDistanceM;
            pipeline.supportsHDR = pcTier;
            pipeline.msaaSampleCount = pcTier ? 4 : 1;
            pipeline.useSRPBatcher = true;
            pipeline.supportsCameraDepthTexture = budget.ScreenSpaceAmbientOcclusion || budget.ScreenSpaceReflections;

            // supportsMainLightShadows and supportsSoftShadows have internal setters in URP 17.3: write the fields.
            var serialized = new SerializedObject(pipeline);
            serialized.FindProperty("m_MainLightShadowsSupported").boolValue = true;
            serialized.FindProperty("m_SoftShadowsSupported").boolValue = budget.SoftShadows;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Rewrites the project's quality levels as one level per tier (lowest first, like <see cref="QualityTier"/>),
        /// each pointing at its pipeline asset. QualitySettings has no public API for adding levels, so this edits
        /// ProjectSettings/QualitySettings.asset the way its inspector does.
        /// </summary>
        private static void ConfigureQualityLevels(UniversalRenderPipelineAsset[] pipelines)
        {
            UnityEngine.Object[] objects = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (objects.Length == 0)
            {
                throw new InvalidOperationException("ProjectSettings/QualitySettings.asset not found");
            }

            var settings = new SerializedObject(objects[0]);
            SerializedProperty levels = settings.FindProperty("m_QualitySettings");
            levels.arraySize = pipelines.Length;
            for (int i = 0; i < pipelines.Length; i++)
            {
                QualityTierSettings budget = QualityTierCatalog.All[i];
                SerializedProperty level = levels.GetArrayElementAtIndex(i);
                level.FindPropertyRelative("name").stringValue = budget.Tier.ToString();
                level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipelines[i];
                level.FindPropertyRelative("vSyncCount").intValue = 0;
                level.FindPropertyRelative("lodBias").floatValue = LodBias(budget.Tier);
                level.FindPropertyRelative("anisotropicTextures").intValue = budget.Tier >= QualityTier.High ? 2 : 1;
                level.FindPropertyRelative("globalTextureMipmapLimit").intValue = budget.Tier == QualityTier.Low ? 1 : 0;
                level.FindPropertyRelative("realtimeReflectionProbes").boolValue = budget.Tier >= QualityTier.High;
                level.FindPropertyRelative("enableLODCrossFade").boolValue = true;
                // The template's levels exclude platforms (Mobile hides on PC, PC on phones); every tier is available everywhere,
                // the per-platform default and the runtime step-down decide which one runs.
                SerializedProperty excluded = level.FindPropertyRelative("excludedTargetPlatforms");
                if (excluded != null)
                {
                    excluded.arraySize = 0;
                }
            }

            int highIndex = (int)QualityTier.High;
            settings.FindProperty("m_CurrentQuality").intValue = highIndex;
            SetPlatformDefaults(settings.FindProperty("m_PerPlatformDefaultQuality"));
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            QualitySettings.SetQualityLevel(highIndex, true);
        }

        /// <summary>Default level per platform: High on PC, Medium on phones; the first-launch benchmark refines it later.</summary>
        private static void SetPlatformDefaults(SerializedProperty map)
        {
            if (map == null)
            {
                Debug.LogWarning("ZSim M0 setup: m_PerPlatformDefaultQuality not found; per-platform defaults left unchanged");
                return;
            }

            var wanted = new System.Collections.Generic.Dictionary<string, int>
            {
                { "Standalone", (int)QualityTier.High },
                { "Android", (int)QualityTier.Medium },
                { "iPhone", (int)QualityTier.Medium },
            };
            // The map is serialized as pairs (first = platform name, second = level index), as the inspector reads it.
            foreach (SerializedProperty pair in map)
            {
                SerializedProperty platform = pair.FindPropertyRelative("first");
                SerializedProperty level = pair.FindPropertyRelative("second");
                if (platform == null || level == null || !wanted.TryGetValue(platform.stringValue, out int index))
                {
                    continue;
                }

                level.intValue = index;
                Debug.Log("ZSim M0 setup: default quality level for " + platform.stringValue + " = " + (QualityTier)index);
            }
        }

        /// <summary>Project identity used by every build; the identifier is an assumption to confirm before any store upload.</summary>
        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "Zycle";
            PlayerSettings.productName = "ZSim";
            // A trainer app keeps riding when the window loses focus; it also lets play mode advance in an unfocused editor
            // (the CLI/MCP verification loop) and the benchmark run unattended.
            PlayerSettings.runInBackground = true;
            foreach (NamedBuildTarget target in new[] { NamedBuildTarget.Standalone, NamedBuildTarget.Android, NamedBuildTarget.iOS })
            {
                PlayerSettings.SetApplicationIdentifier(target, "eu.zycle.zsim");
            }
        }

        /// <summary>
        /// Adds URP's SSAO renderer feature to a renderer once (SSAO on PC and High phones), the way the
        /// renderer inspector does: a sub-asset plus entries in the feature list and the feature map.
        /// </summary>
        private static void EnsureScreenSpaceAmbientOcclusion(UniversalRendererData renderer)
        {
            foreach (ScriptableRendererFeature existing in renderer.rendererFeatures)
            {
                if (existing is ScreenSpaceAmbientOcclusion)
                {
                    return;
                }
            }

            var feature = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            feature.name = "ScreenSpaceAmbientOcclusion";
            AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

            var settings = new SerializedObject(feature);
            SerializedProperty ssao = settings.FindProperty("m_Settings");
            ssao.FindPropertyRelative("Intensity").floatValue = 0.55f;
            ssao.FindPropertyRelative("Radius").floatValue = 0.35f;
            ssao.FindPropertyRelative("Falloff").floatValue = 100f;
            ssao.FindPropertyRelative("DirectLightingStrength").floatValue = 0.25f;
            settings.ApplyModifiedPropertiesWithoutUndo();

            var serialized = new SerializedObject(renderer);
            SerializedProperty features = serialized.FindProperty("m_RendererFeatures");
            SerializedProperty map = serialized.FindProperty("m_RendererFeatureMap");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);
        }

        private static float LodBias(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Ultra:
                    return 2f;
                case QualityTier.High:
                    return 1.5f;
                case QualityTier.Medium:
                    return 1f;
                default:
                    return 0.7f;
            }
        }

        [MenuItem("ZSim/M0 Setup/Create Benchmark Scene")]
        public static void CreateBenchmarkScene()
        {
            EnsureFolder(ScenesFolder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<UniversalAdditionalCameraData>();
            camera.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, -6f), Quaternion.identity);

            var lightObject = new GameObject("Directional Light");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = 2f;
            light.color = new Color(1f, 0.957f, 0.839f);
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(20f, 1f, 20f);

            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "Marker";
            marker.transform.position = new Vector3(0f, 0.5f, 0f);

            var positionsRoot = new GameObject("Fixed Camera Positions");
            Vector3[] placeholders =
            {
                new Vector3(0f, 1.6f, -6f),
                new Vector3(8f, 3f, -8f),
                new Vector3(-8f, 3f, -8f),
                new Vector3(0f, 12f, -20f),
                new Vector3(0f, 1.2f, 4f),
                new Vector3(15f, 25f, -40f),
            };
            var positions = new Transform[placeholders.Length];
            for (int i = 0; i < placeholders.Length; i++)
            {
                var position = new GameObject("Camera " + (i + 1)).transform;
                position.SetParent(positionsRoot.transform, false);
                position.position = placeholders[i];
                position.LookAt(new Vector3(0f, 1f, 0f));
                positions[i] = position;
            }

            var benchmarkObject = new GameObject("Benchmark");
            benchmarkObject.AddComponent<QualityTierController>();
            BenchmarkStub stub = benchmarkObject.AddComponent<BenchmarkStub>();
            var serialized = new SerializedObject(stub);
            serialized.FindProperty("targetCamera").objectReferenceValue = camera;
            SerializedProperty cameraPositions = serialized.FindProperty("fixedCameraPositions");
            cameraPositions.arraySize = positions.Length;
            for (int i = 0; i < positions.Length; i++)
            {
                cameraPositions.GetArrayElementAtIndex(i).objectReferenceValue = positions[i];
            }

            serialized.FindProperty("secondsPerPosition").floatValue = 5f;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, BenchmarkScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(BenchmarkScenePath, true) };
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            return asset;
        }

        private static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }

            Directory.CreateDirectory(assetPath);
        }
    }
}
