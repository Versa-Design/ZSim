#nullable enable
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ZSim.Unity.Demo
{
    /// <summary>What the screenshot script drives on the demo ride.</summary>
    public interface IDemoRideControls
    {
        void ShiftUp();

        void ShiftDown();

        /// <summary>Camera preset numbers: 1 rear-high, 5 drone orbit, 7 handlebar.</summary>
        void SetCameraPreset(int preset);
    }

    /// <summary>
    /// Unattended capture of the demo ride: enabled by the command-line flag <c>-zsimDemoScript</c>,
    /// writes PNG files at fixed moments into <c>-zsimShots &lt;dir&gt;</c> (default: persistentDataPath/screenshots/stamp)
    /// at <c>-zsimShotSize WxH</c> (default 1920x1080), shifts up before the gear shot, switches camera presets,
    /// then quits. Without the flag the component does nothing.
    /// </summary>
    public sealed class DemoScreenshotScript : MonoBehaviour
    {
        [Serializable]
        public struct Step
        {
            public float TimeS;
            public string FileName;
            public int CameraPreset;
            public bool ShiftUp;
            public bool Capture;
        }

        [SerializeField] private MonoBehaviour? controls;
        [SerializeField] private float quitAfterS = 63f;
        [SerializeField]
        private Step[] steps =
        {
            new Step { TimeS = 0f, CameraPreset = 1 },
            new Step { TimeS = 5f, FileName = "01-start-hud", Capture = true },
            new Step { TimeS = 20f, FileName = "02-riding-camera1", Capture = true },
            new Step { TimeS = 28f, ShiftUp = true },
            new Step { TimeS = 30f, FileName = "03-after-shift-gear", Capture = true },
            new Step { TimeS = 40f, CameraPreset = 5 },
            new Step { TimeS = 45f, FileName = "04-camera5-drone", Capture = true },
            new Step { TimeS = 55f, CameraPreset = 7 },
            new Step { TimeS = 60f, FileName = "05-camera7-handlebar", Capture = true },
        };

        /// <summary>The short run of -zsimWorldShots: the three cameras within twelve seconds, for looking at one place of a route (with -zsimRoute and -zsimStartM).</summary>
        private static readonly Step[] WorldSteps =
        {
            new Step { TimeS = 0f, CameraPreset = 1 },
            new Step { TimeS = 5f, FileName = "w1-rear", Capture = true },
            new Step { TimeS = 5.5f, CameraPreset = 5 },
            new Step { TimeS = 8f, FileName = "w2-drone", Capture = true },
            new Step { TimeS = 8.5f, CameraPreset = 7 },
            new Step { TimeS = 11f, FileName = "w3-handlebar", Capture = true },
        };

        /// <summary>
        /// The benchmark run (-zsimBench &lt;seconds&gt;): the default chase camera, one
        /// picture at 8 s, the <c>Perf</c> lines every 5 s, and the player quits after the given seconds (60 by default).
        /// </summary>
        private static readonly Step[] BenchSteps =
        {
            new Step { TimeS = 8f, FileName = "bench", Capture = true },
        };

        public static bool IsEnabled => HasArgument("-zsimDemoScript");

        public string OutputDirectory { get; private set; } = string.Empty;

        private void Start()
        {
            if (!IsEnabled)
            {
                enabled = false;
                return;
            }

            OutputDirectory = ArgumentAfter("-zsimShots")
                ?? Path.Combine(Application.persistentDataPath, "screenshots", DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(OutputDirectory);
            (int w, int h)? asked = ParseSize(ArgumentAfter("-zsimShotSize"));
            int w;
            int h;
            if (asked == null && Application.isMobilePlatform)
            {
                // A phone or tablet keeps its own screen, so the run measures what the rider sees.
                (w, h) = (Screen.width, Screen.height);
            }
            else
            {
                (w, h) = asked ?? (1920, 1080);
                Screen.SetResolution(w, h, FullScreenMode.Windowed);
            }
            ZSimRuntime.Log.Info("DemoScript", "screenshot script: " + w + "x" + h + " into " + OutputDirectory);
            StartCoroutine(Run());
        }

        private float windowStartedAt;
        private int windowFrames;
        private float windowMaxMs;

        /// <summary>Frame-time report every five seconds, so the player log shows the budget on this machine.</summary>
        private void Update()
        {
            if (!enabled)
            {
                return;
            }

            windowFrames++;
            windowMaxMs = Mathf.Max(windowMaxMs, Time.unscaledDeltaTime * 1000f);
            float elapsed = Time.unscaledTime - windowStartedAt;
            if (elapsed >= 5f)
            {
                float meanMs = elapsed * 1000f / windowFrames;
                ZSimRuntime.Log.Info("DemoScript", "frames: mean " + meanMs.ToString("F2") + " ms (" + (1000f / meanMs).ToString("F0")
                    + " fps), max " + windowMaxMs.ToString("F1") + " ms over " + windowFrames + " frames at " + Screen.width + "x" + Screen.height);
                windowStartedAt = Time.unscaledTime;
                windowFrames = 0;
                windowMaxMs = 0f;
            }
        }

        private IEnumerator Run()
        {
            var ride = controls as IDemoRideControls;
            // The clock starts after the first frame: a big world (W1) takes seconds to build in it, and the cameras need
            // the timeline's seconds to settle on the rider.
            yield return null;
            float started = Time.unscaledTime;
            windowStartedAt = started;
            bool worldShots = HasArgument("-zsimWorldShots");
            var split = controls as DemoRideController;
            if (split != null && split.IsSplit && split.Engine != null && (split.Engine.BoostsEnabled || split.Engine.RaceGoal.Kind != ZSim.Core.Ride.RaceGoalKind.None))
            {
                yield return RunRace(split, started);
                yield break;
            }

            bool bench = HasArgument("-zsimBench");
            float benchS = 60f;
            if (bench && float.TryParse(ArgumentAfter("-zsimBench"), System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out float askedS) && askedS > 0f)
            {
                benchS = askedS;
            }

            foreach (Step step in bench ? BenchSteps : worldShots ? WorldSteps : steps)
            {
                while (Time.unscaledTime - started < step.TimeS)
                {
                    yield return null;
                }

                if (step.CameraPreset > 0)
                {
                    ride?.SetCameraPreset(step.CameraPreset);
                    ZSimRuntime.Log.Info("DemoScript", "t=" + step.TimeS + " camera preset " + step.CameraPreset);
                }

                if (step.ShiftUp)
                {
                    ride?.ShiftUp();
                    ZSimRuntime.Log.Info("DemoScript", "t=" + step.TimeS + " shift up");
                }

                if (step.Capture && !string.IsNullOrEmpty(step.FileName))
                {
                    // Two frames so a camera or HUD change is rendered before the capture.
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    string path = Path.Combine(OutputDirectory, step.FileName + ".png");
                    SaveScreen(path);
                    ZSimRuntime.Log.Info("DemoScript", "t=" + step.TimeS + " capture " + path);
                    yield return null;
                }
            }

            while (Time.unscaledTime - started < (bench ? benchS : worldShots ? 12f : quitAfterS))
            {
                yield return null;
            }

            ZSimRuntime.Log.Info("DemoScript", "done, quitting");
            Application.Quit();
        }

        /// <summary>
        /// The scripted split-screen race (-zsimSplit with -zsimRaceKm, -zsimRaceMin or -zsimBoosts): pictures are
        /// taken when things happen, not at fixed times: the first gate ahead, a boost in a rider's slot, a boost
        /// running, the time of a time race up, the finish line ahead, the results. Quits after the results or after
        /// seven minutes.
        /// </summary>
        private IEnumerator RunRace(DemoRideController ride, float started)
        {
            const float limitS = 420f;
            ZSim.Core.Ride.RideEngine engine = ride.Engine!;
            ZSimRuntime.Log.Info("DemoScript", "race script: " + engine.RaceGoal + ", " + engine.BoostGates.Count + " gates in the engine, " + ride.BoostGateCount + " in the world");
            while (Time.unscaledTime - started < 5f)
            {
                yield return null;
            }

            yield return Capture("r1-start");
            if (engine.BoostsEnabled)
            {
                // A boost in every slot for the picture (Lightweight, Slipstream, DRS, Ballast in seat order); the demo riders then
                // use them by themselves, the Ballast on the first descent.
                for (int i = 0; i < ride.SplitRiders.Count; i++)
                {
                    engine.GrantBoost(i, (ZSim.Core.Ride.BoostKind)(1 + (i % 4)));
                }

                yield return Capture("r1-boosts-held");
            }

            bool gate = false;
            bool held = false;
            bool running = false;
            bool timeUp = false;
            bool line = false;
            int used = 0;
            int lastPickups = 0;
            while (Time.unscaledTime - started < limitS && ride.State != ZSim.Core.Ride.RideState.Finished)
            {
                System.Collections.Generic.IReadOnlyList<ZSim.Unity.Split.SplitRider> riders = ride.SplitRiders;
                double leaderS = 0.0;
                double nearestFinish = double.MaxValue;
                bool anyHeld = false;
                bool anyRunning = false;
                int pickups = 0;
                for (int i = 0; i < riders.Count; i++)
                {
                    ZSim.Unity.Split.SplitRider rider = riders[i];
                    if (rider.Rank == 1)
                    {
                        leaderS = rider.State.PositionS;
                    }

                    anyHeld |= rider.Boost.Held != ZSim.Core.Ride.BoostKind.None;
                    anyRunning |= rider.Boost.AnyActive;
                    pickups += rider.Boost.Pickups;
                    if (!double.IsNaN(rider.ToFinishM) && !rider.HasFinished)
                    {
                        nearestFinish = Math.Min(nearestFinish, rider.ToFinishM);
                    }
                }

                if (pickups != lastPickups)
                {
                    lastPickups = pickups;
                    ZSimRuntime.Log.Info("DemoScript", "t=" + ride.ElapsedS.ToString("0.0", CultureInfo.InvariantCulture) + " boosts picked up so far: " + pickups);
                }

                if (anyRunning && !running)
                {
                    used++;
                }

                if (!gate && engine.BoostsEnabled)
                {
                    foreach (double gateS in engine.BoostGates)
                    {
                        if (gateS - leaderS > 15.0 && gateS - leaderS < 60.0)
                        {
                            gate = true;
                            yield return Capture("r2-gate-ahead");
                            break;
                        }
                    }
                }

                if (!held && anyHeld)
                {
                    held = true;
                    yield return Capture("r3-boost-held");
                }

                if (!running && anyRunning)
                {
                    running = true;
                    yield return Capture("r4-boost-running");
                }

                if (!timeUp && engine.RaceTimeUp)
                {
                    timeUp = true;
                    yield return Capture("r5-time-up");
                }

                if (!line && nearestFinish < 70.0)
                {
                    line = true;
                    yield return Capture("r6-finish-line");
                }

                yield return null;
            }

            float ended = Time.unscaledTime;
            while (Time.unscaledTime - ended < 2.5f)
            {
                yield return null;
            }

            yield return Capture("r7-results");
            var summary = new System.Text.StringBuilder();
            for (int i = 0; i < ride.SplitRiders.Count; i++)
            {
                ZSim.Unity.Split.SplitRider rider = ride.SplitRiders[i];
                summary.Append(i > 0 ? "; " : string.Empty).Append(rider.Seat.Name).Append(" place ").Append(rider.Rank)
                    .Append(rider.HasFinished ? " in " + rider.FinishTimeS.ToString("0.0", CultureInfo.InvariantCulture) + " s" : " not finished")
                    .Append(", ").Append((rider.State.DistanceM / 1000.0).ToString("0.00", CultureInfo.InvariantCulture)).Append(" km, ")
                    .Append(rider.Boost.Pickups).Append(" boosts");
            }

            ZSimRuntime.Log.Info("DemoScript", "race over: " + ride.State + " (" + engine.FinishReason + ") after " + ride.ElapsedS.ToString("0.0", CultureInfo.InvariantCulture)
                + " s, finish arch raised " + ride.HasRaisedFinishArch + ", a boost seen running " + (used > 0) + ". " + summary);
            ZSimRuntime.Log.Info("DemoScript", "done, quitting");
            Application.Quit();
        }

        private IEnumerator Capture(string name)
        {
            // A moment so the change that triggered the picture is rendered first (the pane HUD refreshes ten times a second).
            yield return new WaitForSecondsRealtime(0.3f);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(OutputDirectory, name + ".png");
            SaveScreen(path);
            ZSimRuntime.Log.Info("DemoScript", "capture " + path);
            yield return null;
        }

        private static bool HasArgument(string flag)
        {
            foreach (string arg in ZSim.Unity.App.AppFlow.Args)
            {
                if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string? ArgumentAfter(string flag)
        {
            string[] args = ZSim.Unity.App.AppFlow.Args;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        /// <summary>
        /// Saves the screen to <paramref name="path"/>. On a phone or tablet Unity reads the screenshot path as relative to
        /// the app's folder, so the picture is read back and written here instead (call after the frame has rendered). The bench's
        /// camera pictures and the split lobby's picture use it too.
        /// </summary>
        internal static void SaveScreen(string path)
        {
            if (!Application.isMobilePlatform)
            {
                ScreenCapture.CaptureScreenshot(path);
                return;
            }

            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                File.WriteAllBytes(path, shot.EncodeToPNG());
            }
            finally
            {
                Destroy(shot);
            }
        }

        private static (int, int)? ParseSize(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            string[] parts = text!.ToLowerInvariant().Split('x');
            if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h) && w > 0 && h > 0)
            {
                return (w, h);
            }

            return null;
        }
    }
}
