#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ZSim.Core.Devices.Android;
using ZSim.Core.Diagnostics;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.Android;
#endif

namespace ZSim.Unity.Devices.Android
{
    /// <summary>
    /// The runtime Bluetooth permissions of this phone's API level (<see cref="AndroidBlePermissionPlan"/>: BLUETOOTH_SCAN and
    /// BLUETOOTH_CONNECT on Android 12+, ACCESS_FINE_LOCATION on Android 10 and 11), checked and requested with
    /// UnityEngine.Android.Permission. The scanner and the connector of <see cref="AndroidBle"/> ask by themselves before
    /// the first scan or connection; <see cref="Request"/> is for an explicit "Allow" button. One system prompt at a time;
    /// results arrive on the main thread. In the editor and on other platforms nothing is needed and everything reports
    /// granted.
    /// </summary>
    public static class AndroidBlePermissions
    {
        private static int apiLevel = -1;
#if UNITY_ANDROID && !UNITY_EDITOR
        private static readonly object Gate = new object();
        private static readonly List<Waiter> Waiters = new List<Waiter>();
        private static AndroidPermissionRequest? inFlight;

        // A prompt Unity never finished answering stops blocking new requests after this long.
        private static readonly long StalePromptTicks = 60L * System.Diagnostics.Stopwatch.Frequency;

        // A tap on RESCAN or RETRY cannot happen behind a system dialog: a prompt still "in flight" after this long is one
        // Unity never finished (seen under HyperOS) and is asked again.
        private static readonly long StaleOnTapTicks = 5L * System.Diagnostics.Stopwatch.Frequency;
        private static long inFlightSince;

        // Kept until the prompt is answered: Unity's Java side holds only the proxy.
        private static PermissionCallbacks? callbacks;
#endif

        /// <summary>Build.VERSION.SDK_INT; 0 in the editor and on other platforms.</summary>
        public static int ApiLevel
        {
            get
            {
                if (apiLevel < 0)
                {
#if UNITY_ANDROID && !UNITY_EDITOR
                    apiLevel = AndroidJniThreads.Call(() =>
                    {
                        using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                        {
                            return version.GetStatic<int>("SDK_INT");
                        }
                    });
#else
                    apiLevel = 0;
#endif
                }

                return apiLevel;
            }
        }

        public static AndroidBlePermissionPlan Plan
        {
            get { return AndroidBlePermissionPlan.For(ApiLevel); }
        }

        /// <summary>A prompt is up (or Unity has not reported every answer yet).</summary>
        public static bool IsRequestPending
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                lock (Gate)
                {
                    return inFlight != null;
                }
#else
                return false;
#endif
            }
        }

        public static bool AreGranted
        {
            get { return Missing().Count == 0; }
        }

        /// <summary>The adapter the core client asks through.</summary>
        internal static IAndroidBlePermissions Gateway { get; } = new PermissionGateway();

        /// <summary>The runtime permissions not granted yet, in request order (one JNI call per permission).</summary>
        public static IReadOnlyList<string> Missing()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidBlePermissionPlan plan = Plan;
            return AndroidJniThreads.Call(() => plan.Missing(Permission.HasUserAuthorizedPermission));
#else
            return Array.Empty<string>();
#endif
        }

        /// <summary>
        /// Shows the system prompt for the missing permissions; <paramref name="onGranted"/> or <paramref name="onDenied"/>
        /// (with what is still missing) runs on the main thread afterwards. Joins a prompt that is already up, unless
        /// <paramref name="fromTap"/> and it has been up for 5 s: then it is abandoned and asked again. After two refusals
        /// Android stops showing the prompt and answers "denied" at once: the rider must allow it in Settings.
        /// </summary>
        public static void Request(Action onGranted, Action<IReadOnlyList<string>> onDenied, bool fromTap = false)
        {
            if (onGranted == null)
            {
                throw new ArgumentNullException(nameof(onGranted));
            }

            if (onDenied == null)
            {
                throw new ArgumentNullException(nameof(onDenied));
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            IReadOnlyList<string> missing = Missing();
            if (missing.Count == 0)
            {
                ZSimRuntime.MainThread.Post(onGranted);
                return;
            }

            List<Waiter>? abandoned = null;
            bool start;
            lock (Gate)
            {
                if (inFlight != null && System.Diagnostics.Stopwatch.GetTimestamp() - inFlightSince > (fromTap ? StaleOnTapTicks : StalePromptTicks))
                {
                    abandoned = Waiters.ToList();
                    Waiters.Clear();
                    inFlight = null;
                }

                Waiters.Add(new Waiter(onGranted, onDenied));
                start = inFlight == null;
                if (start)
                {
                    inFlight = new AndroidPermissionRequest(missing);
                    inFlightSince = System.Diagnostics.Stopwatch.GetTimestamp();
                }
            }

            if (abandoned != null)
            {
                Finish(abandoned);
            }

            if (!start)
            {
                return;
            }

            var created = new PermissionCallbacks();
            created.PermissionGranted += name => Answer(name, true);
            created.PermissionDenied += name => Answer(name, false);
            created.PermissionRequestDismissed += name => Answer(name, false);
            callbacks = created;
            AndroidBle.Log.Add(LogLevel.Info, AndroidBleLogSource.Transport, "permission prompt: " + string.Join(", ", missing.Select(AndroidBlePermissionPlan.ShortName)));
            Permission.RequestUserPermissions(missing.ToArray(), created);
#else
            onGranted();
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Unity's permission callbacks come from the Android UI thread: finish on the main thread.
        private static void Answer(string permission, bool granted)
        {
            ZSimRuntime.MainThread.Post(() => OnAnswer(permission, granted));
        }

        private static void OnAnswer(string permission, bool granted)
        {
            List<Waiter> done;
            lock (Gate)
            {
                if (inFlight == null || !inFlight.Record(permission, granted))
                {
                    return;
                }

                inFlight = null;
                callbacks = null;
                done = Waiters.ToList();
                Waiters.Clear();
            }

            Finish(done);
        }

        // What is granted now decides, not only the answers Unity reported.
        private static void Finish(List<Waiter> waiters)
        {
            IReadOnlyList<string> still = Missing();
            AndroidBle.Log.Add(
                still.Count == 0 ? LogLevel.Info : LogLevel.Warning,
                AndroidBleLogSource.Transport,
                still.Count == 0 ? "permissions granted" : "permissions missing after the prompt: " + string.Join(", ", still.Select(AndroidBlePermissionPlan.ShortName)));
            foreach (Waiter waiter in waiters)
            {
                if (still.Count == 0)
                {
                    waiter.OnGranted();
                }
                else
                {
                    waiter.OnDenied(still);
                }
            }
        }
#endif

        private readonly struct Waiter
        {
            public Waiter(Action onGranted, Action<IReadOnlyList<string>> onDenied)
            {
                OnGranted = onGranted;
                OnDenied = onDenied;
            }

            public Action OnGranted { get; }

            public Action<IReadOnlyList<string>> OnDenied { get; }
        }

        private sealed class PermissionGateway : IAndroidBlePermissions
        {
            public IReadOnlyList<string> Missing
            {
                get { return AndroidBlePermissions.Missing(); }
            }

            public void Request(Action<IReadOnlyList<string>> onResult)
            {
                AndroidBlePermissions.Request(() => onResult(Array.Empty<string>()), onResult);
            }
        }
    }
}
