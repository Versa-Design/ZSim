#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;
using U = ZSim.Unity.Editor.UiBuilder;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Builds the menu scenes from code: Home (the entries, header chips, rider card, hero card, stat cards and
    /// panels), Devices (smart bike and heart-rate cards with scan lists, the demo bike row and the connected
    /// panels), Routes and the Garage. Idempotent; batch mode:
    /// -executeMethod ZSim.Unity.Editor.MenuSetup.CreateAll.
    /// </summary>
    public static class MenuSetup
    {
        // The panels 70 wider than the column, under the two-line greeting.
        private const float ColumnWidth = 950f;
        private const float ColumnEdge = 48f;
        private const float ColumnTop = 258f;
        private const float HeroProfileHeight = 72f;

        // Home's D2 column, from the bottom of the screen up: the stats strip, Garage and History, the
        // Workouts and Split screen tiles, then the Ride card up to CardTop. Fits the shortest canvas (20:9, 966 high).
        // The column 880 wide, the greeting on two lines, taller tiles, buttons and stats.
        private const float MenuWidth = 880f;
        private const float MenuEdge = 48f;
        private const float HeaderH = 48f;
        private const float StatsBottom = 40f;
        private const float StatsHeight = 86f;
        private const float SmallBottom = 138f;
        private const float SmallHeight = 54f;
        private const float TilesBottom = 204f;
        private const float TileHeight = 150f;
        private const float CardBottom = 366f;
        private const float CardTop = 256f;
        private const float ProfileBottom = 204f;
        private const int HeroProfileSlices = 96;

        public static void CreateAll()
        {
            // Phones hold the app in landscape (the mockups are 844×390); portrait layouts are not supported.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            BrandSetup.CreateLoadingArt();
            CreateHome();
            CreateDevices();
            CreateRoutes();
            CreateGarage();
            ZSimScenes.ApplyBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("ZSim menu scenes created: " + ZSimScenes.Home + ", " + ZSimScenes.Devices);
        }

        public static void CreateHome()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneCamera();
            Canvas canvas = U.Canvas("Home", U.Bg1);
            Transform root = canvas.transform;
            Sprite glass = U.Glass();

            // A hint of the dusk picture behind everything: sky band, warm horizon, dark ground.
            U.Bar(root, "Sky", new Color32(0x1B, 0x1A, 0x26, 0xFF), U.TopLeft, Vector2.zero, new Vector2(1920f, 600f));

            // The menu loop behind everything, filling the screen at its own aspect: about 90 %
            // opaque, darkened only in a band behind the menu column.
            HomeVideoLayer(root);

            // The video keeps the left of the screen, with the wall logo and
            // the RooDol in full view; the menu is one column on the right. Top bar: bike, heart rate, rider (laid out by
            // HomeMenu, all 48 px), the gear for Settings and EXIT (HomeMenu).
            TMP_Text bikeChip = U.Pill(root, "BikeChip", "No bike · pair in Devices", false, Color.white, Color.white, UiType.Label, U.TopRight, new Vector2(-520f, -40f), new Vector2(250f, HeaderH));
            ChipIcon(bikeChip, "bike");
            TMP_Text heartRateChip = U.Pill(root, "HeartRateChip", "No heart rate", false, Color.white, Color.white, UiType.Label, U.TopRight, new Vector2(-262f, -40f), new Vector2(200f, HeaderH));
            ChipIcon(heartRateChip, "heart");
            RectTransform rider = U.Glass(root, "RiderCard", glass, Color.white, U.TopRight, new Vector2(-148f, -40f), new Vector2(220f, HeaderH));
            U.Pill(rider, "Avatar", "R", false, Color.white, Color.white, UiType.Label, new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(34f, 34f));
            U.Text(rider, "Name", "Rider", UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(48f, -2f), new Vector2(160f, 24f));
            U.Text(rider, "Meta", "FTP 220 W · 75 kg", UiType.Caption, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(48f, -25f), new Vector2(160f, 20f));
            Button settings = U.Secondary(root, "Settings", string.Empty, U.TopRight, new Vector2(-98f, -40f), new Vector2(HeaderH, HeaderH), UiType.Label);
            U.Icon(settings.transform, "Icon", LineIcons.Get("gear"), Color.white, U.Middle, Vector2.zero, new Vector2(22f, 22f));

            // The column: wordmark, title, greeting; the Ride card (the route's map and gradient profile, RIDE <route>,
            // ROUTES), Workouts and Split screen side by side, Garage and History, and the stats strip.
            RectTransform column = U.Column(root, "MenuColumn", true, MenuEdge, 0f, 0f, MenuWidth);
            U.Text(column, "Wordmark", "ZYCLE <color=#E30613>//</color> ZSIM", UiType.Label, U.TextDim, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(0f, -98f), new Vector2(400f, 24f)).characterSpacing = 14f;
            TMP_Text title = U.Text(column, "Title", K("home.title"), UiType.AtLeast(UiType.Title, 58f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(-2f, -120f), new Vector2(MenuWidth, 66f));
            title.enableAutoSizing = true;
            title.fontSizeMin = 40f;
            title.fontSizeMax = UiType.AtLeast(UiType.Title, 58f);
            // Two lines at size C: wrapped, not cut.
            TMP_Text greeting = U.Text(column, "Greeting", "Good evening.", UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(0f, -188f), new Vector2(MenuWidth, 60f), true);
            greeting.overflowMode = TextOverflowModes.Ellipsis;

            RectTransform hero = U.Column(column, "HeroPanel", false, 0f, CardTop, CardBottom, MenuWidth);
            Image heroImage = hero.gameObject.AddComponent<Image>();
            heroImage.sprite = U.Solid();
            heroImage.type = Image.Type.Sliced;
            heroImage.color = new Color(0.094f, 0.094f, 0.094f, 0.78f);
            heroImage.raycastTarget = false;
            RectTransform redEdge = U.Column(hero, "Edge", false, 0f, 0f, 0f, 4f);
            redEdge.gameObject.AddComponent<Image>().color = U.ZycleRed;
            Button ride = CardHeader(hero);

            // The chosen route: its map over its profile, drawn by HomeMenu through RouteGraphics; HomeMenu
            // shares the height between them as the card grows with the screen.
            var map = new GameObject("PictureMap", typeof(RectTransform), typeof(RectMask2D));
            map.transform.SetParent(hero, false);
            var mapRect = (RectTransform)map.transform;
            mapRect.anchorMin = Vector2.zero;
            mapRect.anchorMax = Vector2.one;
            mapRect.pivot = Vector2.zero;
            mapRect.offsetMin = new Vector2(22f, ProfileBottom + HeroProfileHeight + 8f);
            mapRect.offsetMax = new Vector2(-22f, -74f);
            foreach (string layer in new[] { "Roads", "Route", "Marks" })
            {
                var lines = new GameObject(layer, typeof(RectTransform), typeof(MinimapLines));
                lines.transform.SetParent(map.transform, false);
                lines.GetComponent<MinimapLines>().raycastTarget = false;
            }

            const float plotWidth = MenuWidth - 44f;
            RectTransform profile = U.Empty(hero, "PictureProfile", U.BottomLeft, new Vector2(22f, ProfileBottom), new Vector2(plotWidth, HeroProfileHeight));
            float slice = plotWidth / HeroProfileSlices;
            for (int i = 0; i < HeroProfileSlices; i++)
            {
                U.Bar(profile, "Slice" + i, U.TextFaint, U.BottomLeft, new Vector2(i * slice, 0f), new Vector2(slice - 1f, 8f));
            }

            for (int i = 0; i <= 5; i++)
            {
                TextAlignmentOptions align = i == 0 ? TextAlignmentOptions.Left : i == 5 ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;
                float x = 22f + plotWidth * i / 5f - (i == 0 ? 0f : i == 5 ? 90f : 45f);
                U.Text(hero, "Axis" + i, i == 0 ? "0 km" : string.Empty, UiType.Caption, U.TextFaint, FontStyles.Normal, align, U.BottomLeft, new Vector2(x, ProfileBottom - 22f), new Vector2(90f, 20f));
            }

            U.Text(hero, "PictureCaption", K("home.hero.caption"), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-22f, -76f), new Vector2(480f, 20f));
            U.Text(hero, "Continue", K("home.hero.continue"), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(22f, 160f), new Vector2(300f, 20f));
            TMP_Text routeName = U.Text(hero, "RouteName", K("home.hero.route"), UiType.AtLeast(UiType.H3, 34f), Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(22f, 116f), new Vector2(520f, 42f));
            routeName.fontWeight = FontWeight.Medium;
            routeName.overflowMode = TextOverflowModes.Ellipsis;
            GradeLegend(hero);
            TMP_Text routeMeta = U.Text(hero, "RouteMeta", "Routes · Coast Loop fixture · 2.0 km · 40 m up", UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(22f, 84f), new Vector2(plotWidth, 28f));
            routeMeta.overflowMode = TextOverflowModes.Ellipsis;
            // No time, weather or traffic chips: the rider cannot change them.
            Button heroRide = U.Cta(hero, "RideButton", K("home.hero.ride"), U.BottomLeft, new Vector2(22f, 20f), new Vector2(plotWidth - 180f, 56f), UiType.AtLeast(UiType.Label, 20f));
            Button heroChange = U.Secondary(hero, "ChangeButton", K("home.hero.change"), U.BottomRight, new Vector2(-22f, 20f), new Vector2(170f, 56f), UiType.Label);

            // Everything under the Ride card, hidden with it while a panel is open.
            RectTransform body = U.Column(column, "MenuBody", false, 0f, 0f, 0f, MenuWidth);
            const float half = (MenuWidth - 10f) / 2f;
            Button workouts = Tile(body, "Workouts", "workout", K("home.workouts"), K("home.workouts.sub"), new Vector2(0f, TilesBottom), half);
            Button split = Tile(body, "SplitScreen", "split", K("home.split"), K("home.split.sub"), new Vector2(half + 10f, TilesBottom), half);
            Button garage = SmallButton(body, "Garage", "kit", K("home.garage"), new Vector2(0f, SmallBottom), half);
            Button history = SmallButton(body, "History", "history", K("home.history"), new Vector2(half + 10f, SmallBottom), half);

            RectTransform strip = U.Glass(body, "Stats", U.Glass(), Color.white, U.BottomLeft, new Vector2(0f, StatsBottom), new Vector2(MenuWidth, StatsHeight));
            const float cell = MenuWidth / 3f;
            StatCell(strip, "ThisWeek", K("home.stat.week"), K("home.stat.week.empty"), 0f, cell, false, out TMP_Text weekValue, out TMP_Text weekMeta, out _);
            StatCell(strip, "LastRide", K("home.stat.last"), K("home.stat.last.empty"), cell, cell, true, out TMP_Text lastValue, out TMP_Text lastMeta, out Button lastRide);
            StatCell(strip, "LastWorkout", K("home.stat.last_workout"), K("home.stat.last_workout.empty"), cell * 2f, cell, true, out TMP_Text lastWorkoutValue, out TMP_Text lastWorkoutMeta, out Button lastWorkout);

            // No key: HomeMenu writes home.footer with the app's version, and the locale beside it.
            U.Text(root, "Footer", "ZSim", UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Right, U.BottomRight, new Vector2(-200f, 10f), new Vector2(200f, 22f));
            U.Text(root, "Locale", "EN · metric", UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Right, U.BottomRight, new Vector2(-MenuEdge, 10f), new Vector2(300f, 22f));

            // Panels the placeholder entries open in place of the hero card.
            Button[] backs = new Button[4];
            GameObject workoutsPanel = Panel(root, "WorkoutsPanel", K("workouts.title"), out TMP_Text workoutsBody, out backs[0]);
            GameObject garagePanel = Panel(root, "GaragePanel", K("garage.title"), out TMP_Text garageBody, out backs[1]);
            GameObject historyPanel = Panel(root, "HistoryPanel", K("history.title"), out TMP_Text historyBody, out backs[2]);
            GameObject settingsPanel = Panel(root, "SettingsPanel", K("settings.title"), out TMP_Text settingsBody, out backs[3]);
            settingsBody.gameObject.SetActive(false);
            U.Text(settingsPanel.transform, "QualityLabel", K("settings.quality"), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -100f), new Vector2(400f, 24f));
            string[] tiers = { "LOW", "MEDIUM", "HIGH", "ULTRA" };
            string[] tierKeys = { "settings.quality.low", "settings.quality.medium", "settings.quality.high", "settings.quality.ultra" };
            var qualityButtons = new Button[tiers.Length];
            for (int i = 0; i < tiers.Length; i++)
            {
                qualityButtons[i] = U.Secondary(settingsPanel.transform, "Quality" + tiers[i], K(tierKeys[i]), U.TopLeft, new Vector2(32f + i * 190f, -130f), new Vector2(176f, 52f));
            }

            U.Text(settingsPanel.transform, "HudLabel", K("settings.hud"), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -220f), new Vector2(400f, 24f));
            string[] presets = { "MINIMAL", "STANDARD", "DATA-RICH" };
            string[] presetKeys = { "settings.hud.minimal", "settings.hud.standard", "settings.hud.datarich" };
            var presetButtons = new Button[presets.Length];
            for (int i = 0; i < presets.Length; i++)
            {
                presetButtons[i] = U.Secondary(settingsPanel.transform, "Hud" + presets[i], K(presetKeys[i]), U.TopLeft, new Vector2(32f + i * 190f, -250f), new Vector2(176f, 52f));
            }

            U.TextColumn(settingsPanel.transform, "SettingsNotes", "Quality tiers are Low, Medium, High and Ultra; the ride starts on the tier chosen here on this machine. The HUD preset is stored for the ride HUD. Audio, controls and language come later.", UiType.Body, U.TextDim, 32f, 340f, 90f, ColumnWidth - 64f);

            var qualityObject = new GameObject("Quality");
            QualityTierController quality = qualityObject.AddComponent<QualityTierController>();

            HomeMenu menu = canvas.gameObject.AddComponent<HomeMenu>();
            var so = new SerializedObject(menu);
            so.FindProperty("ride").objectReferenceValue = ride;
            so.FindProperty("workouts").objectReferenceValue = workouts;
            so.FindProperty("garage").objectReferenceValue = garage;
            so.FindProperty("history").objectReferenceValue = history;
            so.FindProperty("split").objectReferenceValue = split;
            so.FindProperty("lastRide").objectReferenceValue = lastRide;
            so.FindProperty("lastWorkout").objectReferenceValue = lastWorkout;
            so.FindProperty("menuBody").objectReferenceValue = body.gameObject;
            so.FindProperty("settings").objectReferenceValue = settings;
            so.FindProperty("heroRide").objectReferenceValue = heroRide;
            so.FindProperty("heroChange").objectReferenceValue = heroChange;
            so.FindProperty("bikeChip").objectReferenceValue = bikeChip;
            so.FindProperty("heartRateChip").objectReferenceValue = heartRateChip;
            so.FindProperty("greeting").objectReferenceValue = greeting;
            so.FindProperty("lastWorkoutValue").objectReferenceValue = lastWorkoutValue;
            so.FindProperty("lastWorkoutMeta").objectReferenceValue = lastWorkoutMeta;
            so.FindProperty("weekValue").objectReferenceValue = weekValue;
            so.FindProperty("weekMeta").objectReferenceValue = weekMeta;
            so.FindProperty("lastValue").objectReferenceValue = lastValue;
            so.FindProperty("lastMeta").objectReferenceValue = lastMeta;
            so.FindProperty("riderCard").objectReferenceValue = rider;
            so.FindProperty("heroPanel").objectReferenceValue = hero.gameObject;
            so.FindProperty("fixtureRoute").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(DemoRideSetup.RoutePath);
            so.FindProperty("workoutsPanel").objectReferenceValue = workoutsPanel;
            so.FindProperty("garagePanel").objectReferenceValue = garagePanel;
            so.FindProperty("historyPanel").objectReferenceValue = historyPanel;
            so.FindProperty("settingsPanel").objectReferenceValue = settingsPanel;
            so.FindProperty("workoutsBody").objectReferenceValue = workoutsBody;
            so.FindProperty("garageBody").objectReferenceValue = garageBody;
            so.FindProperty("historyBody").objectReferenceValue = historyBody;
            so.FindProperty("quality").objectReferenceValue = quality;
            SetArray(so.FindProperty("backButtons"), backs);
            SetArray(so.FindProperty("qualityButtons"), qualityButtons);
            SetArray(so.FindProperty("hudPresetButtons"), presetButtons);
            so.ApplyModifiedPropertiesWithoutUndo();

            MenuScreenshot shot = canvas.gameObject.AddComponent<MenuScreenshot>();
            var shotSo = new SerializedObject(shot);
            shotSo.FindProperty("fileName").stringValue = "00-home.png";
            shotSo.FindProperty("nextScene").stringValue = AppFlow.DevicesScene;
            shotSo.FindProperty("delayS").floatValue = 3.4f;
            shotSo.ApplyModifiedPropertiesWithoutUndo();

            // The Zycle splash sits last on the canvas (on top) and fades itself out on the first start of the app.
            BrandSetup.AddSplash(root);

            EditorSceneManager.SaveScene(scene, ZSimScenes.Home);
            Debug.Log("ZSim Home scene created at " + ZSimScenes.Home);
        }

        public static void CreateDevices()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneCamera();
            Canvas canvas = U.Canvas("Devices", U.Bg1);
            Transform root = canvas.transform;
            Sprite glass = U.Glass();

            Button back = U.Secondary(root, "Back", "‹", U.TopLeft, new Vector2(48f, -48f), new Vector2(56f, 56f), UiType.AtLeast(UiType.H3, 34f));
            U.Text(root, "Title", K("app.devices.title"), UiType.Display, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(124f, -32f), new Vector2(600f, 96f));
            TMP_Text bluetoothChip = U.Pill(root, "BluetoothChip", "Bluetooth", false, Color.white, U.TextDim, UiType.Label, U.TopRight, new Vector2(-48f, -56f), new Vector2(380f, 40f));

            // Smart bike card.
            RectTransform bikeCard = Card(root, "BikeCard", glass, K("app.devices.bike"), K("app.devices.bike.sub"), "bike", false, 36f, 994f, out TMP_Text bikeStatus, out Button bikeRescan);
            RectTransform bikeList = U.Empty(bikeCard, "List", U.TopLeft, new Vector2(24f, -112f), new Vector2(946f, 240f));
            GameObject bikeRowTemplate = RowTemplate(bikeList, "RowTemplate", 946f);
            RectTransform demoRow = Row(bikeList, "DemoRow", 946f, new Vector2(0f, -240f), K("app.devices.demo.name"), K("app.devices.demo.badge"), true, K("app.devices.demo.meta"), out Button demoUse, out TMP_Text demoUseLabel, false);
            demoRow.gameObject.SetActive(true);
            TMP_Text bikeHint = U.Text(bikeCard, "Hint", "Not listed? Switch the bike on and close other apps that use it.", UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(24f, 14f), new Vector2(946f, 30f), true);

            // Bike connected panel, pinned to the bottom.
            RectTransform bikePanel = U.Glass(root, "BikePanel", glass, Color.white, U.BottomLeft, new Vector2(36f, 56f), new Vector2(994f, 280f));
            TMP_Text bikeName = U.Text(bikePanel, "Name", "Demo bike (simulated)", UiType.AtLeast(UiType.H3, 34f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -20f), new Vector2(600f, 42f));
            TMP_Text bikeBadge = U.Pill(bikePanel, "Badge", "DEMO", true, U.ZycleRed, Color.white, UiType.Label, U.TopLeft, new Vector2(24f, -70f), new Vector2(170f, 28f));
            TMP_Text bikeMeta = U.Text(bikePanel, "Meta", "Always available", UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -104f), new Vector2(760f, 32f));
            ShrinkToFloor(bikeMeta);
            TMP_Text bikeState = U.Text(bikePanel, "State", "Ready", UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -138f), new Vector2(760f, 32f));
            ShrinkToFloor(bikeState);
            U.Text(bikePanel, "PreviewLabel", K("app.devices.preview"), UiType.Caption, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -174f), new Vector2(600f, 24f));
            TMP_Text bikePower = U.Text(bikePanel, "Power", "0", UiType.AtLeast(UiType.H2, 56f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -198f), new Vector2(160f, 64f));
            U.Text(bikePanel, "PowerUnit", "W", UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(150f, -226f), new Vector2(60f, 26f));
            TMP_Text bikeCadence = U.Text(bikePanel, "Cadence", "0", UiType.AtLeast(UiType.H2, 56f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(240f, -198f), new Vector2(160f, 64f));
            U.Text(bikePanel, "CadenceUnit", "rpm", UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(366f, -226f), new Vector2(60f, 26f));
            TMP_Text reconnecting = U.Pill(bikePanel, "Reconnecting", K("app.devices.reconnecting"), true, U.Warn, U.Ink, UiType.Label, U.TopRight, new Vector2(-24f, -22f), new Vector2(160f, 30f));
            reconnecting.transform.parent.gameObject.SetActive(false);
            // No BIKE SETUP button or pages: not in the first release.
            Button bikeDisconnect = U.Secondary(bikePanel, "DisconnectButton", K("app.devices.disconnect"), U.BottomRight, new Vector2(-156f, 24f), new Vector2(150f, 44f), UiType.Label);
            Button bikeForget = U.Secondary(bikePanel, "ForgetButton", K("app.devices.forget"), U.BottomRight, new Vector2(-24f, 24f), new Vector2(120f, 44f), UiType.Label);
            bikePanel.gameObject.SetActive(false);


            // Heart rate card and panel.
            RectTransform heartCard = Card(root, "HeartRateCard", glass, K("app.devices.hr"), K("app.devices.hr.sub"), "heart", true, 36f, 822f, out TMP_Text heartStatus, out Button heartRescan);
            RectTransform heartList = U.Empty(heartCard, "List", U.TopLeft, new Vector2(24f, -112f), new Vector2(774f, 300f));
            GameObject heartRowTemplate = RowTemplate(heartList, "RowTemplate", 774f);
            U.Text(heartCard, "Hint", K("app.devices.hr.hint"), UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(24f, 14f), new Vector2(774f, 30f), true);
            RectTransform heartPanel = U.Glass(root, "HeartRatePanel", glass, Color.white, U.BottomRight, new Vector2(-36f, 56f), new Vector2(822f, 280f));
            TMP_Text heartName = U.Text(heartPanel, "Name", "Heart rate sensor", UiType.AtLeast(UiType.H3, 34f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -20f), new Vector2(600f, 42f));
            TMP_Text heartMeta = U.Text(heartPanel, "Meta", "Chest strap", UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -68f), new Vector2(600f, 32f));
            ShrinkToFloor(heartMeta);
            TMP_Text heartBpm = U.Text(heartPanel, "Bpm", "0", UiType.AtLeast(UiType.H2, 56f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -150f), new Vector2(160f, 64f));
            U.Text(heartPanel, "BpmUnit", K("app.devices.bpm"), UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(150f, -178f), new Vector2(60f, 24f));
            TMP_Text heartReconnecting = U.Pill(heartPanel, "Reconnecting", K("app.devices.reconnecting"), true, U.Warn, U.Ink, UiType.Label, U.TopRight, new Vector2(-24f, -22f), new Vector2(160f, 30f));
            heartReconnecting.transform.parent.gameObject.SetActive(false);
            Button heartDisconnect = U.Secondary(heartPanel, "DisconnectButton", K("app.devices.disconnect"), U.BottomRight, new Vector2(-156f, 24f), new Vector2(150f, 44f), UiType.Label);
            Button heartForget = U.Secondary(heartPanel, "ForgetButton", K("app.devices.forget"), U.BottomRight, new Vector2(-24f, 24f), new Vector2(120f, 44f), UiType.Label);
            heartPanel.gameObject.SetActive(false);

            U.Text(root, "Footer", K("app.devices.footer"), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(52f, 20f), new Vector2(900f, 24f));

            // Bluetooth permission panel (centred; Android shows it when a permission is denied).
            RectTransform permission = U.Glass(root, "PermissionPanel", glass, Color.white, U.Middle, Vector2.zero, new Vector2(760f, 300f));
            permission.GetComponent<Image>().raycastTarget = true;
            U.Bar(permission, "Tab", U.ZycleRed, U.TopLeft, new Vector2(32f, 0f), new Vector2(56f, 4f));
            U.Text(permission, "Title", K("app.devices.permission.title"), UiType.AtLeast(UiType.H3, 30f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -24f), new Vector2(696f, 40f));
            TMP_Text permissionText = U.Text(permission, "Body", string.Empty, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(32f, -72f), new Vector2(696f, 140f), true);
            ShrinkToFloor(permissionText);
            Button permissionRetry = U.Primary(permission, "RetryButton", K("app.devices.permission.retry"), U.BottomLeft, new Vector2(32f, 24f), new Vector2(200f, 50f), UiType.Label);
            Button permissionClose = U.Secondary(permission, "CloseButton", K("app.devices.permission.skip"), U.BottomRight, new Vector2(-32f, 24f), new Vector2(240f, 50f), UiType.Label);
            permission.gameObject.SetActive(false);

            // Bluetooth diagnostics: a collapsible column in place of the heart-rate column (the Android plugin's event log; the bridge status on Windows).
            Button diagnosticsToggle = U.Secondary(root, "DiagnosticsButton", K("app.devices.diagnostics"), U.BottomRight, new Vector2(-48f, 12f), new Vector2(190f, 36f), UiType.Label);
            RectTransform diagnostics = U.GlassColumn(root, "DiagnosticsPanel", glass, Color.white, true, 36f, 150f, 56f, 822f);
            diagnostics.GetComponent<Image>().raycastTarget = true;
            U.Bar(diagnostics, "Tab", U.ZycleRed, U.TopLeft, new Vector2(24f, 0f), new Vector2(56f, 4f));
            U.Text(diagnostics, "Title", K("app.devices.diagnostics.title"), UiType.AtLeast(UiType.H3, 30f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -24f), new Vector2(700f, 40f));
            TMP_Text diagnosticsStatus = U.Text(diagnostics, "Status", string.Empty, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(24f, -70f), new Vector2(774f, 64f), true);
            ShrinkToFloor(diagnosticsStatus);
            TMP_Text diagnosticsText = U.TextColumn(diagnostics, "Log", string.Empty, UiType.Caption, U.TextDim, 24f, 142f, 80f, 774f);
            Button diagnosticsClose = U.Secondary(diagnostics, "CloseButton", K("app.devices.diagnostics.close"), U.BottomRight, new Vector2(-24f, 24f), new Vector2(120f, 44f), UiType.Label);
            diagnostics.gameObject.SetActive(false);

            DevicesScreen screen = canvas.gameObject.AddComponent<DevicesScreen>();
            var so = new SerializedObject(screen);
            so.FindProperty("back").objectReferenceValue = back;
            so.FindProperty("bluetoothChip").objectReferenceValue = bluetoothChip;
            so.FindProperty("bikeRescan").objectReferenceValue = bikeRescan;
            so.FindProperty("bikeStatus").objectReferenceValue = bikeStatus;
            so.FindProperty("bikeList").objectReferenceValue = bikeList;
            so.FindProperty("bikeRowTemplate").objectReferenceValue = bikeRowTemplate;
            so.FindProperty("demoUse").objectReferenceValue = demoUse;
            so.FindProperty("demoUseLabel").objectReferenceValue = demoUseLabel;
            so.FindProperty("bikeHint").objectReferenceValue = bikeHint;
            so.FindProperty("bikePanel").objectReferenceValue = bikePanel.gameObject;
            so.FindProperty("bikeCard").objectReferenceValue = bikeCard.gameObject;
            so.FindProperty("heartRateCard").objectReferenceValue = heartCard.gameObject;
            so.FindProperty("bikeName").objectReferenceValue = bikeName;
            so.FindProperty("bikeBadge").objectReferenceValue = bikeBadge;
            so.FindProperty("bikeMeta").objectReferenceValue = bikeMeta;
            so.FindProperty("bikeState").objectReferenceValue = bikeState;
            so.FindProperty("bikePower").objectReferenceValue = bikePower;
            so.FindProperty("bikeCadence").objectReferenceValue = bikeCadence;
            so.FindProperty("bikeReconnecting").objectReferenceValue = reconnecting.transform.parent.gameObject;
            so.FindProperty("bikeDisconnect").objectReferenceValue = bikeDisconnect;
            so.FindProperty("bikeForget").objectReferenceValue = bikeForget;
            so.FindProperty("heartRateRescan").objectReferenceValue = heartRescan;
            so.FindProperty("heartRateStatus").objectReferenceValue = heartStatus;
            so.FindProperty("heartRateList").objectReferenceValue = heartList;
            so.FindProperty("heartRateRowTemplate").objectReferenceValue = heartRowTemplate;
            so.FindProperty("heartRatePanel").objectReferenceValue = heartPanel.gameObject;
            so.FindProperty("heartRateName").objectReferenceValue = heartName;
            so.FindProperty("heartRateMeta").objectReferenceValue = heartMeta;
            so.FindProperty("heartRateBpm").objectReferenceValue = heartBpm;
            so.FindProperty("heartRateReconnecting").objectReferenceValue = heartReconnecting.transform.parent.gameObject;
            so.FindProperty("heartRateDisconnect").objectReferenceValue = heartDisconnect;
            so.FindProperty("heartRateForget").objectReferenceValue = heartForget;
            so.FindProperty("permissionPanel").objectReferenceValue = permission.gameObject;
            so.FindProperty("permissionText").objectReferenceValue = permissionText;
            so.FindProperty("permissionRetry").objectReferenceValue = permissionRetry;
            so.FindProperty("permissionClose").objectReferenceValue = permissionClose;
            so.FindProperty("diagnosticsToggle").objectReferenceValue = diagnosticsToggle;
            so.FindProperty("diagnosticsPanel").objectReferenceValue = diagnostics.gameObject;
            so.FindProperty("diagnosticsStatus").objectReferenceValue = diagnosticsStatus;
            so.FindProperty("diagnosticsText").objectReferenceValue = diagnosticsText;
            so.FindProperty("diagnosticsClose").objectReferenceValue = diagnosticsClose;
            so.ApplyModifiedPropertiesWithoutUndo();

            MenuScreenshot shot = canvas.gameObject.AddComponent<MenuScreenshot>();
            var shotSo = new SerializedObject(shot);
            shotSo.FindProperty("fileName").stringValue = "00-devices.png";
            shotSo.FindProperty("nextScene").stringValue = AppFlow.RoutesScene;
            shotSo.FindProperty("delayS").floatValue = 8f;
            shotSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ZSimScenes.Devices);
            Debug.Log("ZSim Devices scene created at " + ZSimScenes.Devices);
        }

        /// <summary>Ride → Routes: category tabs, the route list (profile strip, length, ascent, difficulty, source) and the detail card with RIDE.</summary>
        public static void CreateRoutes()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneCamera();
            Canvas canvas = U.Canvas("Routes", U.Bg1);
            Transform root = canvas.transform;
            Sprite glass = U.Glass();

            Button back = U.Secondary(root, "Back", "‹", U.TopLeft, new Vector2(48f, -48f), new Vector2(56f, 56f), UiType.AtLeast(UiType.H3, 34f));
            U.Text(root, "Title", K("app.routes.title"), UiType.Display, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(124f, -32f), new Vector2(600f, 96f));
            // No header hint: it described keys, and its GPX line repeated the footer's (routes.folder).
            // In RouteCategories.DisplayOrder after ALL (RoutesScreen maps the tab index through it).
            // Six tabs (City, Mountains and Sea became OTHERS), 250 px each (size C).
            string[] tabs = { "ALL", "W1", "W2", "GRAND TOURS", "OTHERS", "CUSTOM" };
            string[] tabKeys = { "app.routes.tab.all", "app.routes.tab.w1", "app.routes.tab.w2", "app.routes.tab.grandtours", "app.routes.tab.others", "app.routes.tab.custom" };
            var tabButtons = new Button[tabs.Length];
            for (int i = 0; i < tabs.Length; i++)
            {
                tabButtons[i] = U.Secondary(root, "Tab" + tabs[i], K(tabKeys[i]), U.TopLeft, new Vector2(48f + i * 260f, -136f), new Vector2(250f, 44f), UiType.Label);
            }

            RectTransform list = U.Column(root, "List", false, 48f, 200f, 40f, 1000f);
            GameObject rowTemplate = RouteRow(list, glass);
            TMP_Text empty = U.Text(list, "Empty", string.Empty, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(8f, -16f), new Vector2(984f, 90f), true);
            empty.gameObject.SetActive(false);
            // Pager under the rows (six or more per page, RoutesScreen.FitRows) and the drop folder for the rider's GPX files.
            Button previousPage = U.Secondary(list, "PreviousPage", "‹", U.BottomLeft, new Vector2(0f, 8f), new Vector2(44f, 36f), UiType.AtLeast(UiType.Label, 20f));
            Button nextPage = U.Secondary(list, "NextPage", "›", U.BottomLeft, new Vector2(52f, 8f), new Vector2(44f, 36f), UiType.AtLeast(UiType.Label, 20f));
            TMP_Text pageText = U.Text(list, "PageText", string.Empty, UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(108f, 10f), new Vector2(260f, 32f));
            // Two lines above the pager (one line was cut at 5:3); an ellipsis guards the end.
            TMP_Text folderText = U.Text(list, "FolderText", string.Empty, UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.BottomLeft, U.BottomLeft, new Vector2(0f, 50f), new Vector2(1000f, 44f), true);
            folderText.overflowMode = TextOverflowModes.Ellipsis;

            RectTransform detail = U.GlassColumn(root, "Detail", glass, Color.white, true, 48f, 200f, 40f, 760f);
            U.Bar(detail, "Tab", U.ZycleRed, U.TopLeft, new Vector2(32f, 0f), new Vector2(56f, 4f));
            TMP_Text detailName = U.Text(detail, "Name", "COAST LOOP", UiType.AtLeast(UiType.H2, 40f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -28f), new Vector2(696f, 50f));
            detailName.overflowMode = TextOverflowModes.Ellipsis;
            // Size C: the meta line wraps onto two lines.
            TMP_Text detailMeta = U.Text(detail, "Meta", string.Empty, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(32f, -84f), new Vector2(696f, 58f), true);
            TMP_Text detailTheme = U.Pill(detail, "Theme", "Coast world", false, Color.white, U.TextDim, UiType.Label, U.TopLeft, new Vector2(32f, -150f), new Vector2(200f, 36f));
            TMP_Text detailDescription = U.TextColumn(detail, "Description", string.Empty, UiType.Body, U.TextDim, 32f, 198f, 424f, 696f);
            TMP_Text detailSource = U.Text(detail, "Source", string.Empty, UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.BottomLeft, new Vector2(32f, RoutesScreen.SourceY), new Vector2(696f, 62f), true);
            RectTransform profile = U.Empty(detail, "Profile", U.BottomLeft, new Vector2(32f, 100f), new Vector2(696f, RoutesScreen.DetailProfileHeight));
            var detailSlices = new RectTransform[RoutesScreen.DetailProfileSlices];
            var detailImages = new Image[RoutesScreen.DetailProfileSlices];
            float pitch = 696f / RoutesScreen.DetailProfileSlices;
            for (int k = 0; k < RoutesScreen.DetailProfileSlices; k++)
            {
                Image slice = U.Bar(profile, "Slice" + k, U.TextDim, U.BottomLeft, new Vector2(k * pitch, 0f), new Vector2(pitch - 2f, 30f));
                detailSlices[k] = slice.rectTransform;
                detailImages[k] = slice;
            }

            Button ride = U.Cta(detail, "RideButton", K("app.routes.ride"), U.BottomLeft, new Vector2(32f, 28f), new Vector2(400f, 56f), UiType.AtLeast(UiType.Label, 22f));

            var routesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(DemoRideSetup.RoutePath);
            var gpx = new List<TextAsset>();
            foreach (string guid in AssetDatabase.FindAssets("t:TextAsset", new[] { "Assets/ZSim/Demo/Routes" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".gpx.xml"))
                {
                    gpx.Add(AssetDatabase.LoadAssetAtPath<TextAsset>(path));
                }
            }

            RoutesScreen screen = canvas.gameObject.AddComponent<RoutesScreen>();
            var so = new SerializedObject(screen);
            so.FindProperty("coastLoopJson").objectReferenceValue = routesJson;
            SetArray(so.FindProperty("gpxAssets"), gpx.ToArray());
            so.FindProperty("back").objectReferenceValue = back;
            SetArray(so.FindProperty("categoryTabs"), tabButtons);
            so.FindProperty("list").objectReferenceValue = list;
            so.FindProperty("rowTemplate").objectReferenceValue = rowTemplate;
            so.FindProperty("emptyText").objectReferenceValue = empty;
            so.FindProperty("previousPage").objectReferenceValue = previousPage;
            so.FindProperty("nextPage").objectReferenceValue = nextPage;
            so.FindProperty("pageText").objectReferenceValue = pageText;
            so.FindProperty("folderText").objectReferenceValue = folderText;
            so.FindProperty("detail").objectReferenceValue = detail.gameObject;
            so.FindProperty("detailName").objectReferenceValue = detailName;
            so.FindProperty("detailMeta").objectReferenceValue = detailMeta;
            so.FindProperty("detailDescription").objectReferenceValue = detailDescription;
            so.FindProperty("detailSource").objectReferenceValue = detailSource;
            so.FindProperty("detailTheme").objectReferenceValue = detailTheme;
            SetArray(so.FindProperty("detailSlices"), detailSlices);
            SetArray(so.FindProperty("detailSliceImages"), detailImages);
            so.FindProperty("rideButton").objectReferenceValue = ride;
            so.ApplyModifiedPropertiesWithoutUndo();

            MenuScreenshot shot = canvas.gameObject.AddComponent<MenuScreenshot>();
            var shotSo = new SerializedObject(shot);
            shotSo.FindProperty("fileName").stringValue = "00-routes.png";
            shotSo.FindProperty("nextScene").stringValue = AppFlow.DemoRideScene;
            shotSo.FindProperty("delayS").floatValue = 2f;
            shotSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ZSimScenes.Routes);
            Debug.Log("ZSim Routes scene created at " + ZSimScenes.Routes);
        }

        /// <summary>The inactive route row the picker clones: a selectable glass row with name, meta, source, difficulty dots, a 16-slice profile and a RIDE button.</summary>
        private static GameObject RouteRow(RectTransform list, Sprite glass)
        {
            // Size C: the world moved to the source line so the meta line is not cut; 100 tall keeps six rows on 20:9.
            RectTransform row = U.Glass(list, "RowTemplate", U.Solid(), Color.white, U.TopLeft, Vector2.zero, new Vector2(1000f, RoutesScreen.RowHeight));
            Image image = row.GetComponent<Image>();
            image.raycastTarget = true;
            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            U.Colours(button, new Color(1f, 1f, 1f, 0f), U.Hover, U.Press, U.Hover);
            U.Glass(row, "Frame", glass, Color.white, U.TopLeft, Vector2.zero, new Vector2(1000f, RoutesScreen.RowHeight));
            // The chosen route's red bar; RoutesScreen shows it on the row whose detail is open.
            U.Bar(row, "ChosenBar", U.ZycleRed, U.TopLeft, Vector2.zero, new Vector2(4f, RoutesScreen.RowHeight)).enabled = false;
            U.Text(row, "Name", "Route", UiType.H3, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -6f), new Vector2(586f, 36f)).overflowMode = TextOverflowModes.Ellipsis;
            U.Text(row, "Meta", string.Empty, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -41f), new Vector2(586f, 30f));
            U.Text(row, "Source", string.Empty, UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -71f), new Vector2(586f, 24f)).overflowMode = TextOverflowModes.Ellipsis;
            U.Text(row, "Difficulty", string.Empty, UiType.Label, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(634f, -10f), new Vector2(140f, 26f));
            RectTransform strip = U.Empty(row, "Profile", U.TopLeft, new Vector2(634f, -48f), new Vector2(236f, 40f));
            float pitch = 236f / RoutesScreen.ListProfileSlices;
            for (int k = 0; k < RoutesScreen.ListProfileSlices; k++)
            {
                U.Bar(strip, "Slice" + k, U.TextDim, U.BottomLeft, new Vector2(k * pitch, 0f), new Vector2(pitch - 2f, 12f));
            }

            Button action = U.Secondary(row, "Action", string.Empty, new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(56f, 40f), UiType.Label);
            U.Icon(action.transform, "Arrow", LineIcons.Get("chev-right"), Color.white, U.Middle, Vector2.zero, new Vector2(24f, 24f));
            row.gameObject.SetActive(false);
            return row.gameObject;
        }

        /// <summary>The Home background video: a RawImage filling the screen at 16:9 (cropped, never stretched) with <see cref="HomeVideo"/>.</summary>
        private static void HomeVideoLayer(Transform root)
        {
            // A full-screen frame clips the 16:9 picture where the screen is narrower or wider.
            var frame = new GameObject("VideoFrame", typeof(RectTransform), typeof(RectMask2D));
            var frameRect = (RectTransform)frame.transform;
            frameRect.SetParent(root, false);
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            var go = new GameObject("Video", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            var rect = (RectTransform)go.transform;
            rect.SetParent(frameRect, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            // Pinned left: a screen narrower than 16:9 crops the right, under the menu, never the RooDol.
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(1920f, 1080f);
            AspectRatioFitter fitter = go.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;
            HomeVideo video = go.AddComponent<HomeVideo>();
            var clip = AssetDatabase.LoadAssetAtPath<UnityEngine.Video.VideoClip>("Assets/ZSim/Art/Video/MenuLoop.mp4");
            if (clip == null)
            {
                Debug.LogWarning("Home video clip not found; Home keeps its plain background");
            }

            var so = new SerializedObject(video);
            so.FindProperty("clip").objectReferenceValue = clip;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// The Ride card's header: the route mark, RIDE and its subtitle, a button across the card's top
        /// that opens the Ride menu (as the Ride entry did); tinted while hovered, pressed or focused.
        /// </summary>
        private static Button CardHeader(RectTransform card)
        {
            RectTransform row = U.Glass(card, "Ride", U.Solid(), Color.white, U.TopLeft, Vector2.zero, new Vector2(MenuWidth, 68f));
            row.anchorMax = new Vector2(1f, 1f);
            row.offsetMin = new Vector2(4f, row.offsetMin.y);
            row.offsetMax = new Vector2(0f, 0f);
            Image image = row.GetComponent<Image>();
            image.raycastTarget = true;
            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            U.Colours(button, new Color(1f, 1f, 1f, 0f), U.Hover, U.Press, U.Hover);
            U.Icon(row, "Icon", LineIcons.Get("route"), U.ZycleRed, new Vector2(0f, 0.5f), new Vector2(18f, -2f), new Vector2(34f, 34f));
            TMP_Text title = U.Text(row, "Title", K("home.ride"), UiType.AtLeast(UiType.H3, 30f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(64f, -15f), new Vector2(300f, 38f));
            title.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            TMP_Text sub = U.Text(row, "Subtitle", K("home.ride.sub"), UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-22f, -22f), new Vector2(470f, 24f));
            sub.overflowMode = TextOverflowModes.Ellipsis;
            return button;
        }

        /// <summary>A large entry tile (Workouts, Split screen): icon, title and subtitle, with room under the subtitle.</summary>
        private static Button Tile(Transform parent, string name, string icon, string title, string subtitle, Vector2 position, float width)
        {
            RectTransform tile = U.Glass(parent, name, U.Glass(), Color.white, U.BottomLeft, position, new Vector2(width, TileHeight));
            Image image = tile.GetComponent<Image>();
            image.raycastTarget = true;
            Button button = tile.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            U.Colours(button, Color.white, new Color(1.6f, 1.6f, 1.6f), new Color(1.9f, 1.9f, 1.9f), new Color(1.6f, 1.6f, 1.6f));
            SelectBar(tile, TileHeight);
            U.Icon(tile, "Icon", LineIcons.Get(icon), Color.white, U.TopLeft, new Vector2(20f, -16f), new Vector2(34f, 34f));
            TMP_Text text = U.Text(tile, "Title", title, UiType.H3, Color.white, FontStyles.Bold | FontStyles.UpperCase, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -60f), new Vector2(width - 40f, 36f));
            text.enableAutoSizing = true;
            text.fontSizeMin = 20f;
            text.fontSizeMax = UiType.H3;
            // The subtitle sat too close to the tile's foot; 24 px under it now.
            TMP_Text sub = U.Text(tile, "Subtitle", subtitle, UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -100f), new Vector2(width - 40f, 24f));
            sub.overflowMode = TextOverflowModes.Ellipsis;
            return button;
        }

        /// <summary>A small entry (Garage, History): an outlined button with its icon left of the label.</summary>
        private static Button SmallButton(Transform parent, string name, string icon, string label, Vector2 position, float width)
        {
            Button button = U.Secondary(parent, name, label, U.BottomLeft, position, new Vector2(width, SmallHeight), UiType.Label);
            TMP_Text text = button.GetComponentInChildren<TMP_Text>();
            text.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            text.margin = new Vector4(30f, 0f, 0f, 0f);
            U.Icon(button.transform, "Icon", LineIcons.Get(icon), Color.white, U.Middle, new Vector2(-62f, 0f), new Vector2(20f, 20f));
            return button;
        }

        /// <summary>
        /// One cell of the stats strip: label, value, one line of meta; Last ride and Last workout are buttons that open
        /// that ride's summary.
        /// </summary>
        private static void StatCell(RectTransform strip, string name, string label, string meta, float x, float width, bool button, out TMP_Text valueText, out TMP_Text metaText, out Button cellButton)
        {
            RectTransform cell = U.Empty(strip, name, U.TopLeft, new Vector2(x, 0f), new Vector2(width, StatsHeight));
            if (x > 0f)
            {
                U.Bar(cell, "Rule", new Color(1f, 1f, 1f, 0.12f), U.TopLeft, new Vector2(0f, -10f), new Vector2(1f, StatsHeight - 20f));
            }

            Image hit = cell.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = button;
            cellButton = cell.gameObject.AddComponent<Button>();
            cellButton.targetGraphic = hit;
            cellButton.interactable = button;
            U.Colours(cellButton, new Color(1f, 1f, 1f, 0f), U.Hover, U.Press, U.Hover);
            U.Text(cell, "Label", label, UiType.Label, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -7f), new Vector2(width - 28f, 24f));
            valueText = U.Text(cell, "Value", "—", UiType.Body, Color.white, FontStyles.UpperCase, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -31f), new Vector2(width - 28f, 28f));
            valueText.fontWeight = FontWeight.Medium;
            valueText.overflowMode = TextOverflowModes.Ellipsis;
            metaText = U.Text(cell, "Meta", meta, UiType.Caption, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -60f), new Vector2(width - 28f, 20f));
            metaText.overflowMode = TextOverflowModes.Ellipsis;
        }

        /// <summary>The gradient bands of the profile beside the route's name (the Ride menu's colours).</summary>
        private static void GradeLegend(RectTransform card)
        {
            RectTransform legend = U.Empty(card, "GradeLegend", U.BottomRight, new Vector2(-22f, 124f), new Vector2(270f, 20f));
            string[] labels = { "1–3 %", "3–6 %", "6–9 %" };
            float[] grades = { 2f, 4.5f, 7.5f };
            for (int i = 0; i < labels.Length; i++)
            {
                float x = i * 92f;
                U.Bar(legend, "Swatch" + i, DemoHud.BandColour(grades[i]), U.TopLeft, new Vector2(x, -6f), new Vector2(12f, 8f));
                U.Text(legend, "Label" + i, labels[i], UiType.Caption, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(x + 16f, 0f), new Vector2(74f, 20f));
            }
        }

        /// <summary>A 4 px red bar down the row's left edge, shown while the row is selected (<see cref="SelectionBar"/>).</summary>
        private static void SelectBar(RectTransform row, float height)
        {
            Image bar = U.Bar(row, "SelectBar", U.ZycleRed, U.TopLeft, Vector2.zero, new Vector2(4f, height));
            bar.enabled = false;
            var so = new SerializedObject(row.gameObject.AddComponent<SelectionBar>());
            so.FindProperty("bar").objectReferenceValue = bar;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A white line icon at the left of a top chip, the chip's text moved over to make room.</summary>
        private static void ChipIcon(TMP_Text chipText, string icon)
        {
            U.Icon(chipText.transform.parent, "Icon", LineIcons.Get(icon), Color.white, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(20f, 20f));
            chipText.margin = new Vector4(26f, 0f, 0f, 0f);
        }

        private static GameObject Panel(Transform parent, string name, string title, out TMP_Text body, out Button back)
        {
            // In place of the Ride card and everything under it: under the title, down to the stats strip's foot.
            RectTransform panel = U.GlassColumn(parent, name, U.Glass(), Color.white, true, ColumnEdge, ColumnTop, StatsBottom, ColumnWidth);
            U.Text(panel, "Title", title, UiType.AtLeast(UiType.H2, 40f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -26f), new Vector2(700f, 50f));
            body = U.TextColumn(panel, "Body", string.Empty, UiType.Body, U.TextDim, 32f, 96f, 96f, ColumnWidth - 64f);
            back = U.Secondary(panel, "BackButton", K("home.back"), U.BottomRight, new Vector2(-32f, 24f), new Vector2(150f, 48f), UiType.Label);
            panel.gameObject.SetActive(false);
            return panel.gameObject;
        }

        private static RectTransform Card(Transform parent, string name, Sprite glass, string title, string subtitle, string glyph, bool fromRight, float edge, float width, out TMP_Text status, out Button rescan)
        {
            RectTransform card = U.GlassColumn(parent, name, glass, Color.white, fromRight, edge, 150f, 352f, width);
            RectTransform frame = U.Glass(card, "Icon", U.Outline(), Color.white, U.TopLeft, new Vector2(24f, -24f), new Vector2(56f, 56f));
            U.Icon(frame, "Glyph", LineIcons.Get(glyph), Color.white, U.Middle, Vector2.zero, new Vector2(32f, 32f));
            U.Text(card, "Title", title, UiType.AtLeast(UiType.H3, 34f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(96f, -22f), new Vector2(500f, 40f));
            U.Text(card, "Subtitle", subtitle, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(96f, -62f), new Vector2(width - 280f, 24f));
            status = U.Text(card, "Status", string.Empty, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-190f, -44f), new Vector2(360f, 28f));
            rescan = U.Secondary(card, "Rescan", K("app.devices.rescan"), U.TopRight, new Vector2(-24f, -36f), new Vector2(150f, 44f), UiType.Label);
            return card;
        }

        /// <summary>The inactive row the devices screen clones per scan result.</summary>
        /// <summary>A long line shrinks, down to the floor, rather than run out of its box.</summary>
        private static void ShrinkToFloor(TMP_Text text)
        {
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = Mathf.Min(text.fontSize, UiType.Floor);
            text.enableAutoSizing = true;
        }

        private static GameObject RowTemplate(RectTransform list, string name, float width)
        {
            RectTransform row = Row(list, name, width, Vector2.zero, "Name", "MODEL", false, "ID …", out _, out _, true);
            row.gameObject.SetActive(false);
            return row.gameObject;
        }

        private static RectTransform Row(RectTransform list, string name, float width, Vector2 position, string title, string badge, bool solidBadge, string meta, out Button action, out TMP_Text actionLabel, bool withRssi)
        {
            RectTransform row = U.Glass(list, name, U.Glass(), Color.white, U.TopLeft, position, new Vector2(width, 72f));
            RectTransform frame = U.Glass(row, "Icon", U.Outline(), Color.white, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(48f, 48f));
            U.Icon(frame, "Glyph", LineIcons.Get("bluetooth"), U.TextDim, U.Middle, Vector2.zero, new Vector2(28f, 28f));
            U.Text(row, "Name", title, UiType.H3, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(76f, -10f), new Vector2(400f, 30f));
            U.Pill(row, "Badge", badge, solidBadge, solidBadge ? U.ZycleRed : Color.white, solidBadge ? Color.white : U.TextDim, UiType.Label, U.TopLeft, new Vector2(width - 440f, -22f), new Vector2(150f, 28f));
            U.Text(row, "Meta", meta, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(76f, -42f), new Vector2(width - 400f, 22f));
            if (withRssi)
            {
                for (int i = 0; i < 4; i++)
                {
                    U.Bar(row, "Rssi" + i, new Color(1f, 1f, 1f, 0.2f), new Vector2(1f, 0.5f), new Vector2(-200f + i * 11f, -8f + i * 2f), new Vector2(7f, 10f + i * 5f));
                }
            }

            action = solidBadge
                ? U.Secondary(row, "Action", "USE DEMO", new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(130f, 40f), UiType.Label)
                : U.Secondary(row, "Action", "CONNECT", new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(130f, 40f), UiType.Label);
            actionLabel = action.GetComponentInChildren<TMP_Text>();
            return row;
        }

        /// <summary>
        /// Home → GARAGE: a studio (dark floor fading into the
        /// background, a plinth with a red edge, key, fill and rim lights with soft shadows), the demo rider as the template
        /// the turntable dresses, and the screen's frame: title, preset row, RANDOMISE, RESET, DONE, the side panel and the
        /// viewer. <see cref="GarageScreen"/> builds the rest at run time.
        /// </summary>
        public static void CreateGarage()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Lights and ambience.
            Light key = new GameObject("KeyLight").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.96f, 0.9f);
            key.intensity = 1.3f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.75f;
            key.shadowNormalBias = 0.2f;
            key.shadowBias = 0.02f;
            key.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.sun = key;
            Light fill = new GameObject("FillLight").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.75f, 0.82f, 1f);
            fill.intensity = 0.45f;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(18f, 140f, 0f);
            Light rim = new GameObject("RimLight").AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.color = new Color(1f, 0.92f, 0.92f);
            rim.intensity = 0.8f;
            rim.shadows = LightShadows.None;
            rim.transform.rotation = Quaternion.Euler(28f, 200f, 0f);
            var ambient = new SphericalHarmonicsL2();
            ambient.AddAmbientLight(new Color(0.16f, 0.17f, 0.19f));
            ambient.AddDirectionalLight(Vector3.up, new Color(0.45f, 0.5f, 0.58f), 0.8f);
            ambient.AddDirectionalLight(Vector3.down, new Color(0.2f, 0.18f, 0.16f), 0.4f);
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = U.Bg1;
            RenderSettings.fogStartDistance = 9f;
            RenderSettings.fogEndDistance = 22f;
            RenderSettings.skybox = null;

            // Camera (the turntable places it every frame).
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = U.Bg1;
            camera.fieldOfView = 30f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 80f;
            camera.allowHDR = true;
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, -6f), Quaternion.Euler(9f, 0f, 0f));
            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<UniversalAdditionalCameraData>().renderShadows = true;

            // Floor, plinth and its red edge.
            Primitive("Floor", PrimitiveType.Plane, new Vector3(0f, -0.06f, 0f), new Vector3(8f, 1f, 8f), GarageMaterial("GarageFloor", new Color(0.075f, 0.078f, 0.09f), 0.15f));
            Primitive("Plinth", PrimitiveType.Cylinder, new Vector3(0f, -0.03f, 0f), new Vector3(2.6f, 0.03f, 2.6f), GarageMaterial("GaragePlinth", new Color(0.16f, 0.165f, 0.18f), 0.35f));
            Primitive("PlinthEdge", PrimitiveType.Cylinder, new Vector3(0f, -0.048f, 0f), new Vector3(2.68f, 0.012f, 2.68f), GarageMaterial("GaragePlinthEdge", U.ZycleRed, 0.5f));
            var stage = new GameObject("Stage");

            // The rider the turntable copies and dresses (the ride's own builder and materials).
            var template = new GameObject("RiderTemplate");
            DemoRiderBuilder.Build(template.transform, name => AssetDatabase.LoadAssetAtPath<Material>(DemoMaterials + "/" + name + ".mat"));
            template.SetActive(false);

            // The screen's frame.
            Canvas canvas = U.Canvas("Garage", null);
            Transform root = canvas.transform;
            U.Text(root, "Title", K("garage.title"), UiType.AtLeast(UiType.H2, 44f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(124f, -46f), new Vector2(200f, 60f));
            RectTransform presets = U.Empty(root, "Presets", U.TopLeft, new Vector2(330f, -24f), new Vector2(590f, 48f));
            TMP_Text renameHint = U.Text(root, "RenameHint", K("garage.rename"), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(330f, -80f), new Vector2(590f, 20f));
            Button randomise = U.Secondary(root, "Randomise", K("garage.randomise"), U.TopRight, new Vector2(-358f, -24f), new Vector2(190f, 48f), UiType.Label);
            Button reset = U.Secondary(root, "Reset", K("garage.reset"), U.TopRight, new Vector2(-196f, -24f), new Vector2(150f, 48f), UiType.Label);
            Button done = U.Cta(root, "Done", K("garage.done"), U.TopRight, new Vector2(-24f, -24f), new Vector2(160f, 48f), UiType.Label);
            RectTransform side = U.GlassColumn(root, "Side", U.Glass(), Color.white, true, 24f, 120f, 24f, 720f);

            var viewerObject = new GameObject("Viewer", typeof(RectTransform));
            viewerObject.transform.SetParent(root, false);
            var viewer = (RectTransform)viewerObject.transform;
            viewer.anchorMin = Vector2.zero;
            viewer.anchorMax = Vector2.one;
            viewer.pivot = new Vector2(0.5f, 0.5f);
            viewer.offsetMin = new Vector2(48f + GarageScreen.RailWidth, 24f);
            viewer.offsetMax = new Vector2(-768f, -120f);
            Image hit = viewerObject.AddComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;
            GarageTurntable turntable = viewerObject.AddComponent<GarageTurntable>();
            var turnSo = new SerializedObject(turntable);
            turnSo.FindProperty("template").objectReferenceValue = template.transform;
            turnSo.FindProperty("stage").objectReferenceValue = stage.transform;
            turnSo.FindProperty("viewCamera").objectReferenceValue = camera;
            turnSo.ApplyModifiedPropertiesWithoutUndo();

            GarageScreen screen = canvas.gameObject.AddComponent<GarageScreen>();
            var so = new SerializedObject(screen);
            so.FindProperty("side").objectReferenceValue = side;
            so.FindProperty("presetsRow").objectReferenceValue = presets;
            so.FindProperty("renameHint").objectReferenceValue = renameHint;
            so.FindProperty("randomise").objectReferenceValue = randomise;
            so.FindProperty("reset").objectReferenceValue = reset;
            so.FindProperty("done").objectReferenceValue = done;
            so.FindProperty("turntable").objectReferenceValue = turntable;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ZSimScenes.Garage);
            Debug.Log("ZSim Garage scene created at " + ZSimScenes.Garage);
        }

        private const string DemoMaterials = "Assets/ZSim/Demo/Materials";

        private static void Primitive(string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Material GarageMaterial(string name, Color colour, float smoothness)
        {
            string path = DemoMaterials + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>A baked label from strings.csv (<see cref="LocalizationSetup.K"/>).</summary>
        private static string K(string key) => LocalizationSetup.K(key);

        private static void SceneCamera()
        {
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = U.Bg1;
            camera.cullingMask = 0;
            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<UniversalAdditionalCameraData>();
        }

        private static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }
    }
}
