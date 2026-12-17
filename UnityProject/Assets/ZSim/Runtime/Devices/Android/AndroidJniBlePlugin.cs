#if UNITY_ANDROID && !UNITY_EDITOR
#nullable enable
using System;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Scripting;
using ZSim.Core.Devices.Android;
using ZSim.Core.Diagnostics;

namespace ZSim.Unity.Devices.Android
{
    /// <summary>
    /// <see cref="IAndroidBlePlugin"/> over JNI: the Java singleton eu.zycle.zsim.ble.ZsimBle (compiled by Unity's Gradle
    /// build from Assets/Plugins/Android/zsim-ble) through AndroidJavaObject. Every Java method returns at once; the
    /// outcomes come back as event lines through <see cref="AndroidBleEventProxy"/>. Never passes null to Java (Unity cannot
    /// resolve a method signature from a null argument).
    /// </summary>
    internal sealed class AndroidJniBlePlugin : IAndroidBlePlugin
    {
        public const string PluginClass = "eu.zycle.zsim.ble.ZsimBle";

        private readonly AndroidJavaObject plugin;

        // Java holds the proxy; this reference keeps its C# side alive for the life of the app.
        private AndroidBleEventProxy? proxy;

        public AndroidJniBlePlugin()
        {
            using (var type = new AndroidJavaClass(PluginClass))
            {
                plugin = type.CallStatic<AndroidJavaObject>("getInstance");
            }
        }

        public string? Initialize(Action<string> onEvent, int operationTimeoutMs, int discoveryTimeoutMs, int disconnectTimeoutMs)
        {
            proxy = new AndroidBleEventProxy(onEvent);
            AndroidBleEventProxy bound = proxy;
            string? failure = AndroidJniThreads.Call(() =>
                plugin.Call<string>("initialize", AndroidApplication.currentContext, bound, operationTimeoutMs, discoveryTimeoutMs, disconnectTimeoutMs));
            return string.IsNullOrEmpty(failure) ? null : failure;
        }

        public void Shutdown()
        {
            AndroidJniThreads.Run(() => plugin.Call("shutdown"));
        }

        public int GetAdapterState()
        {
            return AndroidJniThreads.Call(() => plugin.Call<int>("getAdapterState"));
        }

        public bool IsLocationEnabled()
        {
            return AndroidJniThreads.Call(() => plugin.Call<bool>("isLocationEnabled"));
        }

        public int GetSdkInt()
        {
            return AndroidJniThreads.Call(() => plugin.Call<int>("getSdkInt"));
        }

        public int GetBondState(string address)
        {
            string value = address ?? string.Empty;
            return AndroidJniThreads.Call(() => plugin.Call<int>("getBondState", value));
        }

        public int StartScan(string[] serviceUuids, string[] names, int scanMode)
        {
            string[] services = serviceUuids ?? Array.Empty<string>();
            string[] exact = names ?? Array.Empty<string>();
            return AndroidJniThreads.Call(() => plugin.Call<int>("startScan", services, exact, scanMode));
        }

        public void StopScan()
        {
            AndroidJniThreads.Run(() => plugin.Call("stopScan"));
        }

        public int Connect(int connection, string address, int timeoutMs, int retries, int retryDelayMs)
        {
            string value = address ?? string.Empty;
            return AndroidJniThreads.Call(() => plugin.Call<int>("connect", connection, value, timeoutMs, retries, retryDelayMs));
        }

        public int RequestMtu(int connection, int operation, int mtu)
        {
            return AndroidJniThreads.Call(() => plugin.Call<int>("requestMtu", connection, operation, mtu));
        }

        public int Discover(int connection, int operation, bool refreshCache)
        {
            return AndroidJniThreads.Call(() => plugin.Call<int>("discoverServices", connection, operation, refreshCache));
        }

        public int SetNotification(int connection, int operation, string service, string characteristic, int mode)
        {
            string serviceUuid = service ?? string.Empty;
            string characteristicUuid = characteristic ?? string.Empty;
            return AndroidJniThreads.Call(() => plugin.Call<int>("setNotification", connection, operation, serviceUuid, characteristicUuid, mode));
        }

        public int Read(int connection, int operation, string service, string characteristic)
        {
            string serviceUuid = service ?? string.Empty;
            string characteristicUuid = characteristic ?? string.Empty;
            return AndroidJniThreads.Call(() => plugin.Call<int>("read", connection, operation, serviceUuid, characteristicUuid));
        }

        public int Write(int connection, int operation, string service, string characteristic, string hex, bool withResponse)
        {
            string serviceUuid = service ?? string.Empty;
            string characteristicUuid = characteristic ?? string.Empty;
            string value = hex ?? string.Empty;
            return AndroidJniThreads.Call(() => plugin.Call<int>("write", connection, operation, serviceUuid, characteristicUuid, value, withResponse));
        }

        public void Disconnect(int connection)
        {
            AndroidJniThreads.Run(() => plugin.Call("disconnect", connection));
        }
    }

    /// <summary>
    /// Implements eu.zycle.zsim.ble.ZsimBleListener. The plugin calls it on its "zsim-ble" thread; the one String argument
    /// is read with raw JNI (no reflection, no boxing per argument, nothing that IL2CPP stripping could remove) and handed to
    /// the sink, AndroidBleClient.OnPluginEvent, which only posts it to MainThreadQueue. Exceptions never cross into Java.
    /// </summary>
    [Preserve]
    internal sealed class AndroidBleEventProxy : AndroidJavaProxy
    {
        public const string ListenerInterface = "eu.zycle.zsim.ble.ZsimBleListener";

        private readonly Action<string> sink;

        public AndroidBleEventProxy(Action<string> sink)
            : base(ListenerInterface)
        {
            this.sink = sink ?? throw new ArgumentNullException(nameof(sink));
        }

        [Preserve]
        public override IntPtr Invoke(string methodName, IntPtr javaArgs)
        {
            if (methodName != "onEvent")
            {
                return base.Invoke(methodName, javaArgs);
            }

            try
            {
                if (javaArgs == IntPtr.Zero || AndroidJNI.GetArrayLength(javaArgs) < 1)
                {
                    return IntPtr.Zero;
                }

                IntPtr element = AndroidJNI.GetObjectArrayElement(javaArgs, 0);
                if (element == IntPtr.Zero)
                {
                    return IntPtr.Zero;
                }

                string line = AndroidJNI.GetStringChars(element);
                AndroidJNI.DeleteLocalRef(element);
                if (!string.IsNullOrEmpty(line))
                {
                    sink(line);
                }
            }
            catch (Exception exception)
            {
                AndroidBle.Log.Add(LogLevel.Error, AndroidBleLogSource.Transport, "event proxy failed: " + exception.GetType().Name + ": " + exception.Message);
            }

            return IntPtr.Zero;
        }
    }

    /// <summary>JNI from the right thread: Unity's main thread is attached to the Java VM; any other thread is attached for the call.</summary>
    internal static class AndroidJniThreads
    {
        public static T Call<T>(Func<T> call)
        {
            if (ZSimRuntime.IsInitialized && ZSimRuntime.MainThread.IsOwnerThread)
            {
                return call();
            }

            T result = default!;
            AndroidJNI.InvokeAttached(() => result = call());
            return result;
        }

        public static void Run(Action call)
        {
            if (ZSimRuntime.IsInitialized && ZSimRuntime.MainThread.IsOwnerThread)
            {
                call();
                return;
            }

            AndroidJNI.InvokeAttached(call);
        }
    }
}
#endif
