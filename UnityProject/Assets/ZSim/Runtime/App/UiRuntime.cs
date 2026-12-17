#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The runtime twin of the editor's UiBuilder, for panels built by code at run time (the Workouts list, the
    /// workout HUD): the same glass, solid and outline sprites (found among the loaded sprites by the names the
    /// builder gave them), the same colours, text defaults and button colour blocks, so the new panels match the
    /// generated scenes without regenerating them.
    /// </summary>
    public static class UiRuntime
    {
        public static readonly Color TextDim = new Color(1f, 1f, 1f, 0.72f);
        public static readonly Color TextFaint = new Color(1f, 1f, 1f, 0.48f);
        public static readonly Color Ink = new Color32(0x0A, 0x0A, 0x0A, 0xFF);

        /// <summary>Rojo ZYCLE #E30613: the one accent; every red of the UI and the world points here.</summary>
        public static readonly Color ZycleRed = new Color32(0xE3, 0x06, 0x13, 0xFF);

        /// <summary>Rojo ZYCLE at an opacity (tints, selections, cones).</summary>
        public static Color Red(float alpha)
        {
            return new Color(ZycleRed.r, ZycleRed.g, ZycleRed.b, alpha);
        }

        /// <summary>Gris oscuro #3A3A3A of the manual.</summary>
        public static readonly Color GreyDark = new Color32(0x3A, 0x3A, 0x3A, 0xFF);
        public static readonly Color Ok = new Color32(0x22, 0xC5, 0x5E, 0xFF);
        public static readonly Color Warn = new Color32(0xEA, 0xB3, 0x08, 0xFF);
        public static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        public static readonly Vector2 TopRight = new Vector2(1f, 1f);
        public static readonly Vector2 TopCentre = new Vector2(0.5f, 1f);
        public static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        public static readonly Vector2 BottomRight = new Vector2(1f, 0f);
        public static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);

        private static readonly Dictionary<string, Sprite?> Sprites = new Dictionary<string, Sprite?>();

        /// <summary>The dark glass panel sprite (55 % black, thin white border); null when no scene has loaded it.</summary>
        public static Sprite? Glass => Find("Glass");

        /// <summary>The solid white square sprite, tinted for primary buttons and chips.</summary>
        public static Sprite? Solid => Find("GlassSolid");

        /// <summary>The outlined square sprite of secondary buttons.</summary>
        public static Sprite? Outline => Find("GlassOutline");

        /// <summary>The chamfer sprite (45-degree cut at the top left, 32 px of 64), for the main CTA.</summary>
        public static Sprite? Chamfer => Icon("chamfer");

        /// <summary>A line icon from Resources/Icons (white; tint at use), or null when it is missing.</summary>
        public static Sprite? Icon(string name)
        {
            string key = "Icons/" + name;
            if (!Sprites.TryGetValue(key, out Sprite? sprite) || sprite == null)
            {
                sprite = Resources.Load<Sprite>(key);
                Sprites[key] = sprite;
            }

            return sprite;
        }

        /// <summary>Turns a red button into the screen's main CTA: the chamfer sprite, cut at half its height.</summary>
        public static void Chamfered(Image image, float height)
        {
            if (Chamfer is not { } chamfer)
            {
                return;
            }

            image.sprite = chamfer;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 32f / Mathf.Max(1f, height * 0.5f);
        }

        /// <summary>A screen-space overlay canvas scaled like the generated ones (1920 x 1080 reference, width/height match 0.5).</summary>
        public static Canvas Canvas(string name, int sortingOrder)
        {
            var go = new GameObject(name);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            CanvasAspect.SetDesigned(scaler, 0.5f);
            go.AddComponent<GraphicRaycaster>();
            return canvas;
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

        /// <summary>
        /// Moves an element added by code to a generated canvas just beneath the splash overlay (the canvas child named
        /// SplashPanel), so the splash covers it while the app starts; without a splash it stays where it is.
        /// </summary>
        public static void BeneathSplash(Transform element)
        {
            Transform? parent = element.parent;
            Transform? splash = parent != null ? parent.Find("SplashPanel") : null;
            if (splash != null && splash != element)
            {
                element.SetSiblingIndex(splash.GetSiblingIndex());
            }
        }

        /// <summary>A rect that fills its parent minus a margin on every side.</summary>
        public static RectTransform Fill(Transform parent, string name, float left, float top, float right, float bottom)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = TopLeft;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        /// <summary>A glass panel; without the sprite, a plain 55 % black rectangle.</summary>
        public static RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            Sprite? sprite = Glass;
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = sprite != null ? Color.white : new Color(0f, 0f, 0f, 0.55f);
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

        /// <summary>A rounded solid chip (tinted), with a centred label.</summary>
        public static TMP_Text Chip(Transform parent, string name, string text, Color colour, Color textColour, float fontSize, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = Solid;
            image.type = Image.Type.Sliced;
            image.color = colour;
            image.raycastTarget = false;
            return Text(rect, "Text", text, fontSize, textColour, FontStyles.Bold, TextAlignmentOptions.Center, Middle, Vector2.zero, size);
        }

        public static TMP_Text Text(Transform parent, string name, string text, float size, Color color, FontStyles style, TextAlignmentOptions alignment, Vector2 anchor, Vector2 position, Vector2 rectSize, bool wrap = false)
        {
            RectTransform rect = Empty(parent, name, anchor, position, rectSize);
            TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null)
            {
                tmp.font = TMP_Settings.defaultFontAsset;
            }

            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Truncate;
            tmp.richText = true;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>Zycle-red solid button (the generated scenes' primary action).</summary>
        public static Button Primary(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = UiType.Action)
        {
            Button button = Button(parent, name, label, fontSize, Solid, ZycleRed, anchor, position, size);
            Colours(button, Color.white, new Color(1.1f, 1.1f, 1.1f), new Color(0.8f, 0.8f, 0.8f), new Color(1.15f, 1.15f, 1.15f));
            return button;
        }

        /// <summary>A frame of <paramref name="thickness"/> px round <paramref name="parent"/>, drawn over its children (an outlined selection).</summary>
        public static Image Frame(RectTransform parent, string name, Color colour, float thickness)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image frame = go.AddComponent<Image>();
            frame.sprite = Outline;
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = 2f / thickness;
            frame.color = colour;
            frame.raycastTarget = false;
            return frame;
        }

        /// <summary>
        /// The selection mark of the Zycle identity: a red bar, 4 px down the left edge or 3 px along the bottom (tabs), kept
        /// inactive until <see cref="SetMark"/> shows it.
        /// </summary>
        public static Image Mark(RectTransform parent, bool underline)
        {
            var go = new GameObject("Mark", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = underline ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
            rect.pivot = Vector2.zero;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = underline ? new Vector2(0f, 3f) : new Vector2(4f, 0f);
            Image mark = go.AddComponent<Image>();
            mark.color = ZycleRed;
            mark.raycastTarget = false;
            go.SetActive(false);
            return mark;
        }

        /// <summary>Shows or hides the <see cref="Mark"/> of <paramref name="parent"/>, making it on first use.</summary>
        public static void SetMark(RectTransform parent, bool on, bool underline)
        {
            Transform? existing = parent.Find("Mark");
            if (existing == null && !on)
            {
                return;
            }

            GameObject mark = existing != null ? existing.gameObject : Mark(parent, underline).gameObject;
            mark.transform.SetAsLastSibling();
            mark.SetActive(on);
        }

        /// <summary>The screen's main call to action: a red <see cref="Primary"/> with the chamfer cut at half its height.</summary>
        public static Button Cta(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = UiType.Action)
        {
            Button button = Primary(parent, name, label, anchor, position, size, fontSize);
            Chamfered(button.GetComponent<Image>(), size.y);
            return button;
        }

        /// <summary>Outlined button (the generated scenes' secondary action).</summary>
        public static Button Secondary(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = UiType.Label)
        {
            Button button = Button(parent, name, label, fontSize, Outline, Color.white, anchor, position, size);
            Colours(button, Color.white, new Color(1.5f, 1.5f, 1.5f), ZycleRed, new Color(1.6f, 1.6f, 1.6f));
            return button;
        }

        /// <summary>
        /// A number the user clicks and types (digits, and a decimal separator with <paramref name="decimals"/>): an
        /// outlined box with centred text. Read the result in <c>onEndEdit</c>; the caller clamps it.
        /// </summary>
        public static TMP_InputField NumberField(Transform parent, string name, string value, bool decimals, int characterLimit, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = 26f)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            Sprite? sprite = Outline;
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = sprite != null ? Color.white : new Color(1f, 1f, 1f, 0.2f);
            image.raycastTarget = true;

            RectTransform viewport = Fill(rect, "Text Area", 10f, 4f, 10f, 4f);
            viewport.gameObject.AddComponent<RectMask2D>();
            TMP_Text text = Text(viewport, "Text", string.Empty, fontSize, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, Middle, Vector2.zero, Vector2.zero);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;

            TMP_InputField field = rect.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = viewport;
            field.textComponent = text;
            field.targetGraphic = image;
            if (TMP_Settings.defaultFontAsset != null)
            {
                field.fontAsset = TMP_Settings.defaultFontAsset;
            }

            field.pointSize = fontSize;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.contentType = decimals ? TMP_InputField.ContentType.DecimalNumber : TMP_InputField.ContentType.IntegerNumber;
            field.characterLimit = characterLimit;
            field.onFocusSelectAll = true;
            field.customCaretColor = true;
            field.caretColor = Color.white;
            field.caretWidth = 2;
            field.selectionColor = new Color(ZycleRed.r, ZycleRed.g, ZycleRed.b, 0.6f);
            ColorBlock colors = field.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.5f, 1.5f, 1.5f);
            colors.pressedColor = ZycleRed;
            // Red while focused, so the rider sees the click was taken and where the typing goes (a brighter white cannot
            // show on the white outline).
            colors.selectedColor = ZycleRed;
            colors.fadeDuration = 0.08f;
            field.colors = colors;
            field.SetTextWithoutNotify(value);

            // TMP_InputField makes its caret in OnEnable, and only when it already has a text component. On an active parent,
            // AddComponent ran OnEnable before the text component was set, so the field would have no caret: switch it off
            // and on again now that it is set up (fields built on a hidden panel get theirs when the panel opens).
            if (field.isActiveAndEnabled)
            {
                field.enabled = false;
                field.enabled = true;
            }

            return field;
        }

        /// <summary>A one-line text the user types (a name): the number field's box with any characters, left-aligned.</summary>
        public static TMP_InputField TextField(Transform parent, string name, string value, int characterLimit, Vector2 anchor, Vector2 position, Vector2 size, float fontSize = UiType.Body)
        {
            TMP_InputField field = NumberField(parent, name, value, false, characterLimit, anchor, position, size, fontSize);
            field.contentType = TMP_InputField.ContentType.Standard;
            field.textComponent.alignment = TextAlignmentOptions.Left;
            field.textComponent.fontStyle = FontStyles.Normal;
            field.SetTextWithoutNotify(value);
            return field;
        }

        /// <summary>A list row: a transparent button that lights up on hover, focus and selection, with a left-aligned label.</summary>
        public static Button Row(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, out TMP_Text text)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = Solid;
            image.type = Image.Type.Sliced;
            image.color = Color.white; // the colour block below carries the alpha: invisible until hovered or focused
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0f);
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.08f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.14f);
            colors.selectedColor = new Color(1f, 1f, 1f, 0.10f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            text = Text(rect, "Label", label, UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, BottomLeft, new Vector2(14f, 0f), new Vector2(size.x - 28f, size.y));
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

        /// <summary>m:ss under an hour, h:mm:ss above; negative values read as 0.</summary>
        public static string Clock(double seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt((float)seconds - 0.001f));
            int h = total / 3600;
            int m = (total / 60) % 60;
            int s = total % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m + ":" + s.ToString("00");
        }

        private static Button Button(Transform parent, string name, string label, float fontSize, Sprite? sprite, Color tint, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = sprite != null ? tint : new Color(tint.r, tint.g, tint.b, 0.35f);
            image.raycastTarget = true;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            Text(rect, "Label", label, fontSize, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, Middle, Vector2.zero, size);
            return button;
        }

        private static Sprite? Find(string name)
        {
            if (Sprites.TryGetValue(name, out Sprite? cached) && cached != null)
            {
                return cached;
            }

            Sprite? found = null;
            foreach (Sprite sprite in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (sprite.name == name)
                {
                    found = sprite;
                    break;
                }
            }

            Sprites[name] = found;
            return found;
        }
    }
}
