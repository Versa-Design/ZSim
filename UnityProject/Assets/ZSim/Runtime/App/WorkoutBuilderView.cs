#nullable enable
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Builder;
using ZSim.Unity.Demo;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The workout builder: a full screen over Home with the
    /// name, UNDO / CANCEL / SAVE / SAVE AND RIDE, the totals (duration, IF and TSS estimated at the rider's FTP), the timeline in zone
    /// colours with one tile per block (tap to select, drag to move), the palette (drag onto the timeline or tap to add), and the editor
    /// of the selected block (− / + that repeat while held, numbers typed in place, every power in % of FTP and in watts at the rider's
    /// FTP, a message, move, duplicate, delete). Max effort is not offered (a high power does the same) and there is no ERG / SIM
    /// switch: a power target is ridden in ERG, a free ride block is the way to ride without one.
    /// Presentation only: every change goes through core <see cref="WorkoutDraft"/>; saving writes a .zwo file through
    /// <see cref="AppWorkouts.Save"/>. Its own canvas matches the screen height, so the layout is always 1080 units high.
    /// </summary>
    public sealed class WorkoutBuilderView : MonoBehaviour
    {
        private const float Margin = 40f;
        private const float TimelineTop = 192f;
        private const float TimelineHeight = 364f;
        private const float GraphLeft = 70f;
        private const float GraphRight = 24f;
        private const float GraphTop = 20f;
        private const float GraphHeight = 226f;
        private const float TileTop = 276f;
        private const float TileHeight = 64f;
        private const float MinTileWidth = 96f;
        private const float MaxShownFraction = 1.5f;
        private const float PaletteTop = 572f;
        private const float EditorTop = 684f;
        private const float FieldPitch = 252f;

        private static readonly WorkoutBlockType[] PaletteOrder =
        {
            WorkoutBlockType.Warmup, WorkoutBlockType.SteadyState, WorkoutBlockType.IntervalsT, WorkoutBlockType.Ramp,
            WorkoutBlockType.FreeRide, WorkoutBlockType.Cooldown,
        };

        private Action<string?>? onClose;
        private Canvas? canvas;
        private RectTransform? root;
        private TMP_InputField? nameField;
        private Button? undoButton;
        private readonly List<TMP_Text> totalValues = new List<TMP_Text>();
        private TMP_Text? note;
        private RectTransform? graph;
        private RectTransform? tiles;
        private RectTransform? ticks;
        private readonly List<RectTransform> tileRects = new List<RectTransform>();
        private readonly Dictionary<WorkoutBlockType, RectTransform> paletteTiles = new Dictionary<WorkoutBlockType, RectTransform>();
        private RectTransform? editor;
        private int editorBlock = -2;
        private WorkoutBlockType editorType;
        private int editorCount;
        private readonly List<(DraftField Field, bool Watts, TMP_InputField Value)> fieldValues = new List<(DraftField, bool, TMP_InputField)>();
        private TMP_Text? editorTitle;
        private TMP_Text? watts;
        private TMP_InputField? messageField;
        private RectTransform? ghost;
        private TMP_Text? ghostLabel;
        private Image? marker;
        private TMP_Text? markerHint;
        private BuilderDrag? dragging;
        private GameObject? confirm;
        private string? saveError;

        /// <summary>The builder on screen, if any (Home ignores its own keys meanwhile).</summary>
        public static WorkoutBuilderView? Current { get; private set; }

        public WorkoutDraft Draft { get; private set; } = WorkoutDraft.CreateNew("-");

        /// <summary>The file the workout was opened from; null for a new workout or a copy.</summary>
        public string? OwnPath { get; private set; }

        /// <summary>True while the leave-without-saving card is up.</summary>
        public bool ConfirmOpen => confirm != null;

        /// <summary>Opens the builder on a draft; <paramref name="closed"/> gets the saved file (null when cancelled).</summary>
        public static WorkoutBuilderView Open(WorkoutDraft draft, string? ownPath, Action<string?> closed)
        {
            if (Current != null)
            {
                Destroy(Current.gameObject);
            }

            Canvas canvas = U.Canvas("WorkoutBuilder", 40);
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            CanvasAspect.SetDesigned(scaler, 1f);
            WorkoutBuilderView view = canvas.gameObject.AddComponent<WorkoutBuilderView>();
            view.canvas = canvas;
            view.Draft = draft;
            view.OwnPath = ownPath;
            view.onClose = closed;
            Current = view;
            view.Build();
            view.Refresh();
            return view;
        }

        // ---- actions (buttons, keys, tests) ---------------------------------------------------------------------------------

        /// <summary>SAVE: writes the .zwo file and closes; the path, or null when it could not be written (the reason is shown).</summary>
        public string? Save()
        {
            string? path = AppWorkouts.Save(Draft, OwnPath, out string? error);
            if (path == null)
            {
                saveError = error;
                Refresh();
                return null;
            }

            Close(path);
            return path;
        }

        /// <summary>SAVE AND RIDE: saves, then starts the saved workout.</summary>
        public void SaveAndRide()
        {
            string? path = Save();
            Workout? saved = path != null ? AppWorkouts.FindByFile(path) : null;
            if (saved != null)
            {
                AppFlow.StartWorkout(saved);
            }
        }

        /// <summary>CANCEL (or Esc): closes at once when nothing changed, else asks first.</summary>
        public void RequestClose()
        {
            if (!Draft.Changed)
            {
                Close(null);
                return;
            }

            ShowConfirm(Current != null ? root! : transform, Loc.T("builder.leave.title"), Loc.T("builder.leave.body", Draft.Name), Loc.T("builder.leave.ok"), Loc.T("builder.leave.keep"), () => Close(null));
        }

        public void Undo()
        {
            if (Draft.Undo())
            {
                Refresh();
            }
        }

        /// <summary>A palette type tapped: a block of it after the selected one.</summary>
        public void AddFromPalette(WorkoutBlockType type)
        {
            if (Draft.Add(type))
            {
                Refresh();
            }
        }

        public void SelectBlock(int index)
        {
            Draft.Select(index);
            Refresh();
        }

        /// <summary>The tile of a block (tests drag it).</summary>
        public RectTransform TileRect(int index) => tileRects[index];

        /// <summary>The palette tile of a type (tests drag it).</summary>
        public RectTransform PaletteRect(WorkoutBlockType type) => paletteTiles[type];

        /// <summary>The screen point at the boundary before block <paramref name="insertAt"/> on the tile row (Count = after the last).</summary>
        public Vector2 DropPoint(int insertAt)
        {
            float x = TileBoundaryX(insertAt);
            Vector3 world = tiles!.TransformPoint(new Vector3(x, -TileHeight * 0.5f, 0f));
            return RectTransformUtility.WorldToScreenPoint(null, world);
        }

        /// <summary>For the UI tour: a palette tile shown as dragged and dropping before block <paramref name="insertAt"/>.</summary>
        public void PreviewDrag(WorkoutBlockType type, int insertAt)
        {
            ShowGhost(BlockName(type));
            Vector3 world = tiles!.TransformPoint(new Vector3(TileBoundaryX(insertAt) - 40f, 80f, 0f));
            ghost!.position = world;
            ShowMarker(insertAt, Loc.T("builder.drop.insert", insertAt + 1));
            if (paletteTiles.TryGetValue(type, out RectTransform tile) && tile.TryGetComponent(out CanvasGroup group))
            {
                group.alpha = 0.35f;
            }
        }

        // ---- dragging ---------------------------------------------------------------------------------------------------------

        internal void BeginDrag(BuilderDrag source, Vector2 screen)
        {
            dragging = source;
            ShowGhost(source.BlockIndex >= 0 ? BlockName(Draft[source.BlockIndex].Type) : BlockName(source.Type));
            DragTo(screen);
        }

        internal void DragTo(Vector2 screen)
        {
            if (dragging == null || ghost == null || root == null)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local))
            {
                ghost.anchoredPosition = local + new Vector2(-40f, 46f);
            }

            int at = InsertionAt(screen, out bool over);
            if (!over)
            {
                HideMarker();
                return;
            }

            if (dragging.BlockIndex >= 0)
            {
                int target = MoveTarget(dragging.BlockIndex, at);
                if (target == dragging.BlockIndex)
                {
                    HideMarker();
                    return;
                }

                ShowMarker(at, Loc.T("builder.drop.move", target + 1));
            }
            else
            {
                ShowMarker(at, Loc.T("builder.drop.insert", at + 1));
            }
        }

        internal void EndDrag(Vector2 screen)
        {
            BuilderDrag? source = dragging;
            dragging = null;
            ghost?.gameObject.SetActive(false);
            HideMarker();
            if (source == null)
            {
                return;
            }

            int at = InsertionAt(screen, out bool over);
            if (!over)
            {
                return;
            }

            if (source.BlockIndex >= 0)
            {
                Draft.Move(source.BlockIndex, MoveTarget(source.BlockIndex, at));
            }
            else
            {
                Draft.Insert(source.Type, at);
            }

            Refresh();
        }

        private static int MoveTarget(int from, int insertAt)
        {
            return insertAt > from ? insertAt - 1 : insertAt;
        }

        /// <summary>Where a drop at a screen point goes: the number of tiles whose middle is left of it; <paramref name="over"/> when over the timeline.</summary>
        private int InsertionAt(Vector2 screen, out bool over)
        {
            over = false;
            RectTransform? panel = tiles != null ? (RectTransform)tiles.parent : null;
            if (panel == null || tiles == null || !RectTransformUtility.RectangleContainsScreenPoint(panel, screen, null))
            {
                return Draft.Count;
            }

            over = true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(tiles, screen, null, out Vector2 local);
            int at = 0;
            for (int i = 0; i < tileRects.Count; i++)
            {
                RectTransform tile = tileRects[i];
                if (local.x > tile.anchoredPosition.x + tile.sizeDelta.x * 0.5f)
                {
                    at = i + 1;
                }
            }

            return at;
        }

        private float TileBoundaryX(int insertAt)
        {
            if (tileRects.Count == 0)
            {
                return 0f;
            }

            if (insertAt >= tileRects.Count)
            {
                RectTransform last = tileRects[tileRects.Count - 1];
                return last.anchoredPosition.x + last.sizeDelta.x + 2f;
            }

            return tileRects[Mathf.Max(0, insertAt)].anchoredPosition.x - 2f;
        }

        private void ShowGhost(string label)
        {
            if (ghost == null || ghostLabel == null)
            {
                return;
            }

            ghostLabel.text = label;
            ghost.gameObject.SetActive(true);
            ghost.SetAsLastSibling();
        }

        private void ShowMarker(int insertAt, string hint)
        {
            if (marker == null || markerHint == null || tiles == null)
            {
                return;
            }

            float x = TileBoundaryX(insertAt);
            RectTransform rect = marker.rectTransform;
            rect.anchoredPosition = new Vector2(GraphLeft + x - 4f, -GraphTop + 10f);
            marker.gameObject.SetActive(true);
            markerHint.text = hint;
            markerHint.transform.parent.gameObject.SetActive(true);
            ((RectTransform)markerHint.transform.parent).anchoredPosition = new Vector2(GraphLeft + x + 10f, -GraphTop - 120f);
        }

        private void HideMarker()
        {
            marker?.gameObject.SetActive(false);
            markerHint?.transform.parent.gameObject.SetActive(false);
        }

        // ---- building -------------------------------------------------------------------------------------------------------

        private void Build()
        {
            Transform canvasRoot = canvas!.transform;
            var backdropRect = (RectTransform)new GameObject("WorkoutBuilderPanel", typeof(RectTransform), typeof(Image)).transform;
            backdropRect.SetParent(canvasRoot, false);
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            Image backdrop = backdropRect.GetComponent<Image>();
            // Fully opaque: in linear colour even 98 % lets white text below show through at about a tenth.
            backdrop.color = new Color(0.059f, 0.063f, 0.075f, 1f);
            backdrop.raycastTarget = true;
            root = backdropRect;

            // Header: title, name, UNDO, CANCEL, SAVE, SAVE AND RIDE.
            TMP_Text title = U.Text(root, "Title", Loc.T("builder.title"), UiType.AtLeast(UiType.H2, 40f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(Margin, -30f), new Vector2(420f, 52f));
            DemoHud.ShrinkToFit(title, 26f);
            Button ride = U.Cta(root, "SaveAndRide", Loc.T("builder.save_ride"), U.TopRight, new Vector2(-Margin, -28f), new Vector2(260f, 56f), UiType.Label);
            Button save = U.Secondary(root, "Save", Loc.T("builder.save"), U.TopRight, new Vector2(-Margin - 272f, -28f), new Vector2(170f, 56f), UiType.Label);
            Button cancel = U.Secondary(root, "Cancel", Loc.T("builder.cancel"), U.TopRight, new Vector2(-Margin - 454f, -28f), new Vector2(170f, 56f), UiType.Label);
            undoButton = U.Secondary(root, "Undo", Loc.T("builder.undo"), U.TopRight, new Vector2(-Margin - 636f, -28f), new Vector2(160f, 56f), UiType.Label);
            ShrinkLabels(ride, save, cancel, undoButton);
            ride.onClick.AddListener(SaveAndRide);
            save.onClick.AddListener(() => Save());
            cancel.onClick.AddListener(RequestClose);
            undoButton.onClick.AddListener(Undo);
            nameField = U.TextField(root, "Name", Draft.Name, WorkoutDraft.MaxNameLength, U.TopLeft, new Vector2(Margin + 440f, -28f), new Vector2(100f, 56f), UiType.AtLeast(UiType.Body, 24f));
            Stretch((RectTransform)nameField.transform, Margin + 440f, 28f, Margin + 852f, 56f);
            nameField.onEndEdit.AddListener(text =>
            {
                Draft.SetName(text);
                Refresh();
            });

            // Totals.
            string[] labels = { Loc.T("builder.total.duration"), "IF", "TSS", Loc.T("builder.total.ftp"), Loc.T("builder.total.blocks") };
            for (int i = 0; i < labels.Length; i++)
            {
                RectTransform chip = U.Panel(root, "Total" + i, U.TopLeft, new Vector2(Margin + i * 162f, -104f), new Vector2(150f, 78f));
                totalValues.Add(U.Text(chip, "Value", string.Empty, UiType.AtLeast(UiType.H3, 30f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -6f), new Vector2(130f, 40f)));
                TMP_Text label = U.Text(chip, "Label", labels[i].ToUpper(Loc.Culture), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -46f), new Vector2(130f, 26f));
                DemoHud.ShrinkToFit(label, UiType.Floor);
            }

            note = U.Text(root, "Note", string.Empty, UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(Margin + 5 * 162f + 6f, -114f), new Vector2(100f, 60f), true);
            Stretch(note.rectTransform, Margin + 5 * 162f + 6f, 114f, Margin, 60f);

            // Timeline.
            RectTransform timeline = U.Panel(root, "Timeline", U.TopLeft, Vector2.zero, new Vector2(100f, TimelineHeight));
            Stretch(timeline, Margin, TimelineTop, Margin, TimelineHeight);
            Image timelineImage = timeline.GetComponent<Image>();
            timelineImage.raycastTarget = true; // the drop area
            graph = U.Empty(timeline, "Graph", U.TopLeft, new Vector2(GraphLeft, -GraphTop), new Vector2(100f, GraphHeight));
            Stretch(graph, GraphLeft, GraphTop, GraphRight, GraphHeight);
            ticks = U.Empty(timeline, "Ticks", U.TopLeft, new Vector2(GraphLeft, -GraphTop - GraphHeight - 2f), new Vector2(100f, 24f));
            Stretch(ticks, GraphLeft, GraphTop + GraphHeight + 2f, GraphRight, 24f);
            tiles = U.Empty(timeline, "Tiles", U.TopLeft, new Vector2(GraphLeft, -TileTop), new Vector2(100f, TileHeight));
            Stretch(tiles, GraphLeft, TileTop, GraphRight, TileHeight);
            foreach (float p in new[] { 0.5f, 0.75f, 1f, 1.25f })
            {
                float y = -GraphTop - GraphHeight + p / MaxShownFraction * GraphHeight;
                Image line = U.Bar(timeline, "Line" + Mathf.RoundToInt(p * 100f), new Color(1f, 1f, 1f, p == 1f ? 0.35f : 0.12f), U.TopLeft, new Vector2(GraphLeft, y), new Vector2(100f, 2f));
                Stretch(line.rectTransform, GraphLeft, -y, GraphRight, 2f);
                U.Text(timeline, "Pct" + Mathf.RoundToInt(p * 100f), Mathf.RoundToInt(p * 100f) + "%", UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(4f, y + 12f), new Vector2(GraphLeft - 12f, 24f));
            }

            marker = U.Bar(timeline, "DropMarker", U.ZycleRed, U.TopLeft, Vector2.zero, new Vector2(8f, TileTop + TileHeight - GraphTop + 4f));
            marker.gameObject.SetActive(false);
            TMP_Text hint = U.Chip(timeline, "DropHint", string.Empty, U.ZycleRed, Color.white, UiType.Caption, U.TopLeft, Vector2.zero, new Vector2(300f, 32f));
            markerHint = hint;
            hint.transform.parent.gameObject.SetActive(false);

            // Palette.
            TMP_Text paletteLabel = U.Text(root, "PaletteLabel", Loc.T("builder.palette").ToUpper(Loc.Culture), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(Margin, -PaletteTop + 4f), new Vector2(100f, 26f));
            Stretch(paletteLabel.rectTransform, Margin, PaletteTop - 4f, Margin, 26f);
            RectTransform paletteRow = U.Empty(root, "Palette", U.TopLeft, Vector2.zero, new Vector2(100f, 70f));
            Stretch(paletteRow, Margin, PaletteTop + 26f, Margin, 70f);
            HorizontalLayoutGroup layout = paletteRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            foreach (WorkoutBlockType type in PaletteOrder)
            {
                WorkoutBlockType chosen = type;
                Button tile = U.Secondary(paletteRow, "Palette" + type, string.Empty, U.TopLeft, Vector2.zero, new Vector2(100f, 70f));
                tile.gameObject.AddComponent<CanvasGroup>();
                TMP_Text label = tile.GetComponentInChildren<TMP_Text>();
                label.text = BlockName(type);
                label.alignment = TextAlignmentOptions.Left;
                label.fontSize = UiType.Body;
                label.enableAutoSizing = true;
                label.fontSizeMin = UiType.Floor;
                label.fontSizeMax = UiType.Body;
                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(70f, 0f);
                labelRect.offsetMax = new Vector2(-8f, 0f);
                RectTransform icon = U.Empty(tile.transform, "Icon", new Vector2(0f, 0.5f), new Vector2(12f, -15f), new Vector2(50f, 30f));
                icon.pivot = new Vector2(0f, 0f);
                DrawIcon(icon, type);
                BuilderDrag drag = BuilderDrag.OnPalette(tile.gameObject, this, type);
                tile.onClick.AddListener(() =>
                {
                    if (!drag.IsDragging)
                    {
                        AddFromPalette(chosen);
                    }
                });
                paletteTiles[type] = (RectTransform)tile.transform;
            }

            // Editor.
            editor = U.Panel(root, "Editor", U.TopLeft, Vector2.zero, new Vector2(100f, 100f));
            editor.anchorMin = new Vector2(0f, 0f);
            editor.anchorMax = new Vector2(1f, 1f);
            editor.offsetMin = new Vector2(Margin, 24f);
            editor.offsetMax = new Vector2(-Margin, -EditorTop);

            // Drag ghost (above everything).
            ghost = U.Panel(root, "DragGhost", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(250f, 70f));
            Image ghostImage = ghost.GetComponent<Image>();
            ghostImage.sprite = U.Solid;
            ghostImage.color = new Color(0.17f, 0.18f, 0.21f, 1f);
            ghostLabel = U.Text(ghost, "Label", string.Empty, UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.Middle, Vector2.zero, new Vector2(230f, 60f));
            ghost.gameObject.SetActive(false);
        }

        /// <summary>Everything that shows the draft: totals, timeline, editor (rebuilt only when the selected block changes).</summary>
        public void Refresh()
        {
            if (root == null)
            {
                return;
            }

            if (nameField != null && !nameField.isFocused)
            {
                nameField.SetTextWithoutNotify(Draft.Name);
            }

            if (undoButton != null)
            {
                undoButton.interactable = Draft.CanUndo;
            }

            if (dragging == null)
            {
                // A preview (UI tour) or a cancelled drag leaves nothing behind.
                ghost?.gameObject.SetActive(false);
                HideMarker();
                foreach (RectTransform tile in paletteTiles.Values)
                {
                    if (tile.TryGetComponent(out CanvasGroup group))
                    {
                        group.alpha = 1f;
                    }
                }
            }

            RefreshTotals();
            DrawTimeline();
            int selected = Draft.Selected;
            WorkoutBlockType type = selected >= 0 ? Draft[selected].Type : default;
            if (selected != editorBlock || type != editorType || Draft.Count != editorCount)
            {
                BuildEditor();
            }
            else
            {
                RefreshEditor();
            }
        }

        private void RefreshTotals()
        {
            double ftp = Math.Max(1.0, Riders.FtpW);
            WorkoutEstimate estimate = Draft.Count > 0 ? WorkoutEstimate.Of(Draft.ToWorkout("draft"), ftp) : default;
            string[] values =
            {
                DraftText.Clock(Draft.TotalS),
                estimate.IntensityFactor.ToString("0.00", Loc.Culture),
                Math.Round(estimate.Tss).ToString("0", Loc.Culture),
                Riders.FtpW.ToString("0", Loc.Culture) + " W",
                Draft.Count.ToString(Loc.Culture),
            };
            for (int i = 0; i < totalValues.Count; i++)
            {
                totalValues[i].text = values[i];
            }

            if (note != null)
            {
                bool hasMax = false;
                foreach (DraftBlock block in Draft.Blocks)
                {
                    hasMax |= block.Type == WorkoutBlockType.MaxEffort;
                }

                string text = Loc.T(hasMax ? "builder.estimate_note_max" : "builder.estimate_note");
                if (Draft.ConvertedFromWatts)
                {
                    text = Loc.T("builder.converted_note", Riders.FtpW.ToString("0", Loc.Culture)) + " " + text;
                }

                if (saveError != null)
                {
                    text = "<color=#EF4444>" + Loc.T("builder.save_failed", "<noparse>" + saveError.Replace('\\', '/') + "</noparse>") + "</color>";
                }

                note.text = text;
            }
        }

        private void DrawTimeline()
        {
            if (graph == null || tiles == null || ticks == null)
            {
                return;
            }

            Clear(graph);
            Clear(tiles);
            Clear(ticks);
            tileRects.Clear();
            float width = Mathf.Max(100f, graph.rect.width > 1f ? graph.rect.width : CanvasWidth() - 2f * Margin - GraphLeft - GraphRight);
            double total = Math.Max(1.0, Draft.TotalS);
            float sx = (float)(width / total);
            IReadOnlyList<DraftBlock> blocks = Draft.Blocks;

            // Minute ticks every 5, 10 or 30 min.
            double minutes = total / 60.0;
            int every = minutes <= 90 ? 5 : minutes <= 180 ? 10 : 30;
            for (int m = 0; m <= minutes + 0.01; m += every)
            {
                U.Text(ticks, "T" + m, m + "'", UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Center, U.TopLeft, new Vector2(m * 60f * sx - 30f, 0f), new Vector2(60f, 24f));
            }

            float[] tileWidths = TileWidths(blocks, width);
            float x = 0f;
            float tileX = 0f;
            for (int i = 0; i < blocks.Count; i++)
            {
                DraftBlock block = blocks[i];
                int index = i;
                float w = (float)(block.TotalS * sx);
                bool selected = i == Draft.Selected;
                if (selected)
                {
                    U.Bar(graph, "Selected", new Color(1f, 1f, 1f, 0.07f), U.TopLeft, new Vector2(x - 3f, 6f), new Vector2(w + 6f, GraphHeight + 8f));
                    Frame(graph, x - 3f, 6f, w + 6f, GraphHeight + 8f, Color.white, 3f);
                }

                DrawBlock(block, x, w);

                // A transparent target over the block's column: tap to select, drag to move.
                Button column = ClickTarget(graph, "Column" + i, new Vector2(x, 0f), new Vector2(Mathf.Max(w, 4f), GraphHeight));
                BuilderDrag columnDrag = BuilderDrag.OnTile(column.gameObject, this, i, block.Type);
                column.onClick.AddListener(() =>
                {
                    if (!columnDrag.IsDragging)
                    {
                        SelectBlock(index);
                    }
                });

                float tw = tileWidths[i];
                Button tile = U.Secondary(tiles, "Tile" + i, string.Empty, U.TopLeft, new Vector2(tileX + 2f, 0f), new Vector2(tw - 4f, TileHeight), UiType.Label);
                Image tileImage = tile.GetComponent<Image>();
                if (selected)
                {
                    U.Bar(tile.transform, "Fill", new Color(1f, 1f, 1f, 0.12f), U.TopLeft, Vector2.zero, new Vector2(tw - 4f, TileHeight));
                    U.Frame((RectTransform)tile.transform, "Selected", Color.white, 2f);
                }

                TMP_Text label = tile.GetComponentInChildren<TMP_Text>();
                label.text = "<b>" + BlockName(block.Type) + "</b>\n<size=" + UiType.Caption + "><color=#FFFFFF9E>" + TileDetail(block) + "</color></size>";
                label.fontSize = UiType.Label;
                label.alignment = TextAlignmentOptions.TopLeft;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(10f, 4f);
                labelRect.offsetMax = new Vector2(-6f, -8f);
                BuilderDrag drag = BuilderDrag.OnTile(tile.gameObject, this, i, block.Type);
                tile.onClick.AddListener(() =>
                {
                    if (!drag.IsDragging)
                    {
                        SelectBlock(index);
                    }
                });
                tileRects.Add((RectTransform)tile.transform);
                x += w;
                tileX += tw;
            }
        }

        /// <summary>Tile widths: proportional to time, but at least <see cref="MinTileWidth"/>, the others sharing what is left.</summary>
        private static float[] TileWidths(IReadOnlyList<DraftBlock> blocks, float width)
        {
            var widths = new float[blocks.Count];
            if (blocks.Count == 0)
            {
                return widths;
            }

            float minimum = Mathf.Min(MinTileWidth, width / blocks.Count);
            var fixedMin = new bool[blocks.Count];
            for (int pass = 0; pass < blocks.Count; pass++)
            {
                double free = 0.0;
                float room = width;
                for (int i = 0; i < blocks.Count; i++)
                {
                    if (fixedMin[i])
                    {
                        room -= minimum;
                    }
                    else
                    {
                        free += blocks[i].TotalS;
                    }
                }

                bool changed = false;
                for (int i = 0; i < blocks.Count; i++)
                {
                    if (!fixedMin[i])
                    {
                        widths[i] = free > 0.0 ? (float)(blocks[i].TotalS / free * room) : minimum;
                        if (widths[i] < minimum)
                        {
                            fixedMin[i] = true;
                            changed = true;
                        }
                    }
                    else
                    {
                        widths[i] = minimum;
                    }
                }

                if (!changed)
                {
                    break;
                }
            }

            return widths;
        }

        private void DrawBlock(DraftBlock block, float x, float w)
        {
            switch (block.Type)
            {
                case WorkoutBlockType.FreeRide:
                    U.Bar(graph!, "Free", new Color(1f, 1f, 1f, 0.28f), U.BottomLeft, new Vector2(x, 0f), new Vector2(Mathf.Max(1f, w - 0.6f), Height(WorkoutEstimate.FreeRideFraction)));
                    break;
                case WorkoutBlockType.MaxEffort:
                    U.Bar(graph!, "Max", new Color(0.66f, 0.33f, 0.97f, 0.85f), U.BottomLeft, new Vector2(x, 0f), new Vector2(Mathf.Max(1f, w - 0.6f), GraphHeight));
                    break;
                case WorkoutBlockType.IntervalsT:
                    double total = Math.Max(1.0, block.TotalS);
                    float px = x;
                    int parts = Math.Min(block.Repeat, 60);
                    for (int r = 0; r < parts; r++)
                    {
                        float on = (float)(block.OnDurationS / total * w);
                        float off = (float)(block.OffDurationS / total * w);
                        Slice(px, on, block.OnPower);
                        Slice(px + on, off, block.OffPower);
                        px += on + off;
                    }

                    break;
                default:
                    if (block.IsRamped)
                    {
                        int steps = Mathf.Clamp(Mathf.CeilToInt((float)(block.DurationS / 30.0)), 2, 40);
                        for (int k = 0; k < steps; k++)
                        {
                            double p = block.Power + (block.PowerEnd - block.Power) * (k + 0.5) / steps;
                            Slice(x + w * k / steps, w / steps, p);
                        }
                    }
                    else
                    {
                        Slice(x, w, block.Power);
                    }

                    break;
            }
        }

        private void Slice(float x, float w, double fraction)
        {
            if (w <= 0f)
            {
                return;
            }

            Color colour = DemoHud.ZoneColours[DemoHud.ZoneIndex((float)fraction * 100f, 100f)];
            U.Bar(graph!, "S", colour, U.BottomLeft, new Vector2(x, 0f), new Vector2(Mathf.Max(0.8f, w - 0.6f), Height(fraction)));
        }

        private static float Height(double fraction)
        {
            return Mathf.Clamp((float)fraction / MaxShownFraction, 0.02f, 1f) * GraphHeight;
        }

        private void BuildEditor()
        {
            if (editor == null)
            {
                return;
            }

            Clear(editor);
            fieldValues.Clear();
            messageField = null;
            int selected = Draft.Selected;
            editorBlock = selected;
            editorCount = Draft.Count;
            if (selected < 0)
            {
                editorType = default;
                editorTitle = U.Text(editor, "Title", Loc.T("builder.empty"), UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(24f, -20f), new Vector2(900f, 60f), true);
                watts = null;
                return;
            }

            DraftBlock block = Draft[selected];
            editorType = block.Type;
            editorTitle = U.Text(editor, "Title", string.Empty, UiType.AtLeast(UiType.H3, 34f), Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -14f), new Vector2(900f, 44f));

            // Fields: up to two rows of five; every power twice, in % of FTP and in watts.
            (DraftField Field, bool Watts)?[] layout = FieldLayout(block.Type);
            for (int i = 0; i < layout.Length; i++)
            {
                if (layout[i] is (DraftField, bool) entry)
                {
                    AddField(entry.Field, entry.Watts, 24f + (i % 5) * FieldPitch, -72f - (i / 5) * 96f);
                }
            }

            // Message.
            TMP_Text messageLabel = U.Text(editor, "MessageLabel", Loc.T("builder.field.message").ToUpper(Loc.Culture), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -278f), new Vector2(118f, 26f));
            DemoHud.ShrinkToFit(messageLabel, UiType.Floor);
            messageField = U.TextField(editor, "Message", block.Message, WorkoutDraft.MaxMessageLength, U.TopLeft, new Vector2(150f, -266f), new Vector2(900f, 50f), UiType.Body);
            int at = selected;
            messageField.onEndEdit.AddListener(text =>
            {
                Draft.SetMessage(at, text);
                Refresh();
            });
            watts = U.Text(editor, "Watts", string.Empty, UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(24f, -326f), new Vector2(1100f, 24f));

            // MOVE < >, DUPLICATE, DELETE.
            Button left = U.Secondary(editor, "MoveLeft", "<  " + Loc.T("builder.move"), U.TopRight, new Vector2(-220f, -16f), new Vector2(184f, 56f), UiType.Label);
            Button right = U.Secondary(editor, "MoveRight", Loc.T("builder.move") + "  >", U.TopRight, new Vector2(-24f, -16f), new Vector2(184f, 56f), UiType.Label);
            Button duplicate = U.Secondary(editor, "Duplicate", Loc.T("builder.duplicate"), U.TopRight, new Vector2(-220f, -84f), new Vector2(184f, 56f), UiType.Label);
            Button delete = U.Secondary(editor, "Delete", Loc.T("builder.delete"), U.TopRight, new Vector2(-24f, -84f), new Vector2(184f, 56f), UiType.Label);
            ShrinkLabels(left, right, duplicate, delete);
            left.interactable = selected > 0;
            right.interactable = selected < Draft.Count - 1;
            left.onClick.AddListener(() => MoveSelected(-1));
            right.onClick.AddListener(() => MoveSelected(+1));
            duplicate.onClick.AddListener(() =>
            {
                if (Draft.Duplicate(Draft.Selected))
                {
                    Refresh();
                }
            });
            delete.onClick.AddListener(() =>
            {
                Draft.Remove(Draft.Selected);
                Refresh();
            });
            RefreshEditor();
        }

        private void AddField(DraftField field, bool inWatts, float x, float y)
        {
            string name = field + (inWatts ? "W" : string.Empty);
            string text = FieldLabel(field).ToUpper(Loc.Culture);
            if (WorkoutDraft.IsPower(field))
            {
                text += " · " + (inWatts ? "W" : "% FTP");
            }

            TMP_Text label = U.Text(editor!, "Label" + name, text, UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(x, y + 4f), new Vector2(240f, 26f));
            DemoHud.ShrinkToFit(label, UiType.Floor);
            Button minus = U.Secondary(editor!, "Minus" + name, "−", U.TopLeft, new Vector2(x, y - 24f), new Vector2(56f, 56f), 28f);
            minus.onClick.RemoveAllListeners();
            HoldRepeat.On(minus.gameObject, () => StepField(field, inWatts, -1));
            TMP_InputField value = U.TextField(editor!, "Value" + name, string.Empty, 9, U.TopLeft, new Vector2(x + 60f, y - 24f), new Vector2(116f, 56f), 26f);
            value.textComponent.alignment = TextAlignmentOptions.Center;
            value.textComponent.fontStyle = FontStyles.Bold;
            value.onSelect.AddListener(_ => value.SetTextWithoutNotify(RawValue(field, inWatts)));
            value.onEndEdit.AddListener(typed =>
            {
                int at = Draft.Selected;
                if (at >= 0)
                {
                    if (inWatts)
                    {
                        if (DraftText.TryParseWatts(typed, out double watts))
                        {
                            Draft.SetWatts(at, field, watts, Ftp);
                        }
                    }
                    else if (DraftText.TryParse(field, typed, out double parsed))
                    {
                        Draft.Set(at, field, parsed);
                    }
                }

                Refresh();
            });
            Button plus = U.Secondary(editor!, "Plus" + name, "+", U.TopLeft, new Vector2(x + 180f, y - 24f), new Vector2(56f, 56f), 28f);
            HoldRepeat.On(plus.gameObject, () => StepField(field, inWatts, +1));
            fieldValues.Add((field, inWatts, value));
        }

        /// <summary>The rider's FTP for the watt fields (a floor of 1 W keeps the arithmetic sane before a profile exists).</summary>
        private static double Ftp => Math.Max(1.0, Riders.FtpW);

        private void RefreshEditor()
        {
            int selected = Draft.Selected;
            if (selected < 0 || editorTitle == null)
            {
                return;
            }

            DraftBlock block = Draft[selected];
            editorTitle.text = "<b>" + BlockName(block.Type).ToUpper(Loc.Culture) + "</b>  <size=" + UiType.Label + "><color=#FFFFFF7A>" + Loc.T("builder.block_of", selected + 1, Draft.Count, DraftText.Clock(block.TotalS)) + "</color></size>";
            foreach ((DraftField field, bool inWatts, TMP_InputField value) in fieldValues)
            {
                if (!value.isFocused)
                {
                    value.SetTextWithoutNotify(inWatts ? DraftText.FormatWatts(block, field, Ftp) + " W" : ShownValue(block, field));
                }
            }

            if (messageField != null && !messageField.isFocused)
            {
                messageField.SetTextWithoutNotify(block.Message);
            }

            if (watts != null)
            {
                string info = InfoLine(block);
                watts.text = (info.Length > 0 ? info + "  " : string.Empty) + Loc.T("builder.hint", Ftp.ToString("0", Loc.Culture));
            }
        }

        private void StepField(DraftField field, bool inWatts, int direction)
        {
            if (Draft.Selected >= 0)
            {
                if (inWatts)
                {
                    Draft.StepWatts(Draft.Selected, field, direction, Ftp);
                }
                else
                {
                    Draft.Step(Draft.Selected, field, direction);
                }

                Refresh();
            }
        }

        private void MoveSelected(int delta)
        {
            int from = Draft.Selected;
            if (from >= 0 && Draft.Move(from, from + delta))
            {
                Refresh();
            }
        }

        private void Close(string? savedPath)
        {
            Current = null;
            Action<string?>? closed = onClose;
            onClose = null;
            Destroy(gameObject);
            closed?.Invoke(savedPath);
        }

        private void Update()
        {
            if (AppFlow.IsScripted || Keyboard.current == null)
            {
                return;
            }

            bool typing = EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null
                && EventSystem.current.currentSelectedGameObject.TryGetComponent(out TMP_InputField field) && field.isFocused;
            Keyboard keyboard = Keyboard.current;
            if (keyboard.escapeKey.wasPressedThisFrame && !typing)
            {
                if (confirm != null)
                {
                    Destroy(confirm);
                    confirm = null;
                }
                else
                {
                    RequestClose();
                }
            }
            else if (!typing && confirm == null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed) && keyboard.zKey.wasPressedThisFrame)
            {
                Undo();
            }
            else if (!typing && confirm == null && keyboard.deleteKey.wasPressedThisFrame && Draft.Selected >= 0)
            {
                Draft.Remove(Draft.Selected);
                Refresh();
            }
        }

        /// <summary>A new window size (or the layout test's canvas size): the timeline's widths follow.</summary>
        private void OnRectTransformDimensionsChange()
        {
            if (root != null && isActiveAndEnabled && dragging == null)
            {
                DrawTimeline();
            }
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        // ---- confirm card (also used by the Workouts panel) ------------------------------------------------------------------

        /// <summary>
        /// A card over a dimmed screen with a title, a line and two buttons: <paramref name="ok"/> runs <paramref name="onOk"/>,
        /// <paramref name="keep"/> (the primary, red) closes it. Built in <paramref name="parent"/> (a full-screen rect).
        /// </summary>
        public static GameObject ShowConfirm(Transform parent, string title, string body, string ok, string keep, Action onOk)
        {
            RectTransform panel = U.Fill(parent, "ConfirmPanel", 0f, 0f, 0f, 0f);
            Image dim = panel.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.85f);
            dim.raycastTarget = true;
            RectTransform card = U.Panel(panel, "ConfirmCard", U.Middle, Vector2.zero, new Vector2(660f, 256f));
            Image cardImage = card.GetComponent<Image>();
            cardImage.sprite = U.Solid;
            cardImage.color = new Color(0.08f, 0.086f, 0.1f, 1f);
            U.Text(card, "Title", title, UiType.H2, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -24f), new Vector2(596f, 48f));
            U.Text(card, "Body", body, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(32f, -78f), new Vector2(596f, 66f), true);
            Button keepButton = U.Primary(card, "Keep", keep, U.BottomRight, new Vector2(-32f, 26f), new Vector2(250f, 54f), UiType.Label);
            Button okButton = U.Secondary(card, "Confirm", ok, U.BottomRight, new Vector2(-294f, 26f), new Vector2(200f, 54f), UiType.Label);
            ShrinkLabels(keepButton, okButton);
            GameObject go = panel.gameObject;
            keepButton.onClick.AddListener(() => Destroy(go));
            okButton.onClick.AddListener(() =>
            {
                Destroy(go);
                onOk();
            });
            EventSystem.current?.SetSelectedGameObject(keepButton.gameObject);
            if (Current != null && parent == Current.root)
            {
                Current.confirm = go;
            }

            return go;
        }

        // ---- texts and small helpers -------------------------------------------------------------------------------------------

        public static string BlockName(WorkoutBlockType type)
        {
            switch (type)
            {
                case WorkoutBlockType.Warmup: return Loc.T("builder.block.warmup");
                case WorkoutBlockType.SteadyState: return Loc.T("builder.block.steady");
                case WorkoutBlockType.IntervalsT: return Loc.T("builder.block.intervals");
                case WorkoutBlockType.Ramp: return Loc.T("builder.block.ramp");
                case WorkoutBlockType.FreeRide: return Loc.T("builder.block.freeride");
                case WorkoutBlockType.MaxEffort: return Loc.T("builder.block.maxeffort");
                default: return Loc.T("builder.block.cooldown");
            }
        }

        /// <summary>The fields of a block type, five to a row (null leaves a gap so the rows line up); power appears in % and in W.</summary>
        private static (DraftField, bool)?[] FieldLayout(WorkoutBlockType type)
        {
            switch (type)
            {
                case WorkoutBlockType.IntervalsT:
                    return new (DraftField, bool)?[]
                    {
                        (DraftField.Repeat, false), (DraftField.OnDuration, false), (DraftField.OnPower, false), (DraftField.OnPower, true), (DraftField.Cadence, false),
                        null, (DraftField.OffDuration, false), (DraftField.OffPower, false), (DraftField.OffPower, true), (DraftField.OffCadence, false),
                    };
                case WorkoutBlockType.SteadyState:
                    return new (DraftField, bool)?[] { (DraftField.Duration, false), (DraftField.Power, false), (DraftField.Power, true), (DraftField.Cadence, false) };
                case WorkoutBlockType.FreeRide:
                    return new (DraftField, bool)?[] { (DraftField.Duration, false), (DraftField.Cadence, false) };
                case WorkoutBlockType.MaxEffort:
                    return new (DraftField, bool)?[] { (DraftField.Duration, false) };
                default:
                    return new (DraftField, bool)?[]
                    {
                        (DraftField.Duration, false), (DraftField.Power, false), (DraftField.Power, true), (DraftField.Cadence, false), null,
                        null, (DraftField.PowerEnd, false), (DraftField.PowerEnd, true),
                    };
            }
        }

        private string FieldLabel(DraftField field)
        {
            bool ramped = Draft.Selected >= 0 && Draft[Draft.Selected].IsRamped;
            switch (field)
            {
                case DraftField.Duration: return Loc.T("builder.field.time");
                case DraftField.Power: return Loc.T(ramped ? "builder.field.from" : "builder.field.power");
                case DraftField.PowerEnd: return Loc.T("builder.field.to");
                case DraftField.Repeat: return Loc.T("builder.field.repeats");
                case DraftField.OnDuration: return Loc.T("builder.field.on");
                case DraftField.OnPower: return Loc.T("builder.field.on_power");
                case DraftField.OffDuration: return Loc.T("builder.field.off");
                case DraftField.OffPower: return Loc.T("builder.field.off_power");
                case DraftField.Cadence: return Loc.T(Draft.Selected >= 0 && Draft[Draft.Selected].Type == WorkoutBlockType.IntervalsT ? "builder.field.on_cadence" : "builder.field.cadence");
                default: return Loc.T("builder.field.off_cadence");
            }
        }

        private static string ShownValue(DraftBlock block, DraftField field)
        {
            string? text = DraftText.Format(block, field);
            if (text == null)
            {
                return Loc.T("builder.off");
            }

            switch (field)
            {
                case DraftField.Power:
                case DraftField.PowerEnd:
                case DraftField.OnPower:
                case DraftField.OffPower:
                    return text + " %";
                case DraftField.Cadence:
                case DraftField.OffCadence:
                    return text + " rpm";
                default:
                    return text;
            }
        }

        /// <summary>The value as typed text, for editing: no units.</summary>
        private string RawValue(DraftField field, bool inWatts)
        {
            if (Draft.Selected < 0)
            {
                return string.Empty;
            }

            DraftBlock block = Draft[Draft.Selected];
            return (inWatts ? DraftText.FormatWatts(block, field, Ftp) : DraftText.Format(block, field)) ?? string.Empty;
        }

        private static string TileDetail(DraftBlock block)
        {
            if (block.Type == WorkoutBlockType.IntervalsT)
            {
                return block.Repeat + " × " + DraftText.Clock(block.OnDurationS) + " / " + DraftText.Clock(block.OffDurationS);
            }

            string time = DraftText.Clock(block.DurationS);
            if (!block.HasPowerTarget)
            {
                return time;
            }

            string power = block.IsRamped
                ? Mathf.RoundToInt((float)block.Power * 100f) + "-" + Mathf.RoundToInt((float)block.PowerEnd * 100f) + "%"
                : Mathf.RoundToInt((float)block.Power * 100f) + "%";
            return time + " · " + power;
        }

        /// <summary>A line for the blocks without a target; empty for the others (their watts are in the fields).</summary>
        private static string InfoLine(DraftBlock block)
        {
            switch (block.Type)
            {
                case WorkoutBlockType.FreeRide: return Loc.T("builder.watts.free");
                case WorkoutBlockType.MaxEffort: return Loc.T("builder.watts.max");
                default: return string.Empty;
            }
        }

        private static void DrawIcon(RectTransform icon, WorkoutBlockType type)
        {
            // A small silhouette of the block's shape: five columns.
            float[] shape;
            Color colour;
            switch (type)
            {
                case WorkoutBlockType.Warmup: shape = new[] { 0.25f, 0.4f, 0.55f, 0.7f, 0.85f }; colour = DemoHud.ZoneColours[1]; break;
                case WorkoutBlockType.Cooldown: shape = new[] { 0.85f, 0.7f, 0.55f, 0.4f, 0.25f }; colour = DemoHud.ZoneColours[1]; break;
                case WorkoutBlockType.Ramp: shape = new[] { 0.3f, 0.45f, 0.6f, 0.75f, 0.95f }; colour = DemoHud.ZoneColours[3]; break;
                case WorkoutBlockType.IntervalsT: shape = new[] { 0.9f, 0.4f, 0.9f, 0.4f, 0.9f }; colour = DemoHud.ZoneColours[4]; break;
                case WorkoutBlockType.FreeRide: shape = new[] { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f }; colour = new Color(1f, 1f, 1f, 0.4f); break;
                case WorkoutBlockType.MaxEffort: shape = new[] { 1f, 1f, 1f, 1f, 1f }; colour = new Color(0.66f, 0.33f, 0.97f); break;
                default: shape = new[] { 0.65f, 0.65f, 0.65f, 0.65f, 0.65f }; colour = DemoHud.ZoneColours[2]; break;
            }

            for (int i = 0; i < shape.Length; i++)
            {
                U.Bar(icon, "C" + i, colour, U.BottomLeft, new Vector2(i * 10f, 0f), new Vector2(9.4f, 30f * shape[i]));
            }
        }

        private static Button ClickTarget(Transform parent, string name, Vector2 position, Vector2 size)
        {
            RectTransform rect = U.Empty(parent, name, U.BottomLeft, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0f);
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            return button;
        }

        private static void Frame(Transform parent, float x, float y, float w, float h, Color colour, float t)
        {
            U.Bar(parent, "FrameB", colour, U.BottomLeft, new Vector2(x, y - 6f), new Vector2(w, t));
            U.Bar(parent, "FrameT", colour, U.BottomLeft, new Vector2(x, y - 6f + h - t), new Vector2(w, t));
            U.Bar(parent, "FrameL", colour, U.BottomLeft, new Vector2(x, y - 6f), new Vector2(t, h));
            U.Bar(parent, "FrameR", colour, U.BottomLeft, new Vector2(x + w - t, y - 6f), new Vector2(t, h));
        }

        private static void ShrinkLabels(params Button[] buttons)
        {
            foreach (Button button in buttons)
            {
                TMP_Text label = button.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    label.enableAutoSizing = true;
                    label.fontSizeMax = label.fontSize;
                    label.fontSizeMin = Mathf.Min(label.fontSize, UiType.Floor);
                }
            }
        }

        /// <summary>Anchors a rect across its parent's width: <paramref name="left"/> / <paramref name="right"/> insets, <paramref name="top"/> down from the top.</summary>
        private static void Stretch(RectTransform rect, float left, float top, float right, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.offsetMin = new Vector2(left, -top - height);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private float CanvasWidth()
        {
            return canvas != null ? ((RectTransform)canvas.transform).rect.width : 1920f;
        }

        private static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }
}
