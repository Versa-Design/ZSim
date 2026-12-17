#nullable enable
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The background video behind Home: the menu loop played by a VideoPlayer into a
    /// RenderTexture shown by this RawImage under the menu. The wall logo and the RooDol
    /// must show, so the video plays at about 90 % opacity and the scrim is only a band behind the menu column on the
    /// right, fading in over its first <see cref="scrimRamp"/> units. The image and the scrim stay hidden until the first frame is
    /// ready, and for good if the clip cannot play (Home keeps its plain background).
    /// When Home goes the player stops and the RenderTexture is released.
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class HomeVideo : MonoBehaviour
    {
        [SerializeField] private VideoClip? clip;
        [SerializeField, Range(0f, 1f)] private float opacity = 0.9f;
        [SerializeField, Range(0f, 1f)] private float scrimAlpha = 0.8f;
        [Tooltip("The band's width from the right edge, canvas units (the 880 menu column, its 48 margin and the ramp).")]
        [SerializeField] private float scrimWidth = 1040f;
        [SerializeField] private float scrimRamp = 110f;
        [Tooltip("How far the menu column reaches in from the right edge, canvas units (its 48 margin and its 880 width).")]
        [SerializeField] private float menuReach = 928f;

        // The right end of the RooDoL sign on the wall (972; the ZYCLE logo ends at 834) and the RooDol's left end, on the
        // 1920 x 1080 frame (UiLayoutPlayModeTests.CheckBrandInView).
        private const float LogoRight = 972f;
        private const float RooDolLeft = 110f;

        private VideoPlayer? player;
        private RenderTexture? target;
        private RawImage? image;
        private RawImage? scrim;
        private Texture2D? scrimTexture;

        /// <summary>The number of HomeVideo render textures alive (tests: 0 once Home has gone).</summary>
        public static int LiveTextures { get; private set; }

        /// <summary>True while the video is playing.</summary>
        public bool IsPlaying => player != null && player.isPlaying;

        private void Awake()
        {
            image = GetComponent<RawImage>();
            image.enabled = false;
            image.raycastTarget = false;
        }

        private void LateUpdate()
        {
            Frame();
        }

        /// <summary>
        /// Pinned left, unless the screen is narrower than 16:9 and the wider menu column would reach the
        /// wall logos: then the picture slides left by the overlap (about 96 units at 16:10), never so far that the RooDol
        /// leaves the screen (at 4:3 the RooDoL sign stays partly under the column). The
        /// AspectRatioFitter keeps the picture covering the screen; the pivot says where the crop goes.
        /// </summary>
        public void Frame()
        {
            var rect = (RectTransform)transform;
            if (rect.parent is not RectTransform parent)
            {
                return;
            }

            Rect area = parent.rect;
            float scale = Mathf.Max(area.width / 1920f, area.height / 1080f);
            float excess = (1920f * scale) - area.width;
            float pivotX = 0f;
            if (excess > 0.5f)
            {
                float columnLeft = area.width - menuReach;
                float shift = Mathf.Clamp((LogoRight * scale) - columnLeft, 0f, Mathf.Min(excess, (RooDolLeft * scale) - 8f));
                pivotX = shift / excess;
            }

            if (Mathf.Abs(rect.pivot.x - pivotX) > 0.0001f)
            {
                rect.pivot = new Vector2(pivotX, rect.pivot.y);
            }
        }

        private void Start()
        {
            if (clip == null)
            {
                return;
            }

            AddScrim();
            target = new RenderTexture((int)clip.width, (int)clip.height, 0) { name = "HomeVideo" };
            target.Create();
            LiveTextures++;
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.VideoClip;
            player.clip = clip;
            player.isLooping = true;
            player.skipOnDrop = true;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = target;
            player.errorReceived += OnError;
            player.prepareCompleted += OnPrepared;
            player.Prepare();
        }

        private void OnPrepared(VideoPlayer source)
        {
            source.Play();
            if (image != null && target != null)
            {
                image.texture = target;
                image.color = new Color(1f, 1f, 1f, opacity);
                image.enabled = true;
            }

            if (scrim != null)
            {
                scrim.enabled = true;
            }
        }

        // A black band down the right of the frame, just above the video: clear, then scrimAlpha after scrimRamp units.
        private void AddScrim()
        {
            if (transform.parent is not RectTransform frame)
            {
                return;
            }

            scrimTexture = new Texture2D(64, 1, TextureFormat.RGBA32, false) { name = "HomeVideoScrim", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[64];
            for (int i = 0; i < pixels.Length; i++)
            {
                float t = Mathf.Clamp01(i / (pixels.Length - 1f) * scrimWidth / Mathf.Max(1f, scrimRamp));
                pixels[i] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(255f * scrimAlpha * Mathf.SmoothStep(0f, 1f, t)));
            }

            scrimTexture.SetPixels32(pixels);
            scrimTexture.Apply(false, true);
            var go = new GameObject("Scrim", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(frame, false);
            rect.SetSiblingIndex(transform.GetSiblingIndex() + 1);
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(1f, 0.5f);
            rect.offsetMin = new Vector2(-scrimWidth, 0f);
            rect.offsetMax = Vector2.zero;
            scrim = go.AddComponent<RawImage>();
            scrim.texture = scrimTexture;
            scrim.raycastTarget = false;
            scrim.enabled = false;
        }

        private void OnError(VideoPlayer source, string message)
        {
            ZSimRuntime.Log.Warning("App", "Home video cannot play (" + message + "); plain background");
            if (image != null)
            {
                image.enabled = false;
            }

            if (scrim != null)
            {
                scrim.enabled = false;
            }

            Release();
        }

        private void OnDestroy()
        {
            Release();
        }

        private void Release()
        {
            if (player != null)
            {
                player.errorReceived -= OnError;
                player.prepareCompleted -= OnPrepared;
                player.Stop();
                player.targetTexture = null;
            }

            if (target != null)
            {
                target.Release();
                Destroy(target);
                target = null;
                LiveTextures--;
            }

            if (scrimTexture != null)
            {
                Destroy(scrimTexture);
                scrimTexture = null;
            }
        }
    }
}
