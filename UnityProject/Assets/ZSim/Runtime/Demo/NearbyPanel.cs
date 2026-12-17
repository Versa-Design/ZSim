#nullable enable
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Profiles;
using ZSim.Core.Ride;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Riders nearby: on the right under the HUD buttons, the
    /// riders with the smallest gap to the player and the player's own row, ahead first. Rows per preset: Standard 7,
    /// Data-rich 10, a phone 3, none in Minimal; the panel only shows in a ride with NPC riders. A row shows the country
    /// chip, the name (a blue P for the pace partner), the gap (metres up to 99 m, then seconds at the player's speed) and
    /// the 3 s W/kg, with the drafting mark for a rider in the draft; the player's row is tinted red and shows the draft
    /// saving while drafting. Refreshed at 2 Hz from <see cref="RideEngine.FillNearbyRiders"/>; a row that changes place
    /// slides there in about 200 ms. Writes a text only when its value changes.
    /// </summary>
    public sealed class NearbyPanel : MonoBehaviour
    {
        // Size C: names, gaps and W/kg at the HUD list size (30) in 52 px rows, the panel 560 wide.
        public const float Width = 560f;
        public const float RowHeight = 52f;
        public const float HeaderHeight = 48f;

        /// <summary>The header of a pace-partner ride: the group line under the title.</summary>
        public const float PacerHeaderHeight = 80f;

        /// <summary>Within this distance of the pacer the rider is with the group, m.</summary>
        public const double WithGroupM = 10.0;
        /// <summary>Top of the right column (this panel, or the race or time-trial card above it): 14 px under the PAUSE, CAM and ? row.</summary>
        public const float Top = -82f;
        private const float RefreshS = 0.5f;
        private const float SlideTau = 0.06f;
        private const int MaxRows = 10;

        private static readonly Color ChipGrey = new Color(1f, 1f, 1f, 0.16f);
        private static readonly Color PacerBlue = new Color32(0x3B, 0x82, 0xF6, 0xFF);

        private readonly NearbyRider[][] buffers = { new NearbyRider[3], new NearbyRider[5], new NearbyRider[7], new NearbyRider[10] };
        private readonly RowView[] views = new RowView[MaxRows];
        private DemoRideController ride = null!;
        private DemoHud? hud;
        private Canvas? canvas;
        private RectTransform? panel;
        private float nextRefresh;
        private string youText = "You";
        private string draftFormat = "draft {0} %";
        private TMP_Text? groupLine;
        private RideNpc? pacer;
        private bool pacerLooked;
        private int shownGroup = int.MinValue;
        private float header = HeaderHeight;

        /// <summary>Rows on screen (tests and the layout check).</summary>
        public int Rows { get; private set; }

        /// <summary>True while the panel is on screen.</summary>
        public bool Shown => panel != null && panel.gameObject.activeSelf;

        /// <summary>The rows a preset shows: 0 in Minimal, 3 on a phone, 7 in Standard, 10 in Data-rich.</summary>
        public static int RowsFor(HudPreset preset, bool phone)
        {
            if (preset == HudPreset.Minimal)
            {
                return 0;
            }

            return phone ? 3 : preset == HudPreset.DataRich ? 10 : 7;
        }

        private sealed class RowView
        {
            public RectTransform Root = null!;
            public Image Tint = null!;
            public Image Tab = null!;
            public Image Chip = null!;
            public TMP_Text Country = null!;
            public TMP_Text Name = null!;
            public RectTransform Pacer = null!;
            public TMP_Text Gap = null!;
            public TMP_Text Wkg = null!;
            public RectTransform Draft = null!;
            public string? Id;
            public bool Used;
            public float Y;
            public float TargetY;
            public int ShownGap = int.MinValue;
            public int ShownWkg = int.MinValue;
        }

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            hud = FindFirstObjectByType<DemoHud>();
            youText = Loc.T("ride.nearby.you");
            draftFormat = Loc.T("ride.nearby.draft");
            Build();
            ride.Finished += Hide;
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.Finished -= Hide;
            }

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
            }
        }

        private void Hide()
        {
            canvas?.gameObject.SetActive(false);
            enabled = false;
        }

        private void Update()
        {
            RideEngine? engine = ride.Engine;
            if (engine == null || panel == null)
            {
                return;
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + RefreshS;
                Refresh(engine);
            }

            float k = Mathf.Clamp01(Time.unscaledDeltaTime / SlideTau);
            for (int i = 0; i < views.Length; i++)
            {
                RowView view = views[i];
                if (view.Used && Mathf.Abs(view.Y - view.TargetY) > 0.1f)
                {
                    view.Y += (view.TargetY - view.Y) * k;
                    view.Root.anchoredPosition = new Vector2(0f, view.Y);
                }
            }
        }

        private void Refresh(RideEngine engine)
        {
            HudPreset preset = hud != null ? hud.Preset : HudPresets.Current;
            int wanted = ride.IsSplit || engine.Npcs.Count == 0 ? 0 : RowsFor(preset, Application.isMobilePlatform);
            if (wanted == 0)
            {
                if (panel!.gameObject.activeSelf)
                {
                    panel.gameObject.SetActive(false);
                }

                Rows = 0;
                return;
            }

            // In a race the race card stands above the panel: five rows at most, so the panel stays clear of the gear tile.
            bool race = engine.Mode == RideMode.Race;
            if (race && wanted > 5)
            {
                wanted = 5;
            }

            // A time trial or a ride against a ghost has its card there too.
            bool card = !race && engine.TakesSplits;
            if (card && wanted > 5)
            {
                wanted = 5;
            }

            float top = race ? RaceHud.NearbyTop : card ? TimeTrialHud.NearbyTop : Top;
            if (panel!.anchoredPosition.y != top)
            {
                panel.anchoredPosition = new Vector2(panel.anchoredPosition.x, top);
            }

            NearbyRider[] rows = wanted == 3 ? buffers[0] : wanted == 5 ? buffers[1] : wanted == 7 ? buffers[2] : buffers[3];
            int count = engine.FillNearbyRiders(rows);
            ShowGroup(engine);
            panel!.sizeDelta = new Vector2(Width, header + (count * RowHeight) + 8f);
            if (!panel.gameObject.activeSelf)
            {
                panel.gameObject.SetActive(true);
            }

            // Riders who left the list give their row back; the others keep theirs and slide to their new place.
            for (int i = 0; i < views.Length; i++)
            {
                RowView view = views[i];
                if (view.Used && IndexOf(rows, count, view.Id) < 0)
                {
                    view.Used = false;
                    view.Id = null;
                    view.Root.gameObject.SetActive(false);
                }
            }

            for (int r = 0; r < count; r++)
            {
                NearbyRider row = rows[r];
                float y = -header - (r * RowHeight);
                RowView? view = ViewOf(row.Id);
                if (view == null)
                {
                    view = FreeView();
                    Assign(view, row);
                    view.Y = y;
                    view.Root.anchoredPosition = new Vector2(0f, y);
                }

                view.TargetY = y;
                ShowValues(view, row);
            }

            Rows = count;
        }

        /// <summary>
        /// A pace-partner ride shows the group line under the title: with the group (within 10 m of the pacer), the group
        /// so far ahead, or so far behind.
        /// </summary>
        private void ShowGroup(RideEngine engine)
        {
            if (!pacerLooked)
            {
                pacerLooked = true;
                foreach (RideNpc npc in engine.Npcs)
                {
                    if (npc.Personality.Role == ZSim.Core.Npc.NpcRole.Pacer)
                    {
                        pacer = npc;
                        break;
                    }
                }
            }

            header = pacer != null ? PacerHeaderHeight : HeaderHeight;
            if (groupLine == null)
            {
                return;
            }

            groupLine.gameObject.SetActive(pacer != null);
            if (pacer == null)
            {
                return;
            }

            double gap = pacer.RouteDistanceM - engine.Player.RouteDistanceM;
            int metres = (int)System.Math.Round(System.Math.Abs(gap));
            int key = System.Math.Abs(gap) <= WithGroupM ? 0 : gap > 0.0 ? 1_000_000 + metres : -1_000_000 - metres;
            if (key == shownGroup)
            {
                return;
            }

            shownGroup = key;
            groupLine.text = key == 0
                ? Loc.T("ride.pacer.with")
                : Loc.T(gap > 0.0 ? "ride.pacer.ahead" : "ride.pacer.behind", Riders.ShortDistance(System.Math.Abs(gap)));
        }

        private static int IndexOf(NearbyRider[] rows, int count, string? id)
        {
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(rows[i].Id, id) || rows[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        private RowView? ViewOf(string id)
        {
            for (int i = 0; i < views.Length; i++)
            {
                if (views[i].Used && views[i].Id == id)
                {
                    return views[i];
                }
            }

            return null;
        }

        private RowView FreeView()
        {
            for (int i = 0; i < views.Length; i++)
            {
                if (!views[i].Used)
                {
                    return views[i];
                }
            }

            return views[views.Length - 1];
        }

        private void Assign(RowView view, in NearbyRider row)
        {
            view.Used = true;
            view.Id = row.Id;
            view.ShownGap = int.MinValue;
            view.ShownWkg = int.MinValue;
            view.Tint.enabled = row.IsPlayer;
            view.Tab.enabled = row.IsPlayer;
            view.Chip.color = row.IsPlayer ? Color.white : ChipGrey;
            view.Country.text = row.Country;
            view.Name.text = row.IsPlayer ? youText : row.Name;
            view.Name.fontStyle = row.IsPlayer ? FontStyles.Bold : FontStyles.Normal;
            view.Pacer.gameObject.SetActive(row.IsPacer);
            view.Root.gameObject.SetActive(true);
        }

        private void ShowValues(RowView view, in NearbyRider row)
        {
            // One integer per shown text: the text is written only when it changes.
            int gapKey;
            if (row.IsPlayer)
            {
                int percent = Mathf.RoundToInt((float)row.DraftSaving * 100f);
                gapKey = row.IsDrafting ? 1_000_000 + percent : 0;
                if (gapKey != view.ShownGap)
                {
                    view.ShownGap = gapKey;
                    if (row.IsDrafting)
                    {
                        view.Gap.SetText(draftFormat, percent);
                    }
                    else
                    {
                        view.Gap.SetText(string.Empty);
                    }
                }
            }
            else
            {
                // Always the time gap: at your speed a few metres on a climb are more
                // seconds than on a descent, which says more than the distance.
                bool ahead = row.GapM >= 0.0;
                float seconds = (float)System.Math.Abs(row.GapS);
                bool tenths = seconds < 9.95f;
                gapKey = (ahead ? 1 : -1) * (3_000_000 + (tenths ? Mathf.RoundToInt(seconds * 10f) : 100_000 + Mathf.RoundToInt(seconds)));
                if (gapKey != view.ShownGap)
                {
                    view.ShownGap = gapKey;
                    HudText.Set(view.Gap, tenths ? (ahead ? "+{0:1} s" : "−{0:1} s") : (ahead ? "+{0:0} s" : "−{0:0} s"), seconds);
                }
            }

            int wkg = Mathf.RoundToInt((float)row.Wkg * 10f);
            if (wkg != view.ShownWkg)
            {
                view.ShownWkg = wkg;
                HudText.Set(view.Wkg, "{0:1}", wkg / 10f);
            }

            bool draftMark = row.IsDrafting;
            if (view.Draft.gameObject.activeSelf != draftMark)
            {
                view.Draft.gameObject.SetActive(draftMark);
            }
        }

        private void Build()
        {
            canvas = U.Canvas("NearbyPanel", -2);
            panel = U.Panel(canvas.transform, "RidersNearbyPanel", U.TopRight, new Vector2(-24f, Top), new Vector2(Width, HeaderHeight + (7 * RowHeight) + 8f));
            U.Text(panel, "Title", Loc.T("ride.nearby.title"), UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -10f), new Vector2(330f, 30f));
            U.Text(panel, "Unit", "W/kg", UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Right, U.TopRight, new Vector2(-40f, -10f), new Vector2(100f, 30f));
            groupLine = U.Text(panel, "Group", string.Empty, UiType.Notes, new Color32(0x6B, 0xA6, 0xFF, 0xFF), FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -42f), new Vector2(Width - 36f, 30f));
            DemoHud.ShrinkToFit(groupLine, UiType.Floor);
            groupLine.gameObject.SetActive(false);
            for (int i = 0; i < views.Length; i++)
            {
                views[i] = BuildRow(panel, i);
            }

            panel.gameObject.SetActive(false);
        }

        private static RowView BuildRow(RectTransform parent, int index)
        {
            var view = new RowView();
            RectTransform root = U.Empty(parent, "Row" + index, U.TopLeft, new Vector2(0f, -HeaderHeight - (index * RowHeight)), new Vector2(Width, RowHeight));
            view.Root = root;
            view.Tint = U.Bar(root, "Tint", new Color(1f, 1f, 1f, 0.08f), U.TopLeft, Vector2.zero, new Vector2(Width, RowHeight));
            view.Tab = U.Bar(root, "Tab", U.ZycleRed, U.TopLeft, Vector2.zero, new Vector2(4f, RowHeight));
            TMP_Text country = U.Chip(root, "Country", string.Empty, ChipGrey, U.TextDim, UiType.Notes, U.TopLeft, new Vector2(16f, -10f), new Vector2(54f, 32f));
            view.Country = country;
            view.Chip = country.transform.parent.GetComponent<Image>();
            view.Name = U.Text(root, "Name", string.Empty, UiType.List, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(80f, -5f), new Vector2(214f, 42f));
            DemoHud.ShrinkToFit(view.Name, UiType.Label);
            TMP_Text pacer = U.Chip(root, "Pacer", "P", PacerBlue, Color.white, UiType.Notes, U.TopLeft, new Vector2(298f, -12f), new Vector2(28f, 28f));
            view.Pacer = (RectTransform)pacer.transform.parent;
            view.Gap = U.Text(root, "Gap", string.Empty, UiType.List, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(330f, -5f), new Vector2(120f, 42f));
            DemoHud.ShrinkToFit(view.Gap, UiType.Label);
            view.Wkg = U.Text(root, "Wkg", string.Empty, UiType.List, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(454f, -5f), new Vector2(66f, 42f));

            // The drafting mark: three short lines, like wind behind a wheel.
            RectTransform draft = U.Empty(root, "Draft", U.TopLeft, new Vector2(528f, -19f), new Vector2(16f, 14f));
            U.Bar(draft, "L1", U.TextDim, U.TopLeft, new Vector2(0f, 0f), new Vector2(11f, 2f));
            U.Bar(draft, "L2", U.TextDim, U.TopLeft, new Vector2(0f, -6f), new Vector2(15f, 2f));
            U.Bar(draft, "L3", U.TextDim, U.TopLeft, new Vector2(0f, -12f), new Vector2(9f, 2f));
            view.Draft = draft;
            root.gameObject.SetActive(false);
            return view;
        }

        /// <summary>Refreshes at once with every row in its place, no slide (tests and the UI tour), outside the 2 Hz rhythm.</summary>
        public void RefreshNow()
        {
            nextRefresh = 0f;
            if (ride != null && ride.Engine != null && panel != null)
            {
                nextRefresh = Time.unscaledTime + RefreshS;
                Refresh(ride.Engine);
                for (int i = 0; i < views.Length; i++)
                {
                    RowView view = views[i];
                    view.Y = view.TargetY;
                    view.Root.anchoredPosition = new Vector2(0f, view.Y);
                }
            }
        }
    }
}
