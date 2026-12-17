#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Workouts;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The workout overlay, built by code when a ride runs a workout:
    /// the current interval with its countdown, target power (watts, % FTP) and cadence range, the interval's progress,
    /// the rider's 3 s power against the target, what comes next, the whole workout as coloured blocks with a position
    /// marker, the total time left and the intensity buttons (- / + keys, 5 % steps); the workout's text cues as a
    /// toast under the road panel; and at the end a summary card with the saved FIT file and, after an FTP test, the
    /// new FTP. Refreshes ten times a second. Sits on its own canvas just under the HUD's, so the pause and help
    /// panels still cover it.
    /// </summary>
    [RequireComponent(typeof(DemoRideController))]
    public sealed class WorkoutHud : MonoBehaviour
    {
        // Size C: HUD notes 22, the countdown and target as before.
        public const float PanelWidth = 520f;
        public const float PanelHeight = 420f;
        public const float GraphWidth = 480f;
        public const float GraphHeight = 72f;
        private const float RefreshS = 0.1f;
        private const int PowerWindow = 30;
        private const double CueDefaultS = 8.0;

        private readonly float[] powerSamples = new float[PowerWindow];
        private readonly StringBuilder text = new StringBuilder(128);
        private DemoRideController ride = null!;
        private WorkoutSession? session;
        private Canvas? canvas;
        private TMP_Text? title;
        private TMP_Text? modeChip;
        private Image? modeChipImage;
        private TMP_Text? intervalLabel;
        private TMP_Text? countdown;
        private TMP_Text? countdownCaption;
        private TMP_Text? target;
        private TMP_Text? targetMeta;
        private Image? progressFill;
        private TMP_Text? now;
        private TMP_Text? next;
        private TMP_Text? total;
        private TMP_Text? intensity;
        private RectTransform? graphMarker;
        private RectTransform? graphDone;
        private RectTransform? cueToast;
        private TMP_Text? cueText;
        private TimelineTextCue? lastCue;
        private float cueHideAt;
        private float nextRefresh;
        private int powerCount;
        private int powerIndex;

        // Texts in the app language, fetched once in Build.
        private string titleName = string.Empty;

        /// <summary>The workout of this ride; an imported one keeps its own text (AppWorkouts.Text).</summary>
        private Workout? hudWorkout;
        private string youText = "YOU";
        private string onTargetText = "on target";
        private string fasterText = "faster";
        private string slowerText = "slower";
        private string nextPrefix = "NEXT";
        private string finishText = "finish";
        private string freeText = "free";

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            session = ride.Engine?.Workout;
            if (session == null)
            {
                enabled = false;
                return;
            }

            Build(session);
            ride.Finished += HideCue;
            Refresh();
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.Finished -= HideCue;
            }

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
            }
        }

        private void Update()
        {
            if (session == null)
            {
                return;
            }

            if (!AppFlow.IsScripted && Keyboard.current != null)
            {
                Keyboard k = Keyboard.current;
                if (k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame)
                {
                    ride.AdjustWorkoutIntensity(+5);
                }
                else if (k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame)
                {
                    ride.AdjustWorkoutIntensity(-5);
                }
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + RefreshS;
                SamplePower();
                Refresh();
            }

            if (cueToast != null && cueToast.gameObject.activeSelf && Time.unscaledTime >= cueHideAt)
            {
                cueToast.gameObject.SetActive(false);
            }
        }

        // ---- building ------------------------------------------------------------------------------------------------

        private void Build(WorkoutSession workout)
        {
            hudWorkout = workout.Workout;
            titleName = AppWorkouts.Text(hudWorkout, hudWorkout.Name).ToUpper(Loc.Culture);
            youText = Loc.T("workout.you");
            onTargetText = Loc.T("workout.on_target");
            fasterText = Loc.T("workout.cadence.faster");
            slowerText = Loc.T("workout.cadence.slower");
            nextPrefix = "<color=#FFFFFF7A>" + Loc.T("workout.next") + "</color>  ";
            finishText = Loc.T("workout.next.finish");
            freeText = Loc.T("workout.target.free");

            canvas = U.Canvas("WorkoutHUD", -1);
            Transform root = canvas.transform;
            RectTransform panel = U.Panel(root, "WorkoutPanel", U.TopRight, new Vector2(-24f, NearbyPanel.Top - 2f), new Vector2(PanelWidth, PanelHeight));

            title = U.Text(panel, "Title", titleName, UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -12f), new Vector2(380f, 30f));
            modeChip = U.Chip(panel, "Mode", "ERG", U.ZycleRed, Color.white, UiType.Notes, U.TopRight, new Vector2(-20f, -12f), new Vector2(76f, 32f));
            modeChipImage = modeChip.transform.parent.GetComponent<Image>();
            intervalLabel = U.Text(panel, "Interval", string.Empty, UiType.Notes, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -46f), new Vector2(GraphWidth, 32f));

            countdown = U.Text(panel, "Countdown", "0:00", UiType.AtLeast(UiType.Primary, 66f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(18f, -80f), new Vector2(220f, 74f));
            countdownCaption = U.Text(panel, "CountdownCaption", Loc.T("workout.left_in_interval"), UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(22f, -156f), new Vector2(250f, 28f));
            U.Text(panel, "TargetCaption", Loc.T("workout.target"), UiType.Notes, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Right, U.TopRight, new Vector2(-20f, -82f), new Vector2(200f, 28f));
            target = U.Text(panel, "Target", "—", UiType.AtLeast(UiType.Secondary, 46f), Color.white, FontStyles.Bold, TextAlignmentOptions.Right, U.TopRight, new Vector2(-20f, -104f), new Vector2(220f, 54f));
            targetMeta = U.Text(panel, "TargetMeta", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopRight, new Vector2(-20f, -156f), new Vector2(210f, 28f));
            DemoHud.ShrinkToFit(targetMeta, UiType.Floor);

            U.Bar(panel, "ProgressTrack", new Color(1f, 1f, 1f, 0.15f), U.TopLeft, new Vector2(20f, -194f), new Vector2(GraphWidth, 8f));
            progressFill = U.Bar(panel, "ProgressFill", Color.white, U.TopLeft, new Vector2(20f, -194f), new Vector2(0f, 8f));

            now = U.Text(panel, "Now", string.Empty, UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -210f), new Vector2(GraphWidth, 30f));
            next = U.Text(panel, "Next", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -242f), new Vector2(GraphWidth, 30f));
            DemoHud.ShrinkToFit(next, UiType.Floor);

            BuildGraph(panel, workout);

            total = U.Text(panel, "Total", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -374f), new Vector2(260f, 30f));
            Button down = U.Secondary(panel, "IntensityDown", "-", U.TopRight, new Vector2(-152f, -370f), new Vector2(44f, 38f), UiType.Notes);
            intensity = U.Text(panel, "Intensity", "100 %", UiType.Notes, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.TopRight, new Vector2(-66f, -374f), new Vector2(84f, 30f));
            Button up = U.Secondary(panel, "IntensityUp", "+", U.TopRight, new Vector2(-20f, -370f), new Vector2(44f, 38f), UiType.Notes);
            down.onClick.AddListener(() => ride.AdjustWorkoutIntensity(-5));
            up.onClick.AddListener(() => ride.AdjustWorkoutIntensity(+5));

            cueToast = U.Panel(root, "CueToast", U.TopCentre, new Vector2(0f, -232f), new Vector2(900f, 58f));
            cueText = U.Text(cueToast, "Text", string.Empty, UiType.Notes, Color.white, FontStyles.Normal, TextAlignmentOptions.Center, U.Middle, Vector2.zero, new Vector2(860f, 54f), true);
            cueToast.gameObject.SetActive(false);
        }

        private void BuildGraph(RectTransform panel, WorkoutSession workout)
        {
            RectTransform graph = U.Empty(panel, "Graph", U.TopLeft, new Vector2(20f, -282f), new Vector2(GraphWidth, GraphHeight));
            DrawProfile(graph, workout.Timeline, workout.FtpW, GraphWidth, GraphHeight);
            graphDone = U.Bar(graph, "Done", new Color(0f, 0f, 0f, 0.5f), U.BottomLeft, Vector2.zero, new Vector2(0f, GraphHeight)).rectTransform;
            graphMarker = U.Bar(graph, "Marker", Color.white, U.BottomLeft, Vector2.zero, new Vector2(2f, GraphHeight + 8f)).rectTransform;
        }

        /// <summary>
        /// Draws a workout into <paramref name="graph"/> as blocks: width by duration, height and colour by target (the power
        /// zone of the FTP), ramps in steps, intervals without a target as low grey blocks. Also used by the Workouts panel.
        /// </summary>
        public static void DrawProfile(RectTransform graph, WorkoutTimeline timeline, double ftpW, float width, float height)
        {
            U.Bar(graph, "Base", new Color(1f, 1f, 1f, 0.06f), U.BottomLeft, Vector2.zero, new Vector2(width, height));
            IReadOnlyList<TimelineInterval> intervals = timeline.Intervals;
            double totalS = Math.Max(1.0, timeline.TotalDurationS);
            double ftp = ftpW > 1.0 ? ftpW : 200.0;
            double maxFraction = 0.6;
            foreach (TimelineInterval interval in intervals)
            {
                maxFraction = Math.Max(maxFraction, Fraction(interval.PowerStart, ftp));
                maxFraction = Math.Max(maxFraction, Fraction(interval.PowerEnd, ftp));
            }

            foreach (TimelineInterval interval in intervals)
            {
                int steps = interval.IsRamp ? Mathf.Clamp(Mathf.CeilToInt((float)(interval.DurationS / 30.0)), 2, 12) : 1;
                for (int k = 0; k < steps; k++)
                {
                    double from = interval.StartS + interval.DurationS * k / steps;
                    double to = interval.StartS + interval.DurationS * (k + 1) / steps;
                    double? watts = interval.TargetPowerW((from + to) * 0.5, ftp);
                    double fraction = watts.HasValue ? watts.Value / ftp : 0.0;
                    float x = (float)(from / totalS * width);
                    float w = Mathf.Max(1f, (float)((to - from) / totalS * width) - 0.5f);
                    float h = watts.HasValue ? Mathf.Clamp((float)(fraction / maxFraction) * height, 6f, height) : height * 0.25f;
                    Color colour = watts.HasValue ? DemoHud.ZoneColours[DemoHud.ZoneIndex((float)fraction * 100f, 100f)] : new Color(1f, 1f, 1f, 0.3f);
                    U.Bar(graph, "I" + interval.Index + "." + k, colour, U.BottomLeft, new Vector2(x, 0f), new Vector2(w, h));
                }
            }
        }

        // ---- refreshing ----------------------------------------------------------------------------------------------

        private void SamplePower()
        {
            powerSamples[powerIndex] = ride.PowerW;
            powerIndex = (powerIndex + 1) % PowerWindow;
            powerCount = Math.Min(PowerWindow, powerCount + 1);
        }

        private float ThreeSecondPower()
        {
            if (powerCount == 0)
            {
                return 0f;
            }

            float sum = 0f;
            for (int i = 0; i < powerCount; i++)
            {
                sum += powerSamples[i];
            }

            return sum / powerCount;
        }

        private void Refresh()
        {
            WorkoutSession? workout = session;
            if (workout == null)
            {
                return;
            }

            float ftp = ride.FtpW;
            TimelineInterval? current = workout.CurrentInterval;
            bool notStarted = workout.State == WorkoutSessionState.NotStarted;
            TimelineInterval? shown = current ?? (notStarted ? workout.NextInterval : null);
            int count = workout.Timeline.Intervals.Count;
            RideState state = ride.State;

            title?.SetText(titleName + (shown != null ? "  ·  " + (shown.Index + 1) + "/" + count : string.Empty));

            if (intervalLabel != null)
            {
                string label = shown != null ? IntervalName(shown) : (workout.State == WorkoutSessionState.Finished ? Loc.T("workout.finished") : string.Empty);
                if (notStarted)
                {
                    label = Loc.T("workout.start_hint", label);
                }
                else if (state == RideState.Paused || state == RideState.AutoPaused)
                {
                    label = Loc.T("workout.paused", label);
                }

                intervalLabel.text = label;
            }

            double left = current != null ? workout.IntervalRemainingS : (shown != null ? shown.DurationS : 0.0);
            if (countdown != null)
            {
                countdown.text = U.Clock(left);
                bool closing = current != null && left <= 5.0 && left > 0.0 && state == RideState.Riding;
                countdown.color = closing && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.25f ? U.ZycleRed : Color.white;
            }

            WorkoutControlMode mode = shown?.Mode ?? WorkoutControlMode.Erg;
            if (modeChip != null)
            {
                modeChip.text = mode == WorkoutControlMode.Erg && shown != null && shown.HasPowerTarget ? "ERG" : "SIM";
                if (modeChipImage != null)
                {
                    modeChipImage.color = modeChip.text == "ERG" ? U.ZycleRed : new Color(1f, 1f, 1f, 0.25f);
                }
            }

            double? targetW = current != null ? workout.TargetPowerW : (shown != null ? shown.TargetPowerW(shown.StartS, workout.FtpW) : null);
            if (target != null)
            {
                target.text = targetW.HasValue ? Mathf.RoundToInt((float)targetW.Value) + "<size=24> W</size>" : freeText;
                target.color = targetW.HasValue ? ZoneColour((float)targetW.Value, ftp) : Color.white;
            }

            if (targetMeta != null)
            {
                text.Clear();
                if (targetW.HasValue && ftp > 1f)
                {
                    text.Append(Mathf.RoundToInt((float)(targetW.Value / ftp * 100.0))).Append(" % FTP");
                }

                CadenceTarget? cadence = shown?.Cadence;
                if (cadence.HasValue)
                {
                    text.Append(text.Length > 0 ? "  ·  " : string.Empty).Append(Cadence(cadence.Value));
                }

                targetMeta.text = text.ToString();
            }

            if (progressFill != null)
            {
                float done = current != null && current.DurationS > 0.0 ? Mathf.Clamp01((float)(workout.IntervalElapsedS / current.DurationS)) : 0f;
                progressFill.rectTransform.sizeDelta = new Vector2(done * GraphWidth, 8f);
                progressFill.color = targetW.HasValue ? ZoneColour((float)targetW.Value, ftp) : Color.white;
            }

            if (now != null)
            {
                float power = ThreeSecondPower();
                text.Clear();
                text.Append("<color=#FFFFFF7A>").Append(youText).Append("</color>  <b>").Append(Mathf.RoundToInt(power)).Append(" W</b>");
                if (targetW.HasValue && current != null && targetW.Value > 0.0)
                {
                    int delta = Mathf.RoundToInt(power - (float)targetW.Value);
                    bool onTarget = Mathf.Abs(delta) <= Mathf.Max(10f, (float)targetW.Value * 0.05f);
                    text.Append("   <color=").Append(onTarget ? "#22C55E" : (delta < 0 ? "#EAB308" : "#F97316")).Append('>')
                        .Append(onTarget ? onTargetText : (delta > 0 ? "+" + delta + " W" : delta + " W")).Append("</color>");
                }

                text.Append("   ").Append(ride.CadenceRpm).Append(" rpm");
                CadenceTarget? cadence = current?.Cadence;
                if (cadence.HasValue && ride.CadenceRpm > 0 && !cadence.Value.Contains(ride.CadenceRpm))
                {
                    text.Append("  <color=#EAB308>").Append(ride.CadenceRpm < cadence.Value.LowRpm ? fasterText : slowerText).Append("</color>");
                }

                now.text = text.ToString();
            }

            if (next != null)
            {
                TimelineInterval? upcoming = notStarted && shown != null
                    ? (shown.Index + 1 < count ? workout.Timeline.Intervals[shown.Index + 1] : null)
                    : workout.NextInterval;
                next.text = nextPrefix + (upcoming != null ? Describe(upcoming, workout.FtpW, ftp) : finishText);
            }

            float position = (float)Math.Min(1.0, workout.ElapsedS / Math.Max(1.0, workout.TotalDurationS)) * GraphWidth;
            if (graphMarker != null)
            {
                graphMarker.anchoredPosition = new Vector2(position - 1f, 0f);
            }

            if (graphDone != null)
            {
                graphDone.sizeDelta = new Vector2(position, GraphHeight);
            }

            total?.SetText(Loc.T("workout.total_left", U.Clock(workout.RemainingS), Mathf.RoundToInt((float)(workout.Progress * 100.0))));
            intensity?.SetText(ride.WorkoutIntensityPercent + " %");
            RefreshCue();
        }

        private void RefreshCue()
        {
            TimelineTextCue? cue = ride.Engine?.LastWorkoutCue;
            if (cue == null || ReferenceEquals(cue, lastCue) || cueToast == null || cueText == null)
            {
                return;
            }

            lastCue = cue;
            cueText.text = AppWorkouts.Text(hudWorkout, cue.Message);
            cueToast.gameObject.SetActive(true);
            cueHideAt = Time.unscaledTime + (float)(cue.DisplayDurationS > 0.0 ? cue.DisplayDurationS : CueDefaultS);
        }

        /// <summary>At the end the summary (RideSummaryView) takes over; the last coach cue leaves.</summary>
        private void HideCue()
        {
            cueToast?.gameObject.SetActive(false);
        }

        // ---- formatting ----------------------------------------------------------------------------------------------

        private static string IntervalName(TimelineInterval interval)
        {
            switch (interval.BlockType)
            {
                case WorkoutBlockType.Warmup: return Loc.T("workout.block.warmup");
                case WorkoutBlockType.Cooldown: return Loc.T("workout.block.cooldown");
                case WorkoutBlockType.Ramp: return Loc.T("workout.block.ramp");
                case WorkoutBlockType.FreeRide: return Loc.T("workout.block.freeride");
                case WorkoutBlockType.MaxEffort: return Loc.T("workout.block.maxeffort");
                case WorkoutBlockType.IntervalsT:
                    return Loc.T(interval.Phase == IntervalPhase.Rest ? "workout.block.recover_n" : "workout.block.effort_n", interval.RepeatIndex + 1, interval.RepeatCount);
                default: return Loc.T("workout.block.steady");
            }
        }

        private static string Describe(TimelineInterval interval, double workoutFtpW, float riderFtpW)
        {
            string duration = U.Clock(interval.DurationS);
            double? start = interval.PowerStart?.ToWatts(workoutFtpW);
            double? end = interval.PowerEnd?.ToWatts(workoutFtpW);
            if (!start.HasValue)
            {
                return duration + "  " + IntervalName(interval).ToLower(Loc.Culture);
            }

            string watts = interval.IsRamp && end.HasValue
                ? Mathf.RoundToInt((float)start.Value) + "–" + Mathf.RoundToInt((float)end.Value) + " W"
                : Mathf.RoundToInt((float)start.Value) + " W";
            string percent = riderFtpW > 1f ? "  ·  " + Mathf.RoundToInt((float)(start.Value / riderFtpW * 100.0)) + " %" : string.Empty;
            return duration + " @ " + watts + percent + "  ·  " + IntervalName(interval).ToLower(Loc.Culture);
        }

        private static string Cadence(CadenceTarget cadence)
        {
            return cadence.IsRange ? cadence.LowRpm + "–" + cadence.HighRpm + " rpm" : cadence.LowRpm + " rpm";
        }

        private static Color ZoneColour(float watts, float ftp)
        {
            return DemoHud.ZoneColours[DemoHud.ZoneIndex(watts, ftp)];
        }

        private static double Fraction(PowerTarget? power, double ftpW)
        {
            return power.HasValue && ftpW > 0.0 ? power.Value.ToWatts(ftpW) / ftpW : 0.0;
        }
    }
}
