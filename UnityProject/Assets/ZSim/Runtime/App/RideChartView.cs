#nullable enable
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Fit;
using ZSim.Core.RideSummary;
using ZSim.Unity.Demo;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The ride summary's CHART tab: power over the whole ride (bucket
    /// average as a line, the peaks as a faint band, the average as a dashed line, power-zone colours along the bottom
    /// edge, the climb profile shaded behind), cadence under it and heart rate in a third strip when it was recorded, on one
    /// time or distance axis (TIME / DISTANCE), with laps or intervals as alternating bands. Read from the ride's FIT file
    /// through <see cref="RideTrace"/>. The strips stretch with the summary card and are drawn again when its size changes.
    /// </summary>
    public sealed class RideChartView : MonoBehaviour
    {
        private const float Gutter = 64f;
        private const float Header = 56f;
        private const float AxisH = 30f;
        private const float StripGap = 20f;

        private static readonly Color PowerColour = Color.white;
        private static readonly Color CadenceColour = new Color32(0x3B, 0x82, 0xF6, 0xFF);
        private static readonly Color HeartColour = new Color32(0xEF, 0x44, 0x44, 0xFF);
        private static readonly Color[] ZoneColours =
        {
            new Color32(0x9C, 0xA3, 0xAF, 0xFF), new Color32(0x3B, 0x82, 0xF6, 0xFF), new Color32(0x22, 0xC5, 0x5E, 0xFF),
            new Color32(0xEA, 0xB3, 0x08, 0xFF), new Color32(0xF9, 0x73, 0x16, 0xFF), new Color32(0xEF, 0x44, 0x44, 0xFF),
            new Color32(0xA8, 0x55, 0xF7, 0xFF),
        };

        private RideTrace? trace;
        private RideSummaryDto summary = null!;
        private RectTransform plot = null!;
        private Button timeButton = null!;
        private Button distanceButton = null!;
        private bool byDistance;
        private Vector2 drawnSize;
        private Vector2[] points = Array.Empty<Vector2>();
        private Vector2[] dash = new Vector2[2];

        /// <summary>The trace on show (tests); null when the ride's FIT file could not be read.</summary>
        public RideTrace? Trace => trace;

        /// <summary>The chart over <paramref name="parent"/>, read from the FIT file at <paramref name="fitPath"/>.</summary>
        public static RideChartView Create(RectTransform parent, RideSummaryDto summary, string? fitPath)
        {
            RideTrace? trace = null;
            if (fitPath != null && System.IO.File.Exists(fitPath))
            {
                try
                {
                    trace = RideTrace.FromFit(System.IO.File.ReadAllBytes(fitPath));
                }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
                {
                    ZSimRuntime.Log.Warning("Rides", "could not read " + fitPath + " for the chart: " + e.Message);
                }
            }

            RideChartView view = parent.gameObject.AddComponent<RideChartView>();
            view.summary = summary;
            view.trace = trace;
            view.Build(parent);
            return view;
        }

        /// <summary>Shows distance (true) or time (false) along the x axis.</summary>
        /// <summary>TIME / DISTANCE hidden while SAVE IMAGE captures the screen.</summary>
        public void ShowControls(bool show)
        {
            timeButton.gameObject.SetActive(show);
            distanceButton.gameObject.SetActive(show);
        }

        public void ShowDistance(bool distance)
        {
            byDistance = distance;
            U.SetMark((RectTransform)timeButton.transform, !distance, true);
            U.SetMark((RectTransform)distanceButton.transform, distance, true);
            drawnSize = Vector2.zero;
        }

        private void Build(RectTransform root)
        {
            if (trace == null)
            {
                U.Text(root, "ChartNone", Loc.T("summary.chart.none"), UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, U.Middle, Vector2.zero, new Vector2(900f, 60f), true);
                return;
            }

            points = new Vector2[trace.Count * 2];
            timeButton = U.Secondary(root, "ByTime", Loc.T("summary.chart.time"), U.TopRight, new Vector2(-196f, 0f), new Vector2(180f, 44f), UiType.Label);
            distanceButton = U.Secondary(root, "ByDistance", Loc.T("summary.chart.distance"), U.TopRight, new Vector2(0f, 0f), new Vector2(180f, 44f), UiType.Label);
            timeButton.onClick.AddListener(() => ShowDistance(false));
            distanceButton.onClick.AddListener(() => ShowDistance(true));
            distanceButton.interactable = trace.DistanceM > 1.0;
            TMP_Text legend = U.Text(root, "Legend", Loc.T("summary.chart.legend"), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(Gutter, -10f), new Vector2(900f, 24f));
            DemoHud.ShrinkToFit(legend, UiType.Floor);
            plot = U.Fill(root, "Plot", 0f, Header, 0f, 0f);
            ShowDistance(false);
        }

        private void LateUpdate()
        {
            if (trace == null)
            {
                return;
            }

            Vector2 size = plot.rect.size;
            if (size.x > 1f && size.y > 1f && size != drawnSize)
            {
                drawnSize = size;
                Draw(size);
            }
        }

        private void Draw(Vector2 size)
        {
            RideTrace t = trace!;
            for (int i = plot.childCount - 1; i >= 0; i--)
            {
                Destroy(plot.GetChild(i).gameObject);
            }

            float width = size.x - Gutter;
            float height = size.y - AxisH;
            bool heart = t.HasHeartRate;
            float powerH = (height - StripGap * (heart ? 2f : 1f)) * (heart ? 0.5f : 0.6f);
            float otherH = (height - StripGap * (heart ? 2f : 1f) - powerH) / (heart ? 2f : 1f);
            float powerBottom = size.y - powerH;
            float cadenceBottom = powerBottom - StripGap - otherH;
            float heartBottom = cadenceBottom - StripGap - otherH;

            // Laps or intervals as alternating bands behind every strip.
            MinimapLines bands = Lines("Bands");
            double total = byDistance ? Math.Max(1.0, t.DistanceM) : Math.Max(1.0, t.DurationS);
            int band = 0;
            foreach (SplitSummaryDto lap in summary.Laps)
            {
                if (lap.Kind == RideSplitKind.Segment)
                {
                    continue;
                }

                if (band++ % 2 == 1)
                {
                    float x0 = Gutter + width * Mathf.Clamp01((float)(AxisValueAt(lap.StartOffsetS) / total));
                    float x1 = Gutter + width * Mathf.Clamp01((float)(AxisValueAt(lap.StartOffsetS + lap.TimerTimeS) / total));
                    Quad(bands, x0, AxisH, x1, size.y, new Color(1f, 1f, 1f, 0.02f));
                }
            }

            bands.Apply(false);

            float maxPower = Mathf.Max(100f, Nice(t.MaxPowerW));
            Strip("Power", powerBottom, powerH, width, maxPower, 0f);
            Strip("Cadence", cadenceBottom, otherH, width, Mathf.Max(60f, Nice(t.MaxCadenceRpm)), 0f);
            float heartLow = Mathf.Floor(t.MinHeartRateBpm / 10f) * 10f - 10f;
            float heartHigh = Mathf.Max(heartLow + 20f, Mathf.Ceil(t.MaxHeartRateBpm / 10f) * 10f + 10f);
            if (heart)
            {
                Strip("HeartRate", heartBottom, otherH, width, heartHigh, heartLow);
            }

            // Power: the climb profile shaded behind, the peaks as a band, the zones along the bottom edge, the average line.
            MinimapLines power = Lines("PowerLines");
            // At least 50 m of scale, so a 6 m rise on a short ride does not draw a mountain.
            float altitudeSpan = Mathf.Max(50f, t.MaxAltitudeM - t.MinAltitudeM);
            for (int i = 0; i < t.Count; i++)
            {
                float x0 = X(i - 1, width);
                float x1 = X(i, width);
                float a = powerBottom + powerH * 0.6f * (t.AltitudeM[i] - t.MinAltitudeM) / altitudeSpan;
                Quad(power, x0, powerBottom, x1, a, new Color(1f, 1f, 1f, 0.05f));
                float avg = powerBottom + powerH * Mathf.Clamp01(t.PowerW[i] / maxPower);
                float peak = powerBottom + powerH * Mathf.Clamp01(t.PeakPowerW[i] / maxPower);
                if (peak > avg + 0.5f)
                {
                    Quad(power, x0, avg, x1, peak, new Color(1f, 1f, 1f, 0.16f));
                }

                if (summary.FtpW > 0)
                {
                    Quad(power, x0, powerBottom, x1, powerBottom + 5f, ZoneColours[ZoneIndex(t.PowerW[i])]);
                }
            }

            Series(power, t.PowerW, powerBottom, powerH, 0f, maxPower, width, 2f, PowerColour);
            float averageY = powerBottom + powerH * Mathf.Clamp01((float)summary.AveragePowerW / maxPower);
            for (float x = Gutter; x < Gutter + width; x += 18f)
            {
                dash[0] = new Vector2(x, averageY);
                dash[1] = new Vector2(Mathf.Min(x + 10f, Gutter + width), averageY);
                power.AddLine(dash, 2, 1.5f, U.Warn);
            }

            power.Apply(false);
            MinimapLines cadence = Lines("CadenceLines");
            Series(cadence, t.CadenceRpm, cadenceBottom, otherH, 0f, Mathf.Max(60f, Nice(t.MaxCadenceRpm)), width, 2f, CadenceColour);
            cadence.Apply(false);
            if (heart)
            {
                MinimapLines heartLines = Lines("HeartRateLines");
                Series(heartLines, t.HeartRateBpm, heartBottom, otherH, heartLow, heartHigh, width, 2f, HeartColour);
                heartLines.Apply(false);
            }

            // Labels: each strip's name and averages, and the x axis.
            Label("PowerLabel", Loc.T("summary.chart.power", Mathf.RoundToInt((float)summary.AveragePowerW), summary.MaxPowerW), Gutter + 8f, size.y - 4f, PowerColour);
            Label("CadenceLabel", Loc.T("summary.chart.cadence", Mathf.RoundToInt((float)summary.AverageCadenceRpm)), Gutter + 8f, cadenceBottom + otherH - 4f, CadenceColour);
            if (heart && summary.AverageHeartRateBpm is double bpm)
            {
                Label("HeartRateLabel", Loc.T("summary.chart.heart_rate", Mathf.RoundToInt((float)bpm)), Gutter + 8f, heartBottom + otherH - 4f, HeartColour);
            }

            const int ticks = 6;
            for (int i = 0; i <= ticks; i++)
            {
                float f = (float)i / ticks;
                string text = byDistance ? Riders.Distance(t.DistanceM * f, "0.0") : U.Clock(t.DurationS * f);
                TMP_Text tick = U.Text(plot, "Tick" + i, text, UiType.Caption, U.TextFaint, FontStyles.Normal, i == 0 ? TextAlignmentOptions.Left : i == ticks ? TextAlignmentOptions.Right : TextAlignmentOptions.Center, U.BottomLeft, new Vector2(Gutter + width * f - (i == 0 ? 0f : i == ticks ? 140f : 70f), 3f), new Vector2(140f, 24f));
                tick.raycastTarget = false;
            }
        }

        /// <summary>A strip's frame: a faint baseline and its top and bottom values in the gutter.</summary>
        private void Strip(string name, float bottom, float height, float width, float top, float low)
        {
            Image line = U.Bar(plot, name + "Base", new Color(1f, 1f, 1f, 0.18f), U.BottomLeft, new Vector2(Gutter, bottom), new Vector2(width, 1f));
            line.raycastTarget = false;
            U.Bar(plot, name + "Top", new Color(1f, 1f, 1f, 0.06f), U.BottomLeft, new Vector2(Gutter, bottom + height), new Vector2(width, 1f));
            U.Text(plot, name + "Max", Mathf.RoundToInt(top).ToString(), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Right, U.BottomLeft, new Vector2(0f, bottom + height - 16f), new Vector2(Gutter - 10f, 22f));
            U.Text(plot, name + "Min", Mathf.RoundToInt(low).ToString(), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Right, U.BottomLeft, new Vector2(0f, bottom - 6f), new Vector2(Gutter - 10f, 22f));
        }

        private void Label(string name, string text, float x, float top, Color colour)
        {
            TMP_Text label = U.Text(plot, name, text, UiType.Label, colour, FontStyles.Bold, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(x, top - 26f), new Vector2(700f, 26f));
            label.raycastTarget = false;
        }

        private MinimapLines Lines(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(plot, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = plot.rect.size;
            MinimapLines lines = go.AddComponent<MinimapLines>();
            lines.raycastTarget = false;
            return lines;
        }

        private void Series(MinimapLines lines, float[] values, float bottom, float height, float low, float high, float width, float lineWidth, Color colour)
        {
            RideTrace t = trace!;
            int n = 0;
            for (int i = 0; i < t.Count; i++)
            {
                float y = bottom + height * Mathf.Clamp01((values[i] - low) / Mathf.Max(1f, high - low));
                points[n++] = new Vector2(X(i - 1, width) + 0.5f * (X(i, width) - X(i - 1, width)), y);
            }

            lines.AddLine(points, n, lineWidth, colour);
        }

        /// <summary>The x (px) at the end of bucket <paramref name="i"/>; -1 is the start of the ride.</summary>
        private float X(int i, float width)
        {
            RideTrace t = trace!;
            if (i < 0)
            {
                return Gutter;
            }

            double f = byDistance ? t.EndDistanceM[i] / Math.Max(1.0, t.DistanceM) : t.EndTimeS[i] / Math.Max(1.0, t.DurationS - 1.0);
            return Gutter + width * Mathf.Clamp01((float)f);
        }

        /// <summary>The axis value (s or m) at a riding time, for the lap bands.</summary>
        private double AxisValueAt(double seconds)
        {
            RideTrace t = trace!;
            if (!byDistance)
            {
                return seconds;
            }

            for (int i = 0; i < t.Count; i++)
            {
                if (t.EndTimeS[i] >= seconds)
                {
                    return t.EndDistanceM[i];
                }
            }

            return t.DistanceM;
        }

        private int ZoneIndex(float powerW)
        {
            int[]? upper = summary.ZoneUpperPercent;
            for (int zone = 1; zone < PowerZones.Count; zone++)
            {
                int percent = upper != null && upper.Length >= zone ? upper[zone - 1] : PowerZones.UpperPercentOfFtp(zone);
                if (powerW <= summary.FtpW * percent / 100f)
                {
                    return zone - 1;
                }
            }

            return PowerZones.Count - 1;
        }

        private static void Quad(MinimapLines lines, float x0, float y0, float x1, float y1, Color colour)
        {
            if (x1 - x0 < 0.01f)
            {
                return;
            }

            lines.AddTriangle(new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), colour);
            lines.AddTriangle(new Vector2(x0, y0), new Vector2(x1, y1), new Vector2(x1, y0), colour);
        }

        /// <summary>A round top for an axis: 100, 200, 250, 500 steps.</summary>
        private static float Nice(float value)
        {
            float step = value > 600f ? 200f : value > 200f ? 100f : 20f;
            return Mathf.Ceil(value * 1.05f / step) * step;
        }

        /// <summary>
        /// A deterministic one-hour sample ride as FIT bytes (the UI tour and the layout test): warm-up, three 5-minute
        /// efforts with recoveries, cool-down, cadence and heart rate following, over a rolling climb.
        /// </summary>
        public static byte[] SampleFit()
        {
            const uint start = 1164452400u; // 2026-11-26T17:30:00Z
            const int seconds = 3300;
            var encoder = new FitActivityEncoder(new FitActivityInfo { TimeCreated = start });
            encoder.WriteTimerEvent(start, FitEventType.Start);
            double distance = 0.0;
            int heart = 95;
            for (int t = 0; t < seconds; t++)
            {
                int phase = t < 600 ? 0 : t < 2400 ? 1 + ((t - 600) / 300) % 2 : 3;
                int basePower = phase == 0 ? 130 + t / 10 : phase == 1 ? 165 : phase == 2 ? 300 : 140 - (t - 2400) / 20;
                int power = basePower + ((t * 37) % 41) - 20 + ((t % 97) == 0 ? 180 : 0);
                int cadence = (phase == 2 ? 96 : 86) + ((t * 13) % 9) - 4;
                int target = 90 + power / 3;
                heart += heart < target ? 1 : heart > target ? -1 : 0;
                double speed = 6.0 + power / 60.0;
                distance += speed;
                int d = (t / 4) % 400;
                double altitude = 120.0 + (d <= 200 ? d : 400 - d) * 0.3;
                encoder.WriteRecord(new FitRecord(start + (uint)t, power, cadence, heart, speed, distance, altitude, d <= 200 ? 3.0 : -3.0));
            }

            uint end = start + seconds;
            encoder.WriteTimerEvent(end, FitEventType.StopAll);
            encoder.WriteSession(new FitSession { StartTime = start, Timestamp = end, TotalElapsedTimeS = seconds, TotalTimerTimeS = seconds, NumLaps = 0 });
            encoder.WriteActivity(new FitActivity { Timestamp = end, TotalTimerTimeS = seconds, LocalTimestamp = end });
            return encoder.ToArray();
        }
    }
}
