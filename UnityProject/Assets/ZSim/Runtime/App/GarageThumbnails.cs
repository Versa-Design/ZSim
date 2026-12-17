#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;
using ZSim.Unity.Avatars;
using ZSim.Unity.Demo;
using ZSim.Unity.World;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The Garage's tile pictures: the real item, drawn by a second camera on a second copy of the rider
    /// that stands far below the studio. A tab's pictures are drawn the first time it opens, a few per frame, and kept
    /// while the Garage is open; they are drawn again only when something they show changes (the frame colour for the
    /// bikes, the hair colour for the hair, the body or the rest of the kit for the kit). Kit and head items are worn by
    /// the rider without the bike (head items but helmets without a helmet), bikes, wheels and tyres are shown without the
    /// rider. Each picture is its own small texture (drawn at twice its size with MSAA, then halved).
    /// </summary>
    public sealed class GarageThumbnails : MonoBehaviour
    {
        /// <summary>Picture size in pixels (twice the tile's 152 × 56 picture at 1920 × 1080).</summary>
        public const int Width = 304;
        public const int Height = 112;
        private const float FieldOfView = 20f;
        private static readonly Vector3 RigPosition = new Vector3(0f, -200f, 0f);
        private static readonly Color Background = new Color(0.2f, 0.21f, 0.235f, 1f);

        private readonly Dictionary<ItemCategory, Sheet> sheets = new Dictionary<ItemCategory, Sheet>();
        private readonly Queue<(Sheet Sheet, CatalogItem Item)> queue = new Queue<(Sheet, CatalogItem)>();
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly Stopwatch clock = new Stopwatch();

        private Transform? rig;
        private Transform? rider;
        private DemoRiderAvatar? avatar;
        private (Sheet Sheet, CatalogItem Item)? dressed;
        private Camera? shotCamera;
        private Light? shotLight;

        /// <summary>Pictures still to draw.</summary>
        public int Pending => queue.Count + (dressed.HasValue ? 1 : 0);

        /// <summary>Raised after a frame that drew pictures (the screen puts them in its tiles).</summary>
        public event System.Action? Drawn;

        /// <summary>Milliseconds spent drawing each tab's pictures last time, and over how many frames (for the log and the tests).</summary>
        public IReadOnlyDictionary<ItemCategory, (double Ms, int Frames, int Count)> Timings => timings;

        private readonly Dictionary<ItemCategory, (double Ms, int Frames, int Count)> timings = new Dictionary<ItemCategory, (double, int, int)>();

        /// <summary>Makes the rig from the scene's rider template (the one the turntable copies).</summary>
        public void Init(Transform template)
        {
            rig = new GameObject("ThumbnailRig").transform;
            rig.position = RigPosition;
            GameObject copy = Instantiate(template.gameObject, rig);
            copy.name = "ThumbnailRider";
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one;
            copy.SetActive(true);
            rider = copy.transform;
            copy.TryGetComponent(out avatar);

            var cameraObject = new GameObject("ThumbnailCamera");
            cameraObject.transform.SetParent(rig, false);
            shotCamera = cameraObject.AddComponent<Camera>();
            shotCamera.enabled = false;
            shotCamera.clearFlags = CameraClearFlags.SolidColor;
            shotCamera.backgroundColor = Background;
            shotCamera.fieldOfView = FieldOfView;
            shotCamera.nearClipPlane = 0.05f;
            shotCamera.farClipPlane = 12f;
            shotCamera.allowHDR = false;
            shotCamera.allowMSAA = true;
            shotCamera.aspect = (float)Width / Height;
            // URP gives the camera its defaults: no post-processing, shadows on.

            // A soft light from beside the camera, on only while a picture is drawn (the studio's key light comes from
            // behind the rider for a front view).
            var lightObject = new GameObject("ThumbnailLight");
            lightObject.transform.SetParent(rig, false);
            shotLight = lightObject.AddComponent<Light>();
            shotLight.type = LightType.Directional;
            shotLight.color = new Color(1f, 0.97f, 0.93f);
            shotLight.intensity = 0.9f;
            shotLight.shadows = LightShadows.None;
            shotLight.enabled = false;
        }

        /// <summary>
        /// Asks for the pictures of a tab's items as worn with this preset and profile. Nothing happens when they are drawn
        /// or being drawn for the same look; otherwise the tab's pictures are drawn again, in the list's order.
        /// </summary>
        public void Prepare(ItemCategory category, IReadOnlyList<CatalogItem> items, AvatarConfig config, RiderProfile profile)
        {
            if (rider == null)
            {
                return;
            }

            string key = ContextKey(category, config, profile);
            if (sheets.TryGetValue(category, out Sheet? sheet) && sheet.Key == key)
            {
                return;
            }

            if (sheet == null)
            {
                sheet = new Sheet(category);
                sheets[category] = sheet;
            }

            sheet.Key = key;
            sheet.Config = config.Copy();
            sheet.Profile = profile;
            sheet.Ms = 0.0;
            sheet.Frames = 0;
            sheet.Count = 0;

            // Drop what was queued for an older look of this tab; the pictures it drew stay until replaced.
            if (dressed.HasValue && dressed.Value.Sheet == sheet)
            {
                dressed = null;
            }

            int count = queue.Count;
            for (int i = 0; i < count; i++)
            {
                (Sheet Sheet, CatalogItem Item) next = queue.Dequeue();
                if (next.Sheet != sheet)
                {
                    queue.Enqueue(next);
                }
            }

            foreach (CatalogItem item in items)
            {
                queue.Enqueue((sheet, item));
            }
        }

        /// <summary>The picture of an item, or null while it is not drawn yet.</summary>
        public Texture? Picture(ItemCategory category, string id)
        {
            return sheets.TryGetValue(category, out Sheet? sheet) && sheet.Pictures.TryGetValue(id, out RenderTexture? texture) ? texture : null;
        }

        private void Update()
        {
            if (rider == null || shotCamera == null || (queue.Count == 0 && !dressed.HasValue))
            {
                return;
            }

            // One picture a frame: the rider dressed at the end of the last frame is drawn now (Unity hands a renderer's
            // new mesh, material or visibility to a render only after the frame ends), then the next item is dressed.
            bool drew = false;
            if (dressed.HasValue)
            {
                (Sheet sheet, CatalogItem item) = dressed.Value;
                dressed = null;
                clock.Restart();
                Draw(sheet, item, ShotFor(sheet.Category));
                sheet.Ms += clock.Elapsed.TotalMilliseconds;
                sheet.Count++;
                sheet.Frames++;
                drew = true;
                if (!HasMore(sheet))
                {
                    timings[sheet.Category] = (sheet.Ms, sheet.Frames, sheet.Count);
                    ZSimRuntime.Log.Info("App", "garage pictures " + sheet.Category + ": " + sheet.Count + " in " + sheet.Ms.ToString("0.0") + " ms over " + sheet.Frames + " frames");
                }
            }

            if (queue.Count > 0)
            {
                (Sheet sheet, CatalogItem item) = queue.Dequeue();
                clock.Restart();
                Dress(sheet.Config!.Copy(), sheet.Profile!, sheet.Category, item.Id);
                sheet.Ms += clock.Elapsed.TotalMilliseconds;
                dressed = (sheet, item);
            }

            if (drew)
            {
                Drawn?.Invoke();
            }
        }

        private bool HasMore(Sheet sheet)
        {
            foreach ((Sheet Sheet, CatalogItem Item) next in queue)
            {
                if (next.Sheet == sheet)
                {
                    return true;
                }
            }

            return false;
        }

        private void Draw(Sheet sheet, CatalogItem item, Shot shot)
        {
            Aim(shot);

            var large = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width * 2, Height * 2, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
            shotLight!.enabled = true;
            var request = new RenderPipeline.StandardRequest { destination = large };
            if (RenderPipeline.SupportsRenderRequest(shotCamera!, request))
            {
                RenderPipeline.SubmitRenderRequest(shotCamera!, request);
            }
            else
            {
                shotCamera!.targetTexture = large;
                shotCamera.Render();
                shotCamera.targetTexture = null;
            }

            shotLight.enabled = false;
            if (!sheet.Pictures.TryGetValue(item.Id, out RenderTexture? picture))
            {
                picture = new RenderTexture(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 0) { sRGB = true });
                picture.name = "Garage " + item.Id;
                sheet.Pictures[item.Id] = picture;
            }

            Graphics.Blit(large, picture);
            RenderTexture.ReleaseTemporary(large);
        }

        /// <summary>What a picture looks at: a point, the height around it to fit, and the side it is seen from (rider space).</summary>
        private readonly struct Shot
        {
            public Shot(Vector3 target, float size, Vector3 from)
            {
                Target = target;
                Size = size;
                From = from;
            }

            public Vector3 Target { get; }

            public float Size { get; }

            public Vector3 From { get; }
        }

        /// <summary>Dresses the rig for one item of a tab and hides what the picture leaves out.</summary>
        private void Dress(AvatarConfig config, RiderProfile profile, ItemCategory category, string id)
        {
            Restore();
            ItemCatalog catalog = Garages.Catalog;
            GarageScreen.Assign(config, category, id);
            switch (category)
            {
                case ItemCategory.Glasses:
                case ItemCategory.Cap:
                case ItemCategory.Hair:
                case ItemCategory.Face:
                    config.Helmet = "helmet_none";
                    break;
                case ItemCategory.Wheels:
                case ItemCategory.Tyres:
                    config.Frame = FrameFor(config, category, id, catalog);
                    break;
            }

            config = config.Normalised(catalog);
            BodyMeasures body = BodyMeasures.For(profile, config);
            KitLook kit = KitLook.For(config, catalog);
            HeadLook head = HeadLook.For(config, body.Sex, catalog);
            BikeLook bikeLook = BikeLook.For(config, catalog, body.HeightM);
            if (!rider!.TryGetComponent(out RiderKit wearer))
            {
                RiderDresser.Dress(rider, "ZYCLE", config.Helmet, body, kit, head, bikeLook);
            }
            else
            {
                // Dressed already: change what is worn the way the NPC pool does (Dress itself leaves a dressed rider alone).
                wearer.Wear(RiderKit.Look.From(kit, head));
                Transform? bodyTransform = rider.Find("Body");
                Transform? helmetTransform = bodyTransform != null ? bodyTransform.Find("Helmet") : null;
                Transform? headTransform = bodyTransform != null ? bodyTransform.Find("Head") : null;
                if (helmetTransform != null)
                {
                    RiderDresser.WearHelmet(helmetTransform, config.Helmet, 0);
                }

                if (headTransform != null)
                {
                    RiderDresser.WearHead(headTransform, head);
                }

                BikeBuilder.Wear(rider, bikeLook);
                RiderBody.Apply(rider, body);
            }

            avatar?.PoseAt(90f);

            bool bikeOnly = category == ItemCategory.Frame || category == ItemCategory.Wheels || category == ItemCategory.Tyres;
            Transform? bike = rider!.Find("Bike");
            hidden.Clear();
            foreach (Renderer renderer in rider.GetComponentsInChildren<Renderer>(false))
            {
                bool onBike = bike != null && renderer.transform.IsChildOf(bike);
                if (renderer.enabled && onBike != bikeOnly)
                {
                    renderer.enabled = false;
                    hidden.Add(renderer);
                }
            }
        }

        /// <summary>
        /// Where a tab's pictures look, from the rider as it stands when the picture is drawn (the avatar may move its
        /// transforms between the frame it is dressed in and the next).
        /// </summary>
        private Shot ShotFor(ItemCategory category)
        {
            Vector3 side = new Vector3(1f, 0.12f, 0.05f);
            Vector3 front = new Vector3(0.55f, 0.2f, 1f);
            switch (category)
            {
                case ItemCategory.Jersey:
                {
                    Vector3 shoulders = (Point("ShoulderL", 1.3f) + Point("ShoulderR", 1.3f)) * 0.5f;
                    return new Shot(Vector3.Lerp(shoulders, Point("Pelvis", 0.95f), 0.3f), 0.72f, new Vector3(0.75f, 0.3f, 1f));
                }

                case ItemCategory.Bib:
                    return new Shot(Vector3.Lerp(Point("Pelvis", 0.95f), Point("ShoeR", 0.15f), 0.35f), 0.9f, new Vector3(1f, 0.2f, 0.35f));
                case ItemCategory.Socks:
                    return new Shot(Point("ShoeR", 0.15f) + (Vector3.up * 0.12f), 0.42f, new Vector3(1f, 0.15f, 0.25f));
                case ItemCategory.Shoes:
                    return new Shot(Point("ShoeR", 0.15f), 0.26f, new Vector3(1f, 0.35f, 0.3f));
                case ItemCategory.Gloves:
                {
                    Transform? grip = rider!.Find("Bike/HandR");
                    return new Shot((grip != null ? grip.position : Point("GloveR", 1.0f)) + (Vector3.left * 0.18f), 0.46f, new Vector3(0.8f, 0.6f, 0.6f));
                }
                case ItemCategory.Helmet:
                    return new Shot(Point("Head", 1.4f) + (Vector3.up * 0.05f), 0.46f, new Vector3(0.9f, 0.35f, 0.7f));
                case ItemCategory.Glasses:
                case ItemCategory.Face:
                    return new Shot(Point("Head", 1.4f) + (Vector3.up * 0.03f), 0.36f, front);
                case ItemCategory.Cap:
                case ItemCategory.Hair:
                    return new Shot(Point("Head", 1.4f) + (Vector3.up * 0.05f), 0.42f, new Vector3(0.9f, 0.3f, 0.45f));
                case ItemCategory.Wheels:
                    return new Shot(Point("RearWheelPivot", 0.35f), 0.95f, side);
                case ItemCategory.Tyres:
                {
                    Vector3 hub = Point("RearWheelPivot", 0.35f);
                    float radius = Mathf.Max(0.2f, hub.y - rider!.position.y);
                    return new Shot(hub + (Vector3.down * radius * 0.93f), 0.19f, new Vector3(1f, 0.05f, -0.25f));
                }

                default:
                {
                    Bounds bounds = VisibleBounds();
                    float size = Mathf.Max(bounds.size.y, bounds.size.z / shotCamera!.aspect) * 1.08f;
                    return new Shot(bounds.center, size, side);
                }
            }
        }

        /// <summary>The frame a wheel or tyre is shown on: the preset's when it takes it, otherwise the first that does.</summary>
        private static string FrameFor(AvatarConfig config, ItemCategory category, string id, ItemCatalog catalog)
        {
            CatalogItem? current = catalog.Find(config.Frame, ItemCategory.Frame);
            if (current != null && Takes(current, category, id))
            {
                return current.Id;
            }

            foreach (CatalogItem frame in catalog.Of(ItemCategory.Frame))
            {
                if (Takes(frame, category, id))
                {
                    return frame.Id;
                }
            }

            return config.Frame;
        }

        private static bool Takes(CatalogItem frame, ItemCategory category, string id)
        {
            IReadOnlyList<string> allowed = category == ItemCategory.Wheels ? frame.AllowedWheels : frame.AllowedTyres;
            for (int i = 0; i < allowed.Count; i++)
            {
                if (allowed[i] == id)
                {
                    return true;
                }
            }

            return false;
        }

        private void Aim(Shot shot)
        {
            Transform t = shotCamera!.transform;
            Vector3 from = shot.From.normalized;
            float distance = (shot.Size * 0.5f) / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            t.position = shot.Target + (from * distance);
            t.rotation = Quaternion.LookRotation(shot.Target - t.position, Vector3.up);
            shotLight!.transform.rotation = Quaternion.LookRotation(-(from + (Vector3.up * 0.8f) + (Vector3.Cross(Vector3.up, from) * 0.4f)).normalized, Vector3.up);
        }

        private Vector3 Point(string name, float fallbackHeight)
        {
            foreach (Transform t in rider!.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t.position;
                }
            }

            return rider.position + (Vector3.up * fallbackHeight);
        }

        private Bounds VisibleBounds()
        {
            bool any = false;
            var bounds = new Bounds(rider!.position + (Vector3.up * 0.5f), Vector3.one);
            foreach (Renderer renderer in rider.GetComponentsInChildren<Renderer>(false))
            {
                if (!renderer.enabled)
                {
                    continue;
                }

                if (!any)
                {
                    bounds = renderer.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return bounds;
        }

        private void Restore()
        {
            foreach (Renderer renderer in hidden)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }

            hidden.Clear();
        }

        /// <summary>What the pictures of a tab depend on besides their own item.</summary>
        private static string ContextKey(ItemCategory category, AvatarConfig config, RiderProfile profile)
        {
            AvatarConfig c = config.Copy();
            c.Name = null;
            GarageScreen.Assign(c, category, string.Empty);
            bool bike = category == ItemCategory.Frame || category == ItemCategory.Wheels || category == ItemCategory.Tyres;
            if (bike)
            {
                return category + "|" + c.Frame + "|" + c.FrameColour + "|" + c.Wheels + "|" + c.Tyres + "|" + c.Bottles + "|" + profile.HeightCm;
            }

            return category + "|" + profile.Sex + "|" + profile.HeightCm + "|" + profile.WeightKg.ToString("0.0") + "|" + c.Build + "|" + c.SkinTone + "|" + c.Hair + "|" + c.HairColour + "|" + c.Face
                + "|" + c.Helmet + "|" + c.Glasses + "|" + c.Cap + "|" + c.Jersey + "|" + c.Bib + "|" + c.Socks + "|" + c.Shoes + "|" + c.Gloves;
        }

        private void OnDestroy()
        {
            foreach (Sheet sheet in sheets.Values)
            {
                foreach (RenderTexture texture in sheet.Pictures.Values)
                {
                    if (texture != null)
                    {
                        texture.Release();
                        Destroy(texture);
                    }
                }
            }

            sheets.Clear();
            queue.Clear();
            if (rig != null)
            {
                Destroy(rig.gameObject);
            }
        }

        private sealed class Sheet
        {
            public Sheet(ItemCategory category)
            {
                Category = category;
            }

            public ItemCategory Category { get; }

            public string Key { get; set; } = string.Empty;

            public AvatarConfig? Config { get; set; }

            public RiderProfile? Profile { get; set; }

            public double Ms { get; set; }

            public int Frames { get; set; }

            public int Count { get; set; }

            public Dictionary<string, RenderTexture> Pictures { get; } = new Dictionary<string, RenderTexture>();
        }
    }
}
