#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using ZSim.Unity.App;
using ZSim.Unity.Demo;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Builds the demo HUD: dark glass panels (a generated 9-slice
    /// sprite, 55 % black, 1 px light border,
    /// 16 px radius), big numbers, the Zycle red accent, the zone bar, the road profile, the cassette ladder, the
    /// DEMO badge and the gear tile on a 1920×1080 reference canvas that scales with the screen. TMP's
    /// default font stands in for the brand fonts (Bebas Neue and Source Sans 3 are OFL candidates).
    /// </summary>
    public static class DemoHudBuilder
    {
        private const int Sprockets = 20;
        private static readonly List<GameObject> StandardItems = new List<GameObject>();
        private static readonly List<GameObject> DataRichItems = new List<GameObject>();
        public static readonly Color ZycleRed = ZSim.Unity.App.UiRuntime.ZycleRed;
        private static readonly Color TextDim = new Color(1f, 1f, 1f, 0.72f);
        private static readonly Color TextFaint = new Color(1f, 1f, 1f, 0.48f);
        private static readonly Color Ink = new Color(0.043f, 0.043f, 0.051f);
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 TopRight = new Vector2(1f, 1f);
        private static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        private static readonly Vector2 BottomRight = new Vector2(1f, 0f);
        private static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);

        /// <summary>The pause layer's canvas order: above the ride canvases (-2 to 0) and the split results (40).</summary>
        public const int PauseSortingOrder = 45;

        /// <summary>
        /// The scrim's and the card's alpha. The project renders in linear colour, where the UI blends before
        /// the sRGB encode: 60 % black there leaves the scene at two thirds of its brightness to the eye and an 85 % card
        /// lets pane text through (seen on a low-end tablet). These give the design's 60 % scrim and 85 % card as
        /// they look in the sRGB mockup: 0.4 and 0.15 of the brightness, raised to the power 2.2. The 60 % read as
        /// only slightly darker on the tablet (4 bright panes behind the card), so the scene now keeps about a quarter of
        /// its brightness (0.95 in linear, 0.05 ^ (1 / 2.2) = 0.26 to the eye).
        /// </summary>
        public const float ScrimAlpha = 0.95f;
        public const float CardAlpha = 0.985f;

        public static DemoHud Build(DemoRideController controller)
        {
            Sprite glass = UiBuilder.Glass();
            Sprite solid = UiBuilder.Solid();
            Sprite chainring = UiBuilder.Chainring();

            var canvasObject = new GameObject("HUD");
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

            DemoHud hud = canvasObject.AddComponent<DemoHud>();
            var so = new SerializedObject(hud);
            so.FindProperty("ride").objectReferenceValue = controller;
            Transform root = canvasObject.transform;
            StandardItems.Clear();
            DataRichItems.Clear();
            BuildPowerCard(root, so, glass, solid);
            BuildRoadPanel(root, so, glass);
            BuildGearPanel(root, so, glass, chainring);
            BuildRouteProfile(root, so, glass);
            BuildButtons(root, so, glass);
            BuildOverlay(canvasObject, controller, so, glass);
            SetItems(so.FindProperty("standardItems"), StandardItems);
            SetItems(so.FindProperty("dataRichItems"), DataRichItems);
            so.ApplyModifiedPropertiesWithoutUndo();
            return hud;
        }

        /// <summary>Pause menu and controls help (DemoRideOverlay) plus the PAUSE, CAM and ? buttons at the top right.</summary>
        private static void BuildOverlay(GameObject canvasObject, DemoRideController controller, SerializedObject hud, Sprite glass)
        {
            Transform root = canvasObject.transform;
            Button pause = UiBuilder.Button(root, "PauseButton", "PAUSE", UiType.Notes, glass, Color.white, Color.white, TopRight, new Vector2(-24f, -24f), new Vector2(DemoHud.PauseButtonWidth, 44f));
            Button camera = UiBuilder.Button(root, "CameraButton", string.Empty, UiType.Notes, glass, Color.white, Color.white, TopRight, new Vector2(-32f - DemoHud.PauseButtonWidth, -24f), new Vector2(80f, 44f));
            Icon(camera.transform, "Icon", LineIcons.Get("camera"), Color.white, Middle, Vector2.zero, new Vector2(26f, 26f));
            Button help = UiBuilder.Button(root, "HelpButton", string.Empty, UiType.Notes, glass, Color.white, Color.white, TopRight, new Vector2(-120f - DemoHud.PauseButtonWidth, -24f), new Vector2(44f, 44f));
            Icon(help.transform, "Icon", LineIcons.Get("help"), Color.white, Middle, Vector2.zero, new Vector2(26f, 26f));
            hud.FindProperty("pauseButton").objectReferenceValue = pause;
            hud.FindProperty("cameraButton").objectReferenceValue = camera;
            hud.FindProperty("helpButton").objectReferenceValue = help;
            hud.FindProperty("pauseLabel").objectReferenceValue = pause.GetComponentInChildren<TMP_Text>();

            // The pause and help cards on a canvas of their own above every ride canvas (-2 to 0) and the split
            // results card (40), behind a 60 % black scrim, on 85 % glass: nothing of the HUD or the panes reads through them.
            var layerObject = new GameObject("PauseLayer", typeof(RectTransform));
            layerObject.transform.SetParent(root, false);
            var layerRect = (RectTransform)layerObject.transform;
            layerRect.anchorMin = Vector2.zero;
            layerRect.anchorMax = Vector2.one;
            layerRect.offsetMin = Vector2.zero;
            layerRect.offsetMax = Vector2.zero;
            Canvas layer = layerObject.AddComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingOrder = PauseSortingOrder;
            layerObject.AddComponent<GraphicRaycaster>();
            var scrimObject = new GameObject("PauseScrimPanel", typeof(RectTransform), typeof(Image));
            scrimObject.transform.SetParent(layerRect, false);
            var scrimRect = (RectTransform)scrimObject.transform;
            scrimRect.anchorMin = Vector2.zero;
            scrimRect.anchorMax = Vector2.one;
            scrimRect.offsetMin = Vector2.zero;
            scrimRect.offsetMax = Vector2.zero;
            Image scrimImage = scrimObject.GetComponent<Image>();
            scrimImage.color = new Color(0f, 0f, 0f, ScrimAlpha);
            scrimImage.raycastTarget = true;
            Sprite card = UiBuilder.GlassSprite("GlassCard", CardAlpha, false, 0.12f);
            root = layerRect;

            // Size C: 620 × 344, body 22 and labels 18.
            RectTransform pausePanel = UiBuilder.Glass(root, "PausePanel", card, Color.white, Middle, Vector2.zero, new Vector2(620f, 344f));
            pausePanel.GetComponent<Image>().raycastTarget = true;
            UiBuilder.Bar(pausePanel, "Tab", ZycleRed, TopLeft, new Vector2(32f, 0f), new Vector2(56f, 4f));
            Text(pausePanel, "Title", LocalizationSetup.K("pause.title"), UiType.AtLeast(UiType.H2, 40f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, TopLeft, new Vector2(32f, -26f), new Vector2(556f, 50f));
            TMP_Text stats = Text(pausePanel, "Stats", "", UiType.Body, TextDim, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, new Vector2(32f, -84f), new Vector2(556f, 30f));
            // The bike the player rides: the garage's active preset and its frame.
            TMP_Text bike = Text(pausePanel, "Bike", "", UiType.Body, TextDim, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, new Vector2(32f, -116f), new Vector2(556f, 30f));
            Text(pausePanel, "Hint", LocalizationSetup.K("pause.hint"), UiType.Caption, TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, new Vector2(32f, -150f), new Vector2(556f, 24f));
            Text(pausePanel, "HudLabel", "HUD", UiType.Label, TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, TopLeft, new Vector2(32f, -196f), new Vector2(60f, 26f));
            string[] presets = { "MINIMAL", "STANDARD", "DATA-RICH" };
            string[] presetKeys = { "pause.preset.minimal", "pause.preset.standard", "pause.preset.datarich" };
            var presetButtons = new Button[presets.Length];
            for (int i = 0; i < presets.Length; i++)
            {
                presetButtons[i] = UiBuilder.Secondary(pausePanel, "Hud" + presets[i], LocalizationSetup.K(presetKeys[i]), TopLeft, new Vector2(100f + i * 164f, -186f), new Vector2(156f, 46f), UiType.Label);
            }

            Button cont = UiBuilder.Cta(pausePanel, "ContinueButton", LocalizationSetup.K("pause.continue"), BottomLeft, new Vector2(32f, 32f), new Vector2(260f, 56f), UiType.Action);
            Button exit = UiBuilder.Secondary(pausePanel, "ExitButton", LocalizationSetup.K("pause.exit"), BottomRight, new Vector2(-32f, 32f), new Vector2(260f, 56f), UiType.Label);

            RectTransform helpPanel = UiBuilder.Glass(root, "HelpPanel", card, Color.white, Middle, Vector2.zero, new Vector2(1000f, 620f));
            helpPanel.GetComponent<Image>().raycastTarget = true;
            UiBuilder.Bar(helpPanel, "Tab", ZycleRed, TopLeft, new Vector2(32f, 0f), new Vector2(56f, 4f));
            Text(helpPanel, "Title", LocalizationSetup.K("pause.help.title"), UiType.AtLeast(UiType.H2, 40f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, TopLeft, new Vector2(32f, -28f), new Vector2(600f, 50f));
            Text(helpPanel, "KeyboardTitle", LocalizationSetup.K("pause.help.keyboard"), UiType.Label, TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, TopLeft, new Vector2(32f, -96f), new Vector2(440f, 26f));
            UiBuilder.Text(helpPanel, "Keyboard",
                LocalizationSetup.K("pause.help.keyboard_keys"),
                UiType.Body, TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(32f, -128f), new Vector2(450f, 380f), true);
            Text(helpPanel, "PhoneTitle", LocalizationSetup.K("pause.help.phone"), UiType.Label, TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, TopLeft, new Vector2(518f, -96f), new Vector2(440f, 26f));
            UiBuilder.Text(helpPanel, "Phone",
                LocalizationSetup.K("pause.help.phone_keys"),
                UiType.Body, TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(518f, -128f), new Vector2(450f, 380f), true);
            Button close = UiBuilder.Secondary(helpPanel, "CloseButton", LocalizationSetup.K("pause.help.close"), BottomRight, new Vector2(-32f, 32f), new Vector2(180f, 52f), UiType.Label);

            DemoRideOverlay overlay = canvasObject.AddComponent<DemoRideOverlay>();
            var so = new SerializedObject(overlay);
            so.FindProperty("ride").objectReferenceValue = controller;
            so.FindProperty("pausePanel").objectReferenceValue = pausePanel.gameObject;
            so.FindProperty("helpPanel").objectReferenceValue = helpPanel.gameObject;
            so.FindProperty("scrim").objectReferenceValue = scrimObject;
            so.FindProperty("pauseStats").objectReferenceValue = stats;
            so.FindProperty("pauseBike").objectReferenceValue = bike;
            so.FindProperty("continueButton").objectReferenceValue = cont;
            so.FindProperty("exitButton").objectReferenceValue = exit;
            so.FindProperty("closeHelpButton").objectReferenceValue = close;
            so.FindProperty("hud").objectReferenceValue = canvasObject.GetComponent<DemoHud>();
            SerializedProperty buttons = so.FindProperty("presetButtons");
            buttons.arraySize = presetButtons.Length;
            for (int i = 0; i < presetButtons.Length; i++)
            {
                buttons.GetArrayElementAtIndex(i).objectReferenceValue = presetButtons[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            pausePanel.gameObject.SetActive(false);
            helpPanel.gameObject.SetActive(false);
            scrimObject.SetActive(false);
            hud.FindProperty("overlay").objectReferenceValue = overlay;
        }

        /// <summary>P1: hero power with a red W, W/kg, the seven-zone bar with the current zone lit, the zone chip, average, two rows of numbers.</summary>
        private static void BuildPowerCard(Transform root, SerializedObject so, Sprite glass, Sprite solid)
        {
            RectTransform card = Glass(root, "PowerCard", glass, Color.white, TopLeft, new Vector2(24f, -24f), DemoHud.PowerCardStandard);
            so.FindProperty("powerCard").objectReferenceValue = card;
            Bar(card, "Tab", ZycleRed, TopLeft, new Vector2(24f, 0f), new Vector2(56f, 4f));
            so.FindProperty("power").objectReferenceValue = Light(Text(card, "Power", "0<size=40><color=#FFFFFFB8> W</color></size>", UiType.Power, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, new Vector2(24f, -12f), new Vector2(300f, 112f)));
            so.FindProperty("wattsPerKg").objectReferenceValue = Light(Text(card, "WattsPerKg", "0.0", UiType.AtLeast(UiType.Secondary, 34f), Color.white, FontStyles.Normal, TextAlignmentOptions.Right, TopRight, new Vector2(-24f, -26f), new Vector2(120f, 40f)));
            Text(card, "WattsPerKgUnit", "W/kg", UiType.Notes, TextDim, FontStyles.Normal, TextAlignmentOptions.Right, TopRight, new Vector2(-24f, -66f), new Vector2(120f, 28f));

            SerializedProperty segments = so.FindProperty("zoneSegments");
            segments.arraySize = DemoHud.ZoneColours.Length;
            const float gap = 6f;
            float width = (DemoHud.PowerCardStandard.x - 48f - gap * (DemoHud.ZoneColours.Length - 1)) / DemoHud.ZoneColours.Length;
            for (int z = 0; z < DemoHud.ZoneColours.Length; z++)
            {
                Color colour = DemoHud.ZoneColours[z];
                colour.a = 0.3f;
                segments.GetArrayElementAtIndex(z).objectReferenceValue = Bar(card, "Zone" + (z + 1), colour, TopLeft, new Vector2(24f + z * (width + gap), -134f), new Vector2(width, 8f));
            }

            RectTransform chip = Glass(card, "ZoneChip", solid, DemoHud.ZoneColours[3], TopLeft, new Vector2(24f, -152f), new Vector2(54f, 32f));
            so.FindProperty("zoneChip").objectReferenceValue = chip.GetComponent<Image>();
            so.FindProperty("zoneChipText").objectReferenceValue = Text(chip, "Text", "Z4", UiType.Notes, Ink, FontStyles.Bold, TextAlignmentOptions.Center, Middle, Vector2.zero, new Vector2(54f, 32f));
            TMP_Text zoneName = Text(card, "ZoneName", "Threshold", UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, new Vector2(88f, -153f), new Vector2(200f, 30f));
            so.FindProperty("zoneName").objectReferenceValue = zoneName;
            StandardItems.Add(zoneName.gameObject);
            TMP_Text averagePower = Text(card, "AveragePower", "<size=22><color=#FFFFFF7A>AVG </color></size>0<size=22> W</size>", UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, TopRight, new Vector2(-24f, -148f), new Vector2(200f, 38f));
            so.FindProperty("averagePower").objectReferenceValue = averagePower;
            StandardItems.Add(averagePower.gameObject);

            so.FindProperty("cadence").objectReferenceValue = Column(card, "Cadence", "rpm", new Vector2(24f, -204f));
            so.FindProperty("heartRate").objectReferenceValue = Column(card, "HeartRate", LocalizationSetup.K("hud.unit.bpm"), new Vector2(160f, -204f));
            so.FindProperty("speed").objectReferenceValue = Column(card, "Speed", "km/h", new Vector2(296f, -204f));
            // Second row (Standard and Data-rich) and the Data-rich third row (NP, IF, lap time) in containers the presets switch.
            RectTransform row2 = Empty(card, "Row2", TopLeft, new Vector2(0f, -284f), new Vector2(DemoHud.PowerCardStandard.x, 70f));
            StandardItems.Add(row2.gameObject);
            so.FindProperty("distance").objectReferenceValue = Column(row2, "Distance", "km", new Vector2(24f, 0f));
            so.FindProperty("time").objectReferenceValue = Column(row2, "Time", LocalizationSetup.K("hud.unit.time"), new Vector2(160f, 0f));
            so.FindProperty("energy").objectReferenceValue = Column(row2, "Energy", "kJ", new Vector2(296f, 0f));
            RectTransform row3 = Empty(card, "Row3", TopLeft, new Vector2(0f, -364f), new Vector2(DemoHud.PowerCardStandard.x, 70f));
            DataRichItems.Add(row3.gameObject);
            so.FindProperty("normalizedPower").objectReferenceValue = Column(row3, "NormalizedPower", "NP W", new Vector2(24f, 0f));
            so.FindProperty("intensityFactor").objectReferenceValue = Column(row3, "IntensityFactor", "IF", new Vector2(160f, 0f));
            so.FindProperty("lapTime").objectReferenceValue = Column(row3, "LapTime", LocalizationSetup.K("hud.unit.lap"), new Vector2(296f, 0f));
        }

        /// <summary>P3b of the Data-rich preset: the whole route under the Power card (440 × 131), forty slices and a position marker; inactive in the other presets.</summary>
        private static void BuildRouteProfile(Transform root, SerializedObject so, Sprite glass)
        {
            RectTransform panel = Glass(root, "RouteProfile", glass, Color.white, TopLeft, new Vector2(24f, -(24f + DemoHud.PowerCardDataRich.y + 12f)), new Vector2(DemoHud.PowerCardStandard.x, 140f));
            DataRichItems.Add(panel.gameObject);
            so.FindProperty("routeLabel").objectReferenceValue = Text(panel, "Label", "ROUTE", UiType.Notes, TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, TopLeft, new Vector2(24f, -10f), new Vector2(402f, 30f));
            RectTransform strip = Empty(panel, "Strip", TopLeft, new Vector2(24f, -50f), new Vector2(402f, 64f));
            SerializedProperty slices = so.FindProperty("routeSlices");
            SerializedProperty images = so.FindProperty("routeSliceImages");
            slices.arraySize = DemoHud.RouteSlices;
            images.arraySize = DemoHud.RouteSlices;
            float pitch = 402f / DemoHud.RouteSlices;
            for (int k = 0; k < DemoHud.RouteSlices; k++)
            {
                Image slice = Bar(strip, "Slice" + k, TextDim, BottomLeft, new Vector2(k * pitch, 0f), new Vector2(pitch - 1.5f, 20f));
                slices.GetArrayElementAtIndex(k).objectReferenceValue = slice.rectTransform;
                images.GetArrayElementAtIndex(k).objectReferenceValue = slice;
            }

            so.FindProperty("routeMarker").objectReferenceValue = Bar(strip, "Marker", Color.white, BottomLeft, Vector2.zero, new Vector2(3f, 64f)).rectTransform;
        }

        /// <summary>P2: gradient in its band colour, elevation and ascent, the next 500 m as twenty slices coloured by band and sized by altitude.</summary>
        private static void BuildRoadPanel(Transform root, SerializedObject so, Sprite glass)
        {
            RectTransform panel = Glass(root, "RoadPanel", glass, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, -24f), DemoHud.RoadPanelFull);
            so.FindProperty("roadPanel").objectReferenceValue = panel;
            so.FindProperty("grade").objectReferenceValue = Light(Text(panel, "Grade", "0.0<size=24> %</size>", UiType.Primary, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, new Vector2(24f, -12f), new Vector2(260f, 78f)));
            // Everything but the gradient sits in a container the Minimal preset hides (gradient only, 300 × 96).
            RectTransform detail = Empty(panel, "Detail", TopLeft, Vector2.zero, DemoHud.RoadPanelFull);
            StandardItems.Add(detail.gameObject);
            so.FindProperty("elevation").objectReferenceValue = Stat(detail, "Elevation", "m elev", new Vector2(-34f - DemoHud.RoadStatWidth, -20f));
            so.FindProperty("ascent").objectReferenceValue = Stat(detail, "Ascent", "m up", new Vector2(-24f, -20f));

            RectTransform strip = Empty(detail, "Profile", TopLeft, new Vector2(24f, -104f), new Vector2(DemoHud.RoadPanelFull.x - 48f, 48f));
            SerializedProperty slices = so.FindProperty("profileSlices");
            SerializedProperty images = so.FindProperty("profileSliceImages");
            slices.arraySize = DemoHud.ProfileSlices;
            images.arraySize = DemoHud.ProfileSlices;
            float pitch = (DemoHud.RoadPanelFull.x - 48f) / DemoHud.ProfileSlices;
            for (int k = 0; k < DemoHud.ProfileSlices; k++)
            {
                Image slice = Bar(strip, "Slice" + k, TextDim, BottomLeft, new Vector2(k * pitch, 0f), new Vector2(pitch - 2f, 20f));
                slices.GetArrayElementAtIndex(k).objectReferenceValue = slice.rectTransform;
                images.GetArrayElementAtIndex(k).objectReferenceValue = slice;
            }

            Text(detail, "NextLabel", LocalizationSetup.K("hud.road.next500"), UiType.Notes, TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, new Vector2(24f, -158f), new Vector2(220f, 30f));
            Text(detail, "MidLabel", "250 m", UiType.Notes, TextFaint, FontStyles.Normal, TextAlignmentOptions.Center, new Vector2(0.5f, 1f), new Vector2(0f, -158f), new Vector2(130f, 30f));
            Text(detail, "EndLabel", "500 m", UiType.Notes, TextFaint, FontStyles.Normal, TextAlignmentOptions.Right, TopRight, new Vector2(-24f, -158f), new Vector2(130f, 30f));
        }

        /// <summary>P5: chainring icon with its teeth, the cassette ladder (engaged sprocket red), sprocket and teeth, ratio, gear n / N.</summary>
        private static void BuildGearPanel(Transform root, SerializedObject so, Sprite glass, Sprite chainring)
        {
            RectTransform panel = Glass(root, "GearPanel", glass, Color.white, new Vector2(0.5f, 0f), new Vector2(0f, 24f), DemoHud.GearPanelFull);
            so.FindProperty("gearPanel").objectReferenceValue = panel;
            // The chainring group goes in Minimal (ratio and bars, 480 wide) and the ladder slides left.
            RectTransform ringGroup = Empty(panel, "Ring", TopLeft, Vector2.zero, new Vector2(124f, 157f));
            StandardItems.Add(ringGroup.gameObject);
            RectTransform ring = Icon(ringGroup, "Chainring", chainring, new Color(1f, 1f, 1f, 0.85f), TopLeft, new Vector2(24f, -22f), new Vector2(76f, 76f));
            Text(ring, "Teeth", DemoHud.RingTeeth.ToString(), UiType.Notes, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, Middle, Vector2.zero, new Vector2(76f, 76f));
            Text(ringGroup, "RingLabel", LocalizationSetup.K("hud.gear.ring1"), UiType.Notes, TextFaint, FontStyles.Bold, TextAlignmentOptions.Center, BottomLeft, new Vector2(12f, 20f), new Vector2(100f, 28f));

            RectTransform ladder = Empty(panel, "Ladder", BottomLeft, new Vector2(DemoHud.LadderFullX, 0f), new Vector2(270f, 157f));
            so.FindProperty("gearLadder").objectReferenceValue = ladder;
            SerializedProperty bars = so.FindProperty("cassetteBars");
            bars.arraySize = Sprockets;
            float pitch = 270f / Sprockets;
            for (int i = 0; i < Sprockets; i++)
            {
                float height = Mathf.Lerp(56f, 24f, i / (float)(Sprockets - 1));
                bars.GetArrayElementAtIndex(i).objectReferenceValue = Bar(ladder, "Sprocket" + (i + 1), new Color(1f, 1f, 1f, 0.3f), BottomLeft, new Vector2(i * pitch, 62f), new Vector2(pitch - 4f, height));
            }

            so.FindProperty("sprocket").objectReferenceValue = Text(ladder, "Sprocket", "Sprocket <b>8</b> · 29 T", UiType.Notes, TextDim, FontStyles.Normal, TextAlignmentOptions.Center, BottomLeft, new Vector2(0f, 24f), new Vector2(270f, 30f));
            so.FindProperty("ratio").objectReferenceValue = Light(Text(panel, "Ratio", "0.00", UiType.Primary, Color.white, FontStyles.Normal, TextAlignmentOptions.Right, TopRight, new Vector2(-24f, -14f), new Vector2(200f, 78f)));
            so.FindProperty("gearNumber").objectReferenceValue = Text(panel, "GearNumber", "Gear 8 / 20", UiType.Notes, TextDim, FontStyles.Normal, TextAlignmentOptions.Right, BottomRight, new Vector2(-24f, 24f), new Vector2(200f, 30f));
        }

        private static void BuildButtons(Transform root, SerializedObject so, Sprite glass)
        {
            // No on-screen shift buttons (point 3): the bike's own shifters, and the arrow keys on a PC, shift.
            Text(root, "Caption", LocalizationSetup.K("hud.caption"), UiType.Notes, TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, BottomLeft, new Vector2(24f, 18f), new Vector2(720f, 30f));
            // Zycle mark bottom-left above the caption: 4 % of the screen height at 55 % opacity.
            BrandSetup.Watermark(root, BottomLeft, new Vector2(24f, 56f), 43f);
        }

        private static void SetItems(SerializedProperty property, List<GameObject> items)
        {
            property.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
        }

        private static TMP_Text Column(Transform parent, string name, string unit, Vector2 position)
        {
            TMP_Text value = Light(Text(parent, name, "0", UiType.AtLeast(UiType.Secondary, 34f), Color.white, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, position, new Vector2(130f, 40f)));
            Text(parent, name + "Unit", unit, UiType.Notes, TextDim, FontStyles.Normal, TextAlignmentOptions.Left, TopLeft, position + new Vector2(0f, -38f), new Vector2(130f, 28f));
            return value;
        }

        /// <summary>A big HUD numeral in Poppins Light.</summary>
        private static TMP_Text Light(TMP_Text text)
        {
            text.fontStyle = FontStyles.Normal;
            text.fontWeight = FontWeight.Light;
            return text;
        }

        private static TMP_Text Stat(Transform parent, string name, string unit, Vector2 position)
        {
            TMP_Text value = Text(parent, name, "0", UiType.Secondary, Color.white, FontStyles.Normal, TextAlignmentOptions.Center, TopRight, position, new Vector2(DemoHud.RoadStatWidth, 40f));
            value.fontWeight = FontWeight.Medium;
            Text(parent, name + "Unit", unit, UiType.Notes, TextDim, FontStyles.Normal, TextAlignmentOptions.Center, TopRight, position + new Vector2(0f, -40f), new Vector2(DemoHud.RoadStatWidth, 28f));
            return value;
        }

        private static RectTransform Glass(Transform parent, string name, Sprite sprite, Color tint, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = tint;
            image.raycastTarget = false;
            return rect;
        }

        private static RectTransform Icon(Transform parent, string name, Sprite sprite, Color tint, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.color = tint;
            image.raycastTarget = false;
            return rect;
        }

        private static Image Bar(Transform parent, string name, Color color, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform Empty(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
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

        private static TMP_Text Text(Transform parent, string name, string text, float size, Color color, FontStyles style, TextAlignmentOptions alignment, Vector2 anchor, Vector2 position, Vector2 rectSize)
        {
            RectTransform rect = Empty(parent, name, anchor, position, rectSize);
            TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = TMP_Settings.defaultFontAsset;
            UiBuilder.SetText(tmp, text);
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.richText = true;
            tmp.raycastTarget = false;
            return tmp;
        }

    }
}
