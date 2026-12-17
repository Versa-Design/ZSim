#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZSim.Core.Devices;
using ZSim.Core.Physics;
using ZSim.Core.Quality;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Builder;
using ZSim.Core.Workouts.Zwo;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The Home screen: the seven entries (Ride, Workouts, Garage, History,
    /// Devices, Settings, Demo), the connection chips and rider card in the header, and the right-hand panels the
    /// placeholder entries open in place of the hero card. Keyboard (arrows, Enter, Escape), mouse and touch all go
    /// through uGUI's event system; the scene builder (MenuSetup) wires every reference.
    /// </summary>
    public sealed class HomeMenu : MonoBehaviour
    {
        private static readonly Color Selected = UiRuntime.ZycleRed;
        private static readonly Color Unselected = new Color(1f, 1f, 1f, 0.12f);

        [Header("Entries")]
        [SerializeField] private Button? ride;
        [SerializeField] private Button? workouts;
        [SerializeField] private Button? garage;
        [SerializeField] private Button? history;
        /// <summary>The gear in the top bar (Settings left the entries; Devices went, the chips open it).</summary>
        [SerializeField] private Button? settings;
        /// <summary>The Split screen tile (it left the header to be the third large entry).</summary>
        [SerializeField] private Button? split;
        /// <summary>The stats strip's Last ride and Last workout cells: each opens that ride's summary.</summary>
        [SerializeField] private Button? lastRide;
        [SerializeField] private Button? lastWorkout;
        [SerializeField] private Button? heroRide;
        /// <summary>The hero card's CHANGE: opens the Ride menu to pick another route (point 1).</summary>
        [SerializeField] private Button? heroChange;

        [Header("Header")]
        [SerializeField] private TMP_Text? bikeChip;
        [SerializeField] private TMP_Text? heartRateChip;
        [SerializeField] private TMP_Text? greeting;
        /// <summary>The newest workout or test ride (in place of Next workout).</summary>
        [SerializeField] private TMP_Text? lastWorkoutValue;
        [SerializeField] private TMP_Text? lastWorkoutMeta;
        /// <summary>The This week and Last ride cards (they were never filled).</summary>
        [SerializeField] private TMP_Text? weekValue;
        [SerializeField] private TMP_Text? weekMeta;
        [SerializeField] private TMP_Text? lastValue;
        [SerializeField] private TMP_Text? lastMeta;
        /// <summary>The rider card top right; the two chips are laid out to its left.</summary>
        [SerializeField] private RectTransform? riderCard;

        [Header("Hero card")]
        [Tooltip("The ride's route when none is chosen (the Coast Loop fixture), for the preview.")]
        [SerializeField] private TextAsset? fixtureRoute;

        private static ZSim.Core.Routes.RouteTrack? fixtureTrack;
        private string drawnRouteId = string.Empty;
        private Vector2 drawnMapSize;

        [Header("Panels")]
        [SerializeField] private GameObject? heroPanel;
        /// <summary>Everything under the Ride card (tiles, small buttons, stats), hidden with it while a panel is open.</summary>
        [SerializeField] private GameObject? menuBody;
        [SerializeField] private GameObject? workoutsPanel;
        [SerializeField] private GameObject? garagePanel;
        [SerializeField] private GameObject? historyPanel;
        [SerializeField] private GameObject? settingsPanel;
        [SerializeField] private TMP_Text? workoutsBody;
        [SerializeField] private TMP_Text? garageBody;
        [SerializeField] private TMP_Text? historyBody;
        [SerializeField] private Button[] backButtons = Array.Empty<Button>();

        [Header("Settings")]
        [SerializeField] private QualityTierController? quality;
        [SerializeField] private Button[] qualityButtons = Array.Empty<Button>();
        [SerializeField] private Button[] hudPresetButtons = Array.Empty<Button>();

        private GameObject? openPanel;
        private GameObject? quitPanel;
        private GameObject? profilePanel;
        /// <summary>The fewest rows a list shows per page (more when the panel is taller).</summary>
        public const int MinRowsPerPage = 6;
        private int historyPerPage = MinRowsPerPage;
        /// <summary>Two-line History rows at size C: 72 tall every 76, six of them fit the 20:9 phone.</summary>
        private const float HistoryRowPitch = 76f;
        /// <summary>History rows start this far under the panel's top and end above the status line and pager (32 + 80 + 26 + 6).</summary>
        private const float HistoryTop = 96f;
        private const float HistoryBottom = 112f;

        /// <summary>The panel's inner width (MenuSetup's 950 wide panel less 32 each side).</summary>
        private const float PanelInner = 886f;

        // EDIT (or COPY) · DELETE · EXPORT .ZWO under a workout's description, in the detail column's 432 px: the first two
        // short, EXPORT .ZWO wider ("EXPORTAR .ZWO" touched the edges at 122 px on the tablet, 15 Dec 2026).
        private const float OwnButtonWidth = 120f;
        private const float OwnButtonStep = 128f;
        private const float ExportButtonWidth = WorkoutDetailWidth - 2f * OwnButtonStep;
        private readonly List<Button> historyRows = new List<Button>();
        private readonly List<TMP_Text> historyTitles = new List<TMP_Text>();
        private readonly List<TMP_Text> historyDates = new List<TMP_Text>();
        private readonly List<TMP_Text> historyStats = new List<TMP_Text>();
        private List<ZSim.Core.RideSummary.RideIndexEntry> historyEntries = new List<ZSim.Core.RideSummary.RideIndexEntry>();
        private Button? historyPrevious;
        private Button? historyNext;
        private TMP_Text? historyPageText;
        private int historyPage;
        private Button[] languageButtons = Array.Empty<Button>();
        private Button? mapButton;
#if ZSIM_TEST_TOOLS
        private Button? testToolsButton;
        private Button? fpsButton;
        private Button? demoBikeButton;
#endif
        private static bool reopenSettings;

        /// <summary>Set by the Garage's DONE: Home selects its GARAGE entry when it opens again.</summary>
        public static bool ReturnToGarage { get; set; }
        private int workoutsPerPage = MinRowsPerPage;
        // Size C: rows 50 tall every 55 in a 430 px column, under two rows of shelf tabs; six still fit 20:9.
        private const float WorkoutRowPitch = 55f;
        private const float WorkoutRowHeight = 50f;
        private const float WorkoutListWidth = 430f;
        private const float WorkoutDetailX = 32f + WorkoutListWidth + 24f;
        private const float WorkoutDetailWidth = 32f + PanelInner - WorkoutDetailX;
        private const float ShelfTop = 94f;
        private const float ShelfHeight = 44f;
        private const float ShelfGap = 8f;
        /// <summary>Workout rows start this far under the panel's top and end above the import bar (80 + 48 + 8).</summary>
        private const float WorkoutsTop = ShelfTop + 2f * ShelfHeight + ShelfGap + 14f;
        private const float WorkoutsBottom = 136f;
        private RectTransform? workoutList;
        private readonly List<Image> workoutRowMarks = new List<Image>();
        private readonly List<Button> workoutRows = new List<Button>();
        private readonly List<TMP_Text> workoutRowLabels = new List<TMP_Text>();
        private int workoutPage;
        private TMP_Text? workoutPageLabel;
        private Workout? selectedWorkout;

        /// <summary>The shelf the list shows (null: every workout) and the workouts on it, in library order.</summary>
        private WorkoutCategory? workoutShelf;
        private IReadOnlyList<Workout> listedWorkouts = Array.Empty<Workout>();
        private readonly List<(WorkoutCategory? Shelf, Button Button)> shelfButtons = new List<(WorkoutCategory?, Button)>();

        /// <summary>On the IMPORTED shelf, the files that could not be imported, listed after the workouts with their reason.</summary>
        private IReadOnlyList<WorkoutFileImportResult> listedFailures = Array.Empty<WorkoutFileImportResult>();
        private WorkoutFileImportResult? selectedFailure;
        private TMP_Text? workoutEmpty;
        private RectTransform? importBar;
        private Button? editWorkout;
        private Button? copyWorkout;
        private Button? deleteWorkout;
        private Button? exportWorkout;
        private TMP_Text? workoutStatus;
        private TMP_Text? historyStatus;
        private string? lastRideStem;
        private string? lastWorkoutStem;
        private Button? exitButton;

        /// <summary>The workouts the list shows now (tests and the UI tour).</summary>
        public IReadOnlyList<Workout> ListedWorkouts => listedWorkouts;

        /// <summary>The failed files the list shows after the workouts (IMPORTED shelf only).</summary>
        public IReadOnlyList<WorkoutFileImportResult> ListedFailures => listedFailures;

        /// <summary>The workout START would ride; null when a failed file or nothing is selected.</summary>
        public Workout? SelectedWorkout => selectedWorkout;

        private int ListedCount => listedWorkouts.Count + listedFailures.Count;
        private TMP_Text? ftpValue;
        private TMP_Text? workoutName;
        private TMP_Text? workoutMeta;
        private TMP_Text? workoutDescription;
        private RectTransform? workoutGraph;
        private Button? startWorkout;

        private void Start()
        {
            ride?.onClick.AddListener(AppFlow.LoadRoutes);
            heroRide?.onClick.AddListener(AppFlow.StartRide);
            heroChange?.onClick.AddListener(AppFlow.LoadRoutes);
            split?.onClick.AddListener(OpenSplitLobby);
            lastRide?.onClick.AddListener(() => OpenRide(lastRideStem));
            lastWorkout?.onClick.AddListener(() => OpenRide(lastWorkoutStem));
            workouts?.onClick.AddListener(() => ShowPanel(workoutsPanel));
            garage?.onClick.AddListener(AppFlow.LoadGarage);
            history?.onClick.AddListener(() => { FillHistory(); ShowPanel(historyPanel); });
            settings?.onClick.AddListener(() => ShowPanel(settingsPanel));
            foreach (Button back in backButtons)
            {
                back.onClick.AddListener(() => ShowPanel(null));
            }

            for (int i = 0; i < qualityButtons.Length; i++)
            {
                var tier = (QualityTier)i;
                qualityButtons[i].onClick.AddListener(() => SetQuality(tier));
            }

            for (int i = 0; i < hudPresetButtons.Length; i++)
            {
                int index = i;
                hudPresetButtons[i].onClick.AddListener(() => SetHudPreset(index));
            }

            Canvas? canvas = ride != null ? ride.GetComponentInParent<Canvas>() : null;
            if (canvas != null)
            {
                AddExit(canvas.rootCanvas.transform);
            }

            // The bike and heart-rate chips open Devices.
            foreach (TMP_Text? chip in new[] { bikeChip, heartRateChip })
            {
                if (chip != null && chip.transform.parent.TryGetComponent(out Image chipImage))
                {
                    Button chipButton = chip.transform.parent.gameObject.AddComponent<Button>();
                    chipButton.targetGraphic = chipImage;
                    chipImage.raycastTarget = true;
                    chipButton.onClick.AddListener(AppFlow.LoadDevices);
                }
            }

            BuildProfilePanel();
            FillWorkouts();
            FillHistory();
            FillGreeting();
            FillSettings();
            RefreshSettings();
            ShowPanel(reopenSettings ? settingsPanel : null);
            reopenSettings = false;
            Riders.Changed += OnRidersChanged;
            OnRidersChanged();
            DeviceManager.Instance.Changed += RefreshChips;
            RefreshChips();
            Button? first = ReturnToGarage && garage != null ? garage : ride;
            ReturnToGarage = false;
            if (first != null)
            {
                EventSystem.current?.SetSelectedGameObject(first.gameObject);
            }
        }

        private void OnDestroy()
        {
            Riders.Changed -= OnRidersChanged;
            // `is` rather than Unity's null check: the panel may already be destroyed, its handler must still go.
            if (profileComponent is { } profile)
            {
                profile.Detach();
            }

            if (DeviceManager.Exists)
            {
                DeviceManager.Instance.Changed -= RefreshChips;
            }
        }

        /// <summary>
        /// Rows of <paramref name="rowHeight"/> every <paramref name="pitch"/> that fit in <paramref name="available"/> canvas units,
        /// never fewer than <see cref="MinRowsPerPage"/> (at 5:3 six rows left half the panel empty).
        /// </summary>
        public static int RowsThatFit(float available, float pitch, float rowHeight)
        {
            if (available < rowHeight || pitch <= 0f)
            {
                return MinRowsPerPage;
            }

            return Math.Max(MinRowsPerPage, (int)Math.Floor((available - rowHeight) / pitch + 1e-3f) + 1);
        }

        /// <summary>The Workouts list's rows per page (tests).</summary>
        public int WorkoutsPerPage => workoutsPerPage;

        /// <summary>The History list's rows per page (tests).</summary>
        public int HistoryPerPage => historyPerPage;

        /// <summary>The Workouts and History lists fill their panels: rows per page follow the panel's height.</summary>
        public void FitLists()
        {
            if (workoutsPanel != null && workoutsPanel.activeInHierarchy && workoutList != null)
            {
                float height = ((RectTransform)workoutsPanel.transform).rect.height;
                int rows = RowsThatFit(height - WorkoutsTop - WorkoutsBottom, WorkoutRowPitch, WorkoutRowHeight);
                if (rows != workoutsPerPage)
                {
                    int first = workoutPage * workoutsPerPage;
                    workoutsPerPage = rows;
                    EnsureWorkoutRows();
                    ShowWorkoutPage(first / workoutsPerPage);
                }
            }

            if (historyPanel != null && historyPanel.activeInHierarchy && historyRows.Count > 0)
            {
                float height = ((RectTransform)historyPanel.transform).rect.height;
                int rows = RowsThatFit(height - HistoryTop - HistoryBottom, HistoryRowPitch, HistoryRowPitch - 4f);
                if (rows != historyPerPage)
                {
                    int first = historyPage * historyPerPage;
                    historyPerPage = rows;
                    historyPage = first / historyPerPage;
                    EnsureHistoryRows(historyPanel.transform);
                    FillHistory();
                }
            }
        }

        private void Update()
        {
            RefreshPreview();
            FitLists();
            if (WorkoutBuilderView.Current != null || AppFlow.IsScripted || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (quitPanel != null && quitPanel.activeSelf)
            {
                ShowQuit(false);
            }
            else if (openPanel != null)
            {
                ShowPanel(null);
            }
        }

        /// <summary>
        /// EXIT in the header with a confirmation over the screen. Not on iOS: Apple
        /// rejects apps that quit themselves, and the system closes them.
        /// </summary>
        private void AddExit(Transform canvas)
        {
            if (Application.platform == RuntimePlatform.IPhonePlayer)
            {
                return;
            }

            // The last box of the top bar, an icon like the gear beside it; LayoutHeader places it.
            Button exit = UiRuntime.Secondary(canvas, "Exit", string.Empty, UiRuntime.TopRight, Vector2.zero, new Vector2(HeaderHeight, HeaderHeight), UiType.Label);
            if (UiRuntime.Icon("exit") is Sprite exitIcon)
            {
                Image icon = UiRuntime.Bar(exit.transform, "Icon", Color.white, UiRuntime.Middle, Vector2.zero, new Vector2(22f, 22f));
                icon.sprite = exitIcon;
            }

            exit.onClick.AddListener(() => ShowQuit(true));
            UiRuntime.BeneathSplash(exit.transform);
            exitButton = exit;
            LayoutHeader();

            // The confirmation: a dimmed backdrop that takes every click, and a small card with QUIT and CANCEL.
            RectTransform backdrop = UiRuntime.Fill(canvas, "QuitPanel", 0f, 0f, 0f, 0f);
            Image dim = backdrop.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.6f);
            RectTransform card = UiRuntime.Panel(backdrop, "QuitCard", UiRuntime.Middle, Vector2.zero, new Vector2(560f, 236f));
            if (card.TryGetComponent(out Image cardImage))
            {
                // Solid, not glass: what lies behind must not show through the question.
                cardImage.sprite = UiRuntime.Solid ?? cardImage.sprite;
                cardImage.color = new Color(0.09f, 0.09f, 0.11f, 1f);
            }
            UiRuntime.Text(card, "Title", Loc.T("quit.title"), UiType.AtLeast(UiType.H3, 34f), Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.TopCentre, new Vector2(0f, -30f), new Vector2(500f, 46f));
            UiRuntime.Text(card, "Body", Loc.T("quit.body"), UiType.Body, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, UiRuntime.TopCentre, new Vector2(0f, -84f), new Vector2(500f, 34f));
            Button quit = UiRuntime.Primary(card, "Quit", Loc.T("quit.confirm"), UiRuntime.BottomLeft, new Vector2(40f, 32f), new Vector2(230f, 52f), UiType.AtLeast(UiType.Label, 19f));
            Button cancel = UiRuntime.Secondary(card, "Cancel", Loc.T("quit.cancel"), UiRuntime.BottomRight, new Vector2(-40f, 32f), new Vector2(230f, 52f), UiType.Label);
            quit.onClick.AddListener(Quit);
            cancel.onClick.AddListener(() => ShowQuit(false));
            // Its own canvas on top: the hero card draws in a nested canvas that would otherwise cover the dialog.
            Canvas layer = backdrop.gameObject.AddComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingOrder = 50;
            backdrop.gameObject.AddComponent<GraphicRaycaster>();
            quitPanel = backdrop.gameObject;
            quitPanel.SetActive(false);
        }

        /// <summary>Shows or hides the quit confirmation (the UI tour and tests use it too).</summary>
        public void ShowQuit(bool show)
        {
            if (quitPanel == null)
            {
                return;
            }

            quitPanel.SetActive(show);
            quitPanel.transform.SetAsLastSibling();
            Transform? cancel = show ? quitPanel.transform.Find("QuitCard/Cancel") : null;
            if (cancel != null)
            {
                EventSystem.current?.SetSelectedGameObject(cancel.gameObject);
            }
            else if (!show)
            {
                FocusRide();
            }
        }

        private static void Quit()
        {
            ZSimRuntime.Log.Info("App", "quit from Home");
            Application.Quit();
        }

        /// <summary>Opens the pedal-to-join lobby of a split-screen ride over the Home screen.</summary>
        public void OpenSplitLobby()
        {
            if (FindFirstObjectByType<Split.SplitLobby>() == null)
            {
                Split.SplitLobby.Open(FocusRide);
            }
        }

        /// <summary>Keyboard focus on the Ride entry (after the splash, and at start).</summary>
        public void FocusRide()
        {
            if (ride != null)
            {
                EventSystem.current?.SetSelectedGameObject(ride.gameObject);
            }
        }

        /// <summary>Opens a panel by key (workouts, garage, history, settings) or the hero card (anything else); the UI tour and tests use it.</summary>
        public void Show(string key)
        {
            switch (key)
            {
                case "workouts": ShowPanel(workoutsPanel); break;
                case "history": FillHistory(); ShowPanel(historyPanel); break;
                case "settings": ShowPanel(settingsPanel); break;
                case "profile": ShowPanel(profilePanel); break;
                default: ShowPanel(null); break;
            }
        }

        private void ShowPanel(GameObject? panel)
        {
            openPanel = panel;
            if (panel != null && panel == workoutsPanel && shelfButtons.Count > 0)
            {
                // The rider's .zwo folder is read again each time the panel opens.
                AppWorkouts.Refresh();
                ShowWorkoutShelf(workoutShelf);
            }

            heroPanel?.SetActive(panel == null);
            menuBody?.SetActive(panel == null);
            foreach (GameObject? candidate in new[] { workoutsPanel, garagePanel, historyPanel, settingsPanel, profilePanel })
            {
                candidate?.SetActive(candidate == panel);
            }

            // The shelf labels can only be measured once the panel is active (an inactive label measures 0 wide).
            if (panel != null && panel == workoutsPanel && shelfButtons.Count > 0)
            {
                LayOutShelves();
            }

            if (panel == null && ride != null)
            {
                EventSystem.current?.SetSelectedGameObject(ride.gameObject);
            }
            else if (panel != null)
            {
                Button? first = panel.GetComponentInChildren<Button>();
                if (first != null)
                {
                    EventSystem.current?.SetSelectedGameObject(first.gameObject);
                }
            }
        }

        /// <summary>
        /// The Workouts panel, built by code inside the generated panel: the library as a scrolling list on the left,
        /// the chosen workout on the right (meta, coloured profile at the rider's FTP, description) with START, and the
        /// rider's FTP with - and + at the top (5 W steps; RiderProfile).
        /// </summary>
        private void FillWorkouts()
        {
            if (workoutsPanel == null)
            {
                return;
            }

            workoutsBody?.gameObject.SetActive(false);
            Transform panel = workoutsPanel.transform;

            UiRuntime.Text(panel, "FtpLabel", Loc.T("workouts.ftp"), UiType.Label, UiRuntime.TextFaint, FontStyles.Bold, TextAlignmentOptions.Right, UiRuntime.TopRight, new Vector2(-228f, -38f), new Vector2(130f, 26f));
            Button ftpDown = UiRuntime.Secondary(panel, "FtpDown", "-", UiRuntime.TopRight, new Vector2(-176f, -30f), new Vector2(44f, 40f), UiType.AtLeast(UiType.Label, 22f));
            ftpValue = UiRuntime.Text(panel, "FtpValue", string.Empty, UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.TopRight, new Vector2(-80f, -35f), new Vector2(92f, 32f));
            Button ftpUp = UiRuntime.Secondary(panel, "FtpUp", "+", UiRuntime.TopRight, new Vector2(-32f, -30f), new Vector2(44f, 40f), UiType.AtLeast(UiType.Label, 22f));
            ftpDown.onClick.AddListener(() => ChangeFtp(-5));
            ftpUp.onClick.AddListener(() => ChangeFtp(+5));

            // The generated title is 700 px wide; the FTP control now sits at the right of that line.
            if (panel.Find("Title") is RectTransform titleRect)
            {
                titleRect.sizeDelta = new Vector2(420f, titleRect.sizeDelta.y);
            }

            // The shelves: ALL and the categories in one row across the panel, sized to their labels.
            BuildShelfRow(panel);

            // The list: six rows per page (they fit the 20:9 phone height), more on a taller panel, page buttons under it.
            workoutList = UiRuntime.Empty(panel, "WorkoutList", UiRuntime.TopLeft, new Vector2(32f, -WorkoutsTop), new Vector2(WorkoutListWidth, workoutsPerPage * WorkoutRowPitch));
            workoutRowMarks.Clear();
            workoutRows.Clear();
            workoutRowLabels.Clear();
            EnsureWorkoutRows();

            BuildImportArea(panel);

            Button previous = UiRuntime.Secondary(panel, "WorkoutsPrevious", "<", UiRuntime.BottomLeft, new Vector2(32f, 24f), new Vector2(56f, 48f), UiType.AtLeast(UiType.Label, 20f));
            workoutPageLabel = UiRuntime.Text(panel, "WorkoutsPage", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, UiRuntime.BottomLeft, new Vector2(96f, 34f), new Vector2(WorkoutListWidth - 128f, 28f));
            Button nextPage = UiRuntime.Secondary(panel, "WorkoutsNext", ">", UiRuntime.BottomLeft, new Vector2(32f + WorkoutListWidth - 56f, 24f), new Vector2(56f, 48f), UiType.AtLeast(UiType.Label, 20f));
            previous.onClick.AddListener(() => ShowWorkoutPage(workoutPage - 1));
            nextPage.onClick.AddListener(() => ShowWorkoutPage(workoutPage + 1));

            // The detail on the right.
            const float x = WorkoutDetailX;
            const float width = WorkoutDetailWidth;
            workoutName = UiRuntime.Text(panel, "WorkoutName", string.Empty, UiType.H3, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(x, -WorkoutsTop), new Vector2(width, 38f));
            DemoHud.ShrinkToFit(workoutName, UiType.Label);
            workoutMeta = UiRuntime.Text(panel, "WorkoutMeta", string.Empty, UiType.Body, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(x, -WorkoutsTop - 42f), new Vector2(width, 30f));
            workoutGraph = UiRuntime.Empty(panel, "WorkoutGraph", UiRuntime.TopLeft, new Vector2(x, -WorkoutsTop - 82f), new Vector2(width, 80f));
            RectTransform description = UiRuntime.Fill(panel, "WorkoutDescription", x, WorkoutsTop + 176f, 32f, 172f);
            workoutDescription = UiRuntime.Text(description, "Text", string.Empty, UiType.Body, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, UiRuntime.TopLeft, Vector2.zero, new Vector2(width, 100f), true);
            RectTransform descriptionRect = workoutDescription.rectTransform;
            descriptionRect.anchorMin = Vector2.zero;
            descriptionRect.anchorMax = Vector2.one;
            descriptionRect.offsetMin = Vector2.zero;
            descriptionRect.offsetMax = Vector2.zero;
            workoutDescription.overflowMode = TextOverflowModes.Truncate;
            // Poppins runs wider than the old face: a long Spanish description on a short 20:9 screen steps down to fit.
            DemoHud.ShrinkToFit(workoutDescription, UiType.Floor);
            startWorkout = UiRuntime.Primary(panel, "StartWorkout", Loc.T("workouts.start"), UiRuntime.BottomLeft, new Vector2(x, 24f), new Vector2(240f, 48f), UiType.Label);
            BuildOwnButtons(panel, x);

            // EXPORT .ZWO in the third place of the EDIT / DELETE row, for the rider's own workouts and the
            // built-in ones (START and BACK fill the bottom row); its outcome in the line above that row.
            exportWorkout = UiRuntime.Secondary(panel, "ExportWorkout", Loc.T("workouts.export"), UiRuntime.BottomLeft, new Vector2(x + 2f * OwnButtonStep, 84f), new Vector2(ExportButtonWidth, 48f), UiType.Label);
            Shrink(exportWorkout);
            exportWorkout.onClick.AddListener(ExportSelected);
            workoutStatus = UiRuntime.Text(panel, "WorkoutStatus", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(x, 138f), new Vector2(width, 28f));
            workoutStatus.overflowMode = TextOverflowModes.Ellipsis;
            startWorkout.onClick.AddListener(() =>
            {
                if (selectedWorkout != null)
                {
                    AppFlow.StartWorkout(selectedWorkout);
                }
            });

            RefreshFtp();
            ShowWorkoutShelf(null);
            if (WorkoutLibrary.All.Count > 0)
            {
                SelectWorkout(WorkoutLibrary.All[0]);
            }
        }

        /// <summary>
        /// The shelf buttons: ALL, then the library's shelves, each as wide as its label and wrapped onto a second row across the
        /// panel (one row shrank the labels to 10 pt).
        /// </summary>
        private void BuildShelfRow(Transform panel)
        {
            var shelves = new List<WorkoutCategory?> { null };
            foreach (WorkoutCategory shelf in WorkoutLibrary.Shelves)
            {
                shelves.Add(shelf);
            }

            shelves.Add(WorkoutCategory.Imported);

            shelfButtons.Clear();
            foreach (WorkoutCategory? shelf in shelves)
            {
                WorkoutCategory? chosen = shelf;
                string text = ShelfLabel(shelf);
                Button button = UiRuntime.Secondary(panel, "Shelf" + (shelf?.ToString() ?? "All"), text, UiRuntime.TopLeft, new Vector2(32f, -ShelfTop), new Vector2(100f, ShelfHeight), UiType.Label);
                button.onClick.AddListener(() => ShowWorkoutShelf(chosen));
                shelfButtons.Add((shelf, button));
            }

            LayOutShelves();
        }

        /// <summary>
        /// Each button 28 px wider than its label; a button that would pass the panel's edge starts the second row. The
        /// labels are shrunk together only if even two rows are too short (never below 14). Run when the panel opens.
        /// </summary>
        private void LayOutShelves()
        {
            float total = 0f;
            var widths = new float[shelfButtons.Count];
            for (int i = 0; i < shelfButtons.Count; i++)
            {
                TMP_Text label = shelfButtons[i].Button.GetComponentInChildren<TMP_Text>();
                label.enableAutoSizing = false;
                label.fontSize = UiType.Label;
                widths[i] = Mathf.Ceil(label.GetPreferredValues(label.text, 2000f, ShelfHeight).x) + 28f;
                total += widths[i] + ShelfGap;
            }

            float squeeze = Mathf.Min(1f, (2f * (PanelInner + ShelfGap) - 60f) / Mathf.Max(1f, total));
            float xPosition = 0f;
            float y = -ShelfTop;
            for (int i = 0; i < shelfButtons.Count; i++)
            {
                float w = Mathf.Floor(widths[i] * squeeze);
                if (xPosition > 0f && xPosition + w > PanelInner)
                {
                    xPosition = 0f;
                    y -= ShelfHeight + ShelfGap;
                }

                var rect = (RectTransform)shelfButtons[i].Button.transform;
                rect.anchoredPosition = new Vector2(32f + xPosition, y);
                rect.sizeDelta = new Vector2(w, ShelfHeight);
                TMP_Text label = shelfButtons[i].Button.GetComponentInChildren<TMP_Text>();
                label.rectTransform.sizeDelta = new Vector2(w - 8f, ShelfHeight);
                label.enableAutoSizing = squeeze < 1f;
                label.fontSizeMin = UiType.Floor;
                label.fontSizeMax = UiType.Label;
                xPosition += w + ShelfGap;
            }
        }

        private static string ShelfLabel(WorkoutCategory? shelf)
        {
            switch (shelf)
            {
                case null: return Loc.T("workouts.shelf.all");
                case WorkoutCategory.Endurance: return Loc.T("workouts.shelf.endurance");
                case WorkoutCategory.Tempo: return Loc.T("workouts.shelf.tempo");
                case WorkoutCategory.SweetSpot: return Loc.T("workouts.shelf.sweetspot");
                case WorkoutCategory.Threshold: return Loc.T("workouts.shelf.threshold");
                case WorkoutCategory.Vo2Max: return Loc.T("workouts.shelf.vo2max");
                case WorkoutCategory.Sprint: return Loc.T("workouts.shelf.sprint");
                case WorkoutCategory.Recovery: return Loc.T("workouts.shelf.recovery");
                case WorkoutCategory.Tests: return Loc.T("workouts.shelf.tests");
                case WorkoutCategory.Imported: return Loc.T("workouts.shelf.imported");
                default: return shelf.Value.ToString().ToUpperInvariant();
            }
        }

        /// <summary>
        /// Shows one shelf (null: every workout, the imported ones last) from its first page; the selection stays when it is on the
        /// shelf (matched by id, so a re-read imported workout stays chosen). The IMPORTED shelf also lists the files that failed.
        /// </summary>
        public void ShowWorkoutShelf(WorkoutCategory? shelf)
        {
            workoutShelf = shelf;
            if (shelf == null)
            {
                var all = new List<Workout>(WorkoutLibrary.All);
                all.AddRange(AppWorkouts.Imported);
                listedWorkouts = all;
            }
            else
            {
                listedWorkouts = shelf == WorkoutCategory.Imported ? AppWorkouts.Imported : WorkoutLibrary.InCategory(shelf.Value);
            }

            listedFailures = shelf == WorkoutCategory.Imported ? AppWorkouts.Failures : Array.Empty<WorkoutFileImportResult>();
            foreach ((WorkoutCategory? candidate, Button button) in shelfButtons)
            {
                Graphic? graphic = button.targetGraphic;
                if (graphic != null)
                {
                    graphic.color = candidate == shelf ? UiRuntime.ZycleRed : Color.white;
                }
            }

            int kept = selectedWorkout != null ? IndexOf(listedWorkouts, selectedWorkout.Id) : -1;
            int failed = selectedFailure != null ? IndexOfFailure(selectedFailure.FileName) : -1;
            ShowWorkoutPage(0);
            if (kept >= 0)
            {
                SelectWorkout(listedWorkouts[kept]);
            }
            else if (failed >= 0)
            {
                SelectFailure(listedFailures[failed]);
            }
            else if (listedWorkouts.Count > 0)
            {
                SelectWorkout(listedWorkouts[0]);
            }
            else if (listedFailures.Count > 0)
            {
                SelectFailure(listedFailures[0]);
            }
            else
            {
                ShowImportedAbout();
            }

            RefreshImportArea();
        }

        private static int IndexOf(IReadOnlyList<Workout> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private int IndexOfFailure(string fileName)
        {
            for (int i = 0; i < listedFailures.Count; i++)
            {
                if (string.Equals(listedFailures[i].FileName, fileName, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Makes rows up to <see cref="workoutsPerPage"/> and hides the ones past it.</summary>
        private void EnsureWorkoutRows()
        {
            if (workoutList == null)
            {
                return;
            }

            workoutList.sizeDelta = new Vector2(WorkoutListWidth, workoutsPerPage * WorkoutRowPitch);
            for (int i = workoutRows.Count; i < workoutsPerPage; i++)
            {
                Image mark = UiRuntime.Bar(workoutList, "Mark" + i, new Color(1f, 1f, 1f, 0.1f), UiRuntime.TopLeft, new Vector2(0f, -i * WorkoutRowPitch), new Vector2(WorkoutListWidth, WorkoutRowHeight));
                UiRuntime.Bar(mark.transform, "Bar", UiRuntime.ZycleRed, UiRuntime.TopLeft, Vector2.zero, new Vector2(4f, WorkoutRowHeight));
                mark.gameObject.SetActive(false);
                workoutRowMarks.Add(mark);
                Button row = UiRuntime.Row(workoutList, "Workout" + i, string.Empty, UiRuntime.TopLeft, new Vector2(0f, -i * WorkoutRowPitch), new Vector2(WorkoutListWidth, WorkoutRowHeight), out TMP_Text label);
                // "Resistencia 45 con cadencia  45 min" is wider than the row at 22; it shrinks, not cuts.
                DemoHud.ShrinkToFit(label, UiType.Floor);
                int slot = i;
                row.onClick.AddListener(() => SelectWorkoutSlot(slot));
                workoutRows.Add(row);
                workoutRowLabels.Add(label);
            }
        }

        private int WorkoutPageCount => Math.Max(1, (ListedCount + workoutsPerPage - 1) / workoutsPerPage);

        private void ShowWorkoutPage(int page)
        {
            workoutPage = (page % WorkoutPageCount + WorkoutPageCount) % WorkoutPageCount;
            for (int slot = 0; slot < workoutRows.Count; slot++)
            {
                int index = workoutPage * workoutsPerPage + slot;
                bool used = slot < workoutsPerPage && index < ListedCount;
                workoutRows[slot].gameObject.SetActive(used);
                if (used && index < listedWorkouts.Count)
                {
                    Workout workout = listedWorkouts[index];
                    workoutRowLabels[slot].text = "<b>" + AppWorkouts.Text(workout, workout.Name) + "</b>  <color=#FFFFFF7A>" + FormatDuration(workout.TotalDurationS) + "</color>";
                }
                else if (used)
                {
                    // A file that could not be imported: a warning mark and the file name, greyed.
                    workoutRowLabels[slot].text = "<color=#E8A33A><b>!</b></color>  <color=#FFFFFF8A><noparse>" + listedFailures[index - listedWorkouts.Count].FileName + "</noparse></color>";
                }
            }

            workoutPageLabel?.SetText(Loc.T("workouts.page", workoutPage + 1, WorkoutPageCount));
            MarkSelectedWorkout();
        }

        private void SelectWorkoutSlot(int slot)
        {
            int index = workoutPage * workoutsPerPage + slot;
            if (index < listedWorkouts.Count)
            {
                SelectWorkout(listedWorkouts[index]);
            }
            else if (index < ListedCount)
            {
                SelectFailure(listedFailures[index - listedWorkouts.Count]);
            }
        }

        private void MarkSelectedWorkout()
        {
            for (int slot = 0; slot < workoutRowMarks.Count; slot++)
            {
                int index = workoutPage * workoutsPerPage + slot;
                bool marked = slot >= workoutsPerPage ? false : index < listedWorkouts.Count
                    ? ReferenceEquals(listedWorkouts[index], selectedWorkout)
                    : index < ListedCount && ReferenceEquals(listedFailures[index - listedWorkouts.Count], selectedFailure);
                workoutRowMarks[slot].gameObject.SetActive(marked);
            }
        }

        private void SelectWorkout(Workout workout)
        {
            selectedWorkout = workout;
            selectedFailure = null;
            MarkSelectedWorkout();

            workoutName?.SetText(AppWorkouts.Text(workout, workout.Name));
            if (workoutMeta != null)
            {
                string kind = workout.TestProtocol != FtpTestKind.None ? Loc.T("workouts.kind.ftptest") : (workout.Blocks.Count == 1 && !workout.Blocks[0].HasPowerTarget ? "SIM" : "ERG");
                workoutMeta.text = FormatDuration(workout.TotalDurationS) + (workout.Tags.Count > 0 ? "  ·  " + AppWorkouts.Text(workout, workout.Tags[0]) : string.Empty) + "  ·  " + kind;
            }

            workoutDescription?.SetText(AppWorkouts.Text(workout, workout.Description));
            if (startWorkout != null)
            {
                startWorkout.interactable = true;
            }

            RefreshOwnButtons();
            DrawWorkoutGraph();
        }

        /// <summary>A file of the IMPORTED shelf that failed: its name, the translated reason and the parser's detail; START is off.</summary>
        private void SelectFailure(WorkoutFileImportResult failure)
        {
            selectedWorkout = null;
            selectedFailure = failure;
            MarkSelectedWorkout();
            workoutName?.SetText("<noparse>" + failure.FileName + "</noparse>");
            workoutMeta?.SetText("<color=#E8A33A>" + Loc.T("workouts.import.failed") + "</color>");

            // Forward slashes: TextMeshPro reads a backslash pair of a Windows path as an escape.
            string detail = (failure.Error ?? string.Empty).Replace('\\', '/');
            workoutDescription?.SetText(AppWorkouts.ProblemText(failure.Problem) + "\n\n<color=#FFFFFF7A><noparse>" + detail + "</noparse></color>");
            if (startWorkout != null)
            {
                startWorkout.interactable = false;
            }

            RefreshOwnButtons();
            DrawWorkoutGraph();
        }

        /// <summary>The empty IMPORTED shelf: what imported workouts are on the right, START off.</summary>
        private void ShowImportedAbout()
        {
            selectedWorkout = null;
            selectedFailure = null;
            MarkSelectedWorkout();
            workoutName?.SetText(Loc.T("workouts.import.title"));
            workoutMeta?.SetText(".zwo  ·  ERG");
            workoutDescription?.SetText(Loc.T("workouts.import.about"));
            if (startWorkout != null)
            {
                startWorkout.interactable = false;
            }

            RefreshOwnButtons();
            DrawWorkoutGraph();
        }

        /// <summary>
        /// The list column's extras: the empty text of MY WORKOUTS over the rows, and under them on every shelf + NEW (the builder),
        /// IMPORT .ZWO and the folder icon on Windows; on a phone the folder path under the bar on MY WORKOUTS.
        /// </summary>
        private void BuildImportArea(Transform panel)
        {
            const float top = -WorkoutsTop;
            workoutEmpty = UiRuntime.Text(panel, "ImportedEmpty", string.Empty, UiType.Body, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, UiRuntime.TopLeft, new Vector2(32f, top - 8f), new Vector2(WorkoutListWidth, workoutsPerPage * WorkoutRowPitch - 16f), true);
            workoutEmpty.gameObject.SetActive(false);

            // Just above the pager: the panel is 654 high at 1920 x 1080 but only about 556 on a 20:9 phone.
            importBar = UiRuntime.Empty(panel, "ImportBar", UiRuntime.BottomLeft, new Vector2(32f, 80f), new Vector2(WorkoutListWidth, 48f));
            float barX = 0f;
            Button create = UiRuntime.Secondary(importBar, "NewWorkout", Loc.T("workouts.new"), UiRuntime.TopLeft, Vector2.zero, new Vector2(AppWorkouts.CanPickFiles ? 150f : 200f, 48f), UiType.Label);
            create.onClick.AddListener(() => NewWorkout());
            barX += AppWorkouts.CanPickFiles ? 156f : 206f;
            if (AppWorkouts.CanPickFiles)
            {
                Button pick = UiRuntime.Secondary(importBar, "ImportZwo", Loc.T("workouts.import.pick"), UiRuntime.TopLeft, new Vector2(barX, 0f), new Vector2(200f, 48f), UiType.Label);
                Shrink(pick);
                pick.onClick.AddListener(PickWorkoutFiles);
                barX += 206f;
            }

            if (AppWorkouts.CanOpenFolder)
            {
                Button open = UiRuntime.Secondary(importBar, "OpenWorkoutsFolder", string.Empty, UiRuntime.TopLeft, new Vector2(barX, 0f), new Vector2(48f, 48f), UiType.Label);
                // A folder drawn from two bars: the tab and the body.
                UiRuntime.Bar(open.transform, "Tab", new Color(1f, 1f, 1f, 0.85f), UiRuntime.TopLeft, new Vector2(13f, -15f), new Vector2(9f, 4f));
                UiRuntime.Bar(open.transform, "Body", new Color(1f, 1f, 1f, 0.85f), UiRuntime.TopLeft, new Vector2(13f, -18f), new Vector2(22f, 14f));
                open.onClick.AddListener(AppWorkouts.OpenFolder);
            }
        }

        private void RefreshImportArea()
        {
            bool imported = workoutShelf == WorkoutCategory.Imported;
            string folder = AppWorkouts.Folder.Replace('\\', '/');
            if (workoutEmpty != null)
            {
                bool empty = imported && ListedCount == 0;
                workoutEmpty.gameObject.SetActive(empty);
                if (empty)
                {
                    // On a phone nobody can reach the app's folder (Android hides Android/data): no path, only IMPORT .ZWO.
                    workoutEmpty.text = !AppWorkouts.CanOpenFolder ? Loc.T("workouts.import.empty.phone")
                        : Loc.T("workouts.import.empty", "<color=#FFFFFFB0><noparse>" + folder + "</noparse></color>") + (AppWorkouts.CanPickFiles ? "\n\n" + Loc.T("workouts.import.empty.pick") : string.Empty);
                }
            }
        }

        /// <summary>EDIT and DELETE for the rider's own workouts, COPY for a built-in one, DELETE for a file that failed; above START.</summary>
        private void BuildOwnButtons(Transform panel, float x)
        {
            editWorkout = UiRuntime.Secondary(panel, "EditWorkout", Loc.T("workouts.edit"), UiRuntime.BottomLeft, new Vector2(x, 84f), new Vector2(OwnButtonWidth, 48f), UiType.Label);
            deleteWorkout = UiRuntime.Secondary(panel, "DeleteWorkout", Loc.T("workouts.delete"), UiRuntime.BottomLeft, new Vector2(x + OwnButtonStep, 84f), new Vector2(OwnButtonWidth, 48f), UiType.Label);
            copyWorkout = UiRuntime.Secondary(panel, "CopyWorkout", Loc.T("workouts.copy"), UiRuntime.BottomLeft, new Vector2(x, 84f), new Vector2(OwnButtonWidth, 48f), UiType.Label);
            Shrink(editWorkout);
            Shrink(deleteWorkout);
            Shrink(copyWorkout);
            editWorkout.onClick.AddListener(() => EditSelected());
            copyWorkout.onClick.AddListener(() => CopySelected());
            deleteWorkout.onClick.AddListener(DeleteSelected);
            RefreshOwnButtons();
        }

        private void RefreshOwnButtons()
        {
            bool own = selectedWorkout != null && AppWorkouts.IsImported(selectedWorkout);
            editWorkout?.gameObject.SetActive(own);
            copyWorkout?.gameObject.SetActive(selectedWorkout != null && !own);
            deleteWorkout?.gameObject.SetActive(own || selectedFailure != null);
            exportWorkout?.gameObject.SetActive(selectedWorkout != null && FileExport.CanSave);
            workoutStatus?.SetText(string.Empty);
        }

        /// <summary>EXPORT .ZWO: Save As on Windows; SAVE to Download/ZSim or SHARE on Android.</summary>
        public void ExportSelected()
        {
            if (selectedWorkout == null || exportWorkout == null)
            {
                return;
            }

            Workout workout = selectedWorkout;
            FileExport.Offer((RectTransform)exportWorkout.transform, FileKind.Workout, () =>
            {
                string? path = AppWorkouts.ExportFile(workout, out string? error);
                if (path == null)
                {
                    ShowFileOutcome(workoutStatus, new FileOutcome(false, Loc.T("files.save_failed", error ?? string.Empty)));
                }

                return path;
            }, outcome => ShowFileOutcome(workoutStatus, outcome));
        }

        private static void ShowFileOutcome(TMP_Text? line, FileOutcome outcome)
        {
            if (line == null || outcome.Message.Length == 0)
            {
                return;
            }

            line.text = outcome.Message;
            line.color = outcome.Ok ? UiRuntime.Ok : UiRuntime.Warn;
        }

        private static void Shrink(Button button)
        {
            TMP_Text label = button.GetComponentInChildren<TMP_Text>();
            if (label != null)
            {
                label.enableAutoSizing = true;
                label.fontSizeMax = label.fontSize;
                label.fontSizeMin = UiType.Floor;
            }
        }

        /// <summary>+ NEW: the builder on a new workout (a warm-up and a cool-down).</summary>
        public WorkoutBuilderView NewWorkout()
        {
            return OpenBuilder(WorkoutDraft.CreateNew(Loc.T("builder.new_name")), null);
        }

        /// <summary>EDIT: the builder on the selected own workout, saving over its file; null when the selection is not one.</summary>
        public WorkoutBuilderView? EditSelected()
        {
            string? file = AppWorkouts.FileOf(selectedWorkout);
            if (selectedWorkout == null || file == null || !AppWorkouts.IsImported(selectedWorkout))
            {
                return null;
            }

            return OpenBuilder(WorkoutDraft.FromWorkout(selectedWorkout, Riders.FtpW), file);
        }

        /// <summary>COPY: the builder on an editable copy of the selected built-in workout, its texts in the app's language.</summary>
        public WorkoutBuilderView? CopySelected()
        {
            if (selectedWorkout == null)
            {
                return null;
            }

            Workout source = selectedWorkout;
            return OpenBuilder(WorkoutDraft.FromWorkout(source, Riders.FtpW, Loc.Text, Loc.T("workouts.copy_name", Loc.Text(source.Name))), null);
        }

        /// <summary>DELETE: asks, then deletes the selected own workout's file (or the failed file).</summary>
        public void DeleteSelected()
        {
            string? file = selectedFailure?.SourcePath ?? AppWorkouts.FileOf(selectedWorkout);
            if (file == null || workoutsPanel == null)
            {
                return;
            }

            string shown = selectedWorkout != null ? AppWorkouts.Text(selectedWorkout, selectedWorkout.Name) : Path.GetFileName(file);
            Canvas canvas = workoutsPanel.GetComponentInParent<Canvas>().rootCanvas;
            WorkoutBuilderView.ShowConfirm(
                canvas.transform,
                Loc.T("workouts.delete.title"),
                Loc.T("workouts.delete.body", "<noparse>" + shown + "</noparse>", "<noparse>" + Path.GetFileName(file) + "</noparse>"),
                Loc.T("workouts.delete.ok"),
                Loc.T("workouts.delete.keep"),
                () =>
                {
                    AppWorkouts.Delete(file);
                    selectedWorkout = null;
                    selectedFailure = null;
                    ShowWorkoutShelf(WorkoutCategory.Imported);
                });
        }

        private WorkoutBuilderView OpenBuilder(WorkoutDraft draft, string? ownPath)
        {
            return WorkoutBuilderView.Open(draft, ownPath, OnBuilderClosed);
        }

        /// <summary>After SAVE: MY WORKOUTS with the saved workout selected (on its page); after CANCEL nothing changes.</summary>
        private void OnBuilderClosed(string? savedPath)
        {
            if (savedPath == null || this == null)
            {
                return;
            }

            Workout? saved = AppWorkouts.FindByFile(savedPath);
            selectedWorkout = saved;
            selectedFailure = null;
            ShowWorkoutShelf(WorkoutCategory.Imported);
            if (saved != null)
            {
                int index = IndexOf(listedWorkouts, saved.Id);
                if (index >= 0)
                {
                    ShowWorkoutPage(index / workoutsPerPage);
                    SelectWorkout(listedWorkouts[index]);
                }
            }
        }

        /// <summary>
        /// IMPORT .ZWO: the Windows open-file dialog, or Android's file picker; the picked files are copied
        /// into the folder and the first is selected. Files the picker could not copy are named in the line above the buttons.
        /// </summary>
        private void PickWorkoutFiles()
        {
            if (AppFlow.IsScripted)
            {
                return;
            }

            FileExport.Pick(Loc.T("workouts.import.dialog"), Loc.T("workouts.import.filter") + "|*.zwo", true, (picked, failures) =>
            {
                if (this == null)
                {
                    return;
                }

                // Android's picker shows every file (.zwo has no type of its own there): anything else is named, not copied.
                var workouts = new List<string>();
                var skipped = new List<string>(failures);
                foreach (string file in picked)
                {
                    if (string.Equals(Path.GetExtension(file), ".zwo", StringComparison.OrdinalIgnoreCase))
                    {
                        workouts.Add(file);
                    }
                    else
                    {
                        skipped.Add(Loc.T("files.not_zwo", Path.GetFileName(file)));
                    }
                }

                ImportPicked(workouts);
                if (skipped.Count > 0)
                {
                    ShowFileOutcome(workoutStatus, new FileOutcome(false, Loc.T("files.pick_some_failed", string.Join("; ", skipped))));
                }
            });
        }

        private void ImportPicked(IReadOnlyList<string> picked)
        {
            if (picked.Count == 0)
            {
                return;
            }

            IReadOnlyList<string> ids = AppWorkouts.CopyIn(picked);
            AppWorkouts.Refresh();
            selectedWorkout = null;
            selectedFailure = null;
            ShowWorkoutShelf(WorkoutCategory.Imported);
            foreach (string id in ids)
            {
                int index = IndexOf(listedWorkouts, id);
                if (index >= 0)
                {
                    ShowWorkoutPage(index / workoutsPerPage);
                    SelectWorkout(listedWorkouts[index]);
                    break;
                }
            }
        }

        private void DrawWorkoutGraph()
        {
            if (workoutGraph == null)
            {
                return;
            }

            for (int i = workoutGraph.childCount - 1; i >= 0; i--)
            {
                Destroy(workoutGraph.GetChild(i).gameObject);
            }

            if (selectedWorkout == null)
            {
                return;
            }

            WorkoutHud.DrawProfile(workoutGraph, new WorkoutTimeline(selectedWorkout), Riders.FtpW, workoutGraph.sizeDelta.x, workoutGraph.sizeDelta.y);
        }

        private void ChangeFtp(int deltaW)
        {
            Riders.FtpW += deltaW;
        }

        /// <summary>
        /// The Profile panel: a copy of the generated Garage panel (title, glass, BACK) filled by <see cref="ProfilePanel"/>;
        /// the rider card in the header opens it.
        /// </summary>
        private ProfilePanel? profileComponent;

        private void BuildProfilePanel()
        {
            if (garagePanel == null)
            {
                return;
            }

            profilePanel = Instantiate(garagePanel, garagePanel.transform.parent);
            profilePanel.name = "ProfilePanel";
            foreach (LocalizedLabel label in profilePanel.GetComponentsInChildren<LocalizedLabel>(true))
            {
                Destroy(label);
            }

            profilePanel.transform.SetSiblingIndex(garagePanel.transform.GetSiblingIndex() + 1);
            if (profilePanel.transform.Find("BackButton") is Transform back && back.TryGetComponent(out Button backButton))
            {
                backButton.onClick.AddListener(() => ShowPanel(null));
            }

            profileComponent = profilePanel.AddComponent<ProfilePanel>();
            profileComponent.Build();
            profilePanel.SetActive(false);

            GameObject? card = GameObject.Find("RiderCard");
            if (card != null && card.TryGetComponent(out Image image))
            {
                image.raycastTarget = true;
                Button open = card.AddComponent<Button>();
                open.targetGraphic = image;
                UiRuntime.Colours(open, Color.white, new Color(1.4f, 1.4f, 1.4f), UiRuntime.ZycleRed, new Color(1.5f, 1.5f, 1.5f));
                open.onClick.AddListener(() => ShowPanel(profilePanel));
            }
        }

        /// <summary>After any profile change: the rider card, the FTP on Workouts, the Garage text, the footer and the hero card.</summary>
        private void OnRidersChanged()
        {
            historyPage = 0;
            FillHistory();
            FillStats();
            RefreshFtp();
            DrawWorkoutGraph();
            Canvas? canvas = ride != null ? ride.GetComponentInParent<Canvas>() : null;
            Transform? root = canvas != null ? canvas.rootCanvas.transform : null;
            if (root != null && root.Find("Locale") is Transform locale && locale.TryGetComponent(out TMP_Text localeText))
            {
                localeText.text = Loc.T("home.footer.locale", Loc.Code.ToUpperInvariant(), Loc.T(Riders.Units == ZSim.Core.Profiles.UnitSystem.Imperial ? "home.units.imperial" : "home.units.metric"));
            }

            if (root != null && root.Find("Footer") is Transform footer && footer.TryGetComponent(out TMP_Text footerText))
            {
                footerText.text = Loc.T("home.footer", ShortVersion(Application.version));
                // D2: "ZSim V1.0 · EN · metric" in one line under the menu column, right-aligned; at the
                // foot of the video it would sit on the RooDol's mat on a 20:9 phone.
                if (root.Find("Locale") is RectTransform localeRect && localeRect.TryGetComponent(out TMP_Text localeLine))
                {
                    if (!localeLine.text.StartsWith("· ", StringComparison.Ordinal))
                    {
                        localeLine.text = "· " + localeLine.text;
                    }

                    float width = localeLine.GetPreferredValues(localeLine.text).x;
                    var footerRect = (RectTransform)footer;
                    footerRect.anchoredPosition = new Vector2(localeRect.anchoredPosition.x - width - 6f, footerRect.anchoredPosition.y);
                }
            }

            RefreshHero();
        }

        /// <summary>
        /// The hero card names the chosen route: its name as the title, world · distance · climb, the world and
        /// the light in the caption. With no route chosen, the Coast Loop fixture's texts.
        /// </summary>
        private void RefreshHero()
        {
            if (heroPanel == null)
            {
                return;
            }

            ZSim.Core.Routes.Library.RouteDescriptor? route = RideSession.SelectedRoute;
            Transform hero = heroPanel.transform;
            if (hero.Find("RouteName") is Transform title && title.TryGetComponent(out TMP_Text titleText))
            {
                titleText.text = route != null ? Loc.Text(route.Name) : Loc.T("home.hero.route");
            }

            if (hero.Find("RouteMeta") is Transform meta && meta.TryGetComponent(out TMP_Text metaText))
            {
                metaText.text = route != null
                    ? AppRoutes.Label(route.Category) + " · " + Riders.Distance(route.LengthM) + " · " + Riders.Climb(route.AscentM)
                    : Loc.T("home.hero.meta.fixture", Riders.Distance(2002.0), Riders.Climb(40.0));
            }

            // RIDE <route> on the card's button (D2); plain RIDE for the fixture.
            if (heroRide != null && heroRide.GetComponentInChildren<TMP_Text>() is TMP_Text cta)
            {
                cta.enableAutoSizing = true;
                cta.fontSizeMin = UiType.Label;
                cta.fontSizeMax = UiType.AtLeast(UiType.Label, 20f);
                cta.text = route != null ? Loc.T("home.hero.ride.route", Loc.Text(route.Name)).ToUpper(Loc.Culture) : Loc.T("home.hero.ride");
            }

            if (hero.Find("PictureCaption") is Transform caption && caption.TryGetComponent(out TMP_Text captionText))
            {
                captionText.text = route != null ? Loc.T("home.hero.caption.route", WorldName(route)) : Loc.T("home.hero.caption");
            }

            drawnRouteId = string.Empty;
            RefreshPreview();
        }

        /// <summary>The world a route is ridden in: W1 and W2 by name, the others by their theme.</summary>
        public static string WorldName(ZSim.Core.Routes.Library.RouteDescriptor route)
        {
            return route.Category == ZSim.Core.Routes.Library.RouteCategory.CostaAzahar || route.Category == ZSim.Core.Routes.Library.RouteCategory.AltaMontana
                ? AppRoutes.Label(route.Category)
                : AppRoutes.Label(route.WorldTheme);
        }

        /// <summary>The route the next ride takes: the chosen one, else the fixture; null when neither loads.</summary>
        private ZSim.Core.Routes.RouteTrack? PreviewTrack()
        {
            ZSim.Core.Routes.Library.RouteDescriptor? route = RideSession.SelectedRoute;
            if (route != null)
            {
                return AppRoutes.Load(route);
            }

            if (fixtureTrack == null && fixtureRoute != null)
            {
                fixtureTrack = ZSim.Core.Routes.RouteJson.Parse(fixtureRoute.text);
            }

            return fixtureTrack;
        }

        /// <summary>The hero picture: the route's map over its profile, drawn again when the route or the panel's size changes.</summary>
        private void RefreshPreview()
        {
            if (heroPanel == null || !heroPanel.activeInHierarchy || !(heroPanel.transform.Find("PictureMap") is RectTransform map))
            {
                return;
            }

            string id = RideSession.SelectedRoute?.Id ?? "fixture";
            Vector2 size = map.rect.size;
            if (id == drawnRouteId && size == drawnMapSize)
            {
                return;
            }

            if (LayoutRoutePlot(map))
            {
                size = map.rect.size;
            }

            drawnRouteId = id;
            drawnMapSize = size;
            ZSim.Core.Routes.RouteTrack? track = PreviewTrack();
            MinimapLines? roads = map.Find("Roads")?.GetComponent<MinimapLines>();
            MinimapLines? routeLines = map.Find("Route")?.GetComponent<MinimapLines>();
            MinimapLines? marks = map.Find("Marks")?.GetComponent<MinimapLines>();
            if (track == null || roads == null || routeLines == null || marks == null)
            {
                return;
            }

            RouteGraphics.DrawMap(track, size, 12f, roads, routeLines, marks);
            if (heroPanel.transform.Find("PictureProfile") is RectTransform profile)
            {
                var rects = new RectTransform[profile.childCount];
                var images = new Image[profile.childCount];
                for (int i = 0; i < rects.Length; i++)
                {
                    rects[i] = (RectTransform)profile.GetChild(i);
                    images[i] = rects[i].GetComponent<Image>();
                }

                RouteGraphics.FillProfileBars(track, rects, images, 6f, profile.rect.height);
            }

            // The distance axis under the profile: 0 to the route's length in five steps.
            for (int i = 1; i <= 5; i++)
            {
                if (heroPanel.transform.Find("Axis" + i) is Transform axis && axis.TryGetComponent(out TMP_Text axisText))
                {
                    axisText.text = Riders.Distance(track.LengthM * i / 5.0, track.LengthM < 10000.0 ? "0.0" : "0");
                }
            }

            if (heroPanel.transform.Find("Axis0") is Transform zero && zero.TryGetComponent(out TMP_Text zeroText))
            {
                zeroText.text = Riders.Distance(0.0, "0");
            }
        }

        /// <summary>
        /// Shares the Ride card's room between the map and the gradient profile (D2): the card grows with the
        /// screen's height (about 400 high on a 20:9 phone, 640 on the 16:10 tablet), the profile takes about a third of
        /// the room above the route's name, 48 to 120 px. True when it moved anything.
        /// </summary>
        private bool LayoutRoutePlot(RectTransform map)
        {
            if (heroPanel == null || !(heroPanel.transform.Find("PictureProfile") is RectTransform profile))
            {
                return false;
            }

            const float mapTop = 66f;
            const float gap = 8f;
            float card = ((RectTransform)heroPanel.transform).rect.height;
            float bottom = profile.anchoredPosition.y;
            float room = card - mapTop - bottom - gap;
            float height = Mathf.Round(Mathf.Clamp(room * 0.34f, 48f, 120f));
            if (room <= 0f || Mathf.Approximately(profile.sizeDelta.y, height))
            {
                return false;
            }

            profile.sizeDelta = new Vector2(profile.sizeDelta.x, height);
            map.offsetMin = new Vector2(map.offsetMin.x, bottom + height + gap);
            map.offsetMax = new Vector2(map.offsetMax.x, -mapTop);
            return true;
        }

        /// <summary>Vertices of the route on the hero map (tests).</summary>
        public int PreviewRouteVertices => heroPanel != null && heroPanel.transform.Find("PictureMap/Route") is Transform t && t.TryGetComponent(out MinimapLines lines) ? lines.VertexCount : 0;

        /// <summary>The version as the footer shows it: "0.3.0" reads 0.3, "0.3.1" stays 0.3.1.</summary>
        public static string ShortVersion(string version)
        {
            string[] parts = version.Split('.');
            return parts.Length == 3 && parts[2] == "0" ? parts[0] + "." + parts[1] : version;
        }

        private void RefreshFtp()
        {
            ftpValue?.SetText(Riders.FtpW + " W");
            GameObject? card = GameObject.Find("RiderCard");
            if (card == null)
            {
                return;
            }

            ZSim.Core.Profiles.RiderProfile rider = Riders.Active;
            string riderName = Riders.DisplayName(rider);
            card.transform.Find("Name")?.GetComponent<TMP_Text>()?.SetText(riderName);
            card.transform.Find("Avatar")?.GetComponentInChildren<TMP_Text>()?.SetText(riderName.Substring(0, 1).ToUpper(Loc.Culture));
            card.transform.Find("Meta")?.GetComponent<TMP_Text>()?.SetText("FTP " + rider.FtpW + " W · " + WeightText(rider));
        }

        private static string WeightText(ZSim.Core.Profiles.RiderProfile rider)
        {
            return ZSim.Core.Profiles.Units.Weight(rider.WeightKg, rider.Units).ToString("0.#") + " " + ZSim.Core.Profiles.Units.WeightUnit(rider.Units);
        }

        /// <summary>
        /// History: the active rider's rides from the index, newest first, six per page; a row opens
        /// the ride's summary, where it can also be deleted. OPEN FOLDER on desktop; the empty text when there is nothing.
        /// </summary>
        private void FillHistory()
        {
            if (historyBody == null || historyPanel == null)
            {
                return;
            }

            Transform panel = historyPanel.transform;
            string folder = RideFiles.Folder;
            if (Application.platform != RuntimePlatform.Android && Application.platform != RuntimePlatform.IPhonePlayer
                && panel.Find("OpenFolder") == null)
            {
                Button open = UiRuntime.Secondary(panel, "OpenFolder", Loc.T("history.open_folder"), UiRuntime.BottomLeft, new Vector2(32f, 24f), new Vector2(220f, 48f), UiType.Label);
                open.onClick.AddListener(() =>
                {
                    Directory.CreateDirectory(folder);
                    Application.OpenURL("file:///" + folder.Replace('\\', '/'));
                });
            }

            if (historyRows.Count == 0)
            {
                BuildHistoryRows(panel);
            }

            EnsureHistoryRows(panel);

            historyEntries = RideFiles.History();
            int pages = Math.Max(1, (historyEntries.Count + historyPerPage - 1) / historyPerPage);
            historyPage = Mathf.Clamp(historyPage, 0, pages - 1);
            historyBody.text = historyEntries.Count == 0
                ? Loc.T("history.empty") + "\n\n<color=#FFFFFF7A>" + Loc.T("history.empty.folder") + "\n" + folder + "</color>"
                : string.Empty;
            historyBody.gameObject.SetActive(historyEntries.Count == 0); // the rows take its place
            for (int slot = 0; slot < historyRows.Count; slot++)
            {
                int index = historyPage * historyPerPage + slot;
                bool used = slot < historyPerPage && index < historyEntries.Count;
                historyRows[slot].gameObject.SetActive(used);
                if (!used)
                {
                    continue;
                }

                ZSim.Core.RideSummary.RideIndexEntry entry = historyEntries[index];
                DateTime start = entry.StartTimeUtc.ToLocalTime();
                string fallback = RideFiles.NameFromStem(entry.Stem);
                string title = entry.Title.Length > 0 ? Loc.Text(entry.Title) : fallback.Length > 0 ? fallback : Loc.T("summary.untitled");
                // Two lines at size C: the name, and the date under it.
                historyTitles[slot].text = (entry.IsDemo ? "<color=#FFFFFFB8><b>DEMO</b></color>  " : string.Empty) + "<b>" + title + "</b>";
                historyDates[slot].text = start.ToString("d", Loc.Culture) + " " + start.ToString("t", Loc.Culture);
                historyStats[slot].text = Riders.Distance(entry.DistanceM) + "  ·  " + UiRuntime.Clock(entry.TimerTimeS) + "  ·  " + Mathf.RoundToInt((float)entry.AveragePowerW) + " W";
            }

            bool paged = historyEntries.Count > historyPerPage;
            historyPrevious?.gameObject.SetActive(paged);
            historyNext?.gameObject.SetActive(paged);
            historyPageText?.gameObject.SetActive(paged);
            historyPageText?.SetText(Loc.T("workouts.page", historyPage + 1, pages));
        }

        /// <summary>Makes History rows up to <see cref="historyPerPage"/>.</summary>
        private void EnsureHistoryRows(Transform panel)
        {
            for (int i = historyRows.Count; i < historyPerPage; i++)
            {
                AddHistoryRow(panel, i);
            }
        }

        private void AddHistoryRow(Transform panel, int i)
        {
            int slot = i;
            // Each ride's FIT file out, at the end of its row: Save As on Windows, SAVE or SHARE on Android.
            bool export = FileExport.CanSave;
            const float fitWidth = 80f;
            const float rowHeight = HistoryRowPitch - 4f;
            float rowWidth = export ? PanelInner - fitWidth - 8f : PanelInner;
            Button row = UiRuntime.Row(panel, "Ride" + i, string.Empty, UiRuntime.TopLeft, new Vector2(32f, -HistoryTop - i * HistoryRowPitch), new Vector2(rowWidth, rowHeight), out TMP_Text title);
            // The name in the upper half, the date in the lower (two lines at size C).
            title.fontSize = UiType.Body;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.alignment = TextAlignmentOptions.BottomLeft;
            title.rectTransform.anchoredPosition = new Vector2(14f, rowHeight / 2f);
            title.rectTransform.sizeDelta = new Vector2(rowWidth - 400f, rowHeight / 2f);
            TMP_Text date = UiRuntime.Text(row.transform, "Date", string.Empty, UiType.Body, UiRuntime.TextFaint, FontStyles.Normal, TextAlignmentOptions.TopLeft, UiRuntime.BottomLeft, new Vector2(14f, 0f), new Vector2(rowWidth - 400f, rowHeight / 2f));
            if (export)
            {
                Button fit = UiRuntime.Secondary(row.transform, "ExportFit", Loc.T("history.export_fit"), UiRuntime.TopLeft, new Vector2(rowWidth + 8f, 0f), new Vector2(fitWidth, rowHeight), UiType.Label);
                fit.onClick.AddListener(() => ExportHistoryRide(historyPage * historyPerPage + slot, (RectTransform)fit.transform));
            }

            TMP_Text stats = UiRuntime.Text(row.transform, "Stats", string.Empty, UiType.Body, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, UiRuntime.BottomRight, new Vector2(-14f, 0f), new Vector2(360f, rowHeight));
            row.onClick.AddListener(() => OpenHistoryRide(historyPage * historyPerPage + slot));
            historyRows.Add(row);
            historyTitles.Add(title);
            historyDates.Add(date);
            historyStats.Add(stats);
            row.gameObject.SetActive(false);
        }

        private void BuildHistoryRows(Transform panel)
        {
            EnsureHistoryRows(panel);
            historyPrevious = UiRuntime.Secondary(panel, "HistoryPrevious", "<", UiRuntime.BottomLeft, new Vector2(270f, 24f), new Vector2(48f, 48f), UiType.Label);
            historyPageText = UiRuntime.Text(panel, "HistoryPage", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, UiRuntime.BottomLeft, new Vector2(324f, 24f), new Vector2(180f, 48f));
            historyNext = UiRuntime.Secondary(panel, "HistoryNext", ">", UiRuntime.BottomLeft, new Vector2(510f, 24f), new Vector2(48f, 48f), UiType.Label);
            // The .FIT outcome on its own line between the list and the pager (BACK takes the pager row's right end).
            historyStatus = UiRuntime.Text(panel, "HistoryStatus", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(32f, 80f), new Vector2(PanelInner, 26f));
            historyStatus.overflowMode = TextOverflowModes.Ellipsis;
            historyPrevious.onClick.AddListener(() => { historyPage--; FillHistory(); });
            historyNext.onClick.AddListener(() => { historyPage++; FillHistory(); });
        }

        /// <summary>.FIT on a History row: that ride's FIT file out, the outcome in the line beside the pager.</summary>
        private void ExportHistoryRide(int index, RectTransform anchor)
        {
            if (index < 0 || index >= historyEntries.Count)
            {
                return;
            }

            string path = RideFiles.FitPath(historyEntries[index].Stem);
            FileExport.Offer(anchor, FileKind.Ride, () => path, outcome => ShowFileOutcome(historyStatus, outcome));
        }

        /// <summary>Opens a ride of the History list on its summary (the UI tour and tests use it too).</summary>
        public bool OpenHistoryRide(int index)
        {
            if (index < 0 || index >= historyEntries.Count)
            {
                return false;
            }

            string stem = historyEntries[index].Stem;
            ZSim.Core.RideSummary.RideSummaryDto? summary = RideFiles.Open(stem);
            if (summary == null)
            {
                ZSimRuntime.Log.Warning("Rides", "the summary of " + stem + " could not be read");
                FillHistory();
                return false;
            }

            if (summary.RouteName == null && summary.WorkoutName == null)
            {
                string name = RideFiles.NameFromStem(stem);
                summary.RouteName = name.Length > 0 ? name : null;
            }

            RideSummaryView.Show(summary, RideFiles.FitPath(stem), () => FillHistory(), () =>
            {
                RideFiles.Delete(stem);
                FillHistory();
            });
            return true;
        }

        /// <summary>The rides the History list shows now.</summary>
        public int HistoryCount => historyEntries.Count;

        private void FillGreeting()
        {
            if (greeting == null)
            {
                return;
            }

            int hour = DateTime.Now.Hour;
            string moment = Loc.T(hour < 12 ? "home.greeting.morning" : hour < 20 ? "home.greeting.afternoon" : "home.greeting.evening");
            ZSim.Core.Routes.Library.RouteDescriptor? route = RideSession.SelectedRoute;
            // With a Zycle device ready the pairing sentence goes.
            bool paired = DeviceManager.Instance.Bike.State == ConnectionState.Ready;
            greeting.text = moment + " " + (route != null
                ? Loc.T(paired ? "home.greeting.route.paired" : "home.greeting.route", Loc.Text(route.Name))
                : Loc.T(paired ? "home.greeting.body.paired" : "home.greeting.body"));
        }

        /// <summary>
        /// This week (Monday 00:00 local to now) and Last ride from the active rider's saved rides (those over
        /// <see cref="RideFiles.MinimumMovingTimeS"/> of moving time; test rides are never saved).
        /// </summary>
        private void FillStats()
        {
            if (weekValue == null && lastValue == null)
            {
                return;
            }

            List<ZSim.Core.RideSummary.RideIndexEntry> rides = RideFiles.History();
            DateTime now = DateTime.Now;
            DateTime monday = now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7));
            double weekM = 0.0;
            int weekS = 0;
            int weekRides = 0;
            foreach (ZSim.Core.RideSummary.RideIndexEntry entry in rides)
            {
                if (entry.StartTimeUtc.ToLocalTime() >= monday)
                {
                    weekM += entry.DistanceM;
                    weekS += entry.TimerTimeS;
                    weekRides++;
                }
            }

            weekValue?.SetText(weekRides > 0 ? Riders.Distance(weekM) : "—");
            weekMeta?.SetText(rides.Count == 0 ? Loc.T("home.stat.week.empty")
                : weekRides == 0 ? Loc.T("home.stat.week.none")
                : weekRides == 1 ? Loc.T("home.stat.week.one", UiRuntime.Clock(weekS))
                : Loc.T("home.stat.week.many", weekRides, UiRuntime.Clock(weekS)));
            // History() is newest first. Each cell is one line of meta in the D2 strip.
            ZSim.Core.RideSummary.RideIndexEntry? last = rides.Count > 0 ? rides[0] : null;
            lastRideStem = last?.Stem;
            lastValue?.SetText(last != null ? Riders.Distance(last.DistanceM) : "—");
            lastMeta?.SetText(last != null ? RideTitle(last) + " · " + last.StartTimeUtc.ToLocalTime().ToString("d", Loc.Culture) : Loc.T("home.stat.last.empty"));
            if (lastRide != null)
            {
                lastRide.interactable = last != null;
            }

            // Last workout: the newest workout, FTP test or ramp test ride.
            ZSim.Core.RideSummary.RideIndexEntry? workout = ZSim.Core.RideSummary.RideIndex.LastWorkout(rides);
            lastWorkoutStem = workout?.Stem;
            lastWorkoutValue?.SetText(workout != null ? RideTitle(workout) : "—");
            if (lastWorkoutMeta != null)
            {
                lastWorkoutMeta.text = workout == null ? Loc.T("home.stat.last_workout.empty")
                    : workout.StartTimeUtc.ToLocalTime().ToString("d", Loc.Culture) + " · " + UiRuntime.Clock(workout.TimerTimeS) + " · " + Mathf.RoundToInt((float)workout.AveragePowerW) + " W"
                        + (workout.TrainingStressScore is double tss ? " · TSS " + Mathf.RoundToInt((float)tss) : string.Empty);
            }

            if (lastWorkout != null)
            {
                lastWorkout.interactable = workout != null;
            }
        }

        private static string RideTitle(ZSim.Core.RideSummary.RideIndexEntry entry)
        {
            string fallback = RideFiles.NameFromStem(entry.Stem);
            return entry.Title.Length > 0 ? Loc.Text(entry.Title) : fallback.Length > 0 ? fallback : Loc.T("summary.untitled");
        }

        /// <summary>The Last ride and Last workout cells: that ride's summary, from History's list.</summary>
        private void OpenRide(string? stem)
        {
            if (stem == null)
            {
                return;
            }

            for (int i = 0; i < historyEntries.Count; i++)
            {
                if (string.Equals(historyEntries[i].Stem, stem, StringComparison.OrdinalIgnoreCase))
                {
                    OpenHistoryRide(i);
                    return;
                }
            }
        }

        private void RefreshChips()
        {
            DeviceManager devices = DeviceManager.Instance;
            if (bikeChip != null)
            {
                // The demo bike only with its switch on.
                bikeChip.text = devices.Bike.State == ConnectionState.Ready ? Loc.T("home.chip.bike.ready", devices.Bike.AdvertisedName ?? "ZBike")
                    : devices.DemoBikeSelected && TestTools.DemoBike ? Loc.T("home.chip.bike.demo")
                    : Loc.T("home.chip.bike.none");
            }

            if (heartRateChip != null)
            {
                heartRateChip.text = devices.HeartRate.State == ConnectionState.Ready
                    ? (devices.HeartRate.AdvertisedName ?? Loc.T("home.chip.hr.name")) + (devices.HeartRate.BatteryLevelPercent.HasValue ? " · " + devices.HeartRate.BatteryLevelPercent.Value + " %" : string.Empty)
                    : Loc.T("home.chip.hr.none");
            }

            LayoutHeader();
            FillGreeting();
        }

        /// <summary>Header gap between the boxes, px.</summary>
        private const float HeaderGap = 10f;
        private const float HeaderHeight = 48f;
        private const float HeaderTop = -40f;
        private const float HeaderRight = -48f; // the menu column's right edge (MenuSetup.MenuEdge)

        /// <summary>
        /// The rider card, the heart-rate chip and the bike chip from right to left: one height, even gaps, each chip as
        /// wide as its text (the generated scene had fixed slots with uneven gaps).
        /// </summary>
        private void LayoutHeader()
        {
            // EXIT and the gear at the right end, then the rider box and the chips, all 48 px.
            float x = HeaderRight;
            foreach (Button? box in new[] { exitButton, settings })
            {
                if (box != null)
                {
                    Place((RectTransform)box.transform, x, HeaderHeight);
                    x -= HeaderHeight + HeaderGap;
                }
            }

            if (riderCard != null)
            {
                Place(riderCard, x, riderCard.sizeDelta.x);
                x -= riderCard.sizeDelta.x + HeaderGap;
            }

            foreach (TMP_Text? chip in new[] { heartRateChip, bikeChip })
            {
                if (chip == null)
                {
                    continue;
                }

                chip.ForceMeshUpdate();
                float width = Mathf.Ceil(chip.GetPreferredValues(chip.text, 2000f, HeaderHeight).x + chip.margin.x + 44f);
                var rect = (RectTransform)chip.transform.parent;
                Place(rect, x, width);
                var text = (RectTransform)chip.transform;
                text.anchorMin = Vector2.zero;
                text.anchorMax = Vector2.one;
                text.offsetMin = new Vector2(10f, 0f);
                text.offsetMax = new Vector2(-10f, 0f);
                x -= width + HeaderGap;
            }
        }

        private static void Place(RectTransform rect, float right, float width)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(width, HeaderHeight);
            rect.anchoredPosition = new Vector2(right, HeaderTop);
        }

        /// <summary>
        /// Settings below the generated tier and HUD buttons: what is saved where (the quality tier is now kept for every
        /// ride and the next start) and the diagnostics: version, platform, the data folder with OPEN FOLDER on desktop.
        /// Units live in the rider's profile; language comes with the Spanish translation.
        /// </summary>
        private void FillSettings()
        {
            if (settingsPanel == null)
            {
                return;
            }

            Transform panel = settingsPanel.transform;

            // The generated notes give their place to the language row (a device setting; Home reloads in the new language).
            panel.Find("SettingsNotes")?.gameObject.SetActive(false);
            UiRuntime.Text(panel, "LanguageLabel", Loc.T("settings.language"), UiType.Label, UiRuntime.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(32f, -339f), new Vector2(180f, 24f));
            languageButtons = new Button[2];
            AppLanguage[] languages = { AppLanguage.English, AppLanguage.Spanish };
            for (int i = 0; i < languages.Length; i++)
            {
                AppLanguage language = languages[i];
                languageButtons[i] = UiRuntime.Secondary(panel, "Language" + language, Loc.T(language == AppLanguage.Spanish ? "settings.language.es" : "settings.language.en"), UiRuntime.TopLeft, new Vector2(222f + i * 190f, -326f), new Vector2(176f, 48f), UiType.Label);
                languageButtons[i].onClick.AddListener(() => SetLanguage(language));
            }

            // The minimap in the ride: a switch beside the HUD presets, lit while on.
            mapButton = UiRuntime.Secondary(panel, "HudMap", Loc.T("settings.map.on"), UiRuntime.TopLeft, new Vector2(602f, -250f), new Vector2(176f, 52f), UiType.Label);
            mapButton.onClick.AddListener(() => SetMapShown(!HudPresets.MapShown));

            UiRuntime.Text(panel, "DiagnosticsLabel", Loc.T("settings.diagnostics"), UiType.Label, UiRuntime.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(32f, -384f), new Vector2(400f, 24f));
            string folder = Application.persistentDataPath;
            UiRuntime.Text(panel, "Diagnostics", "ZSim " + Application.version + " · " + Application.platform + " · Unity " + Application.unityVersion + "\n<color=#FFFFFF7A>" + folder + "</color>", UiType.Caption, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, UiRuntime.TopLeft, new Vector2(32f, -410f), new Vector2(PanelInner, 52f), true);
            if (Application.platform != RuntimePlatform.Android && Application.platform != RuntimePlatform.IPhonePlayer)
            {
                Button open = UiRuntime.Secondary(panel, "OpenDataFolder", Loc.T("settings.open_data"), UiRuntime.BottomLeft, new Vector2(32f, 24f), new Vector2(240f, 48f), UiType.Label);
                open.onClick.AddListener(() => Application.OpenURL("file:///" + folder.Replace('\\', '/')));
            }

#if ZSIM_TEST_TOOLS
            // The test tools: only in a build with them, off until the rider turns them on.
            testToolsButton = UiRuntime.Secondary(panel, "TestTools", Loc.T("settings.test.off"), UiRuntime.BottomLeft, new Vector2(288f, 24f), new Vector2(240f, 48f), UiType.Label);
            testToolsButton.onClick.AddListener(() =>
            {
                TestTools.On = !TestTools.On;
                RefreshSettings();
            });

            // The frame readout: beside the test tools, independent of them.
            fpsButton = UiRuntime.Secondary(panel, "Fps", Loc.T("settings.fps.off"), UiRuntime.BottomLeft, new Vector2(536f, 24f), new Vector2(130f, 48f), UiType.Label);
            fpsButton.onClick.AddListener(() =>
            {
                TestTools.FpsShown = !TestTools.FpsShown;
                RefreshSettings();
            });

            // The demo bike: a development tool, off by default, only in builds with the test tools; in the
            // right-hand column under the HUD map switch (the bottom row is full, and on 20:9 the diagnostics sit just above it).
            demoBikeButton = UiRuntime.Secondary(panel, "DemoBike", Loc.T("settings.demo.off"), UiRuntime.TopLeft, new Vector2(602f, -326f), new Vector2(176f, 48f), UiType.Label);
            demoBikeButton.onClick.AddListener(() =>
            {
                TestTools.DemoBike = !TestTools.DemoBike;
                if (!TestTools.DemoBike)
                {
                    DeviceManager.Instance.ForgetDemoBike();
                }

                RefreshSettings();
                RefreshChips();
            });
#endif
        }

        /// <summary>Saves the language and reloads Home on the Settings panel, so every text built at run time follows.</summary>
        private void SetLanguage(AppLanguage language)
        {
            if (language == Loc.Language)
            {
                return;
            }

            Loc.SetLanguage(language);
            reopenSettings = true;
            SceneManager.LoadScene(gameObject.scene.name);
        }

        private void SetQuality(QualityTier tier)
        {
            quality?.Choose(tier);
            RefreshSettings();
        }

        private void SetHudPreset(int index)
        {
            HudPresets.Current = (HudPreset)Mathf.Clamp(index, 0, HudPresets.All.Length - 1);
            RefreshSettings();
        }

        private void SetMapShown(bool shown)
        {
            HudPresets.MapShown = shown;
            RefreshSettings();
        }

        private void RefreshSettings()
        {
            // The level actually in use (the controller applies its tier in its own Start, which may come after this one).
            string level = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : string.Empty;
            QualityTier current = Enum.TryParse(level, out QualityTier active) ? active : quality != null ? quality.CurrentTier : QualityTier.High;
            for (int i = 0; i < qualityButtons.Length; i++)
            {
                Tint(qualityButtons[i], (int)current == i);
            }

            for (int i = 0; i < languageButtons.Length; i++)
            {
                Tint(languageButtons[i], (i == 1) == (Loc.Language == AppLanguage.Spanish));
            }

            if (mapButton != null)
            {
                bool map = HudPresets.MapShown;
                Tint(mapButton, map);
                TMPro.TMP_Text? label = mapButton.GetComponentInChildren<TMPro.TMP_Text>();
                label?.SetText(Loc.T(map ? "settings.map.on" : "settings.map.off"));
            }

#if ZSIM_TEST_TOOLS
            if (testToolsButton != null)
            {
                bool test = TestTools.On;
                Tint(testToolsButton, test);
                testToolsButton.GetComponentInChildren<TMPro.TMP_Text>()?.SetText(Loc.T(test ? "settings.test.on" : "settings.test.off"));
            }

            if (fpsButton != null)
            {
                bool fps = TestTools.FpsShown;
                Tint(fpsButton, fps);
                fpsButton.GetComponentInChildren<TMPro.TMP_Text>()?.SetText(Loc.T(fps ? "settings.fps.on" : "settings.fps.off"));
            }

            if (demoBikeButton != null)
            {
                bool demo = TestTools.DemoBike;
                Tint(demoBikeButton, demo);
                demoBikeButton.GetComponentInChildren<TMPro.TMP_Text>()?.SetText(Loc.T(demo ? "settings.demo.on" : "settings.demo.off"));
            }
#endif

            int preset = (int)HudPresets.Current;
            for (int i = 0; i < hudPresetButtons.Length; i++)
            {
                Tint(hudPresetButtons[i], i == preset);
            }
        }

        private static void Tint(Button button, bool selected)
        {
            if (button.targetGraphic != null)
            {
                button.targetGraphic.color = selected ? Selected : Unselected;
            }
        }

        private static string FormatDuration(double seconds)
        {
            int minutes = (int)Math.Round(seconds / 60.0);
            return minutes >= 60 ? (minutes / 60) + " h " + (minutes % 60).ToString("00") : minutes + " min";
        }
    }
}
