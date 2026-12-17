#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;
using ZSim.Unity.Demo;
using ZSim.Unity.World;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Close-ups of the dressed rider for review: the DemoRide scene's rider, dressed as in a
    /// ride with one helmet each, in the studio of <see cref="HelmetReview"/>: the head from the front, the side and behind,
    /// the whole rider from the side, and the foot on the pedal from the side and from behind. One sheet per helmet, one per
    /// body (sex, height and build, with the road helmet), a line-up of those bodies from the side, and the 20
    /// kits from the front and from behind (bibs, socks, shoes, gloves and skin tones taken in turn), and the
    /// heads: the hairstyles bare and under a helmet, the faces of both sexes, the glasses and the caps; and the
    /// bikes: the six frames bare and ridden, the five sizes under riders from 1.50 to 2.00 m, the wheel sets and
    /// tyres, and close-ups of the bars, the drivetrain and the saddle.
    /// Run in batch without -nographics:
    /// Unity.exe -batchmode -projectPath UnityProject -executeMethod ZSim.Unity.Editor.RiderReview.Capture -zsimOut dir
    /// </summary>
    public static class RiderReview
    {
        private const int Tile = 720;
        private static readonly string[] Helmets = { "helmet_road", "helmet_aero", "helmet_tt_long", "helmet_trail", "helmet_hairnet" };

        private static readonly (Sex Sex, double HeightM, BodyBuild Build)[] Bodies =
        {
            (Sex.Female, 1.55, BodyBuild.Slim),
            (Sex.Female, 1.68, BodyBuild.Athletic),
            (Sex.Female, 1.75, BodyBuild.Heavy),
            (Sex.Male, 1.62, BodyBuild.Heavy),
            (Sex.Male, 1.80, BodyBuild.Athletic),
            (Sex.Male, 1.95, BodyBuild.Slim),
        };

        public static void Capture()
        {
            UniversalRenderPipelineAsset? pipeline = UniversalRenderPipeline.asset;
            float shadowDistance = pipeline != null ? pipeline.shadowDistance : 0f;
            try
            {
                if (pipeline != null)
                {
                    pipeline.shadowDistance = 20f;
                }

                Run();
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

        /// <summary>
        /// Each body of <see cref="Bodies"/> from behind, three-quarter behind, the side and the front, and the
        /// foot from the side and from behind, one sheet each (the ankles, the upper back and the lettering).
        /// Unity.exe -batchmode -projectPath UnityProject -executeMethod ZSim.Unity.Editor.RiderReview.CaptureBacks -zsimOut dir
        /// </summary>
        public static void CaptureBacks()
        {
            try
            {
                string output = OutputFolder();
                Directory.CreateDirectory(output);
                EditorSceneManager.OpenScene("Assets/ZSim/Scenes/DemoRide.unity", OpenSceneMode.Single);
                DemoRideController controller = UnityEngine.Object.FindFirstObjectByType<DemoRideController>(FindObjectsInactive.Include)
                    ?? throw new InvalidOperationException("no DemoRideController in DemoRide");
                Transform rider = new SerializedObject(controller).FindProperty("riderRoot").objectReferenceValue as Transform
                    ?? throw new InvalidOperationException("the controller has no rider");
                foreach (GameObject root in rider.gameObject.scene.GetRootGameObjects())
                {
                    root.SetActive(false);
                }

                Camera camera = HelmetReview.Studio();
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.localScale = new Vector3(2f, 1f, 2f);
                foreach ((Sex sex, double height, BodyBuild build) in Bodies)
                {
                    string name = "back-" + sex.ToString().ToLowerInvariant() + "-" + Mathf.RoundToInt((float)height * 100f) + "-" + build.ToString().ToLowerInvariant();
                    GameObject copy = Dressed(rider, "helmet_road", BodyMeasures.For(sex, height, build), Vector3.zero);
                    Vector3 torso = copy.transform.Find("Body/Torso").position;
                    Vector3 foot = copy.transform.Find("Limbs/ShoeR").position + new Vector3(0f, 0.08f, 0f);
                    (Vector3 Target, Vector3 Direction, float Distance)[] views =
                    {
                        (torso, new Vector3(0f, 0.55f, -1f), 1.1f),
                        (torso, new Vector3(0.8f, 0.45f, -1f), 1.3f),
                        (torso + new Vector3(0f, -0.2f, 0f), new Vector3(1f, 0.12f, 0f), 2.4f),
                        (torso, new Vector3(0.6f, 0.3f, 1f), 1.6f),
                        (foot, new Vector3(1f, 0.15f, 0.05f), 0.6f),
                        (foot, new Vector3(0.15f, 0.3f, -1f), 0.6f),
                    };

                    var sheet = new Texture2D(Tile * 3, Tile * 2, TextureFormat.RGBA32, false);
                    for (int v = 0; v < views.Length; v++)
                    {
                        Vector3 from = views[v].Target + (views[v].Direction.normalized * views[v].Distance);
                        camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(views[v].Target - from, Vector3.up));
                        Texture2D tile = HelmetReview.Render(camera, Tile, Tile);
                        sheet.SetPixels((v % 3) * Tile, (1 - (v / 3)) * Tile, Tile, Tile, tile.GetPixels());
                        UnityEngine.Object.DestroyImmediate(tile);
                    }

                    sheet.Apply();
                    File.WriteAllBytes(Path.Combine(output, name + ".png"), sheet.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(sheet);
                    UnityEngine.Object.DestroyImmediate(copy);
                }

                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Run()
        {
            string output = OutputFolder();
            Directory.CreateDirectory(output);
            EditorSceneManager.OpenScene("Assets/ZSim/Scenes/DemoRide.unity", OpenSceneMode.Single);
            DemoRideController controller = UnityEngine.Object.FindFirstObjectByType<DemoRideController>(FindObjectsInactive.Include)
                ?? throw new InvalidOperationException("no DemoRideController in DemoRide");
            Transform rider = new SerializedObject(controller).FindProperty("riderRoot").objectReferenceValue as Transform
                ?? throw new InvalidOperationException("the controller has no rider");

            // Only the rider: the world, its lights and cameras are put away, the review studio comes in.
            foreach (GameObject root in rider.gameObject.scene.GetRootGameObjects())
            {
                root.SetActive(false);
            }

            Camera camera = HelmetReview.Studio();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(2f, 1f, 2f);
            Material? floor = MaterialOf(rider, "Body/Pelvis");
            if (floor != null)
            {
                var grey = new Material(floor) { name = "Floor" };
                grey.SetColor("_BaseColor", new Color(0.62f, 0.63f, 0.64f));
                ground.GetComponent<MeshRenderer>().sharedMaterial = grey;
            }

            foreach (string helmet in Helmets)
            {
                Sheet(rider, camera, helmet, BodyMeasures.Reference, Path.Combine(output, "rider-" + helmet.Substring("helmet_".Length) + ".png"));
            }

            foreach ((Sex sex, double height, BodyBuild build) in Bodies)
            {
                string name = "body-" + sex.ToString().ToLowerInvariant() + "-" + Mathf.RoundToInt((float)height * 100f) + "-" + build.ToString().ToLowerInvariant();
                Sheet(rider, camera, "helmet_road", BodyMeasures.For(sex, height, build), Path.Combine(output, name + ".png"));
            }

            LineUp(rider, camera, Path.Combine(output, "bodies-line-up.png"));
            Kits(rider, camera, output);
            Heads(rider, camera, output);
            Bikes(rider, camera, output);
            Debug.Log("[ZSim] rider review written to " + output);
        }

        /// <summary>One rider in a helmet and a body: six close-ups on one sheet.</summary>
        private static void Sheet(Transform rider, Camera camera, string helmet, BodyMeasures body, string path)
        {
            GameObject copy = Dressed(rider, helmet, body, Vector3.zero);
            Vector3 head = copy.transform.Find("Body/Head").position;
            Vector3 foot = copy.transform.Find("Limbs/ShoeR").position + new Vector3(0f, 0.06f, 0f);
            Vector3 middle = new Vector3(0f, 0.75f, 0.2f);
            (Vector3 Target, Vector3 Direction, float Distance)[] views =
            {
                (head, new Vector3(0.8f, 0.25f, 1f), 0.9f),
                (head, new Vector3(1f, 0.05f, 0f), 0.8f),
                (head + new Vector3(0f, -0.12f, 0f), new Vector3(-0.5f, 0.6f, -1f), 1.4f),
                (middle, new Vector3(1f, 0.12f, 0.15f), 3.4f),
                (foot, new Vector3(1f, 0.15f, 0.05f), 0.75f),
                (middle + new Vector3(0f, 0.25f, 0f), new Vector3(0.6f, 0.3f, 1f), 3f),
            };

            var sheet = new Texture2D(Tile * 3, Tile * 2, TextureFormat.RGBA32, false);
            for (int v = 0; v < views.Length; v++)
            {
                Vector3 from = views[v].Target + (views[v].Direction.normalized * views[v].Distance);
                camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(views[v].Target - from, Vector3.up));
                Texture2D tile = HelmetReview.Render(camera, Tile, Tile);
                sheet.SetPixels((v % 3) * Tile, (1 - (v / 3)) * Tile, Tile, Tile, tile.GetPixels());
                UnityEngine.Object.DestroyImmediate(tile);
            }

            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            UnityEngine.Object.DestroyImmediate(copy);
        }

        /// <summary>The bodies one behind the other, seen from the side in one wide picture.</summary>
        private static void LineUp(Transform rider, Camera camera, string path)
        {
            const float spacing = 2.1f;
            var copies = new GameObject[Bodies.Length];
            for (int i = 0; i < Bodies.Length; i++)
            {
                (Sex sex, double height, BodyBuild build) = Bodies[i];
                copies[i] = Dressed(rider, "helmet_road", BodyMeasures.For(sex, height, build), new Vector3(0f, 0f, i * spacing));
            }

            float span = (Bodies.Length * spacing) + 0.4f;
            Vector3 target = new Vector3(0f, 0.85f, (Bodies.Length - 1) * spacing * 0.5f);
            float distance = (span / 3f * 0.5f) / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector3 from = target + new Vector3(distance, 0.4f, 0f);
            camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from, Vector3.up));
            Texture2D picture = HelmetReview.Render(camera, Tile * 3, Tile);
            File.WriteAllBytes(path, picture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(picture);
            foreach (GameObject copy in copies)
            {
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        /// <summary>The catalogue's jerseys on one rider each, front and back sheets of five by four.</summary>
        private static void Kits(Transform rider, Camera camera, string output)
        {
            const int columns = 5;
            const int tile = 432;
            ItemCatalog catalog = ItemCatalog.BuiltIn;
            var jerseys = catalog.Of(ItemCategory.Jersey);
            var bibs = catalog.Of(ItemCategory.Bib);
            var socks = catalog.Of(ItemCategory.Socks);
            var shoes = catalog.Of(ItemCategory.Shoes);
            var gloves = catalog.Of(ItemCategory.Gloves);
            int rows = (jerseys.Count + columns - 1) / columns;
            var front = new Texture2D(tile * columns, tile * rows, TextureFormat.RGBA32, false);
            var back = new Texture2D(tile * columns, tile * rows, TextureFormat.RGBA32, false);
            for (int i = 0; i < jerseys.Count; i++)
            {
                var config = new AvatarConfig
                {
                    Jersey = jerseys[i].Id,
                    Bib = bibs[i % bibs.Count].Id,
                    Socks = socks[i % socks.Count].Id,
                    Shoes = shoes[i % shoes.Count].Id,
                    Gloves = gloves[i % gloves.Count].Id,
                    SkinTone = i % catalog.SkinTones.Count,
                };
                GameObject copy = Dressed(rider, "helmet_road", BodyMeasures.Reference, Vector3.zero, KitLook.For(config, catalog));
                Vector3 target = new Vector3(0f, 0.95f, 0.15f);
                int x = (i % columns) * tile;
                int y = (rows - 1 - (i / columns)) * tile;
                foreach ((Texture2D sheet, Vector3 direction) in new[] { (front, new Vector3(0.75f, 0.35f, 1f)), (back, new Vector3(0.6f, 0.45f, -1f)) })
                {
                    Vector3 from = target + (direction.normalized * 2.6f);
                    camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from, Vector3.up));
                    Texture2D picture = HelmetReview.Render(camera, tile, tile);
                    sheet.SetPixels(x, y, tile, tile, picture.GetPixels());
                    UnityEngine.Object.DestroyImmediate(picture);
                }

                UnityEngine.Object.DestroyImmediate(copy);
            }

            front.Apply();
            back.Apply();
            File.WriteAllBytes(Path.Combine(output, "kits-front.png"), front.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(output, "kits-back.png"), back.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(front);
            UnityEngine.Object.DestroyImmediate(back);
        }

        /// <summary>
        /// Head close-ups: the ten hairstyles bare and under the road helmet, each from the front and from
        /// behind; the six faces of both sexes; the six glasses and the caps (alone, under a helmet, under the hairnet).
        /// </summary>
        private static void Heads(Transform rider, Camera camera, string output)
        {
            ItemCatalog catalog = ItemCatalog.BuiltIn;
            var hairs = catalog.Of(ItemCategory.Hair);
            var looks = new System.Collections.Generic.List<(AvatarConfig Config, Sex Sex, Vector3 Direction)>();
            foreach (string helmet in new[] { "helmet_none", "helmet_road" })
            {
                looks.Clear();
                for (int i = 0; i < hairs.Count; i++)
                {
                    Sex sex = i >= 6 ? Sex.Female : (i % 2 == 0 ? Sex.Male : Sex.Female);
                    var config = new AvatarConfig { Hair = hairs[i].Id, HairColour = i % catalog.HairColours.Count, SkinTone = (i * 3) % catalog.SkinTones.Count, Helmet = helmet, Glasses = "glasses_none" };
                    looks.Add((config, sex, new Vector3(0.7f, 0.15f, 1f)));
                    looks.Add((config, sex, new Vector3(0.8f, 0.2f, -1f)));
                }

                HeadSheet(rider, camera, looks, 5, Path.Combine(output, helmet == "helmet_none" ? "heads-hair-bare.png" : "heads-hair-helmet.png"));
            }

            looks.Clear();
            foreach (Sex sex in new[] { Sex.Male, Sex.Female })
            {
                for (int face = 1; face <= HeadLook.FaceCount; face++)
                {
                    var config = new AvatarConfig { Face = "face_" + face, Hair = sex == Sex.Male ? "hair_crop" : "hair_bun", HairColour = face % catalog.HairColours.Count, SkinTone = (face * 2) % catalog.SkinTones.Count, Helmet = "helmet_none", Glasses = "glasses_none" };
                    looks.Add((config, sex, new Vector3(0.35f, 0.08f, 1f)));
                }
            }

            // The male faces again in profile, where the jaw, the chin and the beard's volume show.
            for (int face = 1; face <= HeadLook.FaceCount; face++)
            {
                var config = new AvatarConfig { Face = "face_" + face, Hair = "hair_crop", HairColour = face % catalog.HairColours.Count, SkinTone = (face * 2) % catalog.SkinTones.Count, Helmet = "helmet_none", Glasses = "glasses_none" };
                looks.Add((config, Sex.Male, new Vector3(1f, 0.05f, 0.12f)));
            }

            HeadSheet(rider, camera, looks, 6, Path.Combine(output, "heads-faces.png"));

            looks.Clear();
            foreach (CatalogItem glasses in catalog.Of(ItemCategory.Glasses))
            {
                if (!glasses.IsNone)
                {
                    looks.Add((new AvatarConfig { Glasses = glasses.Id }, Sex.Male, new Vector3(0.6f, 0.1f, 1f)));
                }
            }

            looks.Add((new AvatarConfig { Cap = "cap_zycle", Helmet = "helmet_none", Glasses = "glasses_none" }, Sex.Male, new Vector3(0.7f, 0.15f, 1f)));
            looks.Add((new AvatarConfig { Cap = "cap_white", Helmet = "helmet_none", Hair = "hair_ponytail", Glasses = "glasses_none" }, Sex.Female, new Vector3(0.8f, 0.15f, -1f)));
            looks.Add((new AvatarConfig { Cap = "cap_kit", Jersey = "polder_teal", Glasses = "glasses_round" }, Sex.Male, new Vector3(0.7f, 0.1f, 1f)));
            looks.Add((new AvatarConfig { Cap = "cap_zycle", Helmet = "helmet_hairnet", Glasses = "glasses_round" }, Sex.Male, new Vector3(0.7f, 0.25f, 1f)));
            HeadSheet(rider, camera, looks, 5, Path.Combine(output, "heads-glasses-caps.png"));
        }

        private static void HeadSheet(Transform rider, Camera camera, System.Collections.Generic.List<(AvatarConfig Config, Sex Sex, Vector3 Direction)> looks, int columns, string path)
        {
            const int tile = 432;
            int rows = (looks.Count + columns - 1) / columns;
            var sheet = new Texture2D(tile * columns, tile * rows, TextureFormat.RGBA32, false);
            for (int i = 0; i < looks.Count; i++)
            {
                (AvatarConfig config, Sex sex, Vector3 direction) = looks[i];
                BodyMeasures body = BodyMeasures.For(sex, 1.75, BodyBuild.Athletic);
                ItemCatalog catalog = ItemCatalog.BuiltIn;
                GameObject copy = Dressed(rider, config.Helmet, body, Vector3.zero, KitLook.For(config, catalog), HeadLook.For(config, sex, catalog));
                Vector3 target = copy.transform.Find("Body/Head").position + new Vector3(0f, -0.02f, 0f);
                Vector3 from = target + (direction.normalized * 0.62f);
                camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from, Vector3.up));
                Texture2D picture = HelmetReview.Render(camera, tile, tile);
                sheet.SetPixels((i % columns) * tile, (rows - 1 - (i / columns)) * tile, tile, tile, picture.GetPixels());
                UnityEngine.Object.DestroyImmediate(picture);
                UnityEngine.Object.DestroyImmediate(copy);
            }

            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
        }

        /// <summary>The bikes: the frames bare and ridden, the sizes, the wheels and tyres, and close-ups.</summary>
        private static void Bikes(Transform rider, Camera camera, string output)
        {
            ItemCatalog catalog = ItemCatalog.BuiltIn;
            var frames = new System.Collections.Generic.List<CatalogItem>(catalog.Of(ItemCategory.Frame));
            BodyMeasures body = BodyMeasures.For(Sex.Male, 1.75, BodyBuild.Athletic);
            var side = new Vector3(1f, 0.1f, 0.06f);
            foreach (bool ridden in new[] { false, true })
            {
                var sheet = new Texture2D(Tile * 3, Tile * 2, TextureFormat.RGBA32, false);
                for (int i = 0; i < frames.Count && i < 6; i++)
                {
                    var config = new AvatarConfig { Frame = frames[i].Id, FrameColour = i % catalog.FrameColours.Count };
                    if (frames[i].Family == FrameFamily.TimeTrial)
                    {
                        config.Wheels = "wheels_disc";
                    }
                    else if (frames[i].Family == FrameFamily.Aero)
                    {
                        config.Wheels = "wheels_50";
                    }

                    GameObject copy = Dressed(rider, "helmet_road", body, Vector3.zero, bike: BikeLook.For(config, catalog, body.HeightM));
                    if (!ridden)
                    {
                        Strip(copy.transform);
                    }

                    Shoot(camera, sheet, i % 3, 1 - (i / 3), Tile, new Vector3(0f, ridden ? 0.8f : 0.55f, 0.08f), side, ridden ? 3.3f : 2.6f);
                    UnityEngine.Object.DestroyImmediate(copy);
                }

                Save(sheet, Path.Combine(output, ridden ? "bikes-ridden.png" : "bikes-bare.png"));
            }

            // The endurance frame in its five sizes under riders from 1.50 to 2.00 m, one behind the other.
            const float spacing = 2.3f;
            double[] heights = { 1.50, 1.66, 1.75, 1.82, 2.00 };
            var riders = new GameObject[heights.Length];
            for (int i = 0; i < heights.Length; i++)
            {
                BodyMeasures measures = BodyMeasures.For(i < 2 ? Sex.Female : Sex.Male, heights[i], BodyBuild.Athletic);
                riders[i] = Dressed(rider, "helmet_road", measures, new Vector3(0f, 0f, i * spacing), bike: BikeLook.For(AvatarConfig.Reference(), catalog, measures.HeightM));
            }

            float span = (heights.Length * spacing) + 0.4f;
            Vector3 target = new Vector3(0f, 0.85f, (heights.Length - 1) * spacing * 0.5f);
            float distance = (span / 3f * 0.5f) / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector3 from = target + new Vector3(distance, 0.4f, 0f);
            camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from, Vector3.up));
            Save(HelmetReview.Render(camera, Tile * 3, Tile), Path.Combine(output, "bikes-sizes.png"));
            foreach (GameObject copy in riders)
            {
                UnityEngine.Object.DestroyImmediate(copy);
            }

            // The wheel sets on the aero frame (top row) and the tyres (bottom row), the rear wheel from behind and to the side.
            string[] wheelSets = { "wheels_shallow", "wheels_50", "wheels_80", "wheels_disc" };
            (string Frame, string Tyre)[] tyres = { ("frame_aero", "tyre_slick25"), ("frame_endurance", "tyre_semi32"), ("frame_gravel", "tyre_gravel40"), ("frame_mtb", "tyre_knobby") };
            var wheelsSheet = new Texture2D(Tile * 4, Tile * 2, TextureFormat.RGBA32, false);
            for (int i = 0; i < 4; i++)
            {
                for (int row = 0; row < 2; row++)
                {
                    AvatarConfig config = row == 0
                        ? new AvatarConfig { Frame = "frame_aero", Wheels = wheelSets[i], FrameColour = 1 }
                        : new AvatarConfig { Frame = tyres[i].Frame, Tyres = tyres[i].Tyre, FrameColour = 3 + (i % 3) };
                    GameObject copy = Dressed(rider, "helmet_road", body, Vector3.zero, bike: BikeLook.For(config, catalog, body.HeightM));
                    Strip(copy.transform);
                    Transform wheel = copy.transform.Find(row == 0 ? "Bike/RearWheelPivot" : "Bike/FrontWheelPivot");
                    Shoot(camera, wheelsSheet, i, 1 - row, Tile, wheel.position + (row == 0 ? Vector3.zero : new Vector3(0f, 0.2f, 0.25f)), row == 0 ? new Vector3(1f, 0.15f, -0.35f) : new Vector3(0.7f, 0.25f, 1f), row == 0 ? 1.25f : 0.5f);
                    UnityEngine.Object.DestroyImmediate(copy);
                }
            }

            Save(wheelsSheet, Path.Combine(output, "bikes-wheels-tyres.png"));

            // Close-ups: the drop bar, the extensions, the flat bar, the drivetrain, the classic's front end, the saddle.
            (string Frame, string Part, Vector3 Offset, Vector3 Direction, float Distance)[] details =
            {
                ("frame_endurance", "Bike/HandR", new Vector3(-0.2f, -0.03f, -0.05f), new Vector3(0.7f, 0.5f, 1f), 0.75f),
                ("frame_tt", "Bike/HandR", new Vector3(-0.06f, -0.05f, -0.2f), new Vector3(0.8f, 0.55f, 0.6f), 0.85f),
                ("frame_mtb", "Bike/HandR", new Vector3(-0.3f, 0f, 0f), new Vector3(0.3f, 0.6f, 1f), 0.95f),
                ("frame_endurance", "Bike/CrankPivot", new Vector3(0.05f, 0f, -0.2f), new Vector3(1f, 0.25f, -0.1f), 0.95f),
                ("frame_classic", "Bike/FrontWheelPivot", new Vector3(0f, 0.36f, -0.08f), new Vector3(0.9f, 0.35f, 0.7f), 0.85f),
                ("frame_aero", "Bike/Saddle", new Vector3(0f, -0.15f, -0.05f), new Vector3(0.9f, 0.4f, -0.6f), 0.9f),
            };
            var detailSheet = new Texture2D(Tile * 3, Tile * 2, TextureFormat.RGBA32, false);
            for (int i = 0; i < details.Length; i++)
            {
                var config = new AvatarConfig { Frame = details[i].Frame, FrameColour = (i + 2) % catalog.FrameColours.Count };
                GameObject copy = Dressed(rider, "helmet_road", body, Vector3.zero, bike: BikeLook.For(config, catalog, body.HeightM));
                Strip(copy.transform);
                Shoot(camera, detailSheet, i % 3, 1 - (i / 3), Tile, copy.transform.Find(details[i].Part).position + details[i].Offset, details[i].Direction, details[i].Distance);
                UnityEngine.Object.DestroyImmediate(copy);
            }

            Save(detailSheet, Path.Combine(output, "bikes-details.png"));
        }

        /// <summary>Puts the rider away and leaves the bike: the body, the limbs and the skinned mesh are hidden.</summary>
        private static void Strip(Transform copy)
        {
            foreach (string part in new[] { "Body", "Limbs", "BodyMesh" })
            {
                Transform? t = copy.Find(part);
                if (t != null)
                {
                    t.gameObject.SetActive(false);
                }
            }
        }

        private static void Shoot(Camera camera, Texture2D sheet, int column, int row, int tile, Vector3 target, Vector3 direction, float distance)
        {
            Vector3 from = target + (direction.normalized * distance);
            camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from, Vector3.up));
            Texture2D picture = HelmetReview.Render(camera, tile, tile);
            sheet.SetPixels(column * tile, row * tile, tile, tile, picture.GetPixels());
            UnityEngine.Object.DestroyImmediate(picture);
        }

        private static void Save(Texture2D picture, string path)
        {
            picture.Apply();
            File.WriteAllBytes(path, picture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(picture);
        }

        /// <summary>A copy of the scene's rider, dressed in a helmet, a body, a kit, a head and a bike, its right foot just past the bottom going back.</summary>
        private static GameObject Dressed(Transform rider, string helmet, BodyMeasures body, Vector3 position, KitLook? kit = null, HeadLook? head = null, BikeLook? bike = null)
        {
            GameObject copy = UnityEngine.Object.Instantiate(rider.gameObject);
            copy.name = "Rider " + helmet + " " + body.Sex + " " + body.HeightM + " " + body.Build;
            copy.SetActive(true);
            copy.transform.SetPositionAndRotation(position, Quaternion.identity);
            copy.transform.localScale = Vector3.one;
            RiderDresser.Dress(copy.transform, "ZYCLE", helmet, body, kit, head, bike);
            DemoRiderAvatar avatar = copy.GetComponent<DemoRiderAvatar>();
            for (int i = 0; i < 40; i++)
            {
                avatar.SetMotion(8f, 90f, 0.5f / 40f * (195f / 180f));
            }

            return copy;
        }

        private static Material? MaterialOf(Transform root, string path)
        {
            Transform? target = root.Find(path);
            return target != null && target.TryGetComponent(out MeshRenderer renderer) ? renderer.sharedMaterial : null;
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
            return Path.Combine(root, "builds", "design", DateTime.Now.ToString("yyyyMMdd-HHmm") + "-riders");
        }
    }
}
