#nullable enable
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using ZSim.Unity.App;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// uGUI + TextMeshPro building blocks shared by the scene builders: the design tokens as
    /// colours, the generated sprites (glass 9-slice, solid rounded square, outline, chainring icon) saved once under
    /// Assets/ZSim/Demo/Textures and reused by every scene, and helpers for rects, text, bars and buttons on the
    /// 1920×1080 reference canvas. TMP's default font stands in for the brand fonts.
    /// </summary>
    public static class UiBuilder
    {
        public const string TexturesFolder = "Assets/ZSim/Demo/Textures";

        // The ZYCLE identity: Negro ZYCLE, neutral near-blacks, Rojo ZYCLE as the accent.
        public static readonly Color Bg0 = new Color32(0x0A, 0x0A, 0x0A, 0xFF);
        public static readonly Color Bg1 = new Color32(0x11, 0x11, 0x11, 0xFF);
        public static readonly Color Bg2 = new Color32(0x1A, 0x1A, 0x1A, 0xFF);
        public static readonly Color GreyDark = new Color32(0x3A, 0x3A, 0x3A, 0xFF);
        public static readonly Color Line = new Color(1f, 1f, 1f, 0.12f);
        public static readonly Color LineStrong = new Color(1f, 1f, 1f, 0.24f);
        public static readonly Color TextMain = Color.white;
        public static readonly Color TextDim = new Color(1f, 1f, 1f, 0.72f);
        public static readonly Color TextFaint = new Color(1f, 1f, 1f, 0.48f);
        public static readonly Color Ink = new Color32(0x0A, 0x0A, 0x0A, 0xFF);
        public static readonly Color ZycleRed = ZSim.Unity.App.UiRuntime.ZycleRed;
        public static readonly Color RedHover = new Color32(0xF0, 0x26, 0x2F, 0xFF);
        public static readonly Color RedPress = new Color32(0xB8, 0x05, 0x0F, 0xFF);
        public static readonly Color RedTint = new Color32(0xE3, 0x06, 0x13, 0x29);
        public static readonly Color Ok = new Color32(0x22, 0xC5, 0x5E, 0xFF);
        public static readonly Color Warn = new Color32(0xEA, 0xB3, 0x08, 0xFF);
        public static readonly Color Hover = new Color(1f, 1f, 1f, 0.05f);
        public static readonly Color Press = new Color(1f, 1f, 1f, 0.09f);

        public static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        public static readonly Vector2 TopRight = new Vector2(1f, 1f);
        public static readonly Vector2 TopCentre = new Vector2(0.5f, 1f);
        public static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        public static readonly Vector2 BottomRight = new Vector2(1f, 0f);
        public static readonly Vector2 BottomCentre = new Vector2(0.5f, 0f);
        public static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);

        /// <summary>A screen-space overlay canvas scaled from 1920×1080, with an event system on the Input System, and optionally a solid full-screen background.</summary>
        public static Canvas Canvas(string name, Color? background)
        {
            var canvasObject = new GameObject(name);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();
            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<InputSystemUIInputModule>();
            eventSystem.AddComponent<ZSim.Unity.App.ScriptedInputGuard>();
            if (background.HasValue)
            {
                var back = new GameObject("Background", typeof(RectTransform));
                back.transform.SetParent(canvasObject.transform, false);
                var rect = (RectTransform)back.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                Image image = back.AddComponent<Image>();
                image.color = background.Value;
                image.raycastTarget = false;
            }

            return canvas;
        }

        public static Sprite Glass()
        {
            return GlassSprite("Glass", 0.55f, false, 0.12f);
        }

        public static Sprite Solid()
        {
            return GlassSprite("GlassSolid", 1f, true, 0f);
        }

        public static Sprite Outline()
        {
            return GlassSprite("GlassOutline", 0f, true, 0.3f);
        }

        /// <summary>The solid sprite with the identity's 45-degree cut at the top left, tinted red for the main CTA.</summary>
        public static Sprite Chamfer()
        {
            return LineIcons.Get("chamfer");
        }

        public static Sprite Chainring()
        {
            return ChainringSprite();
        }

        public static RectTransform Empty(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>A rect pinned to the top and bottom of its parent (it shrinks on short screens), of fixed width, placed from the left or the right edge.</summary>
        public static RectTransform Column(Transform parent, string name, bool fromRight, float edgeOffset, float top, float bottom, float width)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            float ax = fromRight ? 1f : 0f;
            rect.anchorMin = new Vector2(ax, 0f);
            rect.anchorMax = new Vector2(ax, 1f);
            rect.pivot = new Vector2(ax, 1f);
            rect.anchoredPosition = new Vector2(fromRight ? -edgeOffset : edgeOffset, -top);
            rect.sizeDelta = new Vector2(width, -(top + bottom));
            return rect;
        }

        public static RectTransform GlassColumn(Transform parent, string name, Sprite sprite, Color tint, bool fromRight, float edgeOffset, float top, float bottom, float width)
        {
            RectTransform rect = Column(parent, name, fromRight, edgeOffset, top, bottom, width);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = tint;
            image.raycastTarget = false;
            return rect;
        }

        /// <summary>A text pinned to the top and bottom of its parent, of fixed width, from the left edge.</summary>
        public static TMP_Text TextColumn(Transform parent, string name, string text, float size, Color color, float left, float top, float bottom, float width)
        {
            RectTransform rect = Column(parent, name, false, left, top, bottom, width);
            TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = TMP_Settings.defaultFontAsset;
            SetText(tmp, text);
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.richText = true;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>
        /// Sets a baked text: a <see cref="LocalizationSetup.K"/> label becomes its English text plus a
        /// <see cref="ZSim.Unity.App.LocalizedLabel"/> that switches it to the app language at load; anything else is literal.
        /// </summary>
        public static void SetText(TMP_Text tmp, string text)
        {
            if (LocalizationSetup.TryKey(text, out string key))
            {
                tmp.text = LocalizationSetup.English(key);
                ZSim.Unity.App.LocalizedLabel label = tmp.GetComponent<ZSim.Unity.App.LocalizedLabel>() ?? tmp.gameObject.AddComponent<ZSim.Unity.App.LocalizedLabel>();
                label.Key = key;
            }
            else
            {
                tmp.text = text;
            }
        }

        /// <summary>A rect that stretches over its parent, inset by a margin.</summary>
        public static RectTransform Fill(Transform parent, string name, float margin)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(margin, margin);
            rect.offsetMax = new Vector2(-margin, -margin);
            return rect;
        }

        public static RectTransform Glass(Transform parent, string name, Sprite sprite, Color tint, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = tint;
            image.raycastTarget = false;
            return rect;
        }

        public static RectTransform Icon(Transform parent, string name, Sprite sprite, Color tint, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.color = tint;
            image.raycastTarget = false;
            return rect;
        }

        public static Image Bar(Transform parent, string name, Color color, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static TMP_Text Text(Transform parent, string name, string text, float size, Color color, FontStyles style, TextAlignmentOptions alignment, Vector2 anchor, Vector2 position, Vector2 rectSize, bool wrap = false)
        {
            RectTransform rect = Empty(parent, name, anchor, position, rectSize);
            TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = TMP_Settings.defaultFontAsset;
            SetText(tmp, text);
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.richText = true;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>
        /// A button on a sliced sprite: the image carries the tint, the colour block the hover, press and keyboard
        /// focus states, and a centred label sits on top. The button's target graphic is the image.
        /// </summary>
        public static Button Button(Transform parent, string name, string label, float fontSize, Sprite sprite, Color tint, Color labelColor, Vector2 anchor, Vector2 position, Vector2 size, FontStyles style = FontStyles.Bold)
        {
            RectTransform rect = Glass(parent, name, sprite, tint, anchor, position, size);
            Image image = rect.GetComponent<Image>();
            image.raycastTarget = true;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            Colours(button, Color.white, new Color(1.2f, 1.2f, 1.2f), new Color(0.75f, 0.75f, 0.75f), new Color(1.2f, 1.2f, 1.2f));
            Text(rect, "Label", label, fontSize, labelColor, style, TextAlignmentOptions.Center, Middle, Vector2.zero, size);
            return button;
        }

        public static Button Primary(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = UiType.Action)
        {
            Button button = Button(parent, name, label, fontSize, Solid(), ZycleRed, Color.white, anchor, position, size);
            Colours(button, Color.white, new Color(1.1f, 1.1f, 1.1f), new Color(0.8f, 0.8f, 0.8f), new Color(1.15f, 1.15f, 1.15f));
            return button;
        }

        /// <summary>
        /// The screen's main call to action: a red <see cref="Primary"/> with the chamfer, cut at half its height. The manual
        /// allows two or three chamfered elements per screen, so one CTA each.
        /// </summary>
        public static Button Cta(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = UiType.Action)
        {
            Button button = Primary(parent, name, label, anchor, position, size, fontSize);
            Chamfered(button.GetComponent<Image>(), size.y);
            return button;
        }

        /// <summary>Gives an image the chamfer sprite, its cut a share of <paramref name="height"/> (the sprite's cut is 32 px of 64).</summary>
        public static void Chamfered(Image image, float height, float cutShare = 0.5f)
        {
            image.sprite = Chamfer();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 32f / Mathf.Max(1f, height * cutShare);
        }

        public static Button Secondary(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = UiType.Label)
        {
            Button button = Button(parent, name, label, fontSize, Outline(), Color.white, Color.white, anchor, position, size);
            Colours(button, Color.white, new Color(1.5f, 1.5f, 1.5f), ZycleRed, new Color(1.6f, 1.6f, 1.6f));
            return button;
        }

        public static void Colours(Button button, Color normal, Color highlighted, Color pressed, Color selected)
        {
            ColorBlock colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = highlighted;
            colors.pressedColor = pressed;
            colors.selectedColor = selected;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
        }

        /// <summary>A small square tag with text: solid in a colour (tinted sprite) or outlined.</summary>
        public static TMP_Text Pill(Transform parent, string name, string text, bool solid, Color colour, Color textColour, float fontSize, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Glass(parent, name, solid ? Solid() : Outline(), colour, anchor, position, size);
            return Text(rect, "Text", text, fontSize, textColour, FontStyles.Bold, TextAlignmentOptions.Center, Middle, Vector2.zero, size);
        }

        /// <summary>
        /// A 64 px square with a 9-slice sprite and square corners (the 16 px radius is gone):
        /// translucent black with a 1 px white border for glass, opaque white to tint for chips and badges, or just the
        /// border for outlines. A sprite left from the rounded version is drawn again.
        /// </summary>
        public static Sprite GlassSprite(string name, float fillAlpha, bool whiteFill, float borderAlpha)
        {
            const int size = 64;
            const float radius = 0f;
            const float slice = 2f;
            Sprite? existing = LoadSprite(name);
            if (existing != null && Mathf.Approximately(existing.border.x, slice))
            {
                return existing;
            }

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedRectDistance(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f, size * 0.5f, size * 0.5f, radius);
                    float coverage = Mathf.Clamp01(0.5f - d);
                    float inner = Mathf.Clamp01(0.5f - (d + 1f));
                    float fillA = fillAlpha * coverage;
                    float fillC = whiteFill ? 1f : 0f;
                    float lineA = borderAlpha * (coverage - inner);
                    float outA = lineA + fillA * (1f - lineA);
                    float outC = outA > 0f ? (lineA + fillC * fillA * (1f - lineA)) / outA : 0f;
                    pixels[y * size + x] = new Color(outC, outC, outC, outA);
                }
            }

            return SpriteAsset(name, size, pixels, new Vector4(slice, slice, slice, slice));
        }

        /// <summary>A 96 px chainring icon: a ring with 22 teeth, white on transparent.</summary>
        public static Sprite ChainringSprite()
        {
            const int size = 96;
            Sprite? existing = LoadSprite("ChainringIcon");
            if (existing != null)
            {
                return existing;
            }

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - size * 0.5f;
                    float py = y + 0.5f - size * 0.5f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    float ring = Mathf.Clamp01(Mathf.Min(r - 30f, 38f - r) + 0.5f);
                    float toothPhase = Mathf.Repeat(Mathf.Atan2(py, px) / (Mathf.PI * 2f) * 22f, 1f);
                    float tooth = toothPhase < 0.5f ? Mathf.Clamp01(Mathf.Min(r - 37.5f, 45f - r) + 0.5f) : 0f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Max(ring, tooth));
                }
            }

            return SpriteAsset("ChainringIcon", size, pixels, Vector4.zero);
        }

        private static float RoundedRectDistance(float px, float py, float halfWidth, float halfHeight, float radius)
        {
            float qx = Mathf.Abs(px) - (halfWidth - radius);
            float qy = Mathf.Abs(py) - (halfHeight - radius);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - radius;
        }

        private static Sprite? LoadSprite(string name)
        {
            string path = TexturesFolder + "/" + name + ".asset";
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is Sprite sprite)
                {
                    return sprite;
                }
            }

            return null;
        }

        /// <summary>Saves the pixels as a texture asset under the demo textures with the sprite as a sub-asset; later builders reuse it.</summary>
        private static Sprite SpriteAsset(string name, int size, Color[] pixels, Vector4 border)
        {
            if (!AssetDatabase.IsValidFolder(TexturesFolder))
            {
                AssetDatabase.CreateFolder("Assets/ZSim/Demo", "Textures");
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(pixels);
            texture.Apply(false, false);
            string path = TexturesFolder + "/" + name + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            sprite.name = name;
            AssetDatabase.AddObjectToAsset(sprite, texture);
            AssetDatabase.ImportAsset(path);
            return sprite;
        }
    }
}
