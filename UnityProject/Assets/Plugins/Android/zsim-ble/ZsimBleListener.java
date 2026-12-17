package eu.zycle.zsim.ble;

/**
 * Receives every event of {@link ZsimBle} as one text line: the event kind, then its fields, separated by
 * {@link ZsimBle#SEP} (U+001F). The line format is documented on {@link ZsimBle} and parsed in C# by
 * ZSim.Core.Devices.Android.AndroidBleProtocol; one string per event keeps the JNI crossing to a single argument.
 *
 * <p>Implemented in C# by an AndroidJavaProxy (ZSim.Unity.Devices.Android.AndroidBleEventProxy), which copies the line
 * and posts it to Unity's main thread through MainThreadQueue. Called on the plugin's "zsim-ble" HandlerThread, one
 * call at a time and in order; the GATT callbacks of the stack (Binder threads) and the scan callbacks (main looper)
 * are moved onto that thread first.
 */
public interface ZsimBleListener {
    void onEvent(String line);
}
