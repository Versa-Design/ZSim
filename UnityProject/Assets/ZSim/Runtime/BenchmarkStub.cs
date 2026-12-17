#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity
{
    /// <summary>
    /// Stub of the golden-route benchmark: parks the camera at each of six fixed
    /// positions for a few seconds, records the frame times and logs mean and 95th percentile per position.
    /// The route, the screenshots and tools/perf/last.csv arrive with the benchmark runner; the camera
    /// positions here are placeholders in an empty scene.
    /// </summary>
    public sealed class BenchmarkStub : MonoBehaviour
    {
        private const int MaxSamples = 4096;

        [SerializeField] private Camera? targetCamera;
        [SerializeField] private Transform[] fixedCameraPositions = Array.Empty<Transform>();
        [SerializeField, Min(1f)] private float secondsPerPosition = 5f;
        [SerializeField] private bool loop = true;

        private readonly List<float> frameTimesMs = new List<float>(MaxSamples);
        private readonly float[] sorted = new float[MaxSamples];
        private int positionIndex = -1;
        private float positionStartedAt;
        private float lastMeanMs;
        private float lastP95Ms;
        private bool finished;
        private GUIStyle? labelStyle;

        private void Start()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            ZSimRuntime.Log.Info("Benchmark", "stub started: " + fixedCameraPositions.Length + " positions, "
                + secondsPerPosition + " s each, " + Screen.width + "x" + Screen.height + ", quality level "
                + QualitySettings.names[QualitySettings.GetQualityLevel()]);
            MoveToNextPosition();
        }

        private void Update()
        {
            if (finished)
            {
                return;
            }

            if (frameTimesMs.Count < MaxSamples)
            {
                frameTimesMs.Add(Time.unscaledDeltaTime * 1000f);
            }

            if (Time.unscaledTime - positionStartedAt >= secondsPerPosition)
            {
                ReportPosition();
                MoveToNextPosition();
            }
        }

        private void MoveToNextPosition()
        {
            frameTimesMs.Clear();
            positionStartedAt = Time.unscaledTime;
            if (fixedCameraPositions.Length == 0)
            {
                positionIndex = 0;
                return;
            }

            positionIndex++;
            if (positionIndex >= fixedCameraPositions.Length)
            {
                if (!loop)
                {
                    finished = true;
                    ZSimRuntime.Log.Info("Benchmark", "stub finished");
                    return;
                }

                positionIndex = 0;
            }

            Transform target = fixedCameraPositions[positionIndex];
            if (targetCamera != null && target != null)
            {
                targetCamera.transform.SetPositionAndRotation(target.position, target.rotation);
            }
        }

        private void ReportPosition()
        {
            int n = frameTimesMs.Count;
            if (n == 0)
            {
                return;
            }

            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                sorted[i] = frameTimesMs[i];
                sum += frameTimesMs[i];
            }

            Array.Sort(sorted, 0, n);
            lastMeanMs = sum / n;
            lastP95Ms = sorted[Math.Min(n - 1, (int)(n * 0.95f))];
            ZSimRuntime.Log.Info("Benchmark", "position " + (positionIndex + 1) + "/" + Math.Max(1, fixedCameraPositions.Length)
                + ": " + n + " frames, mean " + lastMeanMs.ToString("F2") + " ms (" + (1000f / lastMeanMs).ToString("F0")
                + " fps), p95 " + lastP95Ms.ToString("F2") + " ms");
        }

        private void OnGUI()
        {
            labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 20 };
            float fps = Time.unscaledDeltaTime > 0f ? 1f / Time.unscaledDeltaTime : 0f;
            string text = "ZSim benchmark stub | position " + (positionIndex + 1) + "/" + Math.Max(1, fixedCameraPositions.Length)
                + " | " + fps.ToString("F0") + " fps now | last: mean " + lastMeanMs.ToString("F1") + " ms, p95 "
                + lastP95Ms.ToString("F1") + " ms | " + QualitySettings.names[QualitySettings.GetQualityLevel()];
            GUI.Label(new Rect(16f, 16f, Screen.width - 32f, 32f), text, labelStyle);
        }
    }
}
