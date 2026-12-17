#nullable enable
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Unity.Demo;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The loading screen between a menu and a ride (point 9): the brand's dark background
    /// with the red // motif, the Zycle mark (still), the ZYCLE wordmark, the route's name, world and
    /// map, and a Zycle-red bar. It appears the moment RIDE is pressed, stays across the scene change, follows the ride
    /// scene's asynchronous load and then the world build's steps (<see cref="DemoRideController"/> reports them), and fades
    /// when the ride is ready. Scripted runs do not use it.
    /// </summary>
    public sealed class LoadingScreen : MonoBehaviour
    {
        /// <summary>The share of the bar the scene load takes; the world build fills the rest.</summary>
        private const float SceneShare = 0.08f;
        private const float FadeS = 0.4f;
        /// <summary>The tips in strings.csv, loading.tip.01 to loading.tip.30.</summary>
        public const int TipCount = 30;
        private const float BarWidth = 760f;
        private static readonly Color Background = new Color32(0x0B, 0x0B, 0x0D, 0xFF);

        private CanvasGroup? group;
        private RectTransform? barFill;
        private float target;
        private float shown;
        private bool claimed;
        private bool finishing;

        /// <summary>The screen while it is up, else null.</summary>
        public static LoadingScreen? Current { get; private set; }

        /// <summary>Shows the screen for <paramref name="route"/> (null: the demo loop) and loads the ride scene behind it.</summary>
        public static void Begin(RouteDescriptor? route)
        {
            if (Current != null)
            {
                return;
            }

            Canvas canvas = UiRuntime.Canvas("ZSim Loading", 31000);
            DontDestroyOnLoad(canvas.gameObject);
            LoadingScreen screen = canvas.gameObject.AddComponent<LoadingScreen>();
            Current = screen;
            screen.Build(canvas.transform, route);
            screen.StartCoroutine(screen.Load());
        }

        /// <summary>The ride takes over the bar: it builds the world in steps and calls <see cref="Report"/> and <see cref="Finish"/>.</summary>
        public void Claim()
        {
            claimed = true;
        }

        /// <summary>The world build's share done, 0 to 1.</summary>
        public void Report(float built)
        {
            target = Mathf.Max(target, SceneShare + ((1f - SceneShare) * Mathf.Clamp01(built)));
        }

        /// <summary>The ride is ready: the bar fills and the screen fades.</summary>
        public void Finish()
        {
            if (finishing)
            {
                return;
            }

            finishing = true;
            target = 1f;
            StartCoroutine(FadeOut());
        }

        private IEnumerator Load()
        {
            // One frame on screen before the load starts, so the press shows at once.
            yield return null;
            AsyncOperation? load = SceneManager.LoadSceneAsync(AppFlow.DemoRideScene);
            if (load == null)
            {
                Finish();
                yield break;
            }

            while (!load.isDone)
            {
                target = Mathf.Max(target, SceneShare * Mathf.Clamp01(load.progress / 0.9f));
                yield return null;
            }

            // A ride that builds its world at once (not a road network world, or the split screen) does not claim the bar.
            yield return null;
            if (!claimed)
            {
                Finish();
            }
        }

        private IEnumerator FadeOut()
        {
            float left = 0.15f;
            while (left > 0f)
            {
                left -= Time.unscaledDeltaTime;
                yield return null;
            }

            float t = 0f;
            while (t < FadeS && group != null)
            {
                t += Time.unscaledDeltaTime;
                group.alpha = 1f - Mathf.Clamp01(t / FadeS);
                yield return null;
            }

            if (Current == this)
            {
                Current = null;
            }

            Destroy(gameObject);
        }

        private void Update()
        {
            shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 1.5f);
            if (barFill != null)
            {
                barFill.sizeDelta = new Vector2(BarWidth * shown, barFill.sizeDelta.y);
            }
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        /// <summary>Any other scene (back to a menu before the ride was ready) closes the screen at once.</summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != AppFlow.DemoRideScene)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        private void Build(Transform root, RouteDescriptor? route)
        {
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = true;
            var backGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            backGo.transform.SetParent(root, false);
            var back = (RectTransform)backGo.transform;
            back.anchorMin = Vector2.zero;
            back.anchorMax = Vector2.one;
            back.offsetMin = Vector2.zero;
            back.offsetMax = Vector2.zero;
            Image backImage = backGo.GetComponent<Image>();
            backImage.color = Background;
            backImage.raycastTarget = true;

            // The red // motif at the right edge.
            for (int i = 0; i < 2; i++)
            {
                Image slash = UiRuntime.Bar(root, "Slash" + i, new Color(UiRuntime.ZycleRed.r, UiRuntime.ZycleRed.g, UiRuntime.ZycleRed.b, 0.85f), UiRuntime.BottomRight, new Vector2(-300f + (i * 130f), -200f), new Vector2(64f, 1500f));
                slash.rectTransform.pivot = new Vector2(0.5f, 0f);
                slash.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -24f);
                slash.raycastTarget = false;
            }

            LoadingScreenArt? art = Resources.Load<LoadingScreenArt>(LoadingScreenArt.ResourceName);
            if (art != null && art.Wordmark != null)
            {
                float height = 52f;
                float width = height * art.Wordmark.rect.width / art.Wordmark.rect.height;
                Image wordmark = Picture(root, "Wordmark", art.Wordmark, UiRuntime.TopLeft, new Vector2(96f, -72f), new Vector2(width, height));
                UiRuntime.Text(root, "ZSim", "ZSIM", 30f, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(96f + width + 18f, -80f), new Vector2(160f, 40f));
                wordmark.raycastTarget = false;
            }

            if (art != null && art.Mark != null)
            {
                // Still: the screen runs at a few frames a second while the world builds, and the bar shows the progress.
                Image picture = Picture(root, "Mark", art.Mark, new Vector2(0f, 0.5f), new Vector2(156f, 190f), new Vector2(120f, 120f));
                picture.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                picture.rectTransform.anchoredPosition = new Vector2(156f, 190f);
            }

            string name = route != null ? Loc.Text(route.Name) : Loc.Text("Coast Loop (demo)");
            TMP_Text title = UiRuntime.Text(root, "RouteName", name, 64f, Color.white, FontStyles.Bold, TextAlignmentOptions.BottomLeft, new Vector2(0f, 0.5f), new Vector2(96f, 70f), new Vector2(900f, 90f));
            title.enableAutoSizing = true;
            title.fontSizeMin = 36f;
            title.fontSizeMax = 64f;
            title.overflowMode = TextOverflowModes.Ellipsis;
            string world = route != null ? AppRoutes.Label(route.Category) : string.Empty;
            UiRuntime.Text(root, "World", world, 26f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, new Vector2(0f, 0.5f), new Vector2(96f, 0f), new Vector2(900f, 40f));
            UiRuntime.Text(root, "Status", Loc.T("loading.status"), 20f, UiRuntime.TextFaint, FontStyles.Normal, TextAlignmentOptions.BottomLeft, new Vector2(0f, 0.5f), new Vector2(96f, -150f), new Vector2(BarWidth, 30f));

            Image barBack = UiRuntime.Bar(root, "BarBack", new Color(1f, 1f, 1f, 0.12f), new Vector2(0f, 0.5f), new Vector2(96f, -170f), new Vector2(BarWidth, 8f));
            barBack.raycastTarget = false;
            Image fill = UiRuntime.Bar(root, "BarFill", UiRuntime.ZycleRed, new Vector2(0f, 0.5f), new Vector2(96f, -170f), new Vector2(0f, 8f));
            fill.raycastTarget = false;
            barFill = fill.rectTransform;

            // One tip about the app under the bar, a different one each time.
            UiRuntime.Text(root, "TipLabel", Loc.T("loading.tip"), UiType.Label, UiRuntime.ZycleRed, FontStyles.Bold, TextAlignmentOptions.TopLeft, new Vector2(0f, 0.5f), new Vector2(96f, -204f), new Vector2(300f, 26f));
            TMP_Text tip = UiRuntime.Text(root, "Tip", Loc.T(TipKey(new System.Random().Next(TipCount))), 22f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, new Vector2(0f, 0.5f), new Vector2(96f, -262f), new Vector2(900f, 64f), true); // centred: 64 high under the label
            tip.enableAutoSizing = true;
            tip.fontSizeMin = 16f;
            tip.fontSizeMax = 22f;

            RouteTrack? track = route != null ? AppRoutes.Load(route) : null;
            if (track != null)
            {
                var size = new Vector2(700f, 520f);
                // The roads off the route reach past the route's frame: clipped with room to spare, not at its edge.
                RectTransform clip = UiRuntime.Empty(root, "MapClip", new Vector2(1f, 0.5f), new Vector2(-150f, 0f), new Vector2(760f, 880f));
                clip.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(60, 90);
                RectTransform map = UiRuntime.Empty(clip, "Map", UiRuntime.Middle, Vector2.zero, size);
                MinimapLines roads = Layer(map, "Roads");
                MinimapLines line = Layer(map, "Route");
                MinimapLines marks = Layer(map, "Marks");
                RouteGraphics.DrawMap(track, size, 12f, roads, line, marks);
            }
        }

        /// <summary>The strings.csv key of tip <paramref name="index"/> (0 to <see cref="TipCount"/> − 1).</summary>
        public static string TipKey(int index)
        {
            return "loading.tip." + (index + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static Image Picture(Transform parent, string name, Sprite sprite, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = UiRuntime.Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static MinimapLines Layer(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(MinimapLines));
            go.transform.SetParent(parent, false);
            MinimapLines lines = go.GetComponent<MinimapLines>();
            lines.raycastTarget = false;
            return lines;
        }
    }
}
