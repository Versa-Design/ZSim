#nullable enable
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Unity.Avatars;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The Zycle splash over the Home scene on the first start of the app: brand background, the horizontal logo
    /// centred, fade in 0.4 s, hold 1.2 s, fade out 0.4 s, skippable by any key or tap; shown once per app run.
    /// With -zsimMenuShots or -zsimUiTour it captures itself mid-hold so the screenshot sets carry it.
    /// Behind the still logo it builds the helmet meshes, one style a frame (about 0.1 s each on the laptop), so the
    /// Garage's helmet pictures and the first ride do not stall for them; the hold lasts until they are built, at most
    /// <see cref="MaxWarmS"/> longer than usual. A skip leaves the rest to be built when first worn.
    /// </summary>
    public sealed class SplashOverlay : MonoBehaviour
    {
        private static bool shownThisRun;

        [SerializeField] private CanvasGroup? group;
        [SerializeField] private float fadeInS = 0.4f;
        [SerializeField] private float holdS = 1.2f;
        [SerializeField] private float fadeOutS = 0.4f;

        private const float MaxWarmS = 2f;

        private bool skipped;

        /// <summary>True while the splash covers the screen (menus wait for it).</summary>
        public static bool IsShowing { get; private set; }

        private void Start()
        {
            if (group == null || shownThisRun)
            {
                gameObject.SetActive(false);
                return;
            }

            shownThisRun = true;
            IsShowing = true;
            group.alpha = 0f;
            StartCoroutine(Run());
        }

        private void Update()
        {
            if (!IsShowing || AppFlow.IsScripted)
            {
                return;
            }

            if (UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject != null)
            {
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            }

            bool key = Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
            bool pointer = Pointer.current != null && Pointer.current.press.wasPressedThisFrame;
            if (key || pointer)
            {
                skipped = true;
            }
        }

        private void OnDestroy()
        {
            // Home can go while the splash still shows (scripted runs, tests): the flag must not outlive it.
            IsShowing = false;
        }

        private IEnumerator Run()
        {
            yield return Fade(0f, 1f, fadeInS);
            string? shots = AppFlow.ArgumentAfter("-zsimMenuShots") ?? AppFlow.ArgumentAfter("-zsimUiTour");
            float held = 0f;
            bool captured = shots == null;
            var styles = (HelmetStyle[])System.Enum.GetValues(typeof(HelmetStyle));
            int next = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while ((held < holdS || (next < styles.Length && held < holdS + MaxWarmS)) && !skipped)
            {
                if (next < styles.Length)
                {
                    HelmetBuilder.Build(styles[next]);
                    next++;
                    if (next == styles.Length)
                    {
                        ZSimRuntime.Log.Info("App", "helmets built behind the splash in " + clock.ElapsedMilliseconds + " ms");
                    }
                }

                held += Time.unscaledDeltaTime;
                if (!captured && held > 0.3f)
                {
                    captured = true;
                    Directory.CreateDirectory(shots!);
                    string path = Path.Combine(shots!, "00-splash.png");
                    ScreenCapture.CaptureScreenshot(path);
                    ZSimRuntime.Log.Info("App", "splash capture " + path);
                }

                yield return null;
            }

            yield return Fade(1f, 0f, fadeOutS);
            IsShowing = false;
            FindFirstObjectByType<HomeMenu>()?.FocusRide();
            gameObject.SetActive(false);
        }

        private IEnumerator Fade(float from, float to, float seconds)
        {
            float t = 0f;
            while (t < seconds && !(skipped && to > from))
            {
                t += Time.unscaledDeltaTime;
                if (group != null)
                {
                    group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds));
                }

                yield return null;
            }

            if (group != null)
            {
                group.alpha = to;
            }
        }
    }
}
