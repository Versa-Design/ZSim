#nullable enable
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// A race's own HUD: the start pen (the field waits; 3-2-1-GO once the rider
    /// pedals) and the race card top right under the buttons: position of the field, distance to go, the riders just ahead
    /// and behind with their gaps, the sprint and KOM jersey holders. Riders nearby moves under the card. Polls the engine
    /// at 4 Hz and writes a text only when it changes.
    /// </summary>
    public sealed class RaceHud : MonoBehaviour
    {
        public const float CardWidth = 560f;
        public const float CardHeight = 236f;
        private const float RefreshS = 0.25f;

        private static readonly Color SprintGreen = new Color32(0x22, 0xC5, 0x5E, 0xFF);
        private static readonly Color KomRed = new Color32(0xE1, 0x1D, 0x2E, 0xFF);

        private DemoRideController ride = null!;
        private Canvas? canvas;
        private RectTransform? card;
        private TMP_Text? position;
        private TMP_Text? field;
        private TMP_Text? toGo;
        private TMP_Text? aheadName;
        private TMP_Text? aheadGap;
        private TMP_Text? behindName;
        private TMP_Text? behindGap;
        private TMP_Text? sprintName;
        private TMP_Text? sprintPoints;
        private TMP_Text? komName;
        private TMP_Text? komPoints;
        private RectTransform? pen;
        private TMP_Text? penCount;
        private TMP_Text? penTitle;
        private TMP_Text? penHint;
        private float nextRefresh;
        private int shownPosition = -1;
        private int shownToGo = -1;
        private int shownAhead = int.MinValue;
        private int shownBehind = int.MinValue;
        private string shownCount = string.Empty;
        private string youText = "You";
        private string aheadText = "Ahead";
        private string behindText = "Behind";

        /// <summary>Where riders nearby starts in a race: under the race card.</summary>
        public static float NearbyTop => NearbyPanel.Top - CardHeight - 12f;

        /// <summary>True while the start pen overlay shows (tests and the UI tour).</summary>
        public bool PenShown => pen != null && pen.gameObject.activeSelf;

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            if (ride.Engine == null || ride.Engine.Mode != RideMode.Race)
            {
                enabled = false;
                return;
            }

            youText = Loc.T("ride.nearby.you");
            aheadText = Loc.T("race.card.ahead");
            behindText = Loc.T("race.card.behind");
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
            if (engine == null)
            {
                return;
            }

            UpdatePen(engine);
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + RefreshS;
                RefreshCard(engine);
            }
        }

        /// <summary>The pen: the field waits for the rider, then 3-2-1 and GO for a second after the start.</summary>
        private void UpdatePen(RideEngine engine)
        {
            string count;
            bool waiting = engine.State == RideState.WaitingForRider;
            if (waiting)
            {
                count = string.Empty;
            }
            else if (engine.State == RideState.Countdown)
            {
                count = Mathf.CeilToInt((float)engine.CountdownRemainingS).ToString();
            }
            else if (engine.State == RideState.Riding && engine.ElapsedS < 1.2)
            {
                count = Loc.T("race.pen.go");
            }
            else
            {
                if (pen != null && pen.gameObject.activeSelf)
                {
                    pen.gameObject.SetActive(false);
                }

                return;
            }

            if (pen != null && !pen.gameObject.activeSelf)
            {
                pen.gameObject.SetActive(true);
            }

            if (count != shownCount)
            {
                shownCount = count;
                penCount?.SetText(count);
            }

            penHint?.gameObject.SetActive(waiting);
        }

        private void RefreshCard(RideEngine engine)
        {
            int place = engine.RacePosition;
            if (place != shownPosition)
            {
                shownPosition = place;
                position?.SetText("{0}", place);
                field?.SetText("/ {0}", engine.RaceRiders);
            }

            int toGoM = Mathf.RoundToInt((float)engine.RaceToGoM);
            if (toGoM != shownToGo)
            {
                shownToGo = toGoM;
                toGo?.SetText(Riders.Distance(toGoM, "0.00"));
            }

            shownAhead = ShowRival(engine, true, aheadName, aheadGap, aheadText, shownAhead);
            shownBehind = ShowRival(engine, false, behindName, behindGap, behindText, shownBehind);
            ShowJersey(engine, SegmentType.Sprint, sprintName, sprintPoints);
            ShowJersey(engine, SegmentType.Kom, komName, komPoints);
        }

        private static int ShowRival(RideEngine engine, bool ahead, TMP_Text? name, TMP_Text? gap, string label, int shown)
        {
            if (name == null || gap == null)
            {
                return shown;
            }

            if (!engine.TryGetRaceRival(ahead, out RaceRival rival))
            {
                if (shown != int.MaxValue)
                {
                    name.text = label + " · —";
                    gap.SetText(string.Empty);
                }

                return int.MaxValue;
            }

            float seconds = Mathf.Abs((float)rival.GapS);
            int key = (Mathf.RoundToInt(seconds * 10f) * 2) + (ahead ? 1 : 0) + (rival.Name.GetHashCode() & 0x7F00);
            if (key == shown)
            {
                return shown;
            }

            name.text = label + " · " + rival.Name;
            string sign = ahead ? "+" : "−";
            HudText.Set(gap, seconds < 9.95f ? sign + "{0:1} s" : sign + "{0:0} s", seconds);
            return key;
        }

        private void ShowJersey(RideEngine engine, SegmentType type, TMP_Text? name, TMP_Text? points)
        {
            if (name == null || points == null)
            {
                return;
            }

            if (!engine.TryGetJersey(type, out RaceJersey jersey))
            {
                if (name.text != "—")
                {
                    name.text = "—";
                    points.SetText(string.Empty);
                }

                return;
            }

            string who = jersey.IsPlayer ? youText : jersey.Name;
            if (name.text != who)
            {
                name.text = who;
                name.fontStyle = jersey.IsPlayer ? FontStyles.Bold : FontStyles.Normal;
            }

            points.SetText("{0} pts", jersey.Points);
        }

        private void Build()
        {
            canvas = U.Canvas("RaceHud", -2);
            Transform root = canvas.transform;
            card = U.Panel(root, "RaceCard", U.TopRight, new Vector2(-24f, NearbyPanel.Top), new Vector2(CardWidth, CardHeight));
            position = U.Text(card, "Position", "-", UiType.Primary, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -6f), new Vector2(140f, 78f));
            DemoHud.ShrinkToFit(position, 36f);
            field = U.Text(card, "Field", string.Empty, UiType.Secondary, U.TextDim, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(164f, -38f), new Vector2(110f, 40f));
            DemoHud.ShrinkToFit(field, 16f);
            toGo = U.Text(card, "ToGo", string.Empty, UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, U.TopRight, new Vector2(-18f, -12f), new Vector2(240f, 40f));
            DemoHud.ShrinkToFit(toGo, 18f);
            U.Text(card, "ToGoLabel", Loc.T("race.card.to_go"), UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Right, U.TopRight, new Vector2(-18f, -54f), new Vector2(240f, 28f));
            aheadName = U.Text(card, "AheadName", string.Empty, UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -96f), new Vector2(390f, 30f));
            DemoHud.ShrinkToFit(aheadName, UiType.Floor);
            aheadGap = U.Text(card, "AheadGap", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-18f, -96f), new Vector2(120f, 30f));
            behindName = U.Text(card, "BehindName", string.Empty, UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -128f), new Vector2(390f, 30f));
            DemoHud.ShrinkToFit(behindName, UiType.Floor);
            behindGap = U.Text(card, "BehindGap", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-18f, -128f), new Vector2(120f, 30f));
            BuildJersey(card, "Sprint", Loc.T("race.card.sprint"), SprintGreen, -164f, out sprintName, out sprintPoints);
            BuildJersey(card, "Kom", Loc.T("race.card.kom"), KomRed, -198f, out komName, out komPoints);

            // The start pen: a glass card in the middle with the count, the race and, while the field waits, what to do.
            pen = U.Panel(root, "RacePen", U.Middle, new Vector2(0f, 60f), new Vector2(860f, 300f));
            penCount = U.Text(pen, "Count", string.Empty, 150f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -10f), new Vector2(820f, 170f));
            penTitle = U.Text(pen, "Title", PenTitle(), UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -186f), new Vector2(820f, 44f));
            DemoHud.ShrinkToFit(penTitle, UiType.Floor);
            penHint = U.Text(pen, "Hint", Loc.T("race.pen.pedal"), UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -238f), new Vector2(820f, 32f));
            DemoHud.ShrinkToFit(penHint, UiType.Floor);
            pen.gameObject.SetActive(false);
        }

        private static void BuildJersey(RectTransform card, string id, string label, Color colour, float y, out TMP_Text name, out TMP_Text points)
        {
            TMP_Text chip = U.Chip(card, id + "Jersey", label, colour, Color.white, UiType.Notes, U.TopLeft, new Vector2(18f, y), new Vector2(116f, 30f));
            DemoHud.ShrinkToFit(chip, UiType.Floor);
            name = U.Text(card, id + "Holder", "—", UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(146f, y), new Vector2(276f, 30f));
            DemoHud.ShrinkToFit(name, UiType.Floor);
            points = U.Text(card, id + "Points", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-18f, y), new Vector2(110f, 30f));
        }

        /// <summary>"Race · Vila Criterium · 3 laps · 40 riders · Category B".</summary>
        private string PenTitle()
        {
            RideEngine engine = ride.Engine!;
            string route = ride.Track != null ? Loc.Text(ride.Track.Name) : string.Empty;
            string laps = engine.Laps > 1 ? Loc.T("race.pen.laps", engine.Laps) + " · " : string.Empty;
            return Loc.T("race.pen.title", route, laps, engine.RaceRiders, engine.RaceCategoryId);
        }

        /// <summary>Shows the pen with a count for the UI tour and the layout test ("3", or empty for the waiting field).</summary>
        public void PreviewPen(string count)
        {
            pen?.gameObject.SetActive(true);
            penCount?.SetText(count);
            penHint?.gameObject.SetActive(count.Length == 0);
            shownCount = "preview";
            enabled = false;
        }

        /// <summary>Ends a preview: the pen follows the ride again.</summary>
        public void EndPreview()
        {
            shownCount = string.Empty;
            enabled = true;
        }
    }
}
