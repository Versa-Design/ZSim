#nullable enable
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Every screen is laid out on a 1920 × 1080 reference canvas. With the scalers' width/height match of 0.5, a screen
    /// narrower than 16:9 got a canvas narrower than 1920 (about 1821 units at the tablet's 16:10, 1663 at 4:3), and the
    /// columns built for 1920 ran into each other. So every canvas scaler follows one rule: below 16:9 it
    /// matches the width (the canvas stays 1920 wide and grows taller), above 2.25 (21:9) it matches the height (the
    /// canvas stays 1080 high and grows wider), and in between it keeps the match it was built with. Applied when a scene
    /// loads, when the window changes size, once a second for canvases built by code, and at once by the code that
    /// builds them. The layout test sizes its canvases by <see cref="MatchFor"/> as well.
    /// </summary>
    public static class CanvasAspect
    {
        /// <summary>Narrower than this (16:9, with a little room for 1366 × 768 and the like), the canvas matches the width.</summary>
        public const float NarrowAspect = 16f / 9f - 0.01f;

        /// <summary>Wider than this (21:9 phones and monitors), the canvas matches the height.</summary>
        public const float WideAspect = 2.25f;

        /// <summary>The match for a screen of <paramref name="aspect"/> (width / height) and a scaler built with <paramref name="designed"/>.</summary>
        public static float MatchFor(float aspect, float designed)
        {
            return aspect < NarrowAspect ? 0f : aspect > WideAspect ? 1f : designed;
        }

        /// <summary>The match a scaler was built with (its current one until this class first changed it).</summary>
        public static float DesignedMatch(CanvasScaler scaler)
        {
            return scaler.TryGetComponent(out CanvasAspectMemory memory) ? memory.Designed : scaler.matchWidthOrHeight;
        }

        /// <summary>Records the match a scaler is built with (code that builds canvases at run time) and applies the rule.</summary>
        public static void SetDesigned(CanvasScaler scaler, float designed)
        {
            if (!scaler.TryGetComponent(out CanvasAspectMemory memory))
            {
                memory = scaler.gameObject.AddComponent<CanvasAspectMemory>();
            }

            memory.Designed = designed;
            Apply(scaler);
        }

        /// <summary>Applies the rule to one scaler for the current screen.</summary>
        public static void Apply(CanvasScaler scaler)
        {
            if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize || Screen.height <= 0)
            {
                return;
            }

            if (!scaler.TryGetComponent(out CanvasAspectMemory memory))
            {
                memory = scaler.gameObject.AddComponent<CanvasAspectMemory>();
                memory.Designed = scaler.matchWidthOrHeight;
            }

            float match = MatchFor((float)Screen.width / Screen.height, memory.Designed);
            if (scaler.matchWidthOrHeight != match)
            {
                scaler.matchWidthOrHeight = match;
            }
        }

        /// <summary>Applies the rule to every canvas scaler, inactive ones included.</summary>
        public static void ApplyAll()
        {
            foreach (CanvasScaler scaler in Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Apply(scaler);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("CanvasAspect");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.AddComponent<CanvasAspectWatcher>();
            SceneManager.sceneLoaded += (_, _) => ApplyAll();
            ApplyAll();
        }
    }

    /// <summary>The match a canvas scaler was built with, kept by <see cref="CanvasAspect"/> before it changes it.</summary>
    public sealed class CanvasAspectMemory : MonoBehaviour
    {
        public float Designed = 0.5f;
    }

    /// <summary>Re-applies <see cref="CanvasAspect"/> when the window changes size and once a second (canvases built by code).</summary>
    public sealed class CanvasAspectWatcher : MonoBehaviour
    {
        private int width;
        private int height;
        private float next;

        private void Update()
        {
            if (Screen.width == width && Screen.height == height && Time.unscaledTime < next)
            {
                return;
            }

            width = Screen.width;
            height = Screen.height;
            next = Time.unscaledTime + 1f;
            CanvasAspect.ApplyAll();
        }
    }
}
