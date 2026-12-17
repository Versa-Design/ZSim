#nullable enable
using TMPro;
using UnityEngine;
using ZSim.Core.Ride;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The time trial's card: top right under the buttons, in a time trial and in
    /// any ride against a ghost. Against a ghost it shows the live gap to the rider's best (green ahead, amber behind) and
    /// the best's time; without one, the moving time. Its last line is the last split (number, place, time, gap to the
    /// ghost), lit for a few seconds when a new one is taken (every lap line, timed
    /// segment end and 5 km). Riders nearby moves under the card. Writes a text only when it changes.
    /// </summary>
    public sealed class TimeTrialHud : MonoBehaviour
    {
        public const float CardWidth = 560f;
        public const float CardHeight = 160f;
        private const float RefreshS = 0.25f;
        private const float SplitLitS = 6f;

        private static readonly Color Ahead = new Color32(0x22, 0xC5, 0x5E, 0xFF);
        private static readonly Color Behind = new Color32(0xF5, 0x9E, 0x0B, 0xFF);

        private DemoRideController ride = null!;
        private Canvas? canvas;
        private RectTransform? card;
        private TMP_Text? big;
        private TMP_Text? best;
        private TMP_Text? split;
        private float nextRefresh;
        private int splitsShown;
        private float splitLitUntil;
        private int shownBig = int.MinValue;

        /// <summary>Where riders nearby starts in a ride with this card: under it.</summary>
        public static float NearbyTop => NearbyPanel.Top - CardHeight - 12f;

        /// <summary>The card shows (tests and the layout check).</summary>
        public bool Shown => card != null && card.gameObject.activeSelf;

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            if (ride.Engine == null || !ride.Engine.TakesSplits)
            {
                enabled = false;
                return;
            }

            Build(ride.Engine);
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
            if (engine == null || Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshS;
            Refresh(engine);
        }

        private void Refresh(RideEngine engine)
        {
            if (engine.GhostDeltaS is double delta)
            {
                // Tenths below 10 s, whole seconds above (a negative gap: ahead of the ghost).
                float seconds = Mathf.Abs((float)delta);
                int key = (delta <= 0.0 ? 1 : -1) * (seconds < 9.95f ? Mathf.RoundToInt(seconds * 10f) : 100_000 + Mathf.RoundToInt(seconds));
                if (key != shownBig)
                {
                    shownBig = key;
                    bool ahead = delta <= 0.0;
                    string sign = ahead ? "−" : "+";
                    HudText.Set(big, seconds < 9.95f ? sign + "{0:1} s" : sign + "{0:0} s", seconds);
                    if (big != null)
                    {
                        big.color = ahead ? Ahead : Behind;
                    }
                }
            }
            else
            {
                int whole = (int)engine.MovingTimeS;
                if (whole != shownBig)
                {
                    shownBig = whole;
                    big?.SetText(U.Clock(whole));
                }
            }

            int count = engine.Splits.Count;
            if (count != splitsShown && count > 0)
            {
                splitsShown = count;
                TimeTrialSplit last = engine.Splits[count - 1];
                split?.SetText(SplitLine(last));
                splitLitUntil = Time.unscaledTime + SplitLitS;
            }

            if (split != null)
            {
                split.color = count > 0 && Time.unscaledTime < splitLitUntil ? Color.white : U.TextDim;
            }
        }

        /// <summary>"Split 3 · lap 1 · 4:08.3 · −2.6 s".</summary>
        public static string SplitLine(in TimeTrialSplit split)
        {
            string where = split.Kind == TimeTrialSplitKind.Lap ? Loc.T("tt.split.lap", split.Label)
                : split.Kind == TimeTrialSplitKind.Distance ? Loc.T("tt.split.km", split.Label)
                : Loc.Text(split.Label);
            string line = Loc.T("tt.split", split.Number, where) + "  ·  <b>" + RaceResultsView.Clock(split.TimeS) + "</b>";
            if (split.DeltaS is double delta)
            {
                string colour = delta <= 0.0 ? "#22C55E" : "#F59E0B";
                string sign = delta <= 0.0 ? "−" : "+";
                line += "  ·  <color=" + colour + ">" + sign + System.Math.Abs(delta).ToString("0.0", Loc.Culture) + " s</color>";
            }

            return line;
        }

        private void Build(RideEngine engine)
        {
            canvas = U.Canvas("TimeTrialHud", -2);
            card = U.Panel(canvas.transform, "TimeTrialCard", U.TopRight, new Vector2(-24f, NearbyPanel.Top), new Vector2(CardWidth, CardHeight));
            string title = Loc.T(engine.HasGhost ? "tt.card.vs_best" : "tt.card.title");
            U.Text(card, "Title", title, UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -12f), new Vector2(300f, 28f));
            big = U.Text(card, "Big", engine.HasGhost ? "0.0 s" : "0:00", UiType.Primary, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -38f), new Vector2(290f, 74f));
            best = U.Text(card, "Best", engine.HasGhost ? Loc.T("tt.card.best", RaceResultsView.Clock(engine.GhostTimeS)) : string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-18f, -58f), new Vector2(220f, 30f));
            DemoHud.ShrinkToFit(best, UiType.Floor);
            split = U.Text(card, "Split", Loc.T("tt.card.hint"), UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -118f), new Vector2(CardWidth - 36f, 30f));
            DemoHud.ShrinkToFit(split, UiType.Floor);
        }
    }
}
