#nullable enable
using System.Globalization;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZSim.Core.Quality;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Frame times on every device: a <c>Perf</c> log line every five seconds in a ride or the benchmark
    /// (so <c>adb logcat</c> and the player log carry it), and, with the test tools' FPS switch on, a small readout at the
    /// top of the screen: frames per second, mean and 95th-percentile frame time over the last second, the 3-D view's
    /// resolution and render scale, and the tier. Lives for the whole run.
    /// </summary>
    public sealed class PerfMonitor : MonoBehaviour
    {
        private const float ReadoutPeriodS = 0.5f;
        private const float LogPeriodS = 5f;

        private readonly FrameStats second = new FrameStats(300);
        private readonly FrameStats window = new FrameStats(1024);
        private float readoutAt;
        private float logAt;
        private int skipFrames;
        private string scene = string.Empty;
        private TextMeshProUGUI? readout;
        private GameObject? readoutRoot;
        private ProfilerRecorder drawCalls;
        private ProfilerRecorder triangles;
        private ProfilerRecorder setPasses;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<PerfMonitor>() != null)
            {
                return;
            }

            var host = new GameObject("ZSim Perf");
            DontDestroyOnLoad(host);
            host.AddComponent<PerfMonitor>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            scene = SceneManager.GetActiveScene().name;
            drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            setPasses = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            drawCalls.Dispose();
            triangles.Dispose();
            setPasses.Dispose();
        }

        private void OnSceneLoaded(Scene loaded, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
            {
                return;
            }

            // The load's own long frames (a world takes seconds to build) are not the ride's frame times.
            scene = loaded.name;
            skipFrames = 3;
            second.Clear();
            window.Clear();
            readoutAt = Time.unscaledTime + ReadoutPeriodS;
            logAt = Time.unscaledTime + LogPeriodS;
        }

        private void Update()
        {
            if (skipFrames > 0)
            {
                skipFrames--;
                return;
            }

            float ms = Time.unscaledDeltaTime * 1000f;
            float now = Time.unscaledTime;
            if (ms > 1000f)
            {
                // A frame over a second is a load (a world builds in one frame), not riding: start the windows afresh.
                second.Clear();
                window.Clear();
                readoutAt = now + ReadoutPeriodS;
                logAt = now + LogPeriodS;
                return;
            }

            second.Add(ms);
            window.Add(ms);

            bool shown = TestTools.FpsShown;
            if (shown && now >= readoutAt)
            {
                ShowReadout();
                second.Clear();
                readoutAt = now + ReadoutPeriodS;
            }
            else if (!shown && readoutRoot != null && readoutRoot.activeSelf)
            {
                readoutRoot.SetActive(false);
            }

            if (now >= logAt)
            {
                if (scene == AppFlow.DemoRideScene || scene == AppFlow.BenchmarkScene)
                {
                    ZSimRuntime.Log.Info("Perf", Line(window, includeCounters: true));
                }

                window.Clear();
                logAt = now + LogPeriodS;
            }
        }

        private string Line(FrameStats stats, bool includeCounters)
        {
            float scale = QualityTierController.CurrentRenderScale;
            int w = Mathf.RoundToInt(Screen.width * scale);
            int h = Mathf.RoundToInt(Screen.height * scale);
            string tier = QualityTierController.Applied?.ToString() ?? "?";
            var c = CultureInfo.InvariantCulture;
            string text = stats.Fps.ToString("F0", c) + " fps, mean " + stats.MeanMs.ToString("F1", c) + " ms, p95 "
                + stats.PercentileMs(0.95f).ToString("F1", c) + " ms, max " + stats.MaxMs.ToString("F1", c) + " ms, "
                + w + "x" + h + " (scale " + scale.ToString("F2", c) + " of " + Screen.width + "x" + Screen.height + "), " + tier;
            if (includeCounters)
            {
                text += ", cap " + Application.targetFrameRate + ", display "
                    + Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value) + " Hz";
                if (drawCalls.Valid && drawCalls.LastValue > 0)
                {
                    text += ", draws " + drawCalls.LastValue + ", setpass " + setPasses.LastValue + ", tris "
                        + (triangles.LastValue / 1000) + "k";
                }

                text += ", " + scene;
            }

            return text;
        }

        private void ShowReadout()
        {
            if (readout == null)
            {
                BuildReadout();
            }

            if (readoutRoot != null && !readoutRoot.activeSelf)
            {
                readoutRoot.SetActive(true);
            }

            readout!.SetText(Line(second, includeCounters: false));
        }

        private void BuildReadout()
        {
            readoutRoot = new GameObject("Frame Readout");
            readoutRoot.transform.SetParent(transform, false);
            var canvas = readoutRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = readoutRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            CanvasAspect.SetDesigned(scaler, 0.5f);

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(readoutRoot.transform, false);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -6f);
            rect.sizeDelta = new Vector2(760f, 30f);
            var image = panel.GetComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.6f);
            image.raycastTarget = false;

            var label = new GameObject("Text", typeof(RectTransform));
            label.transform.SetParent(panel.transform, false);
            var labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(10f, 0f);
            labelRect.offsetMax = new Vector2(-10f, 0f);
            readout = label.AddComponent<TextMeshProUGUI>();
            readout.fontSize = 17f;
            readout.color = new Color(0.55f, 1f, 0.6f);
            readout.alignment = TextAlignmentOptions.Center;
            readout.raycastTarget = false;
            readout.textWrappingMode = TextWrappingModes.NoWrap;
        }
    }
}
