#nullable enable
using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Trainer;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The panels of a single-rider ride outside workouts: the live segment timer (name, time, metres left, the
    /// best to beat), a toast when a segment or a lap ends (time, new best or the gap to it), and the Watt Lock target tile
    /// with − / +. The end of the ride belongs to the ride summary (RideSummaryView).
    /// Polls the engine (no events kept), allocates only when a text changes.
    /// </summary>
    public sealed class RideBanners : MonoBehaviour
    {
        private const float ToastS = 6f;
        private const float RefreshS = 0.25f;

        private DemoRideController ride = null!;
        private Canvas? canvas;
        private RectTransform? segmentPanel;
        private TMP_Text? segmentChip;
        private TMP_Text? segmentName;
        private TMP_Text? segmentTime;
        private TMP_Text? segmentLeft;
        private TMP_Text? segmentBest;
        private RectTransform? toast;
        private TMP_Text? toastTitle;
        private TMP_Text? toastBody;
        private RectTransform? wattLockTile;
        private TMP_Text? wattLockValue;

        private int segmentsSeen;
        private int lapsSeen;
        private float toastHideAt;
        private float nextRefresh;
        private int shownTargetW = -1;
        private string shownSegmentId = string.Empty;

        // Texts in the app language, fetched once.
        private string komText = "KOM";
        private string sprintText = "SPRINT";
        private string noBestText = string.Empty;

        /// <summary>True while the segment timer is on screen (tests and the UI tour).</summary>
        public bool SegmentShown => segmentPanel != null && segmentPanel.gameObject.activeSelf;

        /// <summary>True while a toast is on screen.</summary>
        public bool ToastShown => toast != null && toast.gameObject.activeSelf;

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            if (ride.Engine == null)
            {
                enabled = false;
                return;
            }

            komText = Loc.T("ride.segment.kom");
            sprintText = Loc.T("ride.segment.sprint");
            noBestText = Loc.T("ride.segment.no_best");
            Build();
            ride.Finished += ShowFinish;
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.Finished -= ShowFinish;
            }

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
            }
        }

        private void Update()
        {
            RideEngine? engine = ride.Engine;
            if (engine == null)
            {
                return;
            }

            bool wattLock = engine.Trainer.Mode == TrainerMode.WattLock;
            if (wattLock && !AppFlow.IsScripted && Keyboard.current != null)
            {
                Keyboard k = Keyboard.current;
                if (k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame)
                {
                    ride.AdjustWattLock(+5);
                }
                else if (k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame)
                {
                    ride.AdjustWattLock(-5);
                }
            }

            if (wattLockTile != null && wattLockTile.gameObject.activeSelf != wattLock)
            {
                wattLockTile.gameObject.SetActive(wattLock);
            }

            if (wattLock && wattLockValue != null && engine.Trainer.ErgTargetW != shownTargetW)
            {
                shownTargetW = engine.Trainer.ErgTargetW;
                wattLockValue.SetText("{0}<size=24> W</size>", shownTargetW);
            }

            if (toast != null && toast.gameObject.activeSelf && Time.unscaledTime >= toastHideAt)
            {
                toast.gameObject.SetActive(false);
            }

            if (engine.SegmentResults.Count > segmentsSeen)
            {
                segmentsSeen = engine.SegmentResults.Count;
                ShowSegmentResult(engine.SegmentResults[segmentsSeen - 1]);
            }

            if (engine.LapResults.Count > lapsSeen)
            {
                lapsSeen = engine.LapResults.Count;
                LapResult lap = engine.LapResults[lapsSeen - 1];
                if (lap.IsFullLap)
                {
                    ShowToast(Loc.T("ride.lap.done", lap.LapNumber), U.Clock(lap.ElapsedS) + "  ·  " + Mathf.RoundToInt((float)lap.AveragePowerW) + " W");
                }
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + RefreshS;
                RefreshSegment(engine);
            }
        }

        // ---- the live segment ---------------------------------------------------------------------------------------

        private void RefreshSegment(RideEngine engine)
        {
            if (segmentPanel == null)
            {
                return;
            }

            bool toastShown = toast != null && toast.gameObject.activeSelf;
            bool active = engine.State != RideState.Finished && engine.TryGetActiveSegment(out ActiveSegment segment) && !toastShown;
            if (!active)
            {
                if (segmentPanel.gameObject.activeSelf)
                {
                    segmentPanel.gameObject.SetActive(false);
                    shownSegmentId = string.Empty;
                }

                return;
            }

            engine.TryGetActiveSegment(out segment);
            if (!segmentPanel.gameObject.activeSelf)
            {
                segmentPanel.gameObject.SetActive(true);
            }

            if (shownSegmentId != segment.Segment.Id)
            {
                shownSegmentId = segment.Segment.Id;
                segmentChip?.SetText(segment.Segment.Type == SegmentType.Sprint ? sprintText : komText);
                segmentName?.SetText(Loc.Text(segment.Segment.Name));
                segmentBest?.SetText(segment.BestS.HasValue ? Loc.T("ride.segment.best", U.Clock(segment.BestS.Value)) : noBestText);
            }

            segmentTime?.SetText(U.Clock(segment.ElapsedS));
            segmentLeft?.SetText(Loc.T("ride.segment.left", Riders.ShortDistance(segment.RemainingM)));
        }

        private void ShowSegmentResult(SegmentResult result)
        {
            string title = (result.Segment.Type == SegmentType.Sprint ? sprintText : komText) + "  ·  " + Loc.Text(result.Segment.Name);
            string verdict;
            if (!result.CountsForPersonalBest)
            {
                verdict = Loc.T("ride.segment.demo");
            }
            else if (result.IsPersonalBest)
            {
                verdict = "<color=#22C55E>" + Loc.T("ride.segment.new_best") + "</color>";
                ride.SaveBests();
            }
            else if (result.PreviousBestS.HasValue)
            {
                verdict = Loc.T("ride.segment.off_best", U.Clock(result.ElapsedS - result.PreviousBestS.Value));
            }
            else
            {
                verdict = string.Empty;
            }

            string body = "<b>" + U.Clock(result.ElapsedS) + "</b>  ·  " + Mathf.RoundToInt((float)result.AveragePowerW) + " W" + (verdict.Length > 0 ? "  ·  " + verdict : string.Empty);
            RideEngine? engine = ride.Engine;
            if (engine != null && engine.Mode == RideMode.Race && engine.PlayerRaceLines > 0 && engine.LastPlayerRaceLine.SegmentName == result.Segment.Name)
            {
                // A race: the place over the line and the points come first.
                RaceLineResult line = engine.LastPlayerRaceLine;
                string points = line.Points > 0 ? "  ·  <color=#22C55E>" + Loc.T("race.results.points_plus", line.Points) + "</color>" : string.Empty;
                body = "<b>" + Loc.Ordinal(line.Place) + "</b>" + points + "  ·  " + body;
            }

            ShowToast(title, body);
        }

        /// <summary>A toast under the road panel (the junction prompt's "now on" after a turn).</summary>
        public void Notify(string title, string body)
        {
            ShowToast(title, body);
        }

        private void ShowToast(string title, string body)
        {
            if (toast == null)
            {
                return;
            }

            toastTitle?.SetText(title);
            toastBody?.SetText(body);
            toast.gameObject.SetActive(true);
            segmentPanel?.gameObject.SetActive(false);
            shownSegmentId = string.Empty;
            toastHideAt = Time.unscaledTime + ToastS;
        }

        // ---- the finish ---------------------------------------------------------------------------------------------

        /// <summary>At the end the ride summary (RideSummaryView) takes over: the live panels leave.</summary>
        private void ShowFinish()
        {
            canvas?.gameObject.SetActive(false);
        }

        // ---- building -----------------------------------------------------------------------------------------------

        private void Build()
        {
            canvas = U.Canvas("RideBanners", -1);
            Transform root = canvas.transform;

            // Under the road panel at the top centre (the HUD keeps that column free outside workouts).
            segmentPanel = U.Panel(root, "SegmentPanel", U.TopCentre, new Vector2(0f, -236f), new Vector2(620f, 116f));
            segmentChip = U.Chip(segmentPanel, "Type", komText, U.ZycleRed, Color.white, UiType.Notes, U.TopLeft, new Vector2(20f, -14f), new Vector2(96f, 32f));
            segmentName = U.Text(segmentPanel, "Name", string.Empty, UiType.Notes, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(128f, -13f), new Vector2(472f, 30f));
            DemoHud.ShrinkToFit(segmentName, UiType.Floor);
            segmentTime = U.Text(segmentPanel, "Time", "0:00", UiType.AtLeast(UiType.Secondary, 44f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -50f), new Vector2(200f, 56f));
            segmentLeft = U.Text(segmentPanel, "Left", string.Empty, UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-20f, -50f), new Vector2(360f, 30f));
            segmentBest = U.Text(segmentPanel, "Best", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-20f, -80f), new Vector2(360f, 30f));
            segmentPanel.gameObject.SetActive(false);

            toast = U.Panel(root, "SegmentToast", U.TopCentre, new Vector2(0f, -236f), new Vector2(680f, 98f));
            toastTitle = U.Text(toast, "Title", string.Empty, UiType.Notes, U.TextDim, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -12f), new Vector2(640f, 30f));
            DemoHud.ShrinkToFit(toastTitle, UiType.Floor);
            toastBody = U.Text(toast, "Body", string.Empty, UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -48f), new Vector2(640f, 36f));
            DemoHud.ShrinkToFit(toastBody, UiType.Floor);
            toast.gameObject.SetActive(false);

            // The bottom right corner, where the gear tile sits (hidden while the bike holds a target).
            wattLockTile = U.Panel(root, "WattLockTile", U.BottomRight, new Vector2(-24f, 24f), new Vector2(180f, 366f));
            U.Text(wattLockTile, "Label", Loc.T("ride.wattlock"), UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -12f), new Vector2(166f, 30f));
            Button plus = U.Secondary(wattLockTile, "Plus", "+", U.TopCentre, new Vector2(0f, -46f), new Vector2(140f, 72f), UiType.AtLeast(UiType.Secondary, 34f));
            wattLockValue = U.Text(wattLockTile, "Target", string.Empty, UiType.AtLeast(UiType.Secondary, 44f), Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -130f), new Vector2(170f, 56f));
            Button minus = U.Secondary(wattLockTile, "Minus", "-", U.TopCentre, new Vector2(0f, -200f), new Vector2(140f, 72f), UiType.AtLeast(UiType.Secondary, 34f));
// The +/- keys hint only where there is a keyboard.
            TMP_Text wattLockHint = U.Text(wattLockTile, "Hint", Loc.T("ride.wattlock.hint"), UiType.Notes, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -284f), new Vector2(166f, 70f), true);
            wattLockHint.gameObject.SetActive(!Application.isMobilePlatform);
            plus.onClick.AddListener(() => ride.AdjustWattLock(+5));
            minus.onClick.AddListener(() => ride.AdjustWattLock(-5));
            wattLockTile.gameObject.SetActive(false);
        }

        /// <summary>
        /// Shows sample panels for the UI tour and the layout test: the segment timer with a best to beat, or a segment toast.
        /// </summary>
        public void Preview(string what)
        {
            switch (what)
            {
                case "segment":
                    toast?.gameObject.SetActive(false);
                    segmentPanel?.gameObject.SetActive(true);
                    segmentChip?.SetText(komText);
                    segmentName?.SetText(Loc.Text("Lighthouse Rise"));
                    segmentTime?.SetText(U.Clock(83.0));
                    segmentLeft?.SetText(Loc.T("ride.segment.left", Riders.ShortDistance(320.0)));
                    segmentBest?.SetText(Loc.T("ride.segment.best", U.Clock(185.0)));
                    nextRefresh = float.MaxValue;
                    break;
                case "toast":
                    ShowToast(komText + "  ·  " + Loc.Text("Lighthouse Rise"), "<b>" + U.Clock(178.0) + "</b>  ·  262 W  ·  <color=#22C55E>" + Loc.T("ride.segment.new_best") + "</color>");
                    toastHideAt = float.MaxValue;
                    break;
            }
        }
    }
}
