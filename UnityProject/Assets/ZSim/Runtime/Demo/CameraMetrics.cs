#nullable enable
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using ZSim.Unity.App;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Objective smoothness check for the scripted run (-zsimDemoScript): the main camera's frame-to-frame vertical
    /// and horizontal position steps and pitch steps between 5 s and 35 s (no preset change in that window), logged
    /// as max and p95 with the mean speed, plus five frames 100 ms apart captured at 24 s when -zsimShots is set.
    /// Runs after Cinemachine's late update so it reads the final camera transform.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CameraMetrics : MonoBehaviour
    {
        private const float WindowStartS = 5f;
        private const float WindowEndS = 35f;
        private const float SequenceAtS = 24f;

        [SerializeField] private DemoRideController? ride;

        private readonly List<float> verticalSteps = new List<float>();
        private readonly List<float> horizontalSteps = new List<float>();
        private readonly List<float> pitchSteps = new List<float>();
        private Vector3 lastPosition;
        private float lastPitch;
        private bool hasLast;
        private bool reported;
        private float started;
        private double speedSum;
        private int speedCount;
        private string? shots;
        private int sequence;
        private float nextSequenceAt;

        private void Start()
        {
            if (!AppFlow.HasFlag("-zsimDemoScript"))
            {
                enabled = false;
                return;
            }

            shots = AppFlow.ArgumentAfter("-zsimShots");
            started = Time.unscaledTime;
        }

        private void LateUpdate()
        {
            Camera? camera = Camera.main;
            if (camera == null)
            {
                return;
            }

            float t = Time.unscaledTime - started;
            Transform cam = camera.transform;
            float pitch = cam.eulerAngles.x;
            if (hasLast && t >= WindowStartS && t <= WindowEndS)
            {
                Vector3 step = cam.position - lastPosition;
                verticalSteps.Add(Mathf.Abs(step.y));
                horizontalSteps.Add(new Vector2(step.x, step.z).magnitude);
                pitchSteps.Add(Mathf.Abs(Mathf.DeltaAngle(lastPitch, pitch)));
                if (ride != null)
                {
                    speedSum += ride.SpeedMps;
                    speedCount++;
                }
            }

            lastPosition = cam.position;
            lastPitch = pitch;
            hasLast = true;

            if (!reported && t > WindowEndS && verticalSteps.Count > 0)
            {
                reported = true;
                float meanSpeed = speedCount > 0 ? (float)(speedSum / speedCount) * 3.6f : 0f;
                ZSimRuntime.Log.Info("Camera", "smoothness over " + verticalSteps.Count + " frames (5-35 s, mean " + meanSpeed.ToString("F1") + " km/h): vertical step max "
                    + (Max(verticalSteps) * 100f).ToString("F2") + " cm, p95 " + (Percentile(verticalSteps, 0.95f) * 100f).ToString("F2") + " cm; horizontal step max "
                    + (Max(horizontalSteps) * 100f).ToString("F1") + " cm, p95 " + (Percentile(horizontalSteps, 0.95f) * 100f).ToString("F1") + " cm; pitch step max "
                    + Max(pitchSteps).ToString("F3") + " deg, p95 " + Percentile(pitchSteps, 0.95f).ToString("F3") + " deg");
            }

            if (shots != null && sequence < 5 && t >= SequenceAtS && Time.unscaledTime >= nextSequenceAt)
            {
                sequence++;
                nextSequenceAt = Time.unscaledTime + 0.1f;
                // Through the texture route on a phone or tablet: the raw path got doubled there.
                StartCoroutine(SaveAtEndOfFrame(Path.Combine(shots, "cam-seq-" + sequence + ".png")));
            }
        }

        private static System.Collections.IEnumerator SaveAtEndOfFrame(string path)
        {
            yield return new WaitForEndOfFrame();
            DemoScreenshotScript.SaveScreen(path);
        }

        private static float Max(List<float> values)
        {
            float max = 0f;
            foreach (float v in values)
            {
                max = Mathf.Max(max, v);
            }

            return max;
        }

        private static float Percentile(List<float> values, float p)
        {
            var sorted = new List<float>(values);
            sorted.Sort();
            int index = Mathf.Clamp(Mathf.CeilToInt(p * sorted.Count) - 1, 0, sorted.Count - 1);
            return sorted[index];
        }
    }
}
