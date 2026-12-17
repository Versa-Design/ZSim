#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ZSim.Core.Local;
using ZSim.Core.Profiles;
using ZSim.Core.Ride;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.World;

namespace ZSim.Unity.Split
{
    /// <summary>
    /// The reduced HUD of a split-screen ride, one per pane: the rider's tag and place with the gap to the
    /// leader (top left), the slope (top right) and a strip with power, cadence, gear and speed (bottom). With three
    /// riders the spare quarter shows the standings; when the ride ends a results card covers the screen. Built by
    /// code on its own canvas under the ride's pause menu; refreshed ten times a second without allocations.
    /// With boosts a second row under the tag shows the boost the rider holds and the one that
    /// runs with its countdown; in a race a chip over the strip counts down to the finish line and the clock shows
    /// the time left. Speeds and distances follow the active profile's units; the texts are fetched once at build.
    /// </summary>
    public sealed class SplitHud : MonoBehaviour
    {
        private const float RefreshIntervalS = 0.1f;
        private static readonly Vector2 BottomCentre = new Vector2(0.5f, 0f);

        private sealed class Pane
        {
            public TMP_Text Rank = null!;
            public Image LeadFrame = null!;
            public TMP_Text Gap = null!;
            public TMP_Text Grade = null!;
            public TMP_Text Power = null!;
            public TMP_Text Cadence = null!;
            public TMP_Text Gear = null!;
            public TMP_Text Speed = null!;
            public GameObject Finished = null!;
            public TMP_Text FinishedText = null!;
            public int ShownRank = -1;
            public bool ShownFinished;
            public int ShownGears = -1;

            // Boosts: null in a ride without them.
            public Image? ItemIcon;
            public TMP_Text ItemName = null!;
            public TMP_Text ItemHint = null!;
            public GameObject Active = null!;
            public Image ActiveIcon = null!;
            public TMP_Text ActiveLeft = null!;
            public Image ActiveBar = null!;
            public BoostKind ShownHeld = (BoostKind)(-1);
            public BoostKind ShownActive = BoostKind.None;
            public int ShownHint = -1;
            public int ShownPickups;
            public float FlashUntil;

            // Race: null in a ride without a goal.
            public GameObject? ToGo;
            public TMP_Text ToGoText = null!;
            public bool ShownToGo;
        }

        private const float ActiveBarWidth = 200f;
        private const float TagWidth = 340f;
        private const float TagHeight = 102f;
        private const float BoostHeight = 94f;
        private const float StripHeight = 100f;

        private readonly List<Pane> panes = new List<Pane>(LocalRide.MaxSeats);
        private readonly List<TMP_Text> boardRows = new List<TMP_Text>(LocalRide.MaxSeats);
        private readonly int[] order = new int[LocalRide.MaxSeats];
        private DemoRideController? ride;
        private TMP_Text? clock;
        private TMP_Text? boardClock;
        private GameObject? results;
        private float nextRefresh;

        // Texts in the app language and the active rider's units, fetched once at build: the refresh only formats numbers.
        private readonly string[] places = new string[LocalRide.MaxSeats];
        private readonly string[] boardDistance = new string[LocalRide.MaxSeats];
        private readonly string[] boardGap = new string[LocalRide.MaxSeats];
        private UnitSystem units;
        private string noBikeData = string.Empty;
        private string leading = string.Empty;
        private string gapNear = string.Empty;
        private string gapFar = string.Empty;
        private string toGoFar = string.Empty;
        private string toGoNear = string.Empty;
        private string clockEnds = string.Empty;
        private string clockLeft = string.Empty;

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            if (ride == null || !ride.IsSplit)
            {
                enabled = false;
                return;
            }

            Build(ride);
            Refresh();
        }

        private void Update()
        {
            if (ride == null || Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshIntervalS;
            Refresh();
            if (results == null && ride.State == RideState.Finished && ride.Result != null)
            {
                ShowResults(ride);
            }
        }

        private void Build(DemoRideController controller)
        {
            IReadOnlyList<SplitRider> riders = controller.SplitRiders;
            LoadTexts(riders);
            Canvas canvas = UiRuntime.Canvas("SplitHud", -1);
            canvas.transform.SetParent(transform, false);
            int count = riders.Count;
            bool boosts = controller.Engine != null && controller.Engine.BoostsEnabled;
            bool race = controller.Engine != null && controller.Engine.RaceGoal.Kind != RaceGoalKind.None;
            for (int i = 0; i < count; i++)
            {
                panes.Add(BuildPane(canvas.transform, SplitLayout.Pane(i, count), riders[i], boosts, race));
            }

            // Dividers between the panes.
            var divider = new Color(0.02f, 0.02f, 0.03f, 1f);
            Stretch(UiRuntime.Bar(canvas.transform, "DividerV", divider, UiRuntime.Middle, Vector2.zero, Vector2.zero).rectTransform, 0.5f, 0f, 0.5f, 1f, 4f, 0f);
            if (count > 2)
            {
                Stretch(UiRuntime.Bar(canvas.transform, "DividerH", divider, UiRuntime.Middle, Vector2.zero, Vector2.zero).rectTransform, 0f, 0.5f, 1f, 0.5f, 0f, 4f);
            }

            if (SplitLayout.SparePane(count, out PaneRect spare))
            {
                BuildBoard(canvas.transform, spare, controller, count);
            }
            else
            {
                // Wider in a race: "12:34 left", "ends in 1:45".
                float width = race ? 240f : 156f;
                RectTransform chip = UiRuntime.Panel(canvas.transform, "Clock", BottomCentre, new Vector2(0f, 16f), new Vector2(width, 50f));
                clock = UiRuntime.Text(chip, "Time", "0:00", UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.Middle, Vector2.zero, new Vector2(width - 12f, 50f));
                DemoHud.ShrinkToFit(clock, UiType.Floor);
            }
        }

        /// <summary>The labels and number formats of the panes and the board, in the app language and the active rider's units.</summary>
        private void LoadTexts(IReadOnlyList<SplitRider> riders)
        {
            units = Riders.Units;
            bool imperial = units == UnitSystem.Imperial;
            for (int i = 0; i < places.Length; i++)
            {
                places[i] = Loc.T("split.place." + (i + 1));
            }

            // TextMeshPro SetText formats: {0:1} is one decimal, {1:00} two digits.
            string distanceUnit = Units.DistanceUnit(units);
            string heightUnit = Units.HeightUnit(units);
            for (int i = 0; i < riders.Count && i < boardDistance.Length; i++)
            {
                boardDistance[i] = "{0}   " + riders[i].Seat.Label + "   {1:2} " + distanceUnit;
                boardGap[i] = "{0}   " + riders[i].Seat.Label + "   +{1:0} " + heightUnit;
            }

            noBikeData = Loc.T("split.nodata");
            leading = Loc.T("split.leading");
            gapNear = "+{0:0} " + heightUnit;
            gapFar = imperial ? "+{0:2} mi" : "+{0:1} km";
            toGoFar = Loc.T(imperial ? "split.togo.mi" : "split.togo.km");
            toGoNear = Loc.T(imperial ? "split.finish.ft" : "split.finish.m");
            clockEnds = Loc.T("split.clock.ends");
            clockLeft = Loc.T("split.clock.left");
        }

        private Pane BuildPane(Transform canvas, PaneRect rect, SplitRider rider, bool boosts, bool race)
        {
            RectTransform root = Region(canvas, "Pane " + rider.Seat.Name, rect);
            var pane = new Pane();

            RectTransform tag = UiRuntime.Panel(root, "Tag", UiRuntime.TopLeft, new Vector2(16f, -16f), new Vector2(TagWidth, TagHeight));
            Color tagText = Luma(rider.Seat.Colour) > 0.6f ? UiRuntime.Ink : Color.white;
            UiRuntime.Chip(tag, "Seat", rider.Seat.Label, rider.Seat.Colour, tagText, UiType.Secondary, UiRuntime.TopLeft, new Vector2(14f, -17f), new Vector2(76f, 68f));
            pane.Rank = UiRuntime.Text(tag, "Rank", places[0], UiType.AtLeast(UiType.Secondary, 46f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(106f, -4f), new Vector2(TagWidth - 116f, 56f));
            pane.LeadFrame = LeadFrame(tag);
            pane.Gap = UiRuntime.Text(tag, "Gap", string.Empty, UiType.Notes, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(108f, -60f), new Vector2(TagWidth - 118f, 32f));
            DemoHud.ShrinkToFit(pane.Gap, UiType.Floor);

            // The slope sits beside the tag: the top-right corner of the screen belongs to the ride's pause and help buttons.
            RectTransform slope = UiRuntime.Panel(root, "Slope", UiRuntime.TopLeft, new Vector2(32f + TagWidth, -16f), new Vector2(228f, TagHeight));
            pane.Grade = UiRuntime.Text(slope, "Grade", "0.0", UiType.Primary, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, UiRuntime.TopRight, new Vector2(-58f, -12f), new Vector2(156f, 78f));
            DemoHud.ShrinkToFit(pane.Grade, 40f);
            UiRuntime.Text(slope, "Unit", "%", UiType.Secondary, UiRuntime.TextDim, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopRight, new Vector2(-14f, -38f), new Vector2(40f, 44f));

            RectTransform strip = UiRuntime.Panel(root, "Strip", BottomCentre, new Vector2(0f, 16f), new Vector2(640f, StripHeight));
            pane.Power = Cell(strip, "Power", "W", 0);
            pane.Cadence = Cell(strip, "Cadence", "rpm", 1);
            pane.Gear = Cell(strip, "Gear", Loc.T("split.unit.gear"), 2);
            pane.Speed = Cell(strip, "Speed", Units.SpeedUnit(units), 3);

            // With the boost row under the tag the banner sits in the middle of the pane, clear of it in a quarter pane.
            RectTransform finished = UiRuntime.Panel(root, "Finished", UiRuntime.Middle, new Vector2(0f, boosts ? 0f : 60f), new Vector2(420f, 84f));
            pane.FinishedText = UiRuntime.Text(finished, "Text", Loc.T("split.finished"), 34f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.Middle, Vector2.zero, new Vector2(420f, 84f));
            pane.Finished = finished.gameObject;
            pane.Finished.SetActive(false);

            if (boosts)
            {
                // Under the tag: the boost in the slot; under the slope: the boost that runs, with its seconds.
                RectTransform item = UiRuntime.Panel(root, "Boost", UiRuntime.TopLeft, new Vector2(16f, -28f - TagHeight), new Vector2(TagWidth, BoostHeight));
                pane.ItemIcon = Icon(item, "Icon", new Vector2(14f, -17f), 60f);
                pane.ItemName = UiRuntime.Text(item, "Name", string.Empty, UiType.Notes, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(88f, -10f), new Vector2(TagWidth - 98f, 32f));
                // The longest name ("TURBO") shrinks to fit instead of being cut.
                DemoHud.ShrinkToFit(pane.ItemName, UiType.Floor);
                pane.ItemHint = UiRuntime.Text(item, "Hint", string.Empty, UiType.Notes, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(88f, -50f), new Vector2(TagWidth - 98f, 32f));
                DemoHud.ShrinkToFit(pane.ItemHint, UiType.Floor);

                RectTransform active = UiRuntime.Panel(root, "Running", UiRuntime.TopLeft, new Vector2(32f + TagWidth, -28f - TagHeight), new Vector2(228f, BoostHeight));
                pane.ActiveIcon = Icon(active, "Icon", new Vector2(14f, -14f), 52f);
                pane.ActiveLeft = UiRuntime.Text(active, "Left", "0.0", UiType.AtLeast(UiType.Secondary, 40f), Color.white, FontStyles.Bold, TextAlignmentOptions.Right, UiRuntime.TopRight, new Vector2(-44f, -10f), new Vector2(120f, 52f));
                UiRuntime.Text(active, "Unit", "s", UiType.Notes, UiRuntime.TextDim, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopRight, new Vector2(-14f, -28f), new Vector2(28f, 32f));
                pane.ActiveBar = UiRuntime.Bar(active, "Bar", Color.white, UiRuntime.BottomLeft, new Vector2(14f, 8f), new Vector2(ActiveBarWidth, 6f));
                pane.Active = active.gameObject;
                pane.Active.SetActive(false);
            }

            if (race)
            {
                RectTransform toGo = UiRuntime.Panel(root, "ToGo", BottomCentre, new Vector2(0f, 40f + StripHeight), new Vector2(310f, 54f));
                pane.ToGoText = UiRuntime.Text(toGo, "Text", string.Empty, UiType.List, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.Middle, Vector2.zero, new Vector2(294f, 54f));
                DemoHud.ShrinkToFit(pane.ToGoText, UiType.Floor);
                pane.ToGo = toGo.gameObject;
                pane.ToGo.SetActive(false);
            }

            return pane;
        }

        private static Image Icon(RectTransform parent, string name, Vector2 position, float size)
        {
            Image image = UiRuntime.Bar(parent, name, Color.white, UiRuntime.TopLeft, position, new Vector2(size, size));
            image.preserveAspect = true;
            image.enabled = false;
            return image;
        }

        /// <summary>The boost row of a pane: what the rider holds and how to use it, and the running boost with its seconds and bar.</summary>
        private void RefreshBoost(Pane pane, SplitRider rider, int seat, RideEngine engine)
        {
            if (pane.ItemIcon == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            RideBoostState boost = rider.Boost;
            if (boost.Held != pane.ShownHeld)
            {
                pane.ShownHeld = boost.Held;
                pane.ItemIcon.sprite = BoostIcons.Icon(boost.Held);
                pane.ItemIcon.enabled = boost.Held != BoostKind.None;
                pane.ItemName.text = boost.Held == BoostKind.None ? Loc.T("split.boost.none") : BoostIcons.Name(boost.Held);
            }

            if (boost.Pickups != pane.ShownPickups)
            {
                pane.ShownPickups = boost.Pickups;
                pane.FlashUntil = now + 1.6f;
            }

            pane.ItemName.color = now < pane.FlashUntil ? BoostGates.Colour : (boost.Held == BoostKind.None ? UiRuntime.TextFaint : Color.white);
            int hint = boost.Held == BoostKind.None ? (rider.Seat.AutoBoost ? 4 : 0) : now < rider.RefusedUntil ? 2 : rider.Bike.HasBoostButton ? 3 : 1;
            if (hint != pane.ShownHint)
            {
                pane.ShownHint = hint;
                pane.ItemHint.color = hint == 2 ? UiRuntime.Warn : UiRuntime.TextDim;
                pane.ItemHint.text = hint == 0 ? Loc.T("split.hint.flags")
                    : hint == 4 ? Loc.T("split.hint.auto")
                    : hint == 2 ? Loc.T("split.hint.descent")
                    : hint == 3 ? Loc.T("split.hint.shifter")
                    : Loc.T("split.hint.key", seat + 1);
            }

            BoostKind active = BoostIcons.Primary(boost);
            if (active != pane.ShownActive)
            {
                pane.ShownActive = active;
                pane.Active.SetActive(active != BoostKind.None);
                if (active != BoostKind.None)
                {
                    pane.ActiveIcon.sprite = BoostIcons.Icon(active);
                    pane.ActiveIcon.enabled = true;
                    pane.ActiveBar.color = BoostIcons.Colour(active);
                }
            }

            if (active != BoostKind.None)
            {
                float left = (float)boost.LeftS(active);
                double duration = engine.BoostConfig != null ? engine.BoostConfig.DurationS(active) : 0.0;
                HudText.Set(pane.ActiveLeft, "{0:1}", left);
                pane.ActiveBar.rectTransform.sizeDelta = new Vector2(duration > 0.0 ? ActiveBarWidth * Mathf.Clamp01(left / (float)duration) : 0f, 6f);
            }
        }

        /// <summary>The chip over the strip in a race: how far to the line, once there is one.</summary>
        private void RefreshToGo(Pane pane, SplitRider rider)
        {
            if (pane.ToGo == null)
            {
                return;
            }

            bool show = !double.IsNaN(rider.ToFinishM) && !rider.HasFinished;
            if (show != pane.ShownToGo)
            {
                pane.ShownToGo = show;
                pane.ToGo.SetActive(show);
            }

            if (!show)
            {
                return;
            }

            if (rider.ToFinishM >= (units == UnitSystem.Imperial ? Units.MetresPerMile : 1000.0))
            {
                HudText.Set(pane.ToGoText, toGoFar, (float)Units.Distance(rider.ToFinishM, units));
            }
            else
            {
                pane.ToGoText.SetText(toGoNear, (float)Units.Height(rider.ToFinishM, units));
            }
        }

        /// <summary>The shared clock: the ride time, or in a time race the time left, or the cut-off once somebody has finished.</summary>
        private void RefreshClock(TMP_Text time, DemoRideController controller, RideEngine? engine)
        {
            double cutOff = engine != null ? engine.RaceCutOffLeftS : double.NaN;
            double left = engine != null ? engine.RaceTimeLeftS : double.NaN;
            if (!double.IsNaN(cutOff))
            {
                int seconds = Mathf.CeilToInt((float)cutOff);
                time.color = UiRuntime.Warn;
                time.SetText(clockEnds, seconds / 60, seconds % 60);
            }
            else if (!double.IsNaN(left) && left > 0.0)
            {
                int seconds = Mathf.CeilToInt((float)left);
                time.color = Color.white;
                time.SetText(clockLeft, seconds / 60, seconds % 60);
            }
            else
            {
                int seconds = Mathf.FloorToInt(controller.ElapsedS);
                time.color = Color.white;
                time.SetText("{0}:{1:00}", seconds / 60, seconds % 60);
            }
        }

        /// <summary>One value of the bottom strip with its unit under it.</summary>
        /// <summary>
        /// The strip drops its gear cell for a bike that does not report its gear (a ZBike 2.0 without the Zycle protocol); speed
        /// moves into its place and the strip narrows.
        /// </summary>
        private static void ShowGearCell(Pane pane, bool show)
        {
            int state = show ? 1 : 0;
            if (pane.ShownGears == state)
            {
                return;
            }

            pane.ShownGears = state;
            var strip = (RectTransform)pane.Gear.transform.parent;
            pane.Gear.gameObject.SetActive(show);
            strip.Find("Gear unit")?.gameObject.SetActive(show);
            float speedX = (show ? 3 : 2) * CellWidth;
            foreach (Transform? cell in new[] { pane.Speed.transform, strip.Find("Speed unit") })
            {
                if (cell is RectTransform rect)
                {
                    rect.anchoredPosition = new Vector2(speedX, rect.anchoredPosition.y);
                }
            }

            strip.sizeDelta = new Vector2((show ? 4 : 3) * CellWidth, strip.sizeDelta.y);
        }

        private const float CellWidth = 160f;

        private static TMP_Text Cell(RectTransform strip, string name, string unit, int index)
        {
            const float width = CellWidth;
            float x = index * width;
            TMP_Text value = UiRuntime.Text(strip, name, "0", UiType.AtLeast(UiType.Secondary, 40f), Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.TopLeft, new Vector2(x, -6f), new Vector2(width, 50f));
            TMP_Text unitText = UiRuntime.Text(strip, name + " unit", unit, UiType.Notes, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, UiRuntime.TopLeft, new Vector2(x, -58f), new Vector2(width, 32f));
            DemoHud.ShrinkToFit(unitText, UiType.Floor);
            return value;
        }

        private void BuildBoard(Transform canvas, PaneRect rect, DemoRideController controller, int count)
        {
            RectTransform root = Region(canvas, "Board", rect);
            RectTransform panel = UiRuntime.Panel(root, "Standings", UiRuntime.Middle, Vector2.zero, new Vector2(560f, 380f));
            UiRuntime.Text(panel, "Title", Loc.T("split.standings"), UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(32f, -22f), new Vector2(300f, 44f));
            boardClock = UiRuntime.Text(panel, "Time", "0:00", UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, UiRuntime.TopRight, new Vector2(-32f, -22f), new Vector2(200f, 44f));
            string route = controller.Track != null ? Loc.Text(controller.Track.Name) : string.Empty;
            TMP_Text routeText = UiRuntime.Text(panel, "Route", route, UiType.Notes, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(32f, -68f), new Vector2(496f, 32f));
            routeText.overflowMode = TextOverflowModes.Ellipsis;
            for (int i = 0; i < count; i++)
            {
                boardRows.Add(UiRuntime.Text(panel, "Row " + (i + 1), string.Empty, 34f, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(32f, -124f - (i * 68f)), new Vector2(496f, 52f)));
            }
        }

        private void Refresh()
        {
            if (ride == null)
            {
                return;
            }

            IReadOnlyList<SplitRider> riders = ride.SplitRiders;
            for (int i = 0; i < panes.Count && i < riders.Count; i++)
            {
                Pane pane = panes[i];
                SplitRider rider = riders[i];
                RidePlayerState state = rider.State;
                if (rider.Rank != pane.ShownRank)
                {
                    pane.ShownRank = rider.Rank;
                    pane.Rank.text = places[Mathf.Clamp(rider.Rank - 1, 0, places.Length - 1)];
                    pane.LeadFrame.enabled = rider.Rank == 1 && riders.Count > 1;
                }

                if (state.NoPowerData && !rider.Bike.IsSimulated && ride.State == RideState.Riding)
                {
                    pane.Gap.color = UiRuntime.Warn;
                    pane.Gap.SetText(noBikeData);
                }
                else
                {
                    pane.Gap.color = UiRuntime.TextDim;
                    SetGap(pane.Gap, rider.GapToLeaderM);
                }

                float grade = (float)state.GradePercent;
                HudText.Set(pane.Grade, "{0:1}", Mathf.Abs(grade) < 0.05f ? 0f : grade);
                pane.Grade.color = Mathf.Abs(grade) <= 1f ? Color.white : DemoHud.BandColour(grade);
                pane.Power.SetText("{0}", Mathf.RoundToInt((float)state.PowerW));
                pane.Cadence.SetText("{0}", Mathf.RoundToInt((float)state.CadenceRpm));
                ShowGearCell(pane, rider.Bike.HasGears);
                if (state.GearIndex >= 0)
                {
                    pane.Gear.SetText("{0}", state.GearIndex + 1);
                }
                else
                {
                    pane.Gear.SetText("-");
                }

                HudText.Set(pane.Speed, "{0:1}", (float)Units.Speed(state.SpeedMps, units));
                if (rider.HasFinished != pane.ShownFinished)
                {
                    pane.ShownFinished = rider.HasFinished;
                    pane.Finished.SetActive(rider.HasFinished);
                    pane.FinishedText.text = Loc.T("split.finished.time", UiRuntime.Clock(rider.FinishTimeS));
                }

                if (ride.Engine != null)
                {
                    RefreshBoost(pane, rider, i, ride.Engine);
                }

                RefreshToGo(pane, rider);
            }

            TMP_Text? time = clock != null ? clock : boardClock;
            if (time != null)
            {
                RefreshClock(time, ride, ride.Engine);
            }

            if (boardRows.Count > 0)
            {
                Sort(riders);
                for (int row = 0; row < boardRows.Count && row < riders.Count; row++)
                {
                    int index = order[row];
                    SplitRider rider = riders[index];
                    boardRows[row].color = rider.Seat.Colour;
                    if (rider.GapToLeaderM < 0.5)
                    {
                        HudText.Set(boardRows[row], boardDistance[index], row + 1, (float)Units.Distance(rider.State.DistanceM, units));
                    }
                    else
                    {
                        boardRows[row].SetText(boardGap[index], row + 1, (float)Units.Height(rider.GapToLeaderM, units));
                    }
                }
            }
        }

        /// <summary>The gap to the leader: metres up to 1 km, feet up to 1000 ft in imperial units.</summary>
        private void SetGap(TMP_Text text, double gapM)
        {
            if (gapM < 0.5)
            {
                text.SetText(leading);
            }
            else if (gapM < (units == UnitSystem.Imperial ? 1000.0 * Units.MetresPerFoot : 1000.0))
            {
                text.SetText(gapNear, (float)Units.Height(gapM, units));
            }
            else
            {
                HudText.Set(text, gapFar, (float)Units.Distance(gapM, units));
            }
        }

        /// <summary>Rider indices by place into <see cref="order"/> (at most four: a plain insertion sort).</summary>
        private void Sort(IReadOnlyList<SplitRider> riders)
        {
            for (int i = 0; i < riders.Count; i++)
            {
                order[i] = i;
            }

            for (int i = 1; i < riders.Count; i++)
            {
                int current = order[i];
                int j = i - 1;
                while (j >= 0 && riders[order[j]].Rank > riders[current].Rank)
                {
                    order[j + 1] = order[j];
                    j--;
                }

                order[j + 1] = current;
            }
        }

        /// <summary>The results card when the ride is over: places with finish times (or the distance ridden) and the way out.</summary>
        private void ShowResults(DemoRideController controller)
        {
            IReadOnlyList<SplitRider> riders = controller.SplitRiders;
            Canvas canvas = UiRuntime.Canvas("SplitResults", 40);
            canvas.transform.SetParent(transform, false);
            results = canvas.gameObject;
            Image shade = UiRuntime.Bar(canvas.transform, "Shade", new Color(0f, 0f, 0f, 0.6f), UiRuntime.Middle, Vector2.zero, Vector2.zero);
            Stretch(shade.rectTransform, 0f, 0f, 1f, 1f, 0f, 0f);
            shade.raycastTarget = true;
            float height = 250f + (riders.Count * 64f);
            RectTransform panel = UiRuntime.Panel(canvas.transform, "Results", UiRuntime.Middle, Vector2.zero, new Vector2(680f, height));
            UiRuntime.Text(panel, "Title", Loc.T("split.results"), 40f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.TopCentre, new Vector2(0f, -26f), new Vector2(620f, 50f));
            string route = controller.Track != null ? Loc.Text(controller.Track.Name) : string.Empty;
            bool cutOff = controller.Engine != null && controller.Engine.FinishReason == RideFinishReason.CutOff;
            UiRuntime.Text(panel, "Route", route + " · " + UiRuntime.Clock(controller.ElapsedS) + (cutOff ? " · " + Loc.T("split.results.cutoff") : string.Empty), UiType.Notes, UiRuntime.TextDim, FontStyles.Normal,
                TextAlignmentOptions.Center, UiRuntime.TopCentre, new Vector2(0f, -78f), new Vector2(620f, 32f));
            Sort(riders);
            for (int row = 0; row < riders.Count; row++)
            {
                SplitRider rider = riders[order[row]];
                string detail = rider.HasFinished
                    ? UiRuntime.Clock(rider.FinishTimeS)
                    : Units.Distance(rider.State.DistanceM, units).ToString("0.00") + " " + Units.DistanceUnit(units);
                float y = -130f - (row * 64f);
                UiRuntime.Text(panel, "Place " + (row + 1), places[row], 34f, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(60f, y), new Vector2(120f, 50f));
                UiRuntime.Text(panel, "Name " + (row + 1), rider.Seat.Label, 34f, rider.Seat.Colour, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(200f, y), new Vector2(160f, 50f));
                UiRuntime.Text(panel, "Detail " + (row + 1), detail, 34f, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, UiRuntime.TopRight, new Vector2(-60f, y), new Vector2(260f, 50f));
            }

            Button exit = UiRuntime.Cta(panel, "Exit", Loc.T("split.results.back"), BottomCentre, new Vector2(0f, 30f), new Vector2(320f, 60f), 22f);
            exit.onClick.AddListener(AppFlow.LoadHome);
            EventSystem.current?.SetSelectedGameObject(exit.gameObject);
        }

        /// <summary>A rect covering a pane of the screen, whatever the screen's shape.</summary>
        /// <summary>A 3 px red frame over a pane's tag, shown while that rider leads: red marks the leader, not a seat.</summary>
        private static Image LeadFrame(RectTransform tag)
        {
            var go = new GameObject("LeadFrame", typeof(RectTransform));
            go.transform.SetParent(tag, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image frame = go.AddComponent<Image>();
            frame.sprite = UiRuntime.Outline;
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = 2f / 3f;
            frame.color = UiRuntime.ZycleRed;
            frame.raycastTarget = false;
            frame.enabled = false;
            return frame;
        }

        private static RectTransform Region(Transform parent, string name, PaneRect rect)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var region = (RectTransform)go.transform;
            region.anchorMin = new Vector2((float)rect.X, (float)rect.Y);
            region.anchorMax = new Vector2((float)(rect.X + rect.Width), (float)(rect.Y + rect.Height));
            region.offsetMin = Vector2.zero;
            region.offsetMax = Vector2.zero;
            return region;
        }

        private static void Stretch(RectTransform rect, float minX, float minY, float maxX, float maxY, float width, float height)
        {
            rect.anchorMin = new Vector2(minX, minY);
            rect.anchorMax = new Vector2(maxX, maxY);
            rect.pivot = UiRuntime.Middle;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, height);
        }

        private static float Luma(Color colour)
        {
            return colour.r * 0.3f + colour.g * 0.55f + colour.b * 0.15f;
        }
    }
}
