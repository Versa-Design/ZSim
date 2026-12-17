#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Profiles;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Routes.Library;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The ride summary: shown after every saved ride and when a ride is opened from History.
    /// Header (what, when, mode, the route finish or the FTP test result), the main figures, time in the rider's zones,
    /// the power curve, the segments with their bests and the laps or intervals; a CHART tab with power, cadence and heart
    /// rate over the whole ride (from the ride's FIT file); DONE, SAVE IMAGE, the FIT file out (SAVE, and SHARE on Android), OPEN
    /// FOLDER on desktop and, from History, DELETE with a confirmation. Everything
    /// else is read from the <see cref="RideSummaryDto"/> (summary.json), so a ride opened later looks the same as right
    /// after it.
    /// </summary>
    public sealed class RideSummaryView : MonoBehaviour
    {
        private static readonly Color[] ZoneColours =
        {
            new Color32(0x9C, 0xA3, 0xAF, 0xFF), new Color32(0x3B, 0x82, 0xF6, 0xFF), new Color32(0x22, 0xC5, 0x5E, 0xFF),
            new Color32(0xEA, 0xB3, 0x08, 0xFF), new Color32(0xF9, 0x73, 0x16, 0xFF), new Color32(0xEF, 0x44, 0x44, 0xFF),
            new Color32(0xA8, 0x55, 0xF7, 0xFF),
        };

        private const float Margin = 28f;
        private const float ColumnWidth = 860f;
        private const float FiguresTop = 154f;
        private const float FigurePitch = 78f;
        private const float ListPitch = 34f;
        private const int MaxRows = 6;

        private RideSummaryDto summary = null!;
        private string? stem;
        private Action? onDone;
        private Action? onDelete;
        private GameObject? confirmPanel;
        private TMP_Text? status;
        private RectTransform? overview;
        private RectTransform? chart;
        private RectTransform? controls;
        private Button? overviewTab;
        private Button? chartTab;
        private bool capturing;

        /// <summary>The summary on screen, if any (tests and the UI tour).</summary>
        public static RideSummaryView? Current { get; private set; }

        /// <summary>
        /// Opens the summary over everything. <paramref name="fitPath"/> is the saved ride (null when it was not kept);
        /// <paramref name="onDone"/> runs on LISTO; <paramref name="onDelete"/> (History) adds ELIMINAR.
        /// </summary>
        public static RideSummaryView Show(RideSummaryDto summary, string? fitPath, Action onDone, Action? onDelete = null)
        {
            Current?.Close();
            Canvas canvas = U.Canvas("RideSummary", 40);
            RideSummaryView view = canvas.gameObject.AddComponent<RideSummaryView>();
            view.summary = summary;
            view.stem = fitPath != null ? RideFiles.StemOf(fitPath) : null;
            view.onDone = onDone;
            view.onDelete = onDelete;
            view.Build(canvas.transform);
            Current = view;
            return view;
        }

        /// <summary>The summary of a test ride: a TEST chip at the top right; such a ride is never saved.</summary>
        public void ShowTestChip()
        {
            if (transform.Find("SummaryPanel/SummaryCard") is RectTransform card && card.Find("Test") == null)
            {
                U.Chip(card, "Test", Loc.T("test.chip"), U.Warn, U.Ink, UiType.Label, U.TopRight, new Vector2(summary.IsDemo == true ? -144f : -36f, -26f), new Vector2(96f, 32f));
            }
        }

        public void Close()
        {
            if (Current == this)
            {
                Current = null;
            }

            Destroy(gameObject);
        }

        /// <summary>LISTO.</summary>
        public void Done()
        {
            Action? done = onDone;
            Close();
            done?.Invoke();
        }

        /// <summary>Shows or hides the delete confirmation (tests and the UI tour).</summary>
        public void ShowDeleteConfirm(bool show)
        {
            confirmPanel?.SetActive(show);
        }

        /// <summary>The chart on the CHART tab once it was opened (tests).</summary>
        public RideChartView? Chart { get; private set; }

        /// <summary>The one-line message under the figures (tests).</summary>
        public string StatusText => status != null ? status.text : string.Empty;

        /// <summary>Shows the CHART tab (true) or the overview (false); the chart is read from the FIT file on first show.</summary>
        public void ShowChart(bool show)
        {
            if (overview == null || chart == null)
            {
                return;
            }

            overview.gameObject.SetActive(!show);
            chart.gameObject.SetActive(show);
            if (show && Chart == null)
            {
                Chart = RideChartView.Create(chart, summary, stem != null ? RideFiles.FitPath(stem) : null);
            }

            if (overviewTab != null && chartTab != null)
            {
                U.SetMark((RectTransform)overviewTab.transform, !show, true);
                U.SetMark((RectTransform)chartTab.transform, show, true);
            }
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        // ---- building -------------------------------------------------------------------------------------------------

        private void Build(Transform root)
        {
            RectTransform backdrop = U.Fill(root, "SummaryPanel", 0f, 0f, 0f, 0f);
            Image dim = backdrop.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.72f);
            RectTransform card = U.Fill(backdrop, "SummaryCard", Margin, Margin, Margin, Margin);
            Image cardImage = card.gameObject.AddComponent<Image>();
            cardImage.sprite = U.Solid;
            cardImage.type = Image.Type.Sliced;
            cardImage.color = new Color(0.07f, 0.07f, 0.09f, 0.97f);

            BuildHeader(card);
            overview = U.Fill(card, "Overview", 0f, 0f, 0f, 0f);
            BuildFigures(overview);
            BuildZones(overview);
            BuildPowerCurve(overview);
            float y = BuildSegments(overview, -394f);
            BuildLaps(overview, y - 14f);
            controls = U.Fill(card, "Controls", 0f, 0f, 0f, 0f);
            BuildTabs(card);
            BuildButtons(controls);
            BuildConfirm(backdrop);
        }

        private void BuildHeader(RectTransform card)
        {
            string title = summary.WorkoutName != null ? Loc.Text(summary.WorkoutName) : summary.RouteName != null ? Loc.Text(summary.RouteName) : Loc.T("summary.untitled");
            U.Bar(card, "Tab", U.ZycleRed, U.TopLeft, new Vector2(36f, 0f), new Vector2(56f, 4f));
            TMP_Text name = U.Text(card, "Title", title.ToUpper(Loc.Culture), UiType.AtLeast(UiType.H2, 38f), Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(36f, -20f), new Vector2(1300f, 48f));
            name.overflowMode = TextOverflowModes.Ellipsis;

            DateTime start = summary.StartTimeUtc.ToLocalTime();
            string when = start.ToString("D", Loc.Culture) + " · " + start.ToString("t", Loc.Culture) + "  ·  " + ModeLabel(summary.Mode);
            U.Text(card, "When", when, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(38f, -68f), new Vector2(1100f, 32f));
            if (summary.IsDemo == true)
            {
                U.Chip(card, "Demo", "DEMO", U.ZycleRed, Color.white, UiType.Label, U.TopRight, new Vector2(-36f, -26f), new Vector2(96f, 32f));
            }

            string result = ResultLine(out bool fresh);
            TMP_Text resultText = U.Text(card, "Result", result, UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(38f, -104f), new Vector2(1100f, 34f));
            DemoShrink(resultText, UiType.Floor);
            if (summary.FtpEstimateW is int ftp && ftp > 0)
            {
                Button use = U.Secondary(card, "UseFtp", Loc.T("summary.use_ftp", ftp), U.TopLeft, new Vector2(1160f, -98f), new Vector2(240f, 46f), UiType.Label);
                use.interactable = Riders.FtpW != ftp;
                use.onClick.AddListener(() =>
                {
                    Riders.FtpW = ftp;
                    use.interactable = false;
                    ZSimRuntime.Log.Info("Workout", "FTP set to " + ftp + " W from the test");
                });
            }

            _ = fresh;
        }

        /// <summary>The route finish (META or CIMA with VAM, the best) or the FTP test result; empty otherwise.</summary>
        private string ResultLine(out bool personalBest)
        {
            personalBest = false;
            if (summary.FtpEstimateW is int ftp && ftp > 0)
            {
                return Loc.T("summary.ftp_estimate", ftp, summary.FtpW);
            }

            if (summary.Race != null)
            {
                // A race: the place of the field, the category and any jersey the rider holds.
                RaceSummaryDto race = summary.Race;
                string place = "<b>" + Loc.T("summary.race.place", Loc.Ordinal(race.Position), race.Riders) + "</b>  ·  " + Loc.T("summary.race.category", race.Category);
                if (race.SprintJersey != null && race.SprintJersey.IsPlayer)
                {
                    place += "  ·  <color=#22C55E>" + Loc.T("summary.race.sprint_jersey") + "</color>";
                }

                if (race.KomJersey != null && race.KomJersey.IsPlayer)
                {
                    place += "  ·  <color=#E11D2E>" + Loc.T("summary.race.kom_jersey") + "</color>";
                }

                return summary.RouteTimeS is double raceTime ? place + "  ·  " + RaceResultsView.Clock(raceTime) : place;
            }

            if (!(summary.RouteTimeS is double time))
            {
                return string.Empty;
            }

            bool climb = summary.RouteId != null && AppRoutes.Catalog.TryGetDescriptor(summary.RouteId, out RouteDescriptor? route) && !route.IsLoop
                && (route.Category == RouteCategory.GrandTours || (route.Category == RouteCategory.Others && route.WorldTheme == RouteWorldTheme.Mountain));
            string line = "<b>" + Loc.T(climb ? "ride.finish.summit" : "ride.finish.title") + "  " + U.Clock(time) + "</b>";
            if (climb && time > 1.0)
            {
                line += "  ·  " + Loc.T("ride.finish.vam", Mathf.RoundToInt((float)(summary.AscentM / (time / 3600.0))));
            }

            if (summary.IsDemo == true)
            {
                line += "  ·  <color=#FFFFFF7A>" + Loc.T("ride.segment.demo") + "</color>";
            }
            else if (summary.RoutePersonalBest == true)
            {
                personalBest = true;
                line += "  ·  <color=#22C55E>" + Loc.T("ride.segment.new_best") + "</color>"
                    + (summary.PreviousRouteBestS is double before ? "  " + Loc.T("ride.finish.previous", U.Clock(before)) : string.Empty);
            }
            else if (summary.PreviousRouteBestS is double best)
            {
                line += "  ·  " + Loc.T("ride.finish.best", U.Clock(best));
            }

            return line;
        }

        private void BuildFigures(RectTransform card)
        {
            UnitSystem units = Riders.Units;
            string dash = "—";
            var figures = new (string key, string value)[]
            {
                ("summary.stat.time", U.Clock(summary.TimerTimeS)),
                ("summary.stat.distance", Riders.Distance(summary.DistanceM, "0.00")),
                ("summary.stat.climb", Units.Height(summary.AscentM, units).ToString("0") + " " + Units.HeightUnit(units)),
                ("summary.stat.avg_power", Mathf.RoundToInt((float)summary.AveragePowerW) + " W"),
                ("summary.stat.np", Mathf.RoundToInt((float)summary.NormalizedPowerW) + " W"),
                ("summary.stat.max_power", summary.MaxPowerW + " W"),
                ("summary.stat.if", summary.IntensityFactor.HasValue ? summary.IntensityFactor.Value.ToString("0.00") : dash),
                ("summary.stat.tss", summary.TrainingStressScore.HasValue ? Mathf.RoundToInt((float)summary.TrainingStressScore.Value).ToString() : dash),
                ("summary.stat.work", Mathf.RoundToInt((float)summary.WorkKilojoules) + " kJ"),
                ("summary.stat.cadence", Mathf.RoundToInt((float)summary.AverageCadenceRpm) + " rpm"),
                ("summary.stat.heart_rate", summary.AverageHeartRateBpm.HasValue ? Mathf.RoundToInt((float)summary.AverageHeartRateBpm.Value) + " " + Loc.T("hud.unit.bpm") : dash),
                ("summary.stat.speed", Units.Speed(summary.AverageSpeedMps, units).ToString("0.0") + " " + Units.SpeedUnit(units)),
            };

            const float tileW = 286f;
            for (int i = 0; i < figures.Length; i++)
            {
                float x = 38f + (i % 3) * tileW;
                float y = -FiguresTop - (i / 3) * FigurePitch;
                TMP_Text value = U.Text(card, "Value" + i, figures[i].value, UiType.H3, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(x, y), new Vector2(tileW - 14f, 38f));
                value.fontWeight = FontWeight.Medium;
                DemoShrink(value, 16f);
                TMP_Text label = U.Text(card, "Label" + i, Loc.T(figures[i].key), UiType.Label, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(x + 2f, y - 38f), new Vector2(tileW - 14f, 26f));
                DemoShrink(label, UiType.Floor);
            }
        }

        private void BuildZones(RectTransform card)
        {
            const float top = -(FiguresTop + 4f * FigurePitch + 18f);
            U.Text(card, "ZonesTitle", Loc.T(summary.ZoneUpperPercent != null ? "summary.zones.custom" : "summary.zones"), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(38f, top), new Vector2(ColumnWidth, 26f));
            int[]? zones = summary.TimeInZonesS;
            if (zones == null || zones.Length < PowerZones.Count)
            {
                U.Text(card, "ZonesNone", Loc.T("summary.zones.none"), UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(38f, top - 32f), new Vector2(ColumnWidth, 32f));
                return;
            }

            int total = 0;
            int most = 1;
            foreach (int seconds in zones)
            {
                total += seconds;
                most = Mathf.Max(most, seconds);
            }

            const float barLeft = 38f + 310f + 8f;
            const float barMax = 400f;
            for (int i = 0; i < PowerZones.Count; i++)
            {
                float y = top - 32f - i * 38f;
                TMP_Text label = U.Text(card, "Zone" + i, "Z" + (i + 1) + "  " + Loc.T("zones.name." + (i + 1)), UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(38f, y), new Vector2(barLeft - 46f, 32f));
                DemoShrink(label, UiType.Floor);
                U.Bar(card, "ZoneTrack" + i, new Color(1f, 1f, 1f, 0.08f), U.TopLeft, new Vector2(barLeft, y - 8f), new Vector2(barMax, 16f));
                U.Bar(card, "ZoneBar" + i, ZoneColours[i], U.TopLeft, new Vector2(barLeft, y - 8f), new Vector2(Mathf.Max(2f, barMax * zones[i] / most), 16f));
                string share = total > 0 ? Mathf.RoundToInt(100f * zones[i] / total) + " %" : "0 %";
                U.Text(card, "ZoneTime" + i, U.Clock(zones[i]) + "  <color=#FFFFFF7A>" + share + "</color>", UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(barLeft + barMax + 8f, y), new Vector2(180f, 32f));
            }
        }

        private void BuildPowerCurve(RectTransform card)
        {
            const float left = 960f;
            const float top = -146f;
            const float height = 124f;
            U.Text(card, "CurveTitle", Loc.T("summary.power_curve"), UiType.Label, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, top), new Vector2(ColumnWidth, 26f));
            List<BestEffort> curve = summary.PowerCurve ?? summary.BestEfforts;
            if (curve.Count == 0)
            {
                U.Text(card, "CurveNone", Loc.T("summary.zones.none"), UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, top - 32f), new Vector2(ColumnWidth, 32f));
                return;
            }

            double best = 1.0;
            foreach (BestEffort effort in curve)
            {
                best = Math.Max(best, effort.AveragePowerW);
            }

            float pitch = Mathf.Min(78f, (ColumnWidth - 20f) / curve.Count);
            float bottom = top - 56f - height; // room for the tallest bar's value under the title
            for (int i = 0; i < curve.Count; i++)
            {
                float barHeight = Mathf.Max(3f, (float)(height * curve[i].AveragePowerW / best));
                float x = left + i * pitch;
                Color barColour = curve[i].AveragePowerW >= best ? UiRuntime.ZycleRed : new Color(1f, 1f, 1f, 0.7f);
                U.Bar(card, "CurveBar" + i, barColour, U.TopLeft, new Vector2(x, bottom + barHeight), new Vector2(pitch - 10f, barHeight));
                U.Text(card, "CurveValue" + i, Mathf.RoundToInt((float)curve[i].AveragePowerW).ToString(), UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.TopLeft, new Vector2(x - 6f, bottom + barHeight + 27f), new Vector2(pitch + 2f, 26f));
                U.Text(card, "CurveWindow" + i, WindowLabel(curve[i].WindowSeconds), UiType.Caption, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Center, U.TopLeft, new Vector2(x - 6f, bottom - 4f), new Vector2(pitch + 2f, 24f));
            }
        }

        /// <summary>The segments with their time, power and best mark; returns the y under the list.</summary>
        private float BuildSegments(RectTransform card, float top)
        {
            const float left = 960f;
            List<SegmentTimeDto>? segments = summary.SegmentTimes;
            if (segments == null || segments.Count == 0)
            {
                return top;
            }

            U.Text(card, "SegmentsTitle", Loc.T("summary.segments"), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, top), new Vector2(ColumnWidth, 26f));
            int shown = Mathf.Min(segments.Count, MaxRows);
            for (int i = 0; i < shown; i++)
            {
                SegmentTimeDto segment = segments[i];
                float y = top - ListPitch - i * ListPitch;
                string kind = Loc.T(segment.Type == "sprint" ? "ride.segment.sprint" : "ride.segment.kom");
                string mark = !segment.Counts ? string.Empty
                    : segment.PersonalBest ? "<color=#22C55E>" + Loc.T("summary.best_mark") + "</color>"
                    : segment.PreviousBestS is double before ? "+" + U.Clock(segment.ElapsedS - before) : string.Empty;
                TMP_Text name = U.Text(card, "Segment" + i, "<color=#FFFFFF7A>" + kind + "</color>  " + Loc.Text(segment.Name), UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, y), new Vector2(440f, 32f));
                name.overflowMode = TextOverflowModes.Ellipsis;
                U.Text(card, "SegmentTime" + i, "<b>" + U.Clock(segment.ElapsedS) + "</b>   " + Mathf.RoundToInt((float)segment.AveragePowerW) + " W", UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(left + 440f, y), new Vector2(240f, 32f));
                U.Text(card, "SegmentMark" + i, mark, UiType.Label, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, U.TopLeft, new Vector2(left + 690f, y), new Vector2(170f, 32f));
            }

            float end = top - ListPitch - shown * ListPitch;
            if (segments.Count > shown)
            {
                U.Text(card, "SegmentsMore", Loc.T("summary.more", segments.Count - shown), UiType.Label, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, end), new Vector2(ColumnWidth, 26f));
                end -= 28f;
            }

            return end;
        }

        private void BuildLaps(RectTransform card, float top)
        {
            const float left = 960f;
            var rows = new List<SplitSummaryDto>();
            foreach (SplitSummaryDto lap in summary.Laps)
            {
                if (lap.Kind != RideSplitKind.Segment)
                {
                    rows.Add(lap);
                }
            }

            if (rows.Count <= 1)
            {
                return;
            }

            bool intervals = rows.Exists(r => r.Kind == RideSplitKind.Interval);
            U.Text(card, "LapsTitle", Loc.T(intervals ? "summary.intervals" : "summary.laps"), UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, top), new Vector2(ColumnWidth, 26f));
            // Rows down to 790 px from the top: above the buttons on the shortest canvas (20:9, 966 px).
            int room = Mathf.Max(2, Mathf.FloorToInt((top - ListPitch + 790f) / ListPitch));
            int shown = Mathf.Min(rows.Count, Mathf.Min(MaxRows + 2, room));
            for (int i = 0; i < shown; i++)
            {
                SplitSummaryDto lap = rows[i];
                float y = top - ListPitch - i * ListPitch;
                string label = lap.Name != null ? IntervalLabel(lap.Name) : Loc.T("summary.lap_n", i + 1);
                TMP_Text name = U.Text(card, "Lap" + i, label, UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, y), new Vector2(440f, 32f));
                name.overflowMode = TextOverflowModes.Ellipsis;
                U.Text(card, "LapTime" + i, "<b>" + U.Clock(lap.TimerTimeS) + "</b>   " + Mathf.RoundToInt((float)lap.AveragePowerW) + " W", UiType.Body, Color.white, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(left + 440f, y), new Vector2(240f, 32f));
                U.Text(card, "LapDistance" + i, Riders.Distance(lap.DistanceM, "0.00"), UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(left + 690f, y), new Vector2(170f, 32f));
            }

            if (rows.Count > shown)
            {
                U.Text(card, "LapsMore", Loc.T("summary.more", rows.Count - shown), UiType.Label, U.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(left, top - ListPitch - shown * ListPitch), new Vector2(ColumnWidth, 26f));
            }
        }

        /// <summary>OVERVIEW · CHART at the top right; only for a saved ride, whose FIT file the chart reads.</summary>
        private void BuildTabs(RectTransform card)
        {
            chart = U.Fill(card, "Chart", 36f, 146f, 36f, 128f);
            chart.gameObject.SetActive(false);
            if (stem == null)
            {
                return;
            }

            RectTransform tabs = U.Empty(controls!, "Tabs", U.TopRight, new Vector2(-36f, -88f), new Vector2(376f, 46f));
            overviewTab = U.Secondary(tabs, "OverviewTab", Loc.T("summary.tab.overview"), U.TopLeft, Vector2.zero, new Vector2(180f, 46f), UiType.Label);
            chartTab = U.Secondary(tabs, "ChartTab", Loc.T("summary.tab.chart"), U.TopRight, Vector2.zero, new Vector2(180f, 46f), UiType.Label);
            overviewTab.onClick.AddListener(() => ShowChart(false));
            chartTab.onClick.AddListener(() => ShowChart(true));
            U.SetMark((RectTransform)overviewTab.transform, true, true);
        }

        private void BuildButtons(RectTransform card)
        {
            Button done = U.Cta(card, "Done", Loc.T("summary.done"), U.BottomLeft, new Vector2(36f, 28f), new Vector2(240f, 56f), UiType.Action);
            done.onClick.AddListener(Done);
            float x = 292f;
            if (stem != null)
            {
                // SAVE puts the file in Download/ZSim (the picture in Pictures/ZSim) on Android and opens Save As on
                // Windows; SHARE opens Android's share menu.
                AddButton(card, "SaveImage", "summary.save_image", ref x, () => StartCoroutine(CaptureImage(false)));
                if (FileExport.CanShare)
                {
                    AddButton(card, "ShareImage", "summary.share_image", ref x, () => StartCoroutine(CaptureImage(true)));
                }

                if (FileExport.CanSave)
                {
                    AddButton(card, "SaveFit", "summary.save_fit", ref x, () => Report(FileExport.Save(RideFiles.FitPath(stem), FileKind.Ride)));
                }

                if (FileExport.CanShare)
                {
                    AddButton(card, "ShareFit", "summary.share_fit", ref x, () => Report(FileExport.Share(RideFiles.FitPath(stem), FileKind.Ride)));
                }

                if (Application.platform != RuntimePlatform.Android && Application.platform != RuntimePlatform.IPhonePlayer)
                {
                    AddButton(card, "OpenFolder", "summary.open_folder", ref x, () => Application.OpenURL("file:///" + RideFiles.Folder.Replace('\\', '/')));
                }
            }

            // The one-line message above the buttons, under the zones (left column): where the ride is, or what SAVE did.
            string saved = stem != null ? Loc.T("summary.saved_as", stem) : Loc.T("summary.not_saved", RideFiles.MinimumMovingTimeS.ToString("0"));
            status = U.Text(card, "Saved", saved, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(38f, 96f), new Vector2(880f, 32f));
            status.overflowMode = TextOverflowModes.Ellipsis;

            if (onDelete != null)
            {
                Button delete = U.Secondary(card, "Delete", Loc.T("summary.delete"), U.BottomRight, new Vector2(-36f, 28f), new Vector2(200f, 56f), UiType.Label);
                delete.onClick.AddListener(() => ShowDeleteConfirm(true));
            }
        }

        private void BuildConfirm(RectTransform backdrop)
        {
            if (onDelete == null)
            {
                return;
            }

            RectTransform panel = U.Fill(backdrop, "DeleteConfirmPanel", 0f, 0f, 0f, 0f);
            panel.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
            RectTransform card = U.Panel(panel, "ConfirmCard", U.Middle, Vector2.zero, new Vector2(600f, 260f));
            if (card.TryGetComponent(out Image image))
            {
                image.sprite = U.Solid ?? image.sprite;
                image.color = new Color(0.09f, 0.09f, 0.11f, 1f);
            }

            U.Text(card, "Title", Loc.T("summary.delete.title"), UiType.H2, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -26f), new Vector2(540f, 48f));
            U.Text(card, "Body", Loc.T("summary.delete.body"), UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -80f), new Vector2(540f, 66f), true);
            Button confirm = U.Primary(card, "Confirm", Loc.T("summary.delete.confirm"), U.BottomLeft, new Vector2(40f, 30f), new Vector2(240f, 52f), UiType.Label);
            Button cancel = U.Secondary(card, "Cancel", Loc.T("quit.cancel"), U.BottomRight, new Vector2(-40f, 30f), new Vector2(240f, 52f), UiType.Label);
            confirm.onClick.AddListener(() =>
            {
                Action? delete = onDelete;
                Close();
                delete?.Invoke();
            });
            cancel.onClick.AddListener(() => ShowDeleteConfirm(false));
            confirmPanel = panel.gameObject;
            confirmPanel.SetActive(false);
        }

        private static void AddButton(RectTransform parent, string name, string key, ref float x, UnityEngine.Events.UnityAction onClick)
        {
            Button button = U.Secondary(parent, name, Loc.T(key), U.BottomLeft, new Vector2(x, 28f), new Vector2(248f, 56f), UiType.Label);
            button.onClick.AddListener(onClick);
            x += 260f;
        }

        private void Report(FileOutcome outcome)
        {
            if (status == null || outcome.Message.Length == 0)
            {
                return;
            }

            status.SetText(outcome.Message);
            status.color = outcome.Ok ? U.Ok : U.Warn;
        }

        /// <summary>
        /// SAVE IMAGE and SHARE IMAGE: the summary as it shows, without its buttons, taken at the end of the
        /// frame and written next to the ride (rides/&lt;stem&gt;.png, which History deletes with the ride), then saved
        /// out or shared. The old <c>ScreenCapture.CaptureScreenshot(path)</c> failed on Android, which takes the name as
        /// relative to persistentDataPath and put the two paths end to end.
        /// </summary>
        private IEnumerator CaptureImage(bool share)
        {
            if (stem == null || capturing)
            {
                yield break;
            }

            capturing = true;
            controls?.gameObject.SetActive(false);
            Chart?.ShowControls(false);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(RideFiles.Folder, stem + ".png");
            string? error = null;
            Texture2D? shot = null;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(path, shot.EncodeToPNG());
                ZSimRuntime.Log.Info("Rides", "summary image " + path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                error = e.Message;
            }
            finally
            {
                if (shot != null)
                {
                    Destroy(shot);
                }

                controls?.gameObject.SetActive(true);
                Chart?.ShowControls(true);
                capturing = false;
            }

            if (error != null)
            {
                ZSimRuntime.Log.Warning("Rides", "summary image failed: " + error);
                Report(new FileOutcome(false, Loc.T("files.save_failed", error)));
                yield break;
            }

            yield return null;
            Report(share ? FileExport.Share(path, FileKind.Image) : FileExport.Save(path, FileKind.Image));
        }

        /// <summary>
        /// A full sample summary for the UI tour and the layout test: a route ride with a best, every figure, custom zones,
        /// the whole power curve, more segments and laps than the lists show. <paramref name="test"/> makes it an FTP test.
        /// </summary>
        public static RideSummaryDto Sample(bool test = false)
        {
            var dto = new RideSummaryDto
            {
                StartTimeUtc = new DateTime(2026, 11, 26, 17, 30, 0, DateTimeKind.Utc),
                EndTimeUtc = new DateTime(2026, 11, 26, 18, 25, 0, DateTimeKind.Utc),
                ElapsedTimeS = 3300,
                TimerTimeS = 3130,
                DistanceM = 25012.0,
                AscentM = 168.0,
                FtpW = 250,
                AveragePowerW = 212.4,
                MaxPowerW = 948,
                NormalizedPowerW = 231.8,
                IntensityFactor = 0.927,
                TrainingStressScore = 74.6,
                WorkKilojoules = 664.8,
                AverageCadenceRpm = 89.2,
                MaxCadenceRpm = 121,
                AverageHeartRateBpm = 152.3,
                MaxHeartRateBpm = 181,
                AverageSpeedMps = 7.99,
                MaxSpeedMps = 18.9,
                TimeInZonesS = new[] { 312, 640, 820, 760, 410, 150, 38 },
                ZoneUpperPercent = new[] { 55, 75, 88, 103, 120, 150 },
                PowerCurve = new List<BestEffort>(),
                RiderId = Riders.Active.Id,
                Mode = test ? "ftp_test" : "route",
                IsDemo = false,
                RouteId = "sea_azahar_coast",
                RouteName = "Seaside Loop",
                WorkoutName = test ? "FTP Test 20 min" : null,
                RouteTimeS = test ? (double?)null : 3130.0,
                RoutePersonalBest = test ? (bool?)null : true,
                PreviousRouteBestS = test ? (double?)null : 3184.0,
                FtpEstimateW = test ? 262 : (int?)null,
                SegmentTimes = new List<SegmentTimeDto>(),
            };
            int[] windows = { 1, 5, 15, 30, 60, 120, 300, 600, 1200, 1800, 3600 };
            double[] watts = { 948, 902, 744, 612, 455, 384, 322, 298, 271, 258, 0 };
            for (int i = 0; i < windows.Length - 1; i++)
            {
                dto.PowerCurve.Add(new BestEffort(windows[i], watts[i], 100 * i));
            }

            string[] names = { "Cap Rise", "Lighthouse Rise", "Harbour Sprint", "Cap Rise", "Lighthouse Rise", "Harbour Sprint", "Cap Rise", "Lighthouse Rise" };
            for (int i = 0; i < names.Length; i++)
            {
                dto.SegmentTimes.Add(new SegmentTimeDto
                {
                    Id = "segment" + i,
                    Name = names[i],
                    Type = names[i].Contains("Sprint") ? "sprint" : "kom",
                    LapIndex = i / 3,
                    ElapsedS = names[i].Contains("Sprint") ? 24.6 + i : 92.0 + 3 * i,
                    AveragePowerW = 300 + 7 * i,
                    PersonalBest = i % 3 == 0,
                    PreviousBestS = i % 3 == 0 ? (double?)null : 88.0 + 2 * i,
                    Counts = true,
                });
            }

            for (int i = 0; i < 9; i++)
            {
                dto.Laps.Add(new SplitSummaryDto
                {
                    Index = i,
                    Kind = test && i > 0 ? RideSplitKind.Interval : RideSplitKind.Lap,
                    Name = test ? (i == 0 ? "Warmup" : "IntervalsT " + ((i + 1) / 2) + (i % 2 == 1 ? " on" : " off")) : null,
                    StartOffsetS = 340 * i + 5 * i * (i - 1) / 2 + 10 * i,
                    TimerTimeS = 340 + 5 * i,
                    DistanceM = 2779.0 + 11 * i,
                    AveragePowerW = 205 + 3 * i,
                });
            }

            return dto;
        }

        // ---- helpers ----------------------------------------------------------------------------------------------------

        private static string ModeLabel(string? mode)
        {
            switch (mode)
            {
                case "route": return Loc.T("summary.mode.route");
                case "watt_lock": return Loc.T("summary.mode.watt_lock");
                case "workout": return Loc.T("summary.mode.workout");
                case "ftp_test":
                case "ramp_test": return Loc.T("summary.mode.test");
                case "race": return Loc.T("summary.mode.race");
                case "pace_partner": return Loc.T("summary.mode.pace_partner");
                case "time_trial": return Loc.T("summary.mode.time_trial");
                default: return Loc.T("summary.mode.free_ride");
            }
        }

        /// <summary>
        /// The engine names intervals by block type ("Warmup", "SteadyState", "IntervalsT 2 on", "IntervalsT 2 off"); the
        /// summary shows them in the app language. Any other name (an imported .zwo's text) goes through as written.
        /// </summary>
        private static string IntervalLabel(string name)
        {
            string[] parts = name.Split(' ');
            string kind = parts[0];
            if (parts.Length == 3 && int.TryParse(parts[1], out int n))
            {
                return Loc.T(parts[2] == "off" ? "summary.interval.off" : "summary.interval.on", n);
            }

            switch (kind)
            {
                case "Warmup": return Loc.T("workout.block.warmup");
                case "Cooldown": return Loc.T("workout.block.cooldown");
                case "Ramp": return Loc.T("workout.block.ramp");
                case "FreeRide": return Loc.T("workout.block.freeride");
                case "MaxEffort": return Loc.T("workout.block.maxeffort");
                case "SteadyState": return Loc.T("workout.block.steady");
                default: return Loc.Text(name);
            }
        }

        private static string WindowLabel(int seconds)
        {
            return seconds < 60 ? seconds + " s" : (seconds / 60) + " min";
        }

        private static void DemoShrink(TMP_Text text, float minSize)
        {
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = minSize;
            text.enableAutoSizing = true;
        }
    }
}
