#nullable enable
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Import;
using ZSim.Core.Routes.Library;
using ZSim.Unity.Demo;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Ride → Routes: the route picker over the core route catalog (<see cref="AppRoutes"/>). Category tabs on top,
    /// a paged list of routes (name, length, ascent, difficulty dots, source label, a small profile strip), a detail
    /// card for the selected one with a bigger profile, the world theme, the source with its attribution and the
    /// RIDE button; the drop folder for the rider's GPX files is named under the list. Wired by MenuSetup.
    /// </summary>
    public sealed class RoutesScreen : MonoBehaviour
    {
        public const int ListProfileSlices = 16;
        public const int DetailProfileSlices = 40;
        /// <summary>The fewest rows a page shows; a taller list shows more.</summary>
        public const int MinPageSize = HomeMenu.MinRowsPerPage;

        /// <summary>The rows end this far above the list's bottom: the two-line folder text (50 to 90) and a gap.</summary>
        private const float ListBottomReserve = 98f;

        /// <summary>A row's height and the gap between two rows: six rows still fit the 20:9 list at size C.</summary>
        public const float RowHeight = 100f;
        private const float RowGap = 5f;

        /// <summary>The detail card's gradient profile height (above RIDE).</summary>
        public const float DetailProfileHeight = 72f;

        [SerializeField] private TextAsset? coastLoopJson;
        [SerializeField] private TextAsset[] gpxAssets = Array.Empty<TextAsset>();
        [SerializeField] private Button? back;
        [SerializeField] private Button[] categoryTabs = Array.Empty<Button>();
        [SerializeField] private RectTransform? list;
        [SerializeField] private GameObject? rowTemplate;
        [SerializeField] private TMP_Text? emptyText;
        [SerializeField] private Button? previousPage;
        [SerializeField] private Button? nextPage;
        [SerializeField] private TMP_Text? pageText;
        [SerializeField] private TMP_Text? folderText;

        [Header("Detail")]
        [SerializeField] private GameObject? detail;
        [SerializeField] private TMP_Text? detailName;
        [SerializeField] private TMP_Text? detailMeta;
        [SerializeField] private TMP_Text? detailDescription;
        [SerializeField] private TMP_Text? detailSource;
        [SerializeField] private TMP_Text? detailTheme;
        [SerializeField] private RectTransform[] detailSlices = Array.Empty<RectTransform>();
        [SerializeField] private Image[] detailSliceImages = Array.Empty<Image>();
        [SerializeField] private Button? rideButton;

        private static readonly Color Selected = new Color(1f, 1f, 1f, 0.08f);
        private static readonly Color Idle = new Color(1f, 1f, 1f, 0f);

        private readonly List<GameObject> rows = new List<GameObject>();
        // The card's lower half, bottom up (a second row of modes; the source text is one line). At size C:
        // ride button 28 (the bike line beside it), profile 100-172, source 186, records 228, option row 266,
        // modes 322 and 380 (50 tall), description above 440.
        public const float SourceY = 186f;
        private const float RecordsY = 228f;
        private const float OptionY = 266f;
        private const float ModeRow2Y = 322f;
        private const float ModeRow1Y = 380f;
        private const float ModeHeight = 50f;
        private const float DescriptionBottom = 440f;

        /// <summary>The description's top edge (from the card's top) and its height: three lines of body text, under the
        /// two-line meta and the world pill (point 10).</summary>
        private const float DescriptionTop = 196f;
        private const float DescriptionHeight = 100f;

        /// <summary>The route's map below the description, down to the mode rows; hidden when shorter than this (20:9 phones).</summary>
        private const float MinMapHeight = 90f;
        private const float PacerTileY = 262f;
        private const float BandY = 180f;

        private readonly Button[] styleButtons = new Button[6];
        private Button? ghostToggle;
        private TMP_Text? ghostToggleText;
        private TMP_Text? ghostLine;
        private const float RaceTileY = 268f;
        private const float RaceStepY = 224f;
        private readonly Button[] categoryTiles = new Button[5];
        private readonly List<GameObject> raceItems = new List<GameObject>();
        private TMP_Text? raceFieldValue;
        private TMP_Text? raceLapsLabel;
        private Button? raceLapsMinus;
        private TMP_Text? raceLapsValue;
        private Button? raceLapsPlus;
        private TMP_Text? raceDistance;
        private TMP_Text? truthText;
        private TMP_Text? boostsText;
        private TMP_Text? yourCategory;
        private readonly Button[] pacerTiles = new Button[6];
        private readonly TMP_Text[] pacerTileTexts = new TMP_Text[6];
        private TMP_Text? pacerLine;
        private Button? bandToggle;
        private TMP_Text? bandToggleText;
        private TMP_Text? bandLabel;
        private Button? bandMinus;
        private TMP_Text? bandValue;
        private Button? bandPlus;
        private TMP_Text? optionLabel;
        private TMP_Text? optionValue;
        private Button? optionMinus;
        private Button? optionPlus;
        private TMP_Text? recordsText;
        private TMP_Text? bikeLine;
        private IReadOnlyList<RouteDescriptor> listed = Array.Empty<RouteDescriptor>();
        private RouteCategory? category;
        private RouteDescriptor? selected;
        private RectTransform? detailMap;
        private MinimapLines? mapRoads;
        private MinimapLines? mapRoute;
        private MinimapLines? mapMarks;
        private string? drawnMapId;
        private Vector2 drawnMapSize;
        private int page;
        private int pageSize = MinPageSize;

        /// <summary>Rows per page, from the list's height.</summary>
        public int PageSize => pageSize;

        /// <summary>The routes of the current category in catalog order (the whole catalog without a category).</summary>
        public IReadOnlyList<RouteDescriptor> Listed => listed;

        public int Page => page;

        public int PageCount => Math.Max(1, (listed.Count + PageSize - 1) / PageSize);

        private void Start()
        {
            AppRoutes.AddFixtures(coastLoopJson, gpxAssets);
            AppRoutes.RefreshCustomFolder();
            back?.onClick.AddListener(AppFlow.LoadHome);
            rideButton?.onClick.AddListener(Ride);
            previousPage?.onClick.AddListener(() => ShowPage(page - 1));
            nextPage?.onClick.AddListener(() => ShowPage(page + 1));
            for (int i = 0; i < categoryTabs.Length; i++)
            {
                int index = i;
                categoryTabs[i].onClick.AddListener(() => SelectCategory(CategoryOfTab(index)));
            }

            BuildStyleRows();
            RefreshFolderText();
            selected = RideSession.SelectedRoute;
            SelectCategory(null);
        }

        private void Update()
        {
            if (!AppFlow.IsScripted && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                AppFlow.LoadHome();
            }
        }

        private void LateUpdate()
        {
            FitRows();
            RefreshMap();
        }

        /// <summary>As many rows per page as the list's height takes, never fewer than six; again when the canvas changes shape.</summary>
        public void FitRows()
        {
            if (list == null || rowTemplate == null)
            {
                return;
            }

            float rowHeight = ((RectTransform)rowTemplate.transform).sizeDelta.y;
            int rows = HomeMenu.RowsThatFit(list.rect.height - ListBottomReserve, rowHeight + RowGap, rowHeight);
            if (rows != pageSize)
            {
                int first = page * pageSize;
                pageSize = rows;
                page = first / pageSize;
                RebuildList();
            }
        }

        /// <summary>
        /// The route's map on the detail card (point 10), as on Home: the route in white, a white start and a
        /// red finish, the world's other roads faint. It fills the room between the description and the mode rows.
        /// </summary>
        private void BuildMap(Transform card)
        {
            var map = new GameObject("Map", typeof(RectTransform), typeof(RectMask2D));
            map.transform.SetParent(card, false);
            detailMap = (RectTransform)map.transform;
            detailMap.anchorMin = Vector2.zero;
            detailMap.anchorMax = Vector2.one;
            detailMap.pivot = Vector2.zero;
            detailMap.offsetMin = new Vector2(32f, DescriptionBottom);
            detailMap.offsetMax = new Vector2(-32f, -(DescriptionTop + DescriptionHeight + 10f));
            mapRoads = MapLayer(map.transform, "Roads");
            mapRoute = MapLayer(map.transform, "Route");
            mapMarks = MapLayer(map.transform, "Marks");
        }

        private static MinimapLines MapLayer(Transform parent, string name)
        {
            var layer = new GameObject(name, typeof(RectTransform), typeof(MinimapLines));
            layer.transform.SetParent(parent, false);
            MinimapLines lines = layer.GetComponent<MinimapLines>();
            lines.raycastTarget = false;
            return lines;
        }

        /// <summary>Draws the selected route's map again when the route or the room for it changed.</summary>
        private void RefreshMap()
        {
            if (detailMap == null || mapRoads == null || mapRoute == null || mapMarks == null)
            {
                return;
            }

            Vector2 size = detailMap.rect.size;
            bool show = selected != null && size.y >= MinMapHeight;
            if (detailMap.gameObject.activeSelf != show)
            {
                detailMap.gameObject.SetActive(show);
            }

            string? id = show ? selected!.Id : null;
            if (id == null || (id == drawnMapId && size == drawnMapSize))
            {
                return;
            }

            drawnMapId = id;
            drawnMapSize = size;
            RouteTrack? track = AppRoutes.Load(selected!);
            if (track != null)
            {
                RouteGraphics.DrawMap(track, size, 10f, mapRoads, mapRoute, mapMarks);
            }
        }

        /// <summary>Vertices of the route on the detail card's map (tests).</summary>
        public int DetailMapRouteVertices => mapRoute != null && mapRoute.isActiveAndEnabled ? mapRoute.VertexCount : 0;

        /// <summary>Filters the list; null shows every category. Starts at the first page.</summary>
        public void SelectCategory(RouteCategory? value)
        {
            category = value;
            page = 0;
            for (int i = 0; i < categoryTabs.Length; i++)
            {
                bool active = CategoryOfTab(i) == value;
                Graphic? graphic = categoryTabs[i].targetGraphic;
                if (graphic != null)
                {
                    graphic.color = active ? UiRuntime.ZycleRed : Color.white;
                }
            }

            RebuildList();
        }

        /// <summary>The category of a tab: ALL first, then the categories in display order (MenuSetup builds the tabs in that order).</summary>
        private static RouteCategory? CategoryOfTab(int index)
        {
            return index <= 0 || index > RouteCategories.DisplayOrder.Count ? null : RouteCategories.DisplayOrder[index - 1];
        }

        /// <summary>Turns to a page of the current list (clamped).</summary>
        public void ShowPage(int index)
        {
            page = Mathf.Clamp(index, 0, PageCount - 1);
            RebuildList();
        }

        public void Select(RouteDescriptor route)
        {
            selected = route;
            RideSession.SelectedRoute = route;
            RefreshDetail();
            RefreshRowHighlights();
        }

        /// <summary>Selects the n-th route of the current category, turning to its page (the UI tour and tests use it).</summary>
        public bool SelectIndex(int index)
        {
            if (index < 0 || index >= listed.Count)
            {
                return false;
            }

            RouteDescriptor route = listed[index];
            int target = index / PageSize;
            if (target != page)
            {
                page = target;
                RebuildList();
            }

            Select(route);
            return true;
        }

        /// <summary>Chooses how the selected route is ridden (the UI tour and tests use it too).</summary>
        public void ChooseStyle(RideStyle style)
        {
            RideSession.Style = style;
            RefreshStyle();
        }

        /// <summary>
        /// The mode rows on the detail card: RODADA LIBRE, RUTA (to the end, or 1-10 laps of a
        /// loop) and WATT LOCK (the bike holds a target while the physics rides the route), then LIEBRE (a pacer and its group);
        /// the laps or watts stepper, the six pacers with the rubber band, and the rider's records on the
        /// route. Built here so the generated scene keeps only the card itself; the description and the source text give up
        /// room for the second row.
        /// </summary>
        private void BuildStyleRows()
        {
            if (detail == null)
            {
                return;
            }

            Transform card = detail.transform;
            if (detailDescription != null)
            {
                // Three lines at the top; the room below goes to the route's map (point 10).
                RectTransform rect = detailDescription.rectTransform;
                rect.anchorMin = new Vector2(rect.anchorMin.x, 1f);
                rect.anchorMax = new Vector2(rect.anchorMax.x, 1f);
                rect.pivot = new Vector2(rect.pivot.x, 1f);
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -DescriptionTop);
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, DescriptionHeight);
                detailDescription.enableAutoSizing = false;
                detailDescription.fontSize = UiType.Body;
                detailDescription.overflowMode = TextOverflowModes.Ellipsis;
            }

            BuildMap(card);

            if (detailSource != null)
            {
                detailSource.rectTransform.sizeDelta = new Vector2(detailSource.rectTransform.sizeDelta.x, 24f);
                detailSource.textWrappingMode = TextWrappingModes.NoWrap;
                detailSource.overflowMode = TextOverflowModes.Ellipsis;
            }

            string[] keys = { "routes.style.free", "routes.style.route", "routes.style.wattlock", "routes.style.pacer", "routes.style.race", "routes.style.tt" };
            for (int i = 0; i < styleButtons.Length; i++)
            {
                RideStyle style = (RideStyle)i;
                float x = 32f + (i % 3) * 232f;
                float y = i < 3 ? ModeRow1Y : ModeRow2Y;
                styleButtons[i] = UiRuntime.Secondary(card, "Style" + style, Loc.T(keys[i]), UiRuntime.BottomLeft, new Vector2(x, y), new Vector2(220f, ModeHeight), UiType.Label);
                styleButtons[i].onClick.AddListener(() => ChooseStyle(style));
            }

            optionLabel = UiRuntime.Text(card, "OptionLabel", string.Empty, UiType.Body, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(32f, OptionY), new Vector2(300f, 40f));
            DemoHud.ShrinkToFit(optionLabel, UiType.Floor);
            optionMinus = UiRuntime.Secondary(card, "OptionMinus", "-", UiRuntime.BottomLeft, new Vector2(340f, OptionY), new Vector2(48f, 40f), UiType.AtLeast(UiType.Label, 20f));
            optionValue = UiRuntime.Text(card, "OptionValue", string.Empty, UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.BottomLeft, new Vector2(396f, OptionY), new Vector2(120f, 40f));
            optionPlus = UiRuntime.Secondary(card, "OptionPlus", "+", UiRuntime.BottomLeft, new Vector2(524f, OptionY), new Vector2(48f, 40f), UiType.AtLeast(UiType.Label, 20f));
            optionMinus.onClick.AddListener(() => StepOption(-1));
            optionPlus.onClick.AddListener(() => StepOption(+1));
            recordsText = UiRuntime.Text(card, "Records", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(32f, RecordsY), new Vector2(696f, 26f));
            // The bike of the ride: the garage's active preset and its frame, beside RIDE.
            bikeLine = UiRuntime.Text(card, "Bike", string.Empty, UiType.Caption, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(448f, 28f), new Vector2(280f, 56f), true);
            DemoHud.ShrinkToFit(bikeLine, UiType.Floor);

            // LIEBRE: the six pacers of the catalogue in one row (W/kg and the rider's watts), the chosen pacer's line and the band.
            IReadOnlyList<ZSim.Core.Npc.NpcPersonality> pacers = ZSim.Core.Npc.NpcCatalog.Pacers;
            for (int i = 0; i < pacerTiles.Length && i < pacers.Count; i++)
            {
                double wkg = pacers[i].TargetWkg;
                pacerTiles[i] = UiRuntime.Secondary(card, "Pacer" + i, string.Empty, UiRuntime.BottomLeft, new Vector2(32f + i * 117f, PacerTileY), new Vector2(110f, 52f), UiType.Label);
                pacerTileTexts[i] = pacerTiles[i].GetComponentInChildren<TMP_Text>();
                pacerTiles[i].onClick.AddListener(() => ChoosePacer(wkg));
            }

            pacerLine = UiRuntime.Text(card, "PacerLine", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(32f, RecordsY), new Vector2(696f, 26f));
            DemoHud.ShrinkToFit(pacerLine, UiType.Floor);
            bandToggle = UiRuntime.Secondary(card, "RubberBand", string.Empty, UiRuntime.BottomLeft, new Vector2(32f, BandY), new Vector2(220f, 36f), UiType.Label);
            bandToggleText = bandToggle.GetComponentInChildren<TMP_Text>();
            DemoHud.ShrinkToFit(bandToggleText, UiType.Floor);
            bandToggle.onClick.AddListener(() =>
            {
                RideSession.RubberBand = !RideSession.RubberBand;
                RefreshStyle();
            });
            bandLabel = UiRuntime.Text(card, "BandLabel", Loc.T("routes.pacer.within"), UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, UiRuntime.BottomLeft, new Vector2(260f, BandY), new Vector2(200f, 36f));
            DemoHud.ShrinkToFit(bandLabel, UiType.Floor);
            bandMinus = UiRuntime.Secondary(card, "BandMinus", "-", UiRuntime.BottomLeft, new Vector2(470f, BandY), new Vector2(40f, 36f), UiType.Label);
            bandValue = UiRuntime.Text(card, "BandValue", string.Empty, UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.BottomLeft, new Vector2(514f, BandY), new Vector2(90f, 36f));
            bandPlus = UiRuntime.Secondary(card, "BandPlus", "+", UiRuntime.BottomLeft, new Vector2(608f, BandY), new Vector2(40f, 36f), UiType.Label);
            bandMinus.onClick.AddListener(() => StepBand(-1));
            bandPlus.onClick.AddListener(() => StepBand(+1));
            BuildRaceOptions(card);

            // CONTRARRELOJ and RUTA: ride against the ghost of the rider's best.
            ghostToggle = UiRuntime.Secondary(card, "AgainstBest", string.Empty, UiRuntime.BottomLeft, new Vector2(32f, BandY), new Vector2(300f, 36f), UiType.Label);
            ghostToggleText = ghostToggle.GetComponentInChildren<TMP_Text>();
            DemoHud.ShrinkToFit(ghostToggleText, UiType.Floor);
            ghostToggle.onClick.AddListener(() =>
            {
                RideSession.AgainstBest = !RideSession.AgainstBest;
                RefreshStyle();
            });
            ghostLine = UiRuntime.Text(card, "GhostLine", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, UiRuntime.BottomLeft, new Vector2(344f, BandY), new Vector2(384f, 36f));
            DemoHud.ShrinkToFit(ghostLine, UiType.Floor);
        }

        /// <summary>
        /// The ghost switch: on a time trial always (or the line that there is no ghost yet), on a route ride when the rider
        /// has a ghost of it over the chosen laps; the source text gives way while it shows.
        /// </summary>
        private void ShowGhostOptions(RideStyle style)
        {
            bool tt = style == RideStyle.TimeTrial;
            ZSim.Core.Ride.GhostFile? ghost = null;
            if ((tt || style == RideStyle.Route) && selected != null)
            {
                ghost = Ghosts.Load(Riders.Active.Id, selected.Id, selected.IsLoop ? RideSession.Laps : 1);
            }

            bool toggle = ghost != null;
            bool line = tt || toggle;
            ghostToggle?.gameObject.SetActive(toggle);
            ghostLine?.gameObject.SetActive(line);
            if (line)
            {
                detailSource?.gameObject.SetActive(false);
            }

            if (ghostLine != null)
            {
                RectTransform rect = ghostLine.rectTransform;
                rect.anchoredPosition = new Vector2(toggle ? 344f : 32f, BandY);
                rect.sizeDelta = new Vector2(toggle ? 384f : 696f, 36f);
                ghostLine.alignment = toggle ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
                ghostLine.SetText(ghost != null ? Loc.T("routes.ghost.best", UiRuntime.Clock(ghost.TimeS)) : Loc.T("routes.ghost.none"));
            }

            ghostToggleText?.SetText(Loc.T(RideSession.AgainstBest ? "routes.ghost.on" : "routes.ghost.off"));
        }

        /// <summary>
        /// CARRERA: the categories A to E in fixed W/kg bands, the field and the laps, race of
        /// truth and boosts, and the rider's own category.
        /// </summary>
        private void BuildRaceOptions(Transform card)
        {
            ZSim.Core.Npc.RaceCategory[] categories =
            {
                ZSim.Core.Npc.RaceCategory.A, ZSim.Core.Npc.RaceCategory.B, ZSim.Core.Npc.RaceCategory.C, ZSim.Core.Npc.RaceCategory.D, ZSim.Core.Npc.RaceCategory.E,
            };
            for (int i = 0; i < categoryTiles.Length; i++)
            {
                ZSim.Core.Npc.RaceCategory category = categories[i];
                categoryTiles[i] = UiRuntime.Secondary(card, "Category" + category, CategoryLabel(category), UiRuntime.BottomLeft, new Vector2(32f + i * 141.5f, RaceTileY), new Vector2(130f, 44f), UiType.Label);
                categoryTiles[i].onClick.AddListener(() => ChooseRaceCategory(category));
                raceItems.Add(categoryTiles[i].gameObject);
            }

            TMP_Text ridersLabel = UiRuntime.Text(card, "RaceFieldLabel", Loc.T("routes.race.riders"), UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(32f, RaceStepY), new Vector2(96f, 36f));
            DemoHud.ShrinkToFit(ridersLabel, UiType.Floor);
            Button fieldMinus = UiRuntime.Secondary(card, "RaceFieldMinus", "-", UiRuntime.BottomLeft, new Vector2(130f, RaceStepY), new Vector2(36f, 36f), UiType.Label);
            raceFieldValue = UiRuntime.Text(card, "RaceFieldValue", string.Empty, UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.BottomLeft, new Vector2(168f, RaceStepY), new Vector2(52f, 36f));
            Button fieldPlus = UiRuntime.Secondary(card, "RaceFieldPlus", "+", UiRuntime.BottomLeft, new Vector2(222f, RaceStepY), new Vector2(36f, 36f), UiType.Label);
            fieldMinus.onClick.AddListener(() => StepRaceField(-1));
            fieldPlus.onClick.AddListener(() => StepRaceField(+1));
            raceLapsLabel = UiRuntime.Text(card, "RaceLapsLabel", Loc.T("routes.race.laps"), UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.BottomLeft, new Vector2(282f, RaceStepY), new Vector2(76f, 36f));
            DemoHud.ShrinkToFit(raceLapsLabel, UiType.Floor);
            raceLapsMinus = UiRuntime.Secondary(card, "RaceLapsMinus", "-", UiRuntime.BottomLeft, new Vector2(360f, RaceStepY), new Vector2(36f, 36f), UiType.Label);
            raceLapsValue = UiRuntime.Text(card, "RaceLapsValue", string.Empty, UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.BottomLeft, new Vector2(398f, RaceStepY), new Vector2(40f, 36f));
            raceLapsPlus = UiRuntime.Secondary(card, "RaceLapsPlus", "+", UiRuntime.BottomLeft, new Vector2(440f, RaceStepY), new Vector2(36f, 36f), UiType.Label);
            raceLapsMinus.onClick.AddListener(() => StepOption(-1));
            raceLapsPlus.onClick.AddListener(() => StepOption(+1));
            raceDistance = UiRuntime.Text(card, "RaceDistance", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, UiRuntime.BottomLeft, new Vector2(488f, RaceStepY), new Vector2(240f, 36f));
            DemoHud.ShrinkToFit(raceDistance, UiType.Floor);

            Button truth = UiRuntime.Secondary(card, "RaceOfTruth", string.Empty, UiRuntime.BottomLeft, new Vector2(32f, BandY), new Vector2(220f, 36f), UiType.Label);
            truthText = truth.GetComponentInChildren<TMP_Text>();
            DemoHud.ShrinkToFit(truthText, UiType.Floor);
            truth.onClick.AddListener(() =>
            {
                RideSession.RaceOfTruth = !RideSession.RaceOfTruth;
                RefreshStyle();
            });
            Button boostsButton = UiRuntime.Secondary(card, "RaceBoosts", string.Empty, UiRuntime.BottomLeft, new Vector2(264f, BandY), new Vector2(220f, 36f), UiType.Label);
            boostsText = boostsButton.GetComponentInChildren<TMP_Text>();
            DemoHud.ShrinkToFit(boostsText, UiType.Floor);
            boostsButton.onClick.AddListener(() =>
            {
                RideSession.RaceBoosts = !RideSession.RaceBoosts;
                RefreshStyle();
            });
            yourCategory = UiRuntime.Text(card, "YourCategory", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, UiRuntime.BottomLeft, new Vector2(492f, BandY), new Vector2(236f, 36f));
            DemoHud.ShrinkToFit(yourCategory, UiType.Floor);
            raceItems.Add(ridersLabel.gameObject);
            raceItems.Add(fieldMinus.gameObject);
            raceItems.Add(raceFieldValue.gameObject);
            raceItems.Add(fieldPlus.gameObject);
            raceItems.Add(raceDistance.gameObject);
            raceItems.Add(truth.gameObject);
            raceItems.Add(boostsButton.gameObject);
            raceItems.Add(yourCategory.gameObject);
        }

        private static string CategoryLabel(ZSim.Core.Npc.RaceCategory category)
        {
            string band = category == ZSim.Core.Npc.RaceCategory.A ? "4.0+"
                : category == ZSim.Core.Npc.RaceCategory.E ? "&lt;2.0"
                : ZSim.Core.Npc.RaceFieldGenerator.WkgBandFor(category).MinFactor.ToString("0.0", Loc.Culture) + "-" + ZSim.Core.Npc.RaceFieldGenerator.WkgBandFor(category).MaxFactor.ToString("0.0", Loc.Culture);
            if (category == ZSim.Core.Npc.RaceCategory.A)
            {
                band = (4.0).ToString("0.0", Loc.Culture) + "+";
            }
            else if (category == ZSim.Core.Npc.RaceCategory.E)
            {
                band = "<" + (2.0).ToString("0.0", Loc.Culture);
            }

            return "<b>" + category + "</b>  <size=" + UiType.Caption + ">" + band + "</size>";
        }

        /// <summary>Chooses the race category (the UI tour and tests use it too).</summary>
        public void ChooseRaceCategory(ZSim.Core.Npc.RaceCategory category)
        {
            RideSession.RaceCategoryChosen = category;
            RefreshStyle();
        }

        private void StepRaceField(int direction)
        {
            RideSession.RaceField = Mathf.Clamp(RideSession.RaceField + direction * 5, RideSession.MinRaceField, RideSession.MaxRaceField);
            RefreshStyle();
        }

        /// <summary>Shows the race options (true) or hides them.</summary>
        private void ShowRaceOptions(bool race)
        {
            foreach (GameObject item in raceItems)
            {
                item.SetActive(race);
            }

            bool loop = selected != null && selected.IsLoop;
            raceLapsLabel?.gameObject.SetActive(race && loop);
            raceLapsMinus?.gameObject.SetActive(race && loop);
            raceLapsValue?.gameObject.SetActive(race && loop);
            raceLapsPlus?.gameObject.SetActive(race && loop);
            if (!race)
            {
                return;
            }

            ZSim.Core.Npc.RaceCategory chosen = RideSession.RaceCategory;
            for (int i = 0; i < categoryTiles.Length; i++)
            {
                Graphic? graphic = categoryTiles[i].targetGraphic;
                if (graphic != null)
                {
                    graphic.color = (int)chosen == i ? UiRuntime.ZycleRed : Color.white;
                }
            }

            raceFieldValue?.SetText(RideSession.RaceField.ToString());
            raceLapsValue?.SetText(RideSession.Laps.ToString());
            RouteTrack? track = selected != null ? AppRoutes.Load(selected) : null;
            double lengthM = track == null ? 0.0 : loop && track.TryGetLapSpan(out double start, out double end) ? (end - start) * RideSession.Laps : track.LengthM;
            raceDistance?.SetText(lengthM > 0.0 ? Riders.Distance(lengthM) : string.Empty);
            truthText?.SetText(Loc.T(RideSession.RaceOfTruth ? "routes.race.truth_on" : "routes.race.truth_off"));
            boostsText?.SetText(Loc.T(RideSession.RaceBoosts ? "split.boosts.on" : "split.boosts.off"));
            double wkg = Riders.FtpW / Math.Max(30.0, Riders.WeightKg);
            yourCategory?.SetText(Loc.T("routes.race.yours", RideSession.RiderCategory, wkg.ToString("0.0", Loc.Culture)));
        }

        /// <summary>Chooses the pace partner by its W/kg (the UI tour and tests use it too).</summary>
        public void ChoosePacer(double wkg)
        {
            RideSession.PacerWkg = wkg;
            RefreshStyle();
        }

        private void StepBand(int direction)
        {
            RideSession.RubberBandGapM = Mathf.Clamp(RideSession.RubberBandGapM + direction * 10, RideSession.MinRubberBandGapM, RideSession.MaxRubberBandGapM);
            RefreshStyle();
        }

        private void StepOption(int direction)
        {
            if (RideSession.Style == RideStyle.Route || RideSession.Style == RideStyle.Race || RideSession.Style == RideStyle.TimeTrial)
            {
                RideSession.Laps = Mathf.Clamp(RideSession.Laps + direction, 1, RideSession.MaxLaps);
            }
            else if (RideSession.Style == RideStyle.WattLock)
            {
                RideSession.WattLockTargetW = Mathf.Clamp(RideSession.WattLockOrDefaultW + direction * 5, 50, 1000);
            }

            RefreshStyle();
        }

        /// <summary>Shows the pacer options (true) or the option row, records and source (false).</summary>
        private void ShowPacerOptions(bool pacer)
        {
            foreach (Button tile in pacerTiles)
            {
                tile?.gameObject.SetActive(pacer);
            }

            pacerLine?.gameObject.SetActive(pacer);
            bandToggle?.gameObject.SetActive(pacer);
            bandLabel?.gameObject.SetActive(pacer && RideSession.RubberBand);
            bandMinus?.gameObject.SetActive(pacer && RideSession.RubberBand);
            bandValue?.gameObject.SetActive(pacer && RideSession.RubberBand);
            bandPlus?.gameObject.SetActive(pacer && RideSession.RubberBand);
            optionLabel?.gameObject.SetActive(!pacer);
            recordsText?.gameObject.SetActive(!pacer);
            detailSource?.gameObject.SetActive(!pacer);
            if (!pacer)
            {
                return;
            }

            IReadOnlyList<ZSim.Core.Npc.NpcPersonality> pacers = ZSim.Core.Npc.NpcCatalog.Pacers;
            ZSim.Core.Npc.NpcPersonality chosen = ZSim.Core.Npc.NpcCatalog.PacerFor(RideSession.PacerWkg);
            for (int i = 0; i < pacerTiles.Length && i < pacers.Count; i++)
            {
                double wkg = pacers[i].TargetWkg;
                int watts = (int)Math.Round(wkg * Riders.WeightKg);
                pacerTileTexts[i].text = "<b>" + wkg.ToString("0.0", Loc.Culture) + "</b> <size=" + UiType.Caption + ">W/kg</size>\n<size=" + UiType.Caption + "><color=#FFFFFFB8>" + watts + " W</color></size>";
                Graphic? graphic = pacerTiles[i].targetGraphic;
                if (graphic != null)
                {
                    graphic.color = ReferenceEquals(pacers[i], chosen) ? UiRuntime.ZycleRed : Color.white;
                }
            }

            pacerLine?.SetText(Loc.T("routes.pacer.line", chosen.Name, chosen.Country, RideSession.PacerCompanions));
            bandToggleText?.SetText(Loc.T(RideSession.RubberBand ? "routes.pacer.band_on" : "routes.pacer.band_off"));
            bandValue?.SetText(Riders.ShortDistance(RideSession.RubberBandGapM));
        }

        private void RefreshStyle()
        {
            RideStyle style = RideSession.Style;
            for (int i = 0; i < styleButtons.Length; i++)
            {
                if (styleButtons[i] != null && styleButtons[i].targetGraphic != null)
                {
                    styleButtons[i].targetGraphic.color = (int)style == i ? UiRuntime.ZycleRed : Color.white;
                }
            }

            bool loop = selected != null && selected.IsLoop;
            ShowPacerOptions(style == RideStyle.PacePartner);
            ShowGhostOptions(style);
            ShowRaceOptions(style == RideStyle.Race);
            if (style == RideStyle.Race)
            {
                optionLabel?.gameObject.SetActive(false);
                recordsText?.gameObject.SetActive(false);
                detailSource?.gameObject.SetActive(false);
            }
            bool stepper = style == RideStyle.WattLock || ((style == RideStyle.Route || style == RideStyle.TimeTrial) && loop);
            optionMinus?.gameObject.SetActive(stepper);
            optionPlus?.gameObject.SetActive(stepper);
            optionValue?.gameObject.SetActive(stepper);
            switch (style)
            {
                case RideStyle.Route:
                case RideStyle.TimeTrial:
                    optionLabel?.SetText(Loc.T(loop ? "routes.option.laps" : "routes.option.to_end"));
                    optionValue?.SetText(RideSession.Laps.ToString());
                    break;
                case RideStyle.WattLock:
                    optionLabel?.SetText(Loc.T("routes.option.target"));
                    optionValue?.SetText(RideSession.WattLockOrDefaultW + " W");
                    break;
                default:
                    optionLabel?.SetText(Loc.T(loop ? "routes.option.free_loop" : "routes.option.free_road"));
                    break;
            }

            RefreshRecords();
        }

        /// <summary>The active rider's best on this route (for the chosen laps) and how many of its segments have a best.</summary>
        private void RefreshRecords()
        {
            if (recordsText == null || selected == null)
            {
                return;
            }

            PersonalBestStore bests = PersonalBests.Active;
            int laps = selected.IsLoop ? RideSession.Laps : 1;
            string route = bests.TryGetRouteBest(selected.Id, laps, out double best)
                ? Loc.T(laps > 1 ? "routes.records.route_laps" : "routes.records.route", UiRuntime.Clock(best), laps)
                : Loc.T("routes.records.none");
            int timed = 0;
            int withBest = 0;
            RouteTrack? track = AppRoutes.Load(selected);
            if (track != null)
            {
                foreach (RouteSegment segment in track.Segments)
                {
                    if (segment.Type == SegmentType.Lap || !(segment.EndS > segment.StartS))
                    {
                        continue;
                    }

                    timed++;
                    if (bests.TryGetSegmentBest(selected.Id, segment.Id, out _))
                    {
                        withBest++;
                    }
                }
            }

            recordsText.text = timed > 0 ? route + "  ·  " + Loc.T("routes.records.segments", withBest, timed) : route;
        }

        public void Ride()
        {
            if (selected != null)
            {
                RideSession.SelectedRoute = selected;
            }

            AppFlow.StartRide();
        }

        private void RebuildList()
        {
            listed = category.HasValue ? AppRoutes.Catalog.GetDescriptors(category.Value) : AppRoutes.Catalog.Descriptors;
            page = Mathf.Clamp(page, 0, PageCount - 1);
            foreach (GameObject row in rows)
            {
                // Hidden at once: Destroy waits for the end of the frame, and a refit within a frame must not show both pages.
                row.SetActive(false);
                Destroy(row);
            }

            rows.Clear();
            if (list == null || rowTemplate == null)
            {
                return;
            }

            int first = page * PageSize;
            int last = Math.Min(listed.Count, first + PageSize);
            for (int i = first; i < last; i++)
            {
                RouteDescriptor route = listed[i];
                GameObject row = Instantiate(rowTemplate, list);
                row.name = route.Id;
                row.SetActive(true);
                var rect = (RectTransform)row.transform;
                rect.anchoredPosition = new Vector2(0f, -(i - first) * (rect.sizeDelta.y + RowGap));
                SetText(row, "Name", Loc.Text(route.Name));
                SetText(row, "Meta", Meta(route));
                SetText(row, "Source", AppRoutes.Label(route.Category) + "  ·  " + AppRoutes.SourceLabel(route.Source));
                SetText(row, "Difficulty", Dots(route.Difficulty));
                Transform? strip = row.transform.Find("Profile");
                if (strip != null)
                {
                    FillProfile(route, strip, ListProfileSlices, 36f);
                }

                RouteDescriptor current = route;
                Button? button = row.GetComponent<Button>();
                button?.onClick.AddListener(() => Select(current));
                Transform? action = row.transform.Find("Action");
                action?.GetComponent<Button>()?.onClick.AddListener(() =>
                {
                    Select(current);
                    Ride();
                });
                rows.Add(row);
            }

            bool paged = listed.Count > PageSize;
            previousPage?.gameObject.SetActive(paged);
            nextPage?.gameObject.SetActive(paged);
            if (previousPage != null)
            {
                previousPage.interactable = page > 0;
            }

            if (nextPage != null)
            {
                nextPage.interactable = page < PageCount - 1;
            }

            pageText?.SetText(listed.Count == 0 ? string.Empty : paged ? Loc.T("routes.page", first + 1, last, listed.Count) : Loc.T(listed.Count == 1 ? "routes.count.one" : "routes.count.many", listed.Count));
            if (emptyText != null)
            {
                emptyText.gameObject.SetActive(listed.Count == 0);
                if (listed.Count == 0)
                {
                    emptyText.text = category == RouteCategory.Custom
                        ? Loc.T("routes.empty.custom", AppRoutes.CustomFolder.Replace('\\', '/'))
                        : Loc.T("routes.empty");
                }
            }

            if (selected == null || (category.HasValue && selected.Category != category.Value))
            {
                selected = listed.Count > 0 ? listed[first] : null;
            }

            RefreshDetail();
            RefreshRowHighlights();
            if (rows.Count > 0)
            {
                EventSystem.current?.SetSelectedGameObject(rows[0]);
            }
        }

        private void RefreshFolderText()
        {
            if (folderText == null)
            {
                return;
            }

            // Forward slashes: TextMeshPro parses a backslash-r pair in the text as a carriage return and would overdraw the line.
            string text = Loc.T("routes.folder", AppRoutes.CustomFolder.Replace('\\', '/'));
            RouteFolderImportReport? report = AppRoutes.LastImport;
            if (report != null && report.FailedCount > 0)
            {
                var names = new List<string>();
                foreach (RouteFileImportResult failure in report.Failures)
                {
                    names.Add(failure.FileName);
                }

                text += "  ·  " + Loc.T(report.FailedCount == 1 ? "routes.folder.failed.one" : "routes.folder.failed.many", report.FailedCount, string.Join(", ", names));
            }

            folderText.text = text;
        }

        private void RefreshRowHighlights()
        {
            foreach (GameObject row in rows)
            {
                Image? image = row.GetComponent<Image>();
                if (image != null)
                {
                    image.color = selected != null && row.name == selected.Id ? Selected : Idle;
                }

                Image? bar = row.transform.Find("ChosenBar")?.GetComponent<Image>();
                if (bar != null)
                {
                    bar.enabled = selected != null && row.name == selected.Id;
                }
            }
        }

        private void RefreshDetail()
        {
            detail?.SetActive(selected != null);
            if (selected == null)
            {
                return;
            }

            detailName?.SetText(Loc.Text(selected.Name).ToUpper(Loc.Culture));
            detailMeta?.SetText(Meta(selected) + "  ·  " + AppRoutes.Label(selected.Category) + "  ·  " + Dots(selected.Difficulty));
            if (detailDescription != null)
            {
                detailDescription.text = Loc.Text(selected.Description);
            }

            if (detailSource != null)
            {
                detailSource.text = Loc.T("routes.detail.source", AppRoutes.SourceLabel(selected.Source), Loc.Text(selected.Attribution));
            }

            detailTheme?.SetText(AppRoutes.Label(selected.WorldTheme));
            bikeLine?.SetText(Garages.BikeName(false));
            RefreshStyle();
            if (detailSlices.Length > 0)
            {
                RouteTrack? track = AppRoutes.Load(selected);
                if (track != null)
                {
                    RouteGraphics.FillProfileBars(track, detailSlices, detailSliceImages, 10f, DetailProfileHeight);
                }
            }
        }

        private static void FillProfile(RouteDescriptor route, Transform strip, int slices, float maxHeight)
        {
            var rects = new RectTransform[slices];
            var images = new Image[slices];
            for (int i = 0; i < slices; i++)
            {
                Transform? slice = strip.Find("Slice" + i);
                if (slice == null)
                {
                    return;
                }

                rects[i] = (RectTransform)slice;
                images[i] = slice.GetComponent<Image>();
            }

            RouteTrack? track = AppRoutes.Load(route);
            if (track != null)
            {
                RouteGraphics.FillProfileBars(track, rects, images, 4f, maxHeight);
            }
        }

        /// <summary>Length and climb; the world goes on the source line and after the climb on the detail card.</summary>
        private static string Meta(RouteDescriptor route)
        {
            string length = route.IsLoop ? Loc.T("routes.length.loop", Riders.Distance(route.LengthM)) : Riders.Distance(route.LengthM);
            return length + "  ·  " + Riders.Climb(route.AscentM);
        }

        private static string Dots(int difficulty)
        {
            return new string('●', difficulty) + "<color=#FFFFFF3D>" + new string('●', 5 - difficulty) + "</color>";
        }

        private static void SetText(GameObject root, string child, string text)
        {
            Transform? t = root.transform.Find(child);
            if (t == null)
            {
                return;
            }

            TMP_Text? tmp = t.GetComponent<TMP_Text>();
            if (tmp == null)
            {
                tmp = t.GetComponentInChildren<TMP_Text>();
            }

            if (tmp != null)
            {
                tmp.text = text;
            }
        }
    }
}
