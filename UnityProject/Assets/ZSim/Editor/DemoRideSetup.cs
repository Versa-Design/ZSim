#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using TMPro.EditorUtilities;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZSim.Unity.Demo;
using Object = UnityEngine.Object;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Builds Assets/ZSim/Scenes/DemoRide.unity from primitives, generated meshes and generated textures: the
    /// route fixture, the demo rider, three Cinemachine presets, the HUD and the screenshot script, plus the
    /// lighting, sky, fog and post-processing of the golden-hour look. Idempotent; batch mode:
    /// -executeMethod ZSim.Unity.Editor.DemoRideSetup.CreateScene.
    /// </summary>
    public static class DemoRideSetup
    {
        private const string DemoFolder = "Assets/ZSim/Demo";
        private const string MaterialsFolder = DemoFolder + "/Materials";
        private const string TexturesFolder = DemoFolder + "/Textures";
        public const string RoutePath = DemoFolder + "/Routes/fixture-coast-loop.route.json";
        private const string ScenePath = "Assets/ZSim/Scenes/DemoRide.unity";
        private const string BenchmarkScenePath = "Assets/ZSim/Scenes/Benchmark.unity";
        private static readonly Color ZycleRed = ZSim.Unity.App.UiRuntime.ZycleRed;

        [MenuItem("ZSim/Demo Ride/Create Scene")]
        public static void CreateScene()
        {
            EnsureTextMeshProResources();
            M0Setup.CreateQualityTiers();
            MaterialSet materials = CreateMaterials();
            var route = AssetDatabase.LoadAssetAtPath<TextAsset>(RoutePath);
            if (route == null)
            {
                throw new FileNotFoundException("route fixture missing at " + RoutePath + " (copy of testdata/routes/fixture-coast-loop.route.json)");
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigureEnvironment();

            // Rider and bike from primitives (DemoRiderBuilder).
            var riderRoot = new GameObject("Rider");
            Transform lookTarget = Child(riderRoot.transform, "LookTarget", new Vector3(0f, 1.0f, 0f));
            Transform handlebarMount = Child(riderRoot.transform, "HandlebarMount", new Vector3(0f, 1.22f, 0.52f));

            // The cameras follow a smoothed, level proxy of the rider (CameraTarget), never the rider root or the bobbing body.
            var proxyObject = new GameObject("CameraTarget");
            RiderCameraProxy proxy = proxyObject.AddComponent<RiderCameraProxy>();
            var proxySo = new SerializedObject(proxy);
            proxySo.FindProperty("rider").objectReferenceValue = riderRoot.transform;
            proxySo.ApplyModifiedPropertiesWithoutUndo();
            Transform proxyLook = Child(proxyObject.transform, "Look", new Vector3(0f, 1.0f, 0f));
            DemoRiderAvatar avatar = DemoRiderBuilder.Build(riderRoot.transform, name => materials[name]);

            // Cameras.
            var mainCamera = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera camera = mainCamera.AddComponent<Camera>();
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 3000f;
            camera.allowHDR = true;
            mainCamera.AddComponent<AudioListener>();
            UniversalAdditionalCameraData cameraData = mainCamera.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.renderShadows = true;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.antialiasingQuality = AntialiasingQuality.High;
            CinemachineBrain brain = mainCamera.AddComponent<CinemachineBrain>();
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.5f);
            Cc0Setup.EnsureLayers();
            var cullDistances = new float[32];
            cullDistances[Cc0Setup.VegetationLayer] = 380f;
            cullDistances[Cc0Setup.VillageLayer] = 700f;
            camera.layerCullDistances = cullDistances;
            camera.layerCullSpherical = true;

            CinemachineCamera rearHigh = MakeCamera("CM 1 Rear High", proxyObject.transform, proxyLook, 60f);
            CinemachineFollow follow = rearHigh.gameObject.AddComponent<CinemachineFollow>();
            follow.TrackerSettings.BindingMode = global::Unity.Cinemachine.TargetTracking.BindingMode.LockToTargetWithWorldUp;
            follow.TrackerSettings.PositionDamping = new Vector3(0.6f, 0.9f, 0.6f);
            follow.TrackerSettings.RotationDamping = new Vector3(0f, 1.5f, 0f);
            follow.FollowOffset = new Vector3(0f, 2.6f, -7f);
            CinemachineRotationComposer rearComposer = rearHigh.gameObject.AddComponent<CinemachineRotationComposer>();
            rearComposer.Damping = new Vector2(1.5f, 2f);
            DemoCameraFeel feel = rearHigh.gameObject.AddComponent<DemoCameraFeel>();
            var feelSo = new SerializedObject(feel);
            feelSo.FindProperty("cinemachineCamera").objectReferenceValue = rearHigh;
            feelSo.FindProperty("follow").objectReferenceValue = follow;
            feelSo.ApplyModifiedPropertiesWithoutUndo();

            CinemachineCamera drone = MakeCamera("CM 5 Drone", proxyObject.transform, proxyLook, 50f);
            CinemachineOrbitalFollow orbit = drone.gameObject.AddComponent<CinemachineOrbitalFollow>();
            orbit.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbit.Radius = 21f;
            orbit.HorizontalAxis.Value = 140f;
            orbit.VerticalAxis.Value = 38f;
            CinemachineRotationComposer droneComposer = drone.gameObject.AddComponent<CinemachineRotationComposer>();
            droneComposer.Damping = new Vector2(1.5f, 2f);

            CinemachineCamera handlebar = MakeCamera("CM 7 Handlebar", handlebarMount, null, 72f);
            handlebar.gameObject.AddComponent<CinemachineHardLockToTarget>();
            handlebar.gameObject.AddComponent<CinemachineRotateWithFollowTarget>();

            // World, vegetation and controller.
            var world = new GameObject("World");
            var vegetationObject = new GameObject("Vegetation");
            vegetationObject.transform.SetParent(world.transform, false);
            DemoVegetation vegetation = vegetationObject.AddComponent<DemoVegetation>();
            var vegetationSo = new SerializedObject(vegetation);
            vegetationSo.FindProperty("trunk").objectReferenceValue = materials["Trunk"];
            vegetationSo.FindProperty("canopyA").objectReferenceValue = materials["CanopyA"];
            vegetationSo.FindProperty("canopyB").objectReferenceValue = materials["CanopyB"];
            vegetationSo.FindProperty("canopyC").objectReferenceValue = materials["CanopyC"];
            vegetationSo.FindProperty("rock").objectReferenceValue = materials["Rock"];
            vegetationSo.FindProperty("post").objectReferenceValue = materials["Post"];
            vegetationSo.FindProperty("postBand").objectReferenceValue = materials["PostBand"];
            SetArray(vegetationSo.FindProperty("treeModels"), Cc0Setup.Models("Kenney/NatureKit", "tree_default", "tree_detailed", "tree_oak", "tree_fat", "tree_plateau", "tree_simple", "tree_tall", "tree_thin", "tree_small", "tree_blocks", "tree_palmTall", "tree_palmDetailedTall"));
            SetArray(vegetationSo.FindProperty("bushModels"), Cc0Setup.Models("Kenney/NatureKit", "plant_bush", "plant_bushDetailed", "plant_bushLarge", "plant_bushSmall", "plant_bushTriangle"));
            SetArray(vegetationSo.FindProperty("rockModels"), Cc0Setup.Models("Kenney/NatureKit", "rock_largeA", "rock_largeB", "rock_largeC", "rock_largeD", "rock_smallA", "rock_smallB", "rock_tallA", "rock_tallB"));
            SetArray(vegetationSo.FindProperty("plantModels"), Cc0Setup.Models("Kenney/NatureKit", "flower_purpleA", "flower_redA", "flower_yellowA", "flower_purpleC", "grass", "grass_large", "grass_leafs", "plant_flatShort"));
            SetArray(vegetationSo.FindProperty("mountainTreeModels"), Cc0Setup.Models("Kenney/NatureKit", "tree_pineDefaultA", "tree_pineDefaultB", "tree_pineGroundA", "tree_pineGroundB", "tree_pineRoundA", "tree_pineRoundB", "tree_pineRoundC", "tree_pineRoundD", "tree_pineTallA", "tree_pineTallB", "tree_pineTallC", "tree_pineTallD", "tree_pineSmallA", "tree_pineSmallB"));
            SetArray(vegetationSo.FindProperty("mountainRockModels"), Cc0Setup.Models("Kenney/NatureKit", "rock_largeA", "rock_largeB", "rock_largeC", "rock_largeD", "rock_largeE", "rock_largeF", "rock_tallA", "rock_tallB", "rock_tallC", "rock_tallD", "stone_largeA", "stone_largeB"));
            SetArray(vegetationSo.FindProperty("cityTreeModels"), Cc0Setup.Models("Kenney/CitySuburban", "tree-large", "tree-small"));
            vegetationSo.FindProperty("modelLayer").intValue = Cc0Setup.VegetationLayer;
            (string name, Material material)[] palette = Cc0Setup.KenneyPalette();
            SerializedProperty overrides = vegetationSo.FindProperty("materialOverrides");
            overrides.arraySize = palette.Length;
            for (int i = 0; i < palette.Length; i++)
            {
                SerializedProperty entry = overrides.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("Name").stringValue = palette[i].name;
                entry.FindPropertyRelative("Material").objectReferenceValue = palette[i].material;
            }

            vegetationSo.ApplyModifiedPropertiesWithoutUndo();
            var villageObject = new GameObject("Village");
            villageObject.transform.SetParent(world.transform, false);
            DemoVillage village = villageObject.AddComponent<DemoVillage>();
            var villageSo = new SerializedObject(village);
            SetArray(villageSo.FindProperty("houses"), Cc0Setup.Models("Kenney/CitySuburban", "building-type-a", "building-type-b", "building-type-c", "building-type-d", "building-type-e", "building-type-f", "building-type-g", "building-type-h", "building-type-i", "building-type-j"));
            SetArray(villageSo.FindProperty("fences"), Cc0Setup.Models("Kenney/CitySuburban", "fence", "fence-low", "fence-1x3"));
            SetArray(villageSo.FindProperty("gardenTrees"), Cc0Setup.Models("Kenney/CitySuburban", "tree-large", "tree-small"));
            villageSo.FindProperty("layer").intValue = Cc0Setup.VillageLayer;
            villageSo.ApplyModifiedPropertiesWithoutUndo();

            // Hero props: the Poly Haven models that are imported, as near-road accents with impostor LODs.
            var heroObject = new GameObject("HeroProps");
            heroObject.transform.SetParent(world.transform, false);
            DemoHeroProps heroes = heroObject.AddComponent<DemoHeroProps>();
            var heroSo = new SerializedObject(heroes);
            // Per model: where it belongs, its scale range around the real size, a cap per route and the screen height
            // where the impostor takes over (the 1.07 M-triangle island tree only up close and at most four times).
            (string name, bool tree, bool coast, bool mountain, bool city, float min, float max, int maxCount, float screenHeight)[] wanted =
            {
                ("island_tree_02", true, true, true, true, 1.2f, 1.6f, 4, 0.10f),
                ("quiver_tree_01", true, true, false, false, 1.3f, 1.8f, 8, 0.05f),
                ("boulder_01", false, true, true, false, 1.0f, 1.8f, 6, 0.05f),
                ("rock_moss_set_01", false, true, true, false, 0.8f, 1.0f, 4, 0.04f),
                ("namaqualand_boulder_02", false, true, true, false, 1.0f, 1.6f, 6, 0.05f),
            };
            SerializedProperty heroModels = heroSo.FindProperty("models");
            heroModels.arraySize = 0;
            foreach ((string name, bool tree, bool coast, bool mountain, bool city, float min, float max, int maxCount, float screenHeight) in wanted)
            {
                (GameObject prefab, (string token, Material material)[] parts)? hero = Cc0Setup.HeroModel(name);
                if (hero == null)
                {
                    continue;
                }

                heroModels.arraySize++;
                SerializedProperty entry = heroModels.GetArrayElementAtIndex(heroModels.arraySize - 1);
                entry.FindPropertyRelative("Name").stringValue = name;
                entry.FindPropertyRelative("Prefab").objectReferenceValue = hero.Value.prefab;
                entry.FindPropertyRelative("IsTree").boolValue = tree;
                entry.FindPropertyRelative("Coast").boolValue = coast;
                entry.FindPropertyRelative("Mountain").boolValue = mountain;
                entry.FindPropertyRelative("City").boolValue = city;
                entry.FindPropertyRelative("ScaleMin").floatValue = min;
                entry.FindPropertyRelative("ScaleMax").floatValue = max;
                entry.FindPropertyRelative("MaxCount").intValue = maxCount;
                entry.FindPropertyRelative("ScreenHeight").floatValue = screenHeight;
                SerializedProperty heroMaterials = entry.FindPropertyRelative("Materials");
                heroMaterials.arraySize = hero.Value.parts.Length;
                for (int i = 0; i < hero.Value.parts.Length; i++)
                {
                    SerializedProperty part = heroMaterials.GetArrayElementAtIndex(i);
                    part.FindPropertyRelative("Name").stringValue = hero.Value.parts[i].token;
                    part.FindPropertyRelative("Material").objectReferenceValue = hero.Value.parts[i].material;
                }
            }

            heroSo.FindProperty("layer").intValue = Cc0Setup.VegetationLayer;
            heroSo.FindProperty("impostorMaterial").objectReferenceValue = materials["Impostor"];
            heroSo.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("hero props: " + heroModels.arraySize + " models wired");

            var demo = new GameObject("DemoRide");
            DemoRideController controller = demo.AddComponent<DemoRideController>();
            var controllerSo = new SerializedObject(controller);
            controllerSo.FindProperty("routeJson").objectReferenceValue = route;
            controllerSo.FindProperty("worldRoot").objectReferenceValue = world.transform;
            controllerSo.FindProperty("roadMaterial").objectReferenceValue = materials["Road"];
            controllerSo.FindProperty("markingMaterial").objectReferenceValue = materials["Marking"];
            controllerSo.FindProperty("groundMaterial").objectReferenceValue = materials["Ground"];
            controllerSo.FindProperty("seaMaterial").objectReferenceValue = materials["Sea"];
            controllerSo.FindProperty("seaDirection").vector2Value = new Vector2(0.62f, 0.79f);
            controllerSo.FindProperty("vegetation").objectReferenceValue = vegetation;
            controllerSo.FindProperty("village").objectReferenceValue = village;
            controllerSo.FindProperty("heroProps").objectReferenceValue = heroes;
            controllerSo.FindProperty("riderRoot").objectReferenceValue = riderRoot.transform;
            controllerSo.FindProperty("avatar").objectReferenceValue = avatar;
            controllerSo.FindProperty("cameraRearHigh").objectReferenceValue = rearHigh;
            controllerSo.FindProperty("cameraDrone").objectReferenceValue = drone;
            controllerSo.FindProperty("droneOrbit").objectReferenceValue = orbit;
            controllerSo.FindProperty("cameraHandlebar").objectReferenceValue = handlebar;
            controllerSo.ApplyModifiedPropertiesWithoutUndo();
            feelSo.Update();
            feelSo.FindProperty("ride").objectReferenceValue = controller;
            feelSo.ApplyModifiedPropertiesWithoutUndo();

            CameraMetrics metrics = demo.AddComponent<CameraMetrics>();
            var metricsSo = new SerializedObject(metrics);
            metricsSo.FindProperty("ride").objectReferenceValue = controller;
            metricsSo.ApplyModifiedPropertiesWithoutUndo();
            DemoScreenshotScript script = demo.AddComponent<DemoScreenshotScript>();
            var scriptSo = new SerializedObject(script);
            scriptSo.FindProperty("controls").objectReferenceValue = controller;
            scriptSo.ApplyModifiedPropertiesWithoutUndo();
            QualityTierController tier = demo.AddComponent<QualityTierController>();
            var tierSo = new SerializedObject(tier);
            tierSo.FindProperty("startTier").enumValueIndex = (int)ZSim.Core.Quality.QualityTier.Ultra;
            tierSo.ApplyModifiedPropertiesWithoutUndo();

            // NPC riders: clones of the player's avatar in other kits, placed by the engine's NPC state.
            GameObject npcTemplate = Object.Instantiate(riderRoot);
            npcTemplate.name = "NpcTemplate";
            npcTemplate.SetActive(false);
            var npcs = new GameObject("NPC Riders");
            DemoNpcRiders npcRiders = npcs.AddComponent<DemoNpcRiders>();
            var npcSo = new SerializedObject(npcRiders);
            npcSo.FindProperty("ride").objectReferenceValue = controller;
            npcSo.FindProperty("template").objectReferenceValue = npcTemplate;
            npcSo.FindProperty("playerJersey").objectReferenceValue = materials["Jersey"];
            npcSo.ApplyModifiedPropertiesWithoutUndo();

            DemoHudBuilder.Build(controller);

            EditorSceneManager.SaveScene(scene, ScenePath);
            ZSimScenes.ApplyBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("ZSim demo ride scene created at " + ScenePath);
        }

        /// <summary>Golden hour (the default start): low warm sun with soft shadows, procedural sky with a sun disk, warm haze, ACES grading.</summary>
        private static void ConfigureEnvironment()
        {
            var lightObject = new GameObject("Sun");
            Light sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.9f, 0.76f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.88f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.5f;
            lightObject.transform.rotation = Quaternion.Euler(31f, -142f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.skybox = SkyboxMaterial();
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.05f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.76f, 0.81f, 0.9f);
            RenderSettings.fogStartDistance = 250f;
            RenderSettings.fogEndDistance = 2800f;
            Cc0Setup.Sky? hdri = Cc0Setup.Skybox("spruit_sunrise_4k");
            if (hdri.HasValue)
            {
                RenderSettings.skybox = hdri.Value.Material;
                lightObject.transform.rotation = hdri.Value.SunRotation;
                sun.color = hdri.Value.SunColour;
                sun.intensity = 1.5f;
                RenderSettings.fogColor = hdri.Value.Horizon;
                DynamicGI.UpdateEnvironment();
            }

            var volumeObject = new GameObject("Post Processing");
            Volume volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.sharedProfile = PostProcessingProfile();
        }

        private static Material SkyboxMaterial()
        {
            Material sky = LoadOrCreateMaterial("Sky", "Skybox/Procedural");
            sky.SetFloat("_SunSize", 0.03f);
            sky.SetFloat("_SunSizeConvergence", 6f);
            sky.SetFloat("_AtmosphereThickness", 0.85f);
            sky.SetColor("_SkyTint", new Color(0.36f, 0.56f, 0.92f));
            sky.SetColor("_GroundColor", new Color(0.46f, 0.44f, 0.4f));
            sky.SetFloat("_Exposure", 1.15f);
            EditorUtility.SetDirty(sky);
            return sky;
        }

        /// <summary>ACES tonemapping, subtle bloom, vignette and a mild warm grade, one shared profile asset.</summary>
        private static VolumeProfile PostProcessingProfile()
        {
            const string path = DemoFolder + "/DemoPostProcessing.asset";
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            Tonemapping tonemapping = AddOverride<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            Bloom bloom = AddOverride<Bloom>(profile);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.2f);
            bloom.scatter.Override(0.65f);

            Vignette vignette = AddOverride<Vignette>(profile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);

            ColorAdjustments grading = AddOverride<ColorAdjustments>(profile);
            grading.postExposure.Override(0.1f);
            grading.contrast.Override(6f);
            grading.saturation.Override(8f);
            grading.colorFilter.Override(new Color(1f, 0.985f, 0.96f));

            WhiteBalance whiteBalance = AddOverride<WhiteBalance>(profile);
            whiteBalance.temperature.Override(4f);
            whiteBalance.tint.Override(1f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component = profile.Add<T>(false);
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        private static CinemachineCamera MakeCamera(string name, Transform tracking, Transform? lookAt, float fieldOfView)
        {
            var go = new GameObject(name);
            CinemachineCamera cam = go.AddComponent<CinemachineCamera>();
            cam.Target.TrackingTarget = tracking;
            cam.Target.LookAtTarget = lookAt;
            cam.Target.CustomLookAtTarget = lookAt != null;
            cam.Lens.FieldOfView = fieldOfView;
            PrioritySettings priority = cam.Priority;
            priority.Enabled = true;
            priority.Value = 0;
            cam.Priority = priority;
            return cam;
        }

        private static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static Transform Child(Transform parent, string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        private sealed class MaterialSet
        {
            private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

            public Material this[string name] => materials[name];

            public void Add(string name, Material material)
            {
                materials[name] = material;
            }
        }

        private static MaterialSet CreateMaterials()
        {
            EnsureFolder(MaterialsFolder);
            EnsureFolder(TexturesFolder);
            var set = new MaterialSet();

            Material road = LitMaterial("Road", new Color(0.52f, 0.52f, 0.53f), 0.28f, 0f);
            road.SetTexture("_BaseMap", AsphaltTexture());
            road.SetTextureScale("_BaseMap", new Vector2(1f, 1f));
            set.Add("Road", road);
            Material? asphalt = Cc0Setup.PbrMaterial("aerial_asphalt_01", new Vector2(1.5f, 2.5f), 0.28f);
            if (asphalt != null)
            {
                set.Add("Road", asphalt);
            }

            set.Add("Marking", UnlitMaterial("Marking", new Color(0.93f, 0.92f, 0.86f)));
            Material ground = LitMaterial("Ground", new Color(0.9f, 0.9f, 0.86f), 0.06f, 0f);
            ground.SetTexture("_BaseMap", GroundTexture());
            ground.SetTextureScale("_BaseMap", new Vector2(1f, 1f));
            set.Add("Ground", ground);
            Material? grass = Cc0Setup.PbrMaterial("aerial_grass_rock", new Vector2(1.8f, 1.8f), 0.06f);
            if (grass != null)
            {
                set.Add("Ground", grass);
            }

            set.Add("Sea", SeaMaterial());
            set.Add("Impostor", ImpostorMaterial());
            set.Add("Trunk", Cc0Setup.PbrMaterial("bark_willow_02", new Vector2(1f, 1f), 0.1f) ?? LitMaterial("Trunk", new Color(0.33f, 0.24f, 0.16f), 0.12f, 0f));
            set.Add("CanopyA", LitMaterial("CanopyA", new Color(0.24f, 0.4f, 0.17f), 0.15f, 0f));
            set.Add("CanopyB", LitMaterial("CanopyB", new Color(0.33f, 0.48f, 0.2f), 0.15f, 0f));
            set.Add("CanopyC", LitMaterial("CanopyC", new Color(0.44f, 0.5f, 0.25f), 0.15f, 0f));
            set.Add("Rock", Cc0Setup.PbrMaterial("rock_boulder_dry", new Vector2(1f, 1f), 0.12f) ?? LitMaterial("Rock", new Color(0.55f, 0.52f, 0.47f), 0.1f, 0f));
            set.Add("Post", LitMaterial("Post", new Color(0.92f, 0.92f, 0.9f), 0.4f, 0f));
            set.Add("PostBand", LitMaterial("PostBand", new Color(0.78f, 0.08f, 0.1f), 0.4f, 0f));
            set.Add("Bike", LitMaterial("Bike", new Color(0.07f, 0.07f, 0.08f), 0.65f, 0.3f));
            set.Add("Tyre", LitMaterial("Tyre", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0f));
            set.Add("Rim", LitMaterial("Rim", new Color(0.7f, 0.71f, 0.73f), 0.8f, 0.9f));
            set.Add("Jersey", LitMaterial("Jersey", ZycleRed, 0.45f, 0f));
            set.Add("Bib", LitMaterial("Bib", new Color(0.06f, 0.06f, 0.07f), 0.4f, 0f));
            set.Add("Skin", LitMaterial("Skin", new Color(0.86f, 0.66f, 0.52f), 0.3f, 0f));
            set.Add("Helmet", LitMaterial("Helmet", new Color(0.95f, 0.95f, 0.95f), 0.7f, 0.1f));
            AssetDatabase.SaveAssets();
            return set;
        }

        private static Material SeaMaterial()
        {
            Shader? shader = Shader.Find("ZSim/Demo/Sea");
            if (shader == null)
            {
                Debug.LogWarning("ZSim demo: the sea shader did not import, falling back to a lit material");
                return LitMaterial("Sea", new Color(0.08f, 0.33f, 0.52f), 0.92f, 0.1f);
            }

            Material sea = LoadOrCreateMaterial("Sea", "ZSim/Demo/Sea");
            if (sea.shader != shader)
            {
                sea.shader = shader;
            }

            EditorUtility.SetDirty(sea);
            return sea;
        }

        /// <summary>Dark asphalt with coarse and fine variation and light speckles; tiles once per 6 × 10 m of road.</summary>
        private static Texture2D AsphaltTexture()
        {
            return ProceduralTexture("Asphalt", 512, (x, y) =>
            {
                float coarse = Mathf.PerlinNoise(x * 6f + 3.1f, y * 10f + 7.7f);
                float fine = Mathf.PerlinNoise(x * 90f + 1.3f, y * 150f + 2.9f);
                float speck = Mathf.PerlinNoise(x * 400f, y * 660f) > 0.78f ? 0.09f : 0f;
                float v = 0.38f + (coarse - 0.5f) * 0.1f + (fine - 0.5f) * 0.14f + speck;
                return new Color(v, v, v * 1.02f);
            });
        }

        /// <summary>Mediterranean ground: olive and dry-grass patches with fine grain; tiles every 18 m.</summary>
        private static Texture2D GroundTexture()
        {
            var olive = new Color(0.36f, 0.43f, 0.2f);
            var dry = new Color(0.62f, 0.56f, 0.32f);
            var dark = new Color(0.27f, 0.36f, 0.17f);
            return ProceduralTexture("Ground", 512, (x, y) =>
            {
                float patch = Mathf.PerlinNoise(x * 3f + 11f, y * 3f + 5f);
                float detail = Mathf.PerlinNoise(x * 28f + 2f, y * 28f + 9f);
                float grain = Mathf.PerlinNoise(x * 170f, y * 170f);
                Color c = Color.Lerp(Color.Lerp(dark, olive, Mathf.Clamp01(detail * 1.4f)), dry, Mathf.SmoothStep(0.45f, 0.75f, patch));
                return c * (0.88f + grain * 0.24f);
            });
        }

        private static Texture2D ProceduralTexture(string name, int size, Func<float, float, Color> shade)
        {
            string path = TexturesFolder + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null)
            {
                return existing;
            }

            var texture = new Texture2D(size, size, TextureFormat.RGB24, true) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    pixels[y * size + x] = shade(x / (float)size, y / (float)size);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true, false);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        /// <summary>The hero impostor quads: unlit, alpha-clipped, both faces; the baked snapshot becomes its texture at run time.</summary>
        private static Material ImpostorMaterial()
        {
            Material material = LoadOrCreateMaterial("HeroImpostor", "Universal Render Pipeline/Unlit");
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LitMaterial(string name, Color color, float smoothness, float metallic)
        {
            Material material = LoadOrCreateMaterial(name, "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material UnlitMaterial(string name, Color color)
        {
            Material material = LoadOrCreateMaterial(name, "Universal Render Pipeline/Unlit");
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LoadOrCreateMaterial(string name, string shaderName)
        {
            string path = MaterialsFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find(shaderName);
                if (shader == null)
                {
                    throw new InvalidOperationException("shader not found: " + shaderName);
                }

                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            return material;
        }

        /// <summary>Imports TextMeshPro's essential resources (font, shaders, settings) once; they live in Assets/TextMesh Pro.</summary>
        private static void EnsureTextMeshProResources()
        {
            if (TMP_Settings.instance != null && TMP_Settings.defaultFontAsset != null)
            {
                return;
            }

            string package = Path.Combine(TMP_EditorUtility.packageFullPath, "Package Resources", "TMP Essential Resources.unitypackage");
            if (!File.Exists(package))
            {
                throw new FileNotFoundException("TMP essential resources package not found", package);
            }

            AssetDatabase.ImportPackage(package, false);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
            {
                throw new InvalidOperationException("TextMeshPro essential resources did not import (Assets/TextMesh Pro/Resources/TMP Settings.asset)");
            }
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
        }
    }
}
