#nullable enable
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Garage;
using ZSim.Core.Physics;
using ZSim.Core.Profiles;
using ZSim.Unity.Demo;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The Garage: the three presets, RANDOMISE, RESET and DONE on
    /// top, the category rail on the left, the turntable in the middle, and on the right the category's sub-tabs, a paged grid
    /// of item tiles (or the Body and Extras forms), colour swatches and the effects card. Every choice is stored in the shown
    /// preset at once and shown on the rider; the preset chip a rider picks is the bike they ride. The garage file and the
    /// profile are written when the rider leaves (DONE, Escape, Android back) and when a phone pauses the app. The scene's
    /// frame comes from MenuSetup; the rest is built here.
    /// </summary>
    public sealed class GarageScreen : MonoBehaviour
    {
        // Three columns of 217 px tiles; as many rows as the panel's height takes over the Performance box:
        // two on 20:9, three on 16:9, four on 16:10 and 4:3.
        public const int Columns = 3;
        public const int MinRows = 2;
        public const int MaxRows = 4;
        private const float TileW = 217f;
        private const float TileH = 124f;
        private const float PitchX = 227.66f;
        private const float PitchY = 132f;
        private const float PictureH = 56f;
        public const float RailWidth = 136f;
        private const float GridTop = 186f;
        private const float PagerRoom = 44f;
        private const float SwatchRoom = 44f;
        private const float EffectsHeight = 232f;
        private const float EffectsBottom = 16f;
        private const float FormTop = 142f;
        private const float RedressS = 0.08f;
        private const float HoldS = 0.6f;

        private static readonly Color Unselected = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color TileColour = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color TileSelected = new Color(1f, 1f, 1f, 0.16f);
        private static readonly Color TileGreyed = new Color(1f, 1f, 1f, 0.03f);

        [SerializeField] private RectTransform? side;
        [SerializeField] private RectTransform? presetsRow;
        [SerializeField] private TMP_Text? renameHint;
        [SerializeField] private Button? randomise;
        [SerializeField] private Button? reset;
        [SerializeField] private Button? done;
        [SerializeField] private GarageTurntable? turntable;

        private readonly List<Button> railButtons = new List<Button>();
        private readonly List<Button> chipButtons = new List<Button>();
        private readonly List<Button> tabButtons = new List<Button>();
        private readonly List<Tile> tiles = new List<Tile>();
        private readonly List<Button> swatches = new List<Button>();
        private readonly List<CatalogItem> listed = new List<CatalogItem>();
        private readonly RidePhysicsConfig physics = RidePhysicsConfig.Default;

        private AvatarConfig config = AvatarConfig.Reference();
        private int presetIndex;
        private Category category = Category.Kit;
        private int tab;
        private int page;
        private int rows = 3;
        private string? notice;
        private bool dirty = true;
        private float dressedAt = -1f;
        private bool built;

        private TMP_Text? heading;
        private TMP_Text? help;
        private RectTransform? gridRoot;
        private RectTransform? bodyForm;
        private RectTransform? extrasForm;
        private Button? previousPage;
        private Button? nextPage;
        private TMP_Text? pageText;
        private RectTransform? swatchRow;
        private TMP_Text? swatchLabel;
        private TMP_Text? caption;
        private TMP_Text? closeLabel;
        private TMP_Text? rotateLabel;
        // The bars card: flat speed, climbing, lightness, aero; segments and a figure per bar.
        private readonly Image[][] barSegments = new Image[4][];
        private readonly TMP_Text?[] barFigures = new TMP_Text?[4];
        private RectTransform? noDraftTag;
        private GarageRatingScale? ratingScale;
        private string ratingScaleFor = string.Empty;
        private Button[] sexButtons = Array.Empty<Button>();
        private Button[] buildButtons = Array.Empty<Button>();
        private Button[] bottleButtons = Array.Empty<Button>();
        private Button[] skinButtons = Array.Empty<Button>();
        private Slider? heightSlider;
        private Slider? weightSlider;
        private TMP_Text? heightValue;
        private TMP_Text? weightValue;
        private TMP_InputField? renameField;
        private GarageThumbnails? thumbnails;

        /// <summary>The categories of the rail, in its order.</summary>
        public enum Category
        {
            Kit = 0,
            Body = 1,
            Head = 2,
            Bike = 3,
            Wheels = 4,
            Tyres = 5,
            Extras = 6,
        }

        private static readonly string[] CategoryKeys = { "kit", "body", "head", "bike", "wheels", "tyres", "extras" };
        private static readonly ItemCategory[] KitTabs = { ItemCategory.Jersey, ItemCategory.Bib, ItemCategory.Socks, ItemCategory.Shoes, ItemCategory.Gloves };
        private static readonly string[] KitTabKeys = { "garage.tab.jerseys", "garage.tab.bibs", "garage.tab.socks", "garage.tab.shoes", "garage.tab.gloves" };
        private static readonly ItemCategory[] HeadTabs = { ItemCategory.Helmet, ItemCategory.Glasses, ItemCategory.Cap, ItemCategory.Hair, ItemCategory.Face };
        private static readonly string[] HeadTabKeys = { "garage.tab.helmets", "garage.tab.glasses", "garage.tab.caps", "garage.tab.hair", "garage.tab.face" };

        /// <summary>The category on show.</summary>
        public Category Shown => category;

        /// <summary>The sub-tab on show (0 where the category has none).</summary>
        public int ShownTab => tab;

        /// <summary>The preset on show, which is also the active one.</summary>
        public int ShownPreset => presetIndex;

        /// <summary>A copy of the preset on show.</summary>
        public AvatarConfig Config => config.Copy();

        /// <summary>The panel's help line (with the note of what a frame change refitted).</summary>
        public string HelpText => help != null ? help.text : string.Empty;

        /// <summary>The tile pictures; null before Start.</summary>
        public GarageThumbnails? Thumbnails => thumbnails;

        /// <summary>Tile pictures still to draw.</summary>
        public int PicturesPending => thumbnails != null ? thumbnails.Pending : 0;

        /// <summary>The items of the grid on show, in order.</summary>
        public IReadOnlyList<CatalogItem> Listed => listed;

        /// <summary>Tiles per page: three columns, two to four rows by the panel's height.</summary>
        public int PageSize => Columns * rows;

        /// <summary>Pages of the grid on show.</summary>
        public int Pages => Math.Max(1, (listed.Count + PageSize - 1) / PageSize);

        /// <summary>How many sub-tabs a category has.</summary>
        public static int TabsOf(Category c) => c == Category.Kit ? KitTabs.Length : c == Category.Head ? HeadTabs.Length : 1;

        public GarageTurntable? Turntable => turntable;

        private RiderGarage Garage => Garages.Active;

        private ItemCatalog Catalog => Garages.Catalog;

        private RiderProfile Profile => Riders.Active;

        private void Start()
        {
            Loc.Ensure();
            presetIndex = Garage.ActiveIndex;
            config = Garage.Presets[presetIndex].Copy();
            if (turntable != null && turntable.Template != null)
            {
                thumbnails = gameObject.AddComponent<GarageThumbnails>();
                thumbnails.Init(turntable.Template);
                thumbnails.Drawn += RefreshPictures;
            }

            Build();
            built = true;
            randomise?.onClick.AddListener(() => Randomise());
            reset?.onClick.AddListener(ResetPreset);
            done?.onClick.AddListener(Done);
            if (turntable != null)
            {
                turntable.ZoomChanged += RefreshViewButtons;
            }

            ShowCategory(Category.Kit);
            Redress();
            EventSystem.current?.SetSelectedGameObject(railButtons.Count > 0 ? railButtons[0].gameObject : null);
        }

        private void Update()
        {
            FitRows();
            if (dirty && Time.unscaledTime - dressedAt >= RedressS)
            {
                Redress();
            }

            if (!AppFlow.IsScripted && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (renameField != null)
                {
                    EndRename(null);
                }
                else
                {
                    Done();
                }
            }
        }

        /// <summary>The rows of tiles that fit between the tabs and the Performance box; again when the canvas changes shape.</summary>
        public void FitRows()
        {
            if (side == null || !built)
            {
                return;
            }

            float room = side.rect.height - GridTop - PagerRoom - SwatchRoom - EffectsHeight - EffectsBottom - 6f;
            int fit = Mathf.Clamp(Mathf.FloorToInt((room + PitchY - TileH) / PitchY), MinRows, MaxRows);
            if (fit == rows)
            {
                return;
            }

            int first = page * PageSize;
            rows = fit;
            page = first / PageSize;
            float pagerY = -GridTop - (rows * PitchY) + (PitchY - TileH) - 6f;
            if (previousPage != null && nextPage != null && pageText != null)
            {
                ((RectTransform)previousPage.transform).anchoredPosition = new Vector2(24f, pagerY);
                ((RectTransform)nextPage.transform).anchoredPosition = new Vector2(76f, pagerY);
                pageText.rectTransform.anchoredPosition = new Vector2(132f, pagerY - 5f);
            }

            if (swatchRow != null)
            {
                swatchRow.anchoredPosition = new Vector2(24f, pagerY - PagerRoom);
            }

            RefreshPanel();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                Save();
            }
        }

        private void OnApplicationQuit()
        {
            Save();
        }

        // ---- What the tests and the UI tour drive ----

        /// <summary>Opens a category of the rail at one of its sub-tabs.</summary>
        public void ShowCategory(Category c, int subTab = 0)
        {
            if (c != category)
            {
                notice = null;
            }

            category = c;
            tab = Mathf.Clamp(subTab, 0, TabsOf(c) - 1);
            page = SelectedPage();
            if (turntable != null)
            {
                turntable.CloseUpFocus = FocusOf(c, tab);
            }

            RefreshPanel();
        }

        /// <summary>Shows a preset and makes it the active one (the bike the rider rides).</summary>
        public void ShowPreset(int index)
        {
            EndRename(null);
            Garage.ActiveIndex = index;
            presetIndex = Garage.ActiveIndex;
            config = Garage.Presets[presetIndex].Copy();
            notice = null;
            Changed();
        }

        /// <summary>Picks an item of a category for the shown preset; a new frame refits the wheels and tyres it cannot take.</summary>
        public void Choose(ItemCategory itemCategory, string id)
        {
            AvatarConfig before = config.Copy();
            Assign(config, itemCategory, id);
            config = config.Normalised(Catalog);
            notice = null;
            if (itemCategory == ItemCategory.Frame)
            {
                var refitted = new List<string>();
                if (config.Wheels != before.Wheels)
                {
                    refitted.Add(Loc.T("garage.item." + config.Wheels));
                }

                if (config.Tyres != before.Tyres)
                {
                    refitted.Add(Loc.T("garage.item." + config.Tyres));
                }

                if (refitted.Count > 0)
                {
                    notice = Loc.T("garage.repaired", string.Join(", ", refitted));
                }
            }

            Changed();
        }

        public void ChooseFrameColour(int index)
        {
            config.FrameColour = index;
            Changed();
        }

        public void ChooseHairColour(int index)
        {
            config.HairColour = index;
            Changed();
        }

        public void ChooseSkinTone(int index)
        {
            config.SkinTone = index;
            Changed();
        }

        public void ChooseBuild(BodyBuild build)
        {
            config.Build = build;
            Changed();
        }

        public void ChooseBottles(int bottles)
        {
            config.Bottles = bottles;
            Changed();
        }

        /// <summary>The profile's sex, height and weight (the same in every preset); written to the file when the rider leaves.</summary>
        public void SetBody(Sex sex, int heightCm, double weightKg)
        {
            Riders.SetBody(sex, heightCm, weightKg, false);
            Changed();
        }

        /// <summary>A coherent random look for the shown preset (core <see cref="GarageRandomiser"/>), keeping the rider's body.</summary>
        public void Randomise(uint? seed = null)
        {
            uint value = seed ?? (AppFlow.IsScripted ? 7u : (uint)DateTime.Now.Ticks);
            config = GarageRandomiser.Coherent(value, config, Catalog);
            notice = null;
            Changed();
        }

        /// <summary>RESET: the shown preset back to its default, its name kept.</summary>
        public void ResetPreset()
        {
            Garage.Reset(presetIndex);
            config = Garage.Presets[presetIndex].Copy();
            notice = null;
            Changed();
        }

        public void ShowPage(int index)
        {
            page = Mathf.Clamp(index, 0, Pages - 1);
            RefreshPanel();
        }

        public void SetCloseUp(bool closeUp)
        {
            if (turntable != null)
            {
                turntable.CloseUp = closeUp;
            }

            RefreshViewButtons();
        }

        /// <summary>Puts a text field over a preset chip to rename it (a long press or a double click on the chip).</summary>
        public void BeginRename(int index)
        {
            EndRename(null);
            if (presetsRow == null || index < 0 || index >= chipButtons.Count)
            {
                return;
            }

            ShowPreset(index);
            Button chip = chipButtons[index];
            chip.gameObject.SetActive(false);
            var rect = (RectTransform)chip.transform;
            renameField = UiRuntime.TextField(presetsRow, "Rename", Garages.PresetName(index), AvatarConfig.MaxNameLength, UiRuntime.TopLeft, rect.anchoredPosition, rect.sizeDelta, UiType.Label);
            if (renameField.placeholder is TMP_Text placeholder)
            {
                placeholder.text = Loc.T("garage.preset.renamed");
            }

            renameField.onEndEdit.AddListener(text => EndRename(text));
            renameField.Select();
            renameField.ActivateInputField();
        }

        /// <summary>Renames a preset (blank goes back to its default name).</summary>
        public void Rename(int index, string? name)
        {
            Garage.Rename(index, name);
            if (index == presetIndex)
            {
                config = Garage.Presets[presetIndex].Copy();
            }

            RefreshChips();
            RefreshCaption();
        }

        /// <summary>DONE: saves the garage and the profile and goes back to Home with GARAGE selected.</summary>
        public void Done()
        {
            Save();
            HomeMenu.ReturnToGarage = true;
            AppFlow.LoadHome();
        }

        /// <summary>Writes the garage file and the profiles.</summary>
        public void Save()
        {
            if (!built)
            {
                return;
            }

            Garage.Set(presetIndex, config);
            Garages.Save();
            Riders.Save();
        }

        // ---- State changes ----

        private void Changed()
        {
            Garage.Set(presetIndex, config);
            config = Garage.Presets[presetIndex].Copy();
            dirty = true;
            if (built)
            {
                RefreshChips();
                RefreshPanel();
            }
        }

        private void Redress()
        {
            dirty = false;
            dressedAt = Time.unscaledTime;
            turntable?.Show(config, Profile);
        }

        private void EndRename(string? text)
        {
            if (renameField == null)
            {
                return;
            }

            TMP_InputField field = renameField;
            renameField = null;
            Destroy(field.gameObject);
            if (text != null)
            {
                Rename(presetIndex, text);
            }

            RefreshChips();
        }

        // ---- Building ----

        private void Build()
        {
            Transform root = transform;

            // The back arrow where Routes and Devices have theirs: it leaves like DONE.
            Button back = UiRuntime.Secondary(root, "Back", "‹", UiRuntime.TopLeft, new Vector2(48f, -48f), new Vector2(56f, 56f), 34f);
            back.onClick.AddListener(Done);

            // The category rail.
            for (int i = 0; i < CategoryKeys.Length; i++)
            {
                var c = (Category)i;
                Button b = Solid(root, "Rail" + CategoryKeys[i], Loc.T("garage.cat." + CategoryKeys[i]), UiRuntime.TopLeft, new Vector2(24f, -120f - (i * 92f)), new Vector2(RailWidth, 84f), UiType.Label);
                b.onClick.AddListener(() => ShowCategory(c));
                railButtons.Add(b);
            }

            // The preset chips; the hint under them.
            RefreshChips();
            renameHint?.SetText(Loc.T("garage.rename"));

            // The viewer: caption on top, the hint and the view buttons at the bottom.
            GarageTurntable? table = turntable;
            if (table != null)
            {
                var viewer = (RectTransform)table.transform;
                caption = UiRuntime.Text(viewer, "Caption", string.Empty, UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.TopCentre, new Vector2(0f, -12f), new Vector2(700f, 32f));
                caption.overflowMode = TextOverflowModes.Ellipsis;
                UiRuntime.Text(viewer, "DragHint", Loc.T("garage.drag"), UiType.Caption, UiRuntime.TextFaint, FontStyles.Normal, TextAlignmentOptions.Center, new Vector2(0.5f, 0f), new Vector2(0f, 76f), new Vector2(760f, 24f));
                RectTransform views = UiRuntime.Empty(viewer, "Views", new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(838f, 50f));
                (string Key, float Yaw)[] faces = { ("garage.view.front", 180f), ("garage.view.side", 90f), ("garage.view.rear", 0f) };
                for (int i = 0; i < faces.Length; i++)
                {
                    float yaw = faces[i].Yaw;
                    Button face = UiRuntime.Secondary(views, "View" + i, Loc.T(faces[i].Key), UiRuntime.TopLeft, new Vector2(i * 152f, 0f), new Vector2(140f, 50f), UiType.Label);
                    face.onClick.AddListener(() => table.Face(yaw));
                }

                Button close = UiRuntime.Secondary(views, "CloseUp", string.Empty, UiRuntime.TopLeft, new Vector2(456f, 0f), new Vector2(150f, 50f), UiType.Label);
                closeLabel = close.GetComponentInChildren<TMP_Text>();
                close.onClick.AddListener(() => SetCloseUp(!table.CloseUp));
                Button rotate = UiRuntime.Secondary(views, "AutoRotate", string.Empty, UiRuntime.TopLeft, new Vector2(618f, 0f), new Vector2(220f, 50f), UiType.Label);
                rotateLabel = rotate.GetComponentInChildren<TMP_Text>();
                rotate.onClick.AddListener(() => { table.AutoRotate = !table.AutoRotate; RefreshViewButtons(); });
                RefreshViewButtons();
            }

            if (side == null)
            {
                return;
            }

            heading = UiRuntime.Text(side, "Heading", string.Empty, UiType.AtLeast(UiType.H2, 34f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(24f, -16f), new Vector2(672f, 50f));
            help = UiRuntime.Text(side, "Help", string.Empty, UiType.Body, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, UiRuntime.TopLeft, new Vector2(24f, -66f), new Vector2(672f, 64f), true);
            DemoHud.ShrinkToFit(help, UiType.Floor);
            for (int i = 0; i < 5; i++)
            {
                int index = i;
                Button t = UiRuntime.Secondary(side, "Tab" + i, string.Empty, UiRuntime.TopLeft, new Vector2(24f + (i * 136f), -134f), new Vector2(128f, 46f), UiType.Label);
                TMP_Text tabLabel = t.GetComponentInChildren<TMP_Text>();
                tabLabel.enableAutoSizing = true;
                tabLabel.fontSizeMax = UiType.Label;
                tabLabel.fontSizeMin = UiType.Floor;
                t.onClick.AddListener(() => ShowCategory(category, index));
                tabButtons.Add(t);
            }

            gridRoot = UiRuntime.Empty(side, "Grid", UiRuntime.TopLeft, new Vector2(24f, -GridTop), new Vector2(672f, MaxRows * PitchY));
            for (int i = 0; i < Columns * MaxRows; i++)
            {
                tiles.Add(new Tile(gridRoot, i, this));
            }

            float pagerY = -GridTop - (rows * PitchY) + (PitchY - TileH) - 6f;
            previousPage = UiRuntime.Secondary(side, "PreviousPage", "‹", UiRuntime.TopLeft, new Vector2(24f, pagerY), new Vector2(44f, 36f), UiType.AtLeast(UiType.Label, 20f));
            nextPage = UiRuntime.Secondary(side, "NextPage", "›", UiRuntime.TopLeft, new Vector2(76f, pagerY), new Vector2(44f, 36f), UiType.AtLeast(UiType.Label, 20f));
            pageText = UiRuntime.Text(side, "PageText", string.Empty, UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(132f, pagerY - 5f), new Vector2(140f, 26f));
            previousPage.onClick.AddListener(() => ShowPage(page - 1));
            nextPage.onClick.AddListener(() => ShowPage(page + 1));

            swatchRow = UiRuntime.Empty(side, "Swatches", UiRuntime.TopLeft, new Vector2(24f, pagerY - PagerRoom), new Vector2(672f, 44f));
            swatchLabel = UiRuntime.Text(swatchRow, "Label", Loc.T("garage.colour"), UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(0f, -8f), new Vector2(140f, 26f));
            DemoHud.ShrinkToFit(swatchLabel, UiType.Floor);
            for (int i = 0; i < 8; i++)
            {
                swatches.Add(Swatch(swatchRow, "Swatch" + i, new Vector2(160f + (i * 50f), -2f)));
            }

            BuildBodyForm(side);
            BuildExtrasForm(side);
            BuildEffects(side);
        }

        private void BuildBodyForm(RectTransform parent)
        {
            bodyForm = UiRuntime.Empty(parent, "BodyForm", UiRuntime.TopLeft, new Vector2(24f, -FormTop), new Vector2(672f, 340f));
            string[] labels = { "garage.sex", "garage.height", "garage.weight", "garage.build", "garage.skin" };
            for (int i = 0; i < labels.Length; i++)
            {
                TMP_Text label = UiRuntime.Text(bodyForm, "Label" + i, Loc.T(labels[i]), UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(0f, -9f - (i * 70f)), new Vector2(170f, 26f));
                DemoHud.ShrinkToFit(label, UiType.Floor);
            }

            sexButtons = new[]
            {
                Solid(bodyForm, "Female", Loc.T("garage.sex.female"), UiRuntime.TopLeft, new Vector2(176f, 0f), new Vector2(200f, 44f), UiType.Label),
                Solid(bodyForm, "Male", Loc.T("garage.sex.male"), UiRuntime.TopLeft, new Vector2(386f, 0f), new Vector2(200f, 44f), UiType.Label),
            };
            sexButtons[0].onClick.AddListener(() => SetBody(Sex.Female, Profile.HeightCm, Profile.WeightKg));
            sexButtons[1].onClick.AddListener(() => SetBody(Sex.Male, Profile.HeightCm, Profile.WeightKg));

            heightSlider = Slider(bodyForm, "Height", new Vector2(176f, -70f), RiderProfile.MinHeightCm, RiderProfile.MaxHeightCm);
            heightValue = UiRuntime.Text(bodyForm, "HeightValue", string.Empty, UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(536f, -76f), new Vector2(136f, 32f));
            heightSlider.onValueChanged.AddListener(v => SetBody(Profile.Sex, Mathf.RoundToInt(v), Profile.WeightKg));
            weightSlider = Slider(bodyForm, "Weight", new Vector2(176f, -140f), 35f, 150f);
            weightValue = UiRuntime.Text(bodyForm, "WeightValue", string.Empty, UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(536f, -146f), new Vector2(136f, 32f));
            weightSlider.onValueChanged.AddListener(v => SetBody(Profile.Sex, Profile.HeightCm, Mathf.Round(v)));

            BodyBuild[] builds = { BodyBuild.Slim, BodyBuild.Athletic, BodyBuild.Heavy };
            string[] buildKeys = { "garage.build.slim", "garage.build.athletic", "garage.build.heavy" };
            buildButtons = new Button[builds.Length];
            for (int i = 0; i < builds.Length; i++)
            {
                BodyBuild build = builds[i];
                buildButtons[i] = Solid(bodyForm, "Build" + i, Loc.T(buildKeys[i]), UiRuntime.TopLeft, new Vector2(176f + (i * 160f), -210f), new Vector2(150f, 44f), UiType.Label);
                buildButtons[i].onClick.AddListener(() => ChooseBuild(build));
            }

            skinButtons = new Button[Catalog.SkinTones.Count];
            for (int i = 0; i < skinButtons.Length; i++)
            {
                int index = i;
                skinButtons[i] = Swatch(bodyForm, "Skin" + i, new Vector2(176f + (i * 50f), -282f));
                skinButtons[i].onClick.AddListener(() => ChooseSkinTone(index));
            }
        }

        private void BuildExtrasForm(RectTransform parent)
        {
            extrasForm = UiRuntime.Empty(parent, "ExtrasForm", UiRuntime.TopLeft, new Vector2(24f, -FormTop), new Vector2(672f, 60f));
            TMP_Text bottles = UiRuntime.Text(extrasForm, "Label", Loc.T("garage.bottles"), UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(0f, -9f), new Vector2(170f, 26f));
            DemoHud.ShrinkToFit(bottles, UiType.Floor);
            bottleButtons = new Button[AvatarConfig.MaxBottles + 1];
            for (int i = 0; i < bottleButtons.Length; i++)
            {
                int count = i;
                bottleButtons[i] = Solid(extrasForm, "Bottles" + i, Loc.T(i == 0 ? "garage.bottles.0" : i == 1 ? "garage.bottles.1" : "garage.bottles.2"), UiRuntime.TopLeft, new Vector2(176f + (i * 160f), 0f), new Vector2(150f, 44f), UiType.Label);
                bottleButtons[i].onClick.AddListener(() => ChooseBottles(count));
            }
        }

        private void BuildEffects(RectTransform parent)
        {
            RectTransform card = UiRuntime.Empty(parent, "Effects", UiRuntime.BottomLeft, new Vector2(24f, EffectsBottom), new Vector2(672f, EffectsHeight));
            Image back = card.gameObject.AddComponent<Image>();
            back.sprite = UiRuntime.Solid;
            back.type = Image.Type.Sliced;
            back.color = new Color(1f, 1f, 1f, 0.05f);
            back.raycastTarget = false;
            UiRuntime.Text(card, "Title", Loc.T("garage.effects"), UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(16f, -8f), new Vector2(400f, 26f));

            Image tag = UiRuntime.Bar(card, "NoDraft", UiRuntime.ZycleRed, UiRuntime.TopRight, new Vector2(-16f, -8f), new Vector2(160f, 28f));
            tag.raycastTarget = false;
            TMP_Text tagText = UiRuntime.Text(tag.rectTransform, "Text", Loc.T("garage.bars.nodraft"), UiType.Caption, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.Middle, Vector2.zero, new Vector2(152f, 28f));
            DemoHud.ShrinkToFit(tagText, UiType.Floor);
            noDraftTag = tag.rectTransform;

            string[] labels = { "garage.bars.flat", "garage.bars.climb", "garage.bars.light", "garage.bars.aero" };
            const float segmentWidth = 15f;
            const float segmentGap = 3f;
            for (int i = 0; i < labels.Length; i++)
            {
                float y = -38f - (i * 32f);
                TMP_Text barLabel = UiRuntime.Text(card, "BarLabel" + i, Loc.T(labels[i]), UiType.Label, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(16f, y), new Vector2(196f, 30f));
                DemoHud.ShrinkToFit(barLabel, UiType.Floor);
                barSegments[i] = new Image[GarageRatings.Segments];
                for (int k = 0; k < GarageRatings.Segments; k++)
                {
                    Image segment = UiRuntime.Bar(card, "Bar" + i + "Segment" + k, BarOff, UiRuntime.TopLeft, new Vector2(218f + (k * (segmentWidth + segmentGap)), y - 8f), new Vector2(segmentWidth, 14f));
                    segment.raycastTarget = false;
                    barSegments[i][k] = segment;
                }

                barFigures[i] = UiRuntime.Text(card, "BarFigure" + i, string.Empty, UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, UiRuntime.TopRight, new Vector2(-16f, y), new Vector2(240f, 30f));
                DemoHud.ShrinkToFit(barFigures[i]!, UiType.Floor);
            }

            TMP_Text note = UiRuntime.Text(card, "Note", Loc.T("garage.effects.note"), UiType.Caption, UiRuntime.TextFaint, FontStyles.Normal, TextAlignmentOptions.TopLeft, UiRuntime.TopLeft, new Vector2(16f, -168f), new Vector2(640f, 58f), true);
            DemoHud.ShrinkToFit(note, UiType.Floor);
        }

        private static readonly Color BarOff = new Color(1f, 1f, 1f, 0.12f);

        // ---- Refreshing ----

        private void RefreshChips()
        {
            if (presetsRow == null)
            {
                return;
            }

            if (chipButtons.Count == 0)
            {
                for (int i = 0; i < RiderGarage.PresetCount; i++)
                {
                    int index = i;
                    Button chip = Solid(presetsRow, "Preset" + i, string.Empty, UiRuntime.TopLeft, new Vector2(i * 200f, 0f), new Vector2(190f, 48f), UiType.Label);
                    chip.GetComponentInChildren<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                    chip.onClick.AddListener(() => ShowPreset(index));
                    chip.gameObject.AddComponent<ChipPress>().Init(this, index);
                    chipButtons.Add(chip);
                }
            }

            for (int i = 0; i < chipButtons.Count; i++)
            {
                chipButtons[i].gameObject.SetActive(renameField == null || i != presetIndex);
                chipButtons[i].GetComponentInChildren<TMP_Text>().text = Garages.PresetName(i);
                Paint(chipButtons[i], i == presetIndex);
            }
        }

        private void RefreshPanel()
        {
            if (side == null)
            {
                return;
            }

            for (int i = 0; i < railButtons.Count; i++)
            {
                Paint(railButtons[i], i == (int)category, false);
            }

            string key = CategoryKeys[(int)category];
            heading?.SetText(Loc.T("garage.cat." + key));
            help?.SetText(notice ?? Loc.T("garage.help." + key));

            string[]? tabKeys = category == Category.Kit ? KitTabKeys : category == Category.Head ? HeadTabKeys : null;
            for (int i = 0; i < tabButtons.Count; i++)
            {
                bool visible = tabKeys != null && i < tabKeys.Length;
                tabButtons[i].gameObject.SetActive(visible);
                if (visible)
                {
                    tabButtons[i].GetComponentInChildren<TMP_Text>().text = Loc.T(tabKeys![i]);
                    UiRuntime.Colours(tabButtons[i], i == tab ? UiRuntime.ZycleRed : Color.white, new Color(1.5f, 1.5f, 1.5f), UiRuntime.ZycleRed, new Color(1.6f, 1.6f, 1.6f));
                }
            }

            ItemCategory? items = ItemsOf(category, tab);
            bool form = items == null;
            listed.Clear();
            if (items.HasValue)
            {
                foreach (CatalogItem item in Catalog.Of(items.Value))
                {
                    listed.Add(item);
                }
            }

            if (items.HasValue)
            {
                thumbnails?.Prepare(items.Value, listed, config, Profile);
            }

            page = Mathf.Clamp(page, 0, Pages - 1);
            gridRoot?.gameObject.SetActive(!form);
            for (int i = 0; i < tiles.Count; i++)
            {
                int index = (page * PageSize) + i;
                tiles[i].Show(i < PageSize && index < listed.Count ? listed[index] : null);
            }

            bool paged = !form && Pages > 1;
            previousPage?.gameObject.SetActive(paged);
            nextPage?.gameObject.SetActive(paged);
            pageText?.gameObject.SetActive(paged);
            if (previousPage != null && nextPage != null)
            {
                previousPage.interactable = page > 0;
                nextPage.interactable = page < Pages - 1;
            }

            pageText?.SetText(Loc.T("garage.page", (page + 1).ToString(), Pages.ToString()));

            bodyForm?.gameObject.SetActive(category == Category.Body);
            extrasForm?.gameObject.SetActive(category == Category.Extras);
            RefreshSwatches(items);
            RefreshForms();
            RefreshEffects();
            RefreshCaption();
        }

        private void RefreshSwatches(ItemCategory? items)
        {
            if (swatchRow == null)
            {
                return;
            }

            IReadOnlyList<string>? palette = items == ItemCategory.Frame ? Catalog.FrameColours : items == ItemCategory.Hair ? Catalog.HairColours : null;
            swatchRow.gameObject.SetActive(palette != null);
            if (palette == null)
            {
                return;
            }

            int selected = items == ItemCategory.Frame ? config.FrameColour : config.HairColour;
            for (int i = 0; i < swatches.Count; i++)
            {
                bool visible = i < palette.Count;
                swatches[i].gameObject.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                int index = i;
                swatches[i].onClick.RemoveAllListeners();
                swatches[i].onClick.AddListener(() =>
                {
                    if (items == ItemCategory.Frame)
                    {
                        ChooseFrameColour(index);
                    }
                    else
                    {
                        ChooseHairColour(index);
                    }
                });
                PaintSwatch(swatches[i], Hex(palette[i]), i == selected);
            }
        }

        private void RefreshForms()
        {
            RiderProfile profile = Profile;
            for (int i = 0; i < sexButtons.Length; i++)
            {
                Paint(sexButtons[i], (i == 0) == (profile.Sex == Sex.Female));
            }

            heightSlider?.SetValueWithoutNotify(profile.HeightCm);
            weightSlider?.SetValueWithoutNotify((float)profile.WeightKg);
            heightValue?.SetText(HeightText(profile.HeightCm, profile.Units));
            weightValue?.SetText(Mass(profile.WeightKg, profile.Units));
            BodyBuild[] builds = { BodyBuild.Slim, BodyBuild.Athletic, BodyBuild.Heavy };
            for (int i = 0; i < buildButtons.Length; i++)
            {
                Paint(buildButtons[i], builds[i] == config.Build);
            }

            for (int i = 0; i < skinButtons.Length; i++)
            {
                PaintSwatch(skinButtons[i], Hex(Catalog.SkinTones[i]), i == config.SkinTone);
            }

            for (int i = 0; i < bottleButtons.Length; i++)
            {
                Paint(bottleButtons[i], i == config.Bottles);
            }
        }

        private void RefreshEffects()
        {
            RiderProfile profile = Profile;
            double heightM = profile.HeightCm / 100.0;
            string scaleFor = profile.WeightKg.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "/" + heightM.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (ratingScale == null || scaleFor != ratingScaleFor)
            {
                ratingScale = GarageRatingScale.For(Catalog, physics, profile.WeightKg, heightM);
                ratingScaleFor = scaleFor;
            }

            GarageRatings r = ratingScale.Rate(config);
            double[] fills = { r.FlatSpeed, r.Climbing, r.Lightness, r.Aero };
            for (int i = 0; i < fills.Length; i++)
            {
                Image[]? segments = barSegments[i];
                if (segments == null)
                {
                    continue;
                }

                int lit = GarageRatings.Lit(fills[i]);
                for (int k = 0; k < segments.Length; k++)
                {
                    segments[k].color = k < lit ? UiRuntime.ZycleRed : BarOff;
                }
            }

            string unit = Units.SpeedUnit(profile.Units);
            barFigures[0]?.SetText(Loc.T("garage.bars.flat.value", Units.Speed(r.FlatSpeedKmh / 3.6, profile.Units).ToString("0.0", Loc.Culture) + " " + unit, GarageRatings.PowerW.ToString("0", Loc.Culture)));
            barFigures[1]?.SetText(Loc.T("garage.bars.climb.value", Units.Speed(r.ClimbSpeedKmh / 3.6, profile.Units).ToString("0.0", Loc.Culture) + " " + unit, GarageRatings.ClimbGradePercent.ToString("0", Loc.Culture)));
            barFigures[2]?.SetText(Loc.T("garage.bars.mass.value", Mass(r.TotalMassKg, profile.Units)));
            barFigures[3]?.SetText(Loc.T("garage.bars.aero.value", r.CdaM2.ToString("0.000", Loc.Culture)));
            noDraftTag?.gameObject.SetActive(!r.Drafts);
        }

        private void RefreshCaption()
        {
            CatalogItem? frame = Catalog.Find(config.Frame, ItemCategory.Frame);
            caption?.SetText(Loc.T("garage.caption", Garages.PresetName(presetIndex), frame != null ? Loc.T("garage.item." + frame.Id) : config.Frame, Loc.T("garage.item." + config.Jersey)));
        }

        private void RefreshViewButtons()
        {
            if (turntable == null)
            {
                return;
            }

            closeLabel?.SetText(Loc.T(turntable.CloseUp ? "garage.view.whole" : "garage.view.close"));
            rotateLabel?.SetText(Loc.T(turntable.AutoRotate ? "garage.rotate.on" : "garage.rotate.off"));
        }

        /// <summary>The page that holds the selected item, so a category opens where the rider's choice is.</summary>
        private int SelectedPage()
        {
            ItemCategory? items = ItemsOf(category, tab);
            if (!items.HasValue)
            {
                return 0;
            }

            string selected = Selected(config, items.Value);
            int index = 0;
            foreach (CatalogItem item in Catalog.Of(items.Value))
            {
                if (item.Id == selected)
                {
                    return index / PageSize;
                }

                index++;
            }

            return 0;
        }

        // ---- Tiles ----

        /// <summary>What a tile says under its name, and whether the item can be chosen with the rest of the preset.</summary>
        private (string Line, string Tag, bool Allowed) Describe(CatalogItem item)
        {
            CatalogItem? frame = Catalog.Find(config.Frame, ItemCategory.Frame);
            RiderProfile profile = Profile;
            switch (item.Category)
            {
                case ItemCategory.Jersey:
                    return (string.Empty, item.Cut.HasValue ? Loc.T("garage.tag." + CutKey(item.Cut.Value)) : string.Empty, true);
                case ItemCategory.Frame:
                {
                    var bare = new AvatarConfig { Frame = item.Id };
                    double cda = physics.RiderCda(GarageSetup.ToRiderSetup(bare.Normalised(Catalog), 75.0, 1.80, Catalog));
                    string line = Loc.T(item.Family == FrameFamily.TimeTrial ? "garage.tile.nodraft" : "garage.tile.frame", cda.ToString("0.000", Loc.Culture), Mass(item.MassKg, profile.Units));
                    return (line, string.Empty, true);
                }

                case ItemCategory.Wheels:
                {
                    if (frame != null && !Contains(frame.AllowedWheels, item.Id))
                    {
                        return (Loc.T("garage.tile.notframe"), string.Empty, false);
                    }

                    if (item.Id == "wheels_shallow")
                    {
                        return (Loc.T("garage.tile.baseline"), string.Empty, true);
                    }

                    AvatarConfig with = config.Copy();
                    with.Wheels = item.Id;
                    AvatarConfig without = config.Copy();
                    without.Wheels = "wheels_shallow";
                    return (Loc.T("garage.tile.wheels", Percent(CdaOf(with) / CdaOf(without) - 1.0), Mass(item.MassKg, profile.Units)), string.Empty, true);
                }

                case ItemCategory.Tyres:
                {
                    if (frame != null && !Contains(frame.AllowedTyres, item.Id))
                    {
                        return (Loc.T("garage.tile.notframe"), string.Empty, false);
                    }

                    TyreClass tyre = item.Tyre ?? TyreClass.Road;
                    string line = Loc.T("garage.tile.tyre", physics.RollingResistance(SurfaceType.Asphalt, tyre, false).ToString("0.0000", Loc.Culture), physics.RollingResistance(SurfaceType.Gravel, tyre, false).ToString("0.0000", Loc.Culture));
                    return (line, string.Empty, true);
                }

                case ItemCategory.Helmet:
                {
                    if (!item.AeroHelmet)
                    {
                        return (string.Empty, string.Empty, true);
                    }

                    AvatarConfig with = config.Copy();
                    with.Helmet = item.Id;
                    AvatarConfig without = config.Copy();
                    without.Helmet = "helmet_road";
                    return (Loc.T("garage.tile.aero", Percent(CdaOf(with) / CdaOf(without) - 1.0)), string.Empty, true);
                }

                case ItemCategory.Glasses:
                    return config.Helmet.StartsWith("helmet_tt", StringComparison.Ordinal) && !item.IsNone
                        ? (Loc.T("garage.tile.visor"), string.Empty, false)
                        : (string.Empty, string.Empty, true);
                default:
                    return (string.Empty, string.Empty, true);
            }
        }

        /// <summary>The colour of a tile's disc: the item's own, or the preset's where the item takes it (kit colour, hair, skin, frame).</summary>
        private Color DiscColour(CatalogItem item)
        {
            CatalogItem? jersey = Catalog.Find(config.Jersey, ItemCategory.Jersey);
            switch (item.Category)
            {
                case ItemCategory.Hair:
                    return Hex(Catalog.HairColours[config.HairColour]);
                case ItemCategory.Face:
                    return Hex(Catalog.SkinTones[config.SkinTone]);
                case ItemCategory.Frame:
                    return Hex(Catalog.FrameColours[config.FrameColour]);
                case ItemCategory.Helmet:
                case ItemCategory.Wheels:
                case ItemCategory.Tyres:
                    return item.IsNone ? Color.clear : new Color(0.23f, 0.24f, 0.27f);
            }

            if (item.IsNone)
            {
                return Color.clear;
            }

            if (item.Colours.Count > 0)
            {
                return Hex(item.Colours[0]);
            }

            return jersey != null && jersey.Colours.Count > 0 ? Hex(jersey.Colours[0]) : Color.grey;
        }

        private double CdaOf(AvatarConfig c)
        {
            RiderProfile profile = Profile;
            return physics.RiderCda(GarageSetup.ToRiderSetup(c.Normalised(Catalog), profile.WeightKg, profile.HeightCm / 100.0, Catalog));
        }

        private sealed class Tile
        {
            private readonly GarageScreen screen;
            private readonly Button button;
            private readonly Image back;
            private readonly Image frame;
            private readonly Image well;
            private readonly RawImage picture;
            private readonly Image disc;
            private readonly Image tagBack;
            private readonly TMP_Text name;
            private readonly TMP_Text line;
            private readonly TMP_Text tag;
            private CatalogItem? item;

            public Tile(RectTransform parent, int index, GarageScreen screen)
            {
                this.screen = screen;
                int column = index % Columns;
                int row = index / Columns;
                RectTransform rect = UiRuntime.Empty(parent, "Tile" + index, UiRuntime.TopLeft, new Vector2(column * PitchX, -row * PitchY), new Vector2(TileW, TileH));
                back = rect.gameObject.AddComponent<Image>();
                back.sprite = UiRuntime.Solid;
                back.type = Image.Type.Sliced;
                back.raycastTarget = true;
                button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = back;
                UiRuntime.Colours(button, Color.white, new Color(1.6f, 1.6f, 1.6f), new Color(0.8f, 0.8f, 0.8f), new Color(1.7f, 1.7f, 1.7f));
                button.onClick.AddListener(() =>
                {
                    if (item != null)
                    {
                        screen.Choose(item.Category, item.Id);
                    }
                });
                // The picture (the disc in the item's colour until it is drawn), the tag in its corner.
                well = UiRuntime.Bar(rect, "Well", Color.black, UiRuntime.TopLeft, new Vector2(4f, -4f), new Vector2(TileW - 8f, PictureH));
                well.sprite = UiRuntime.Solid;
                well.type = Image.Type.Sliced;
                well.raycastTarget = false;
                var pictureObject = new GameObject("Picture", typeof(RectTransform));
                pictureObject.transform.SetParent(well.transform, false);
                var pictureRect = (RectTransform)pictureObject.transform;
                pictureRect.anchorMin = Vector2.zero;
                pictureRect.anchorMax = Vector2.one;
                pictureRect.offsetMin = Vector2.zero;
                pictureRect.offsetMax = Vector2.zero;
                picture = pictureObject.AddComponent<RawImage>();
                picture.raycastTarget = false;
                picture.enabled = false;
                disc = UiRuntime.Bar(well.transform, "Disc", Color.grey, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 24f));
                disc.sprite = UiRuntime.Solid;
                disc.type = Image.Type.Sliced;
                disc.raycastTarget = false;
                tagBack = UiRuntime.Bar(rect, "TagBack", new Color(0f, 0f, 0f, 0.55f), UiRuntime.TopLeft, new Vector2(8f, -8f), new Vector2(64f, 24f));
                tagBack.sprite = UiRuntime.Solid;
                tagBack.type = Image.Type.Sliced;
                tagBack.raycastTarget = false;
                tag = UiRuntime.Text(tagBack.transform, "Tag", string.Empty, UiType.Caption, UiRuntime.TextDim, FontStyles.Bold, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60f, 22f));
                DemoHud.ShrinkToFit(tag, UiType.Floor);
                name = UiRuntime.Text(rect, "Name", string.Empty, UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.TopLeft, new Vector2(6f, -PictureH - 10f), new Vector2(TileW - 12f, 26f));
                name.overflowMode = TextOverflowModes.Ellipsis;
                line = UiRuntime.Text(rect, "Line", string.Empty, UiType.Caption, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, UiRuntime.TopLeft, new Vector2(6f, -PictureH - 36f), new Vector2(TileW - 12f, 24f));
                line.overflowMode = TextOverflowModes.Ellipsis;
                frame = UiRuntime.Frame(rect, "Chosen", UiRuntime.ZycleRed, 2f);
                frame.enabled = false;
            }

            public void Show(CatalogItem? shown)
            {
                item = shown;
                button.gameObject.SetActive(shown != null);
                if (shown == null)
                {
                    return;
                }

                (string text, string label, bool allowed) = screen.Describe(shown);
                bool selected = Selected(screen.config, shown.Category) == shown.Id;
                name.text = Loc.T("garage.item." + shown.Id);
                line.text = text;
                tag.text = label;
                tagBack.gameObject.SetActive(!string.IsNullOrEmpty(label));
                disc.color = screen.DiscColour(shown);
                button.interactable = allowed;
                back.color = selected ? TileSelected : allowed ? TileColour : TileGreyed;
                frame.enabled = selected;
                name.color = allowed ? Color.white : UiRuntime.TextFaint;
                well.color = new Color(0.2f, 0.21f, 0.235f, allowed ? 1f : 0.5f);
                picture.color = allowed ? Color.white : new Color(1f, 1f, 1f, 0.35f);
                RefreshPicture();
            }

            /// <summary>Shows the item's picture once it is drawn.</summary>
            public void RefreshPicture()
            {
                Texture? texture = item != null ? screen.thumbnails?.Picture(item.Category, item.Id) : null;
                picture.texture = texture;
                picture.enabled = texture != null;
                disc.enabled = texture == null;
            }
        }

        /// <summary>A long press or a double click on a preset chip renames it.</summary>
        private sealed class ChipPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
        {
            private GarageScreen? screen;
            private int index;
            private float downAt = -1f;

            public void Init(GarageScreen owner, int presetIndex)
            {
                screen = owner;
                index = presetIndex;
            }

            public void OnPointerDown(PointerEventData eventData)
            {
                downAt = Time.unscaledTime;
            }

            public void OnPointerUp(PointerEventData eventData)
            {
                downAt = -1f;
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                downAt = -1f;
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.clickCount == 2)
                {
                    screen?.BeginRename(index);
                }
            }

            private void Update()
            {
                if (downAt >= 0f && Time.unscaledTime - downAt >= HoldS)
                {
                    downAt = -1f;
                    screen?.BeginRename(index);
                }
            }
        }

        // ---- Small helpers ----

        private static ItemCategory? ItemsOf(Category c, int subTab)
        {
            switch (c)
            {
                case Category.Kit: return KitTabs[Mathf.Clamp(subTab, 0, KitTabs.Length - 1)];
                case Category.Head: return HeadTabs[Mathf.Clamp(subTab, 0, HeadTabs.Length - 1)];
                case Category.Bike: return ItemCategory.Frame;
                case Category.Wheels: return ItemCategory.Wheels;
                case Category.Tyres: return ItemCategory.Tyres;
                default: return null;
            }
        }

        private static GarageTurntable.Focus FocusOf(Category c, int subTab)
        {
            switch (c)
            {
                case Category.Head: return GarageTurntable.Focus.Head;
                case Category.Bike: return GarageTurntable.Focus.FrontEnd;
                case Category.Wheels:
                case Category.Tyres: return GarageTurntable.Focus.RearWheel;
                case Category.Extras: return GarageTurntable.Focus.Bottle;
                default: return GarageTurntable.Focus.Torso;
            }
        }

        /// <summary>Puts the pictures drawn since the last frame in the tiles on show.</summary>
        private void RefreshPictures()
        {
            foreach (Tile tile in tiles)
            {
                tile.RefreshPicture();
            }
        }

        internal static string Selected(AvatarConfig c, ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Jersey: return c.Jersey;
                case ItemCategory.Bib: return c.Bib;
                case ItemCategory.Socks: return c.Socks;
                case ItemCategory.Shoes: return c.Shoes;
                case ItemCategory.Gloves: return c.Gloves;
                case ItemCategory.Helmet: return c.Helmet;
                case ItemCategory.Glasses: return c.Glasses;
                case ItemCategory.Cap: return c.Cap;
                case ItemCategory.Hair: return c.Hair;
                case ItemCategory.Face: return c.Face;
                case ItemCategory.Frame: return c.Frame;
                case ItemCategory.Wheels: return c.Wheels;
                case ItemCategory.Tyres: return c.Tyres;
                default: return string.Empty;
            }
        }

        internal static void Assign(AvatarConfig c, ItemCategory category, string id)
        {
            switch (category)
            {
                case ItemCategory.Jersey: c.Jersey = id; break;
                case ItemCategory.Bib: c.Bib = id; break;
                case ItemCategory.Socks: c.Socks = id; break;
                case ItemCategory.Shoes: c.Shoes = id; break;
                case ItemCategory.Gloves: c.Gloves = id; break;
                case ItemCategory.Helmet: c.Helmet = id; break;
                case ItemCategory.Glasses: c.Glasses = id; break;
                case ItemCategory.Cap: c.Cap = id; break;
                case ItemCategory.Hair: c.Hair = id; break;
                case ItemCategory.Face: c.Face = id; break;
                case ItemCategory.Frame: c.Frame = id; break;
                case ItemCategory.Wheels: c.Wheels = id; break;
                case ItemCategory.Tyres: c.Tyres = id; break;
            }
        }

        private static string CutKey(JerseyCut cut)
        {
            switch (cut)
            {
                case JerseyCut.LongSleeve: return "long";
                case JerseyCut.Aero: return "aero";
                case JerseyCut.Gilet: return "gilet";
                default: return "short";
            }
        }

        private static bool Contains(IReadOnlyList<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>"−9 %", "+3 %", "0 %".</summary>
        private static string Percent(double change)
        {
            int rounded = (int)Math.Round(change * 100.0);
            return (rounded > 0 ? "+" : rounded < 0 ? "−" : string.Empty) + Math.Abs(rounded) + " %";
        }

        private static string Mass(double kg, UnitSystem units)
        {
            return Units.Weight(kg, units).ToString(units == UnitSystem.Imperial ? "0" : "0.0", Loc.Culture) + " " + Units.WeightUnit(units);
        }

        private static string HeightText(int cm, UnitSystem units)
        {
            if (units != UnitSystem.Imperial)
            {
                return cm + " cm";
            }

            int inches = Mathf.RoundToInt(cm / 2.54f);
            return (inches / 12) + " ft " + (inches % 12) + " in";
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.grey;
        }

        private static Button Solid(Transform parent, string name, string label, Vector2 anchor, Vector2 position, Vector2 size, float fontSize)
        {
            RectTransform rect = UiRuntime.Empty(parent, name, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = UiRuntime.Solid;
            image.type = Image.Type.Sliced;
            image.color = Unselected;
            image.raycastTarget = true;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            UiRuntime.Colours(button, Color.white, new Color(1.5f, 1.5f, 1.5f), new Color(0.8f, 0.8f, 0.8f), new Color(1.6f, 1.6f, 1.6f));
            UiRuntime.Text(rect, "Label", label, fontSize, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.Middle, Vector2.zero, size - new Vector2(12f, 0f));
            return button;
        }

        // The chosen one: a lighter grey with a red underline (a red bar at the left in the rail), not a red fill.
        private static void Paint(Button button, bool selected, bool underline = true)
        {
            if (button.targetGraphic is Image image)
            {
                image.color = selected ? PaintedSelected : Unselected;
            }

            UiRuntime.SetMark((RectTransform)button.transform, selected, underline);
        }

        private static readonly Color PaintedSelected = new Color(1f, 1f, 1f, 0.28f);

        private static Button Swatch(Transform parent, string name, Vector2 position)
        {
            RectTransform rect = UiRuntime.Empty(parent, name, UiRuntime.TopLeft, position, new Vector2(40f, 40f));
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = UiRuntime.Solid;
            image.type = Image.Type.Sliced;
            image.raycastTarget = true;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            UiRuntime.Colours(button, Color.white, new Color(1.15f, 1.15f, 1.15f), new Color(0.8f, 0.8f, 0.8f), new Color(1.2f, 1.2f, 1.2f));
            Image ring = UiRuntime.Bar(rect, "Ring", Color.white, UiRuntime.Middle, Vector2.zero, new Vector2(48f, 48f));
            ring.sprite = UiRuntime.Outline;
            ring.type = Image.Type.Sliced;
            return button;
        }

        private static void PaintSwatch(Button swatch, Color colour, bool selected)
        {
            if (swatch.targetGraphic is Image image)
            {
                image.color = colour;
            }

            swatch.transform.Find("Ring")?.gameObject.SetActive(selected);
        }

        /// <summary>A slider 340 wide: a thin track, the red fill and a round handle; the root's clear image takes the clicks.</summary>
        private static Slider Slider(Transform parent, string name, Vector2 position, float min, float max)
        {
            RectTransform root = UiRuntime.Empty(parent, name, UiRuntime.TopLeft, position, new Vector2(340f, 44f));
            Image hit = root.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;
            Image track = UiRuntime.Bar(root, "Track", new Color(1f, 1f, 1f, 0.18f), UiRuntime.Middle, Vector2.zero, new Vector2(320f, 8f));
            track.sprite = UiRuntime.Solid;
            track.type = Image.Type.Sliced;
            RectTransform fillArea = UiRuntime.Empty(root, "FillArea", UiRuntime.Middle, Vector2.zero, new Vector2(320f, 8f));
            Image fill = UiRuntime.Bar(fillArea, "Fill", UiRuntime.ZycleRed, UiRuntime.TopLeft, Vector2.zero, Vector2.zero);
            fill.sprite = UiRuntime.Solid;
            fill.type = Image.Type.Sliced;
            Stretch(fill.rectTransform);
            RectTransform handleArea = UiRuntime.Empty(root, "HandleArea", UiRuntime.Middle, Vector2.zero, new Vector2(308f, 28f));
            Image handle = UiRuntime.Bar(handleArea, "Handle", Color.white, UiRuntime.Middle, Vector2.zero, new Vector2(28f, 28f));
            handle.sprite = UiRuntime.Solid;
            handle.type = Image.Type.Sliced;
            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            return slider;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
