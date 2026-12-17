package eu.zycle.zsim.ble;

import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothManager;
import android.bluetooth.le.BluetoothLeScanner;
import android.bluetooth.le.ScanCallback;
import android.bluetooth.le.ScanFilter;
import android.bluetooth.le.ScanRecord;
import android.bluetooth.le.ScanResult;
import android.bluetooth.le.ScanSettings;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.PackageManager;
import android.location.LocationManager;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.ParcelUuid;
import android.util.Log;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.UUID;

/**
 * Bluetooth LE central for ZSim on Android. One process-wide instance,
 * driven from C# through AndroidJavaObject by ZSim.Unity.Devices.Android.AndroidJniBlePlugin; the policy (timeouts on
 * the C# side, scan multiplexing and throttling, permissions, reconnection) lives in
 * ZSim.Core.Devices.Android.AndroidBleClient. This class only talks to the Android stack.
 *
 * <p><b>Threading.</b> Every public method may be called from any thread and returns at once: it validates its
 * arguments and posts the work to the "zsim-ble" HandlerThread, where all state lives. The return value reports only
 * argument and state errors ({@link #OK} or a negative E_ code); the outcome arrives later as an event. GATT callbacks
 * are delivered on the same thread (connectGatt with a Handler) and scan callbacks are re-posted to it, so events reach
 * the listener one at a time and in order.
 *
 * <p><b>GATT queue.</b> Android runs one GATT operation per connection at a time and refuses a second one. Each
 * connection ({@link ZsimBleLink}) keeps a FIFO of operations, starts the next one only when the callback of the
 * current one has arrived, and fails an operation whose callback does not come within the operation timeout so that
 * the queue never stalls. Notifications are not operations and arrive at any time.
 *
 * <p><b>Events</b> (fields separated by {@link #SEP}; hex is lower case without separators; UUIDs are the 36-character
 * lower-case form; a status is a GATT status from the stack when 0 or more and an E_ code of this class when negative):
 * <ul>
 * <li>{@code adapter state}: ADAPTER_* code.</li>
 * <li>{@code scan address rssi connectable(0|1) name serviceUuids serviceData}: one advertisement merged with its scan
 * response; serviceUuids is a comma-separated list, serviceData a comma-separated list of {@code uuid=hex}.</li>
 * <li>{@code scanFailed code}: ScanCallback error code (1 to 6) or an E_ code; the scan is over.</li>
 * <li>{@code connected connection bondState attempts}: the link is up (BluetoothDevice.BOND_* code).</li>
 * <li>{@code disconnected connection status requested(0|1) wasConnected(0|1)}: the link is down or the attempt failed;
 * the GATT object is closed. Always the last event of a connection.</li>
 * <li>{@code done connection operation status value data}: an operation completed. value is the MTU for an MTU request;
 * data is the hex value of a read, or the services of a discovery as
 * {@code service=characteristic/properties,characteristic/properties;service=...} (properties: the Core octet).</li>
 * <li>{@code notify connection service characteristic hex}: a notification or indication.</li>
 * <li>{@code mtu connection mtu}: the MTU changed outside a request (exchange started by the peripheral).</li>
 * <li>{@code bond address state previous}: a bond state broadcast (this plugin never starts bonding).</li>
 * <li>{@code log level message}: 0 debug, 1 info, 2 warning, 3 error.</li>
 * </ul>
 */
public final class ZsimBle {
    /** Field separator of the event lines (U+001F, unit separator). */
    public static final char SEP = '\u001f';

    public static final int ADAPTER_UNSUPPORTED = 0;
    public static final int ADAPTER_OFF = 1;
    public static final int ADAPTER_TURNING_ON = 2;
    public static final int ADAPTER_ON = 3;
    public static final int ADAPTER_TURNING_OFF = 4;

    public static final int OK = 0;
    public static final int E_NOT_INITIALIZED = -1;
    public static final int E_ADAPTER_OFF = -2;
    public static final int E_UNSUPPORTED = -3;
    public static final int E_BAD_ARGUMENT = -4;
    public static final int E_NOT_CONNECTED = -5;
    public static final int E_PERMISSION = -6;
    public static final int E_NOT_FOUND = -7;
    public static final int E_NOT_PERMITTED = -8;
    public static final int E_BUSY = -9;
    public static final int E_TIMEOUT = -10;
    public static final int E_DISCONNECTED = -11;
    public static final int E_INTERNAL = -12;
    public static final int E_DUPLICATE = -13;
    public static final int E_CLOSED = -14;

    public static final int NOTIFY_OFF = 0;
    public static final int NOTIFY_NOTIFICATIONS = 1;
    public static final int NOTIFY_INDICATIONS = 2;

    static final String TAG = "ZSimBle";
    static final int LOG_DEBUG = 0;
    static final int LOG_INFO = 1;
    static final int LOG_WARNING = 2;
    static final int LOG_ERROR = 3;

    private static final int SEEN_DEVICES = 256;
    private static final char[] HEX = "0123456789abcdef".toCharArray();
    private static ZsimBle instance;

    private final Object lock = new Object();
    private volatile ZsimBleListener listener;
    private volatile Handler handler;
    private volatile Context context;
    private volatile BluetoothAdapter adapter;
    private volatile boolean leSupported;
    volatile int operationTimeoutMs = 8000;
    volatile int discoveryTimeoutMs = 15000;
    volatile int disconnectTimeoutMs = 3000;

    // The fields below are touched on the handler thread only.
    private final HashMap<Integer, ZsimBleLink> links = new HashMap<>();

    // Devices seen in scans, most recent last: connecting through the scanned object keeps the address type the stack
    // learnt (a random static address is otherwise taken for a public one).
    private final LinkedHashMap<String, BluetoothDevice> seen = new LinkedHashMap<String, BluetoothDevice>(64, 0.75f, true) {
        @Override
        protected boolean removeEldestEntry(Map.Entry<String, BluetoothDevice> eldest) {
            return size() > SEEN_DEVICES;
        }
    };
    private Scan scan;
    private BroadcastReceiver receiver;

    private ZsimBle() {
    }

    public static synchronized ZsimBle getInstance() {
        if (instance == null) {
            instance = new ZsimBle();
        }

        return instance;
    }

    /**
     * Binds the plugin to the application and to {@code listener}, starting a new session: links and the scan of an
     * earlier session are closed first, without events. Returns null when Bluetooth LE can be used, else the reason.
     */
    public String initialize(Context context, ZsimBleListener listener, int operationTimeoutMs, int discoveryTimeoutMs, int disconnectTimeoutMs) {
        if (context == null) {
            return "no Android context";
        }

        Handler h;
        synchronized (lock) {
            if (operationTimeoutMs > 0) {
                this.operationTimeoutMs = operationTimeoutMs;
            }

            if (discoveryTimeoutMs > 0) {
                this.discoveryTimeoutMs = discoveryTimeoutMs;
            }

            if (disconnectTimeoutMs > 0) {
                this.disconnectTimeoutMs = disconnectTimeoutMs;
            }

            if (handler == null) {
                HandlerThread thread = new HandlerThread("zsim-ble");
                thread.start();
                handler = new Handler(thread.getLooper());
            }

            h = handler;
            if (this.context == null) {
                Context application = context.getApplicationContext();
                this.context = application != null ? application : context;
                leSupported = this.context.getPackageManager().hasSystemFeature(PackageManager.FEATURE_BLUETOOTH_LE);
                BluetoothManager manager = (BluetoothManager) this.context.getSystemService(Context.BLUETOOTH_SERVICE);
                adapter = manager != null ? manager.getAdapter() : null;
                registerReceiver(h);
            }

            this.listener = null;
        }

        final ZsimBleListener bound = listener;
        h.post(new Runnable() {
            @Override
            public void run() {
                closeAll();
                ZsimBle.this.listener = bound;
                int state = getAdapterState();
                emit(new StringBuilder(16).append("adapter").append(SEP).append(state).toString());
                log(LOG_INFO, "initialized: API " + Build.VERSION.SDK_INT + ", " + Build.MANUFACTURER + " " + Build.MODEL
                    + ", adapter state " + state + (leSupported ? "" : ", no Bluetooth LE"));
            }
        });
        if (!leSupported) {
            return "this device has no Bluetooth LE";
        }

        if (adapter == null) {
            return "this device has no Bluetooth adapter";
        }

        return null;
    }

    /** Stops the scan and closes every link; no event is delivered once this returns. Idempotent. */
    public void shutdown() {
        listener = null;
        Handler h = handler;
        if (h != null) {
            h.post(new Runnable() {
                @Override
                public void run() {
                    closeAll();
                }
            });
        }
    }

    /** ADAPTER_* code. Needs no runtime permission. */
    public int getAdapterState() {
        BluetoothAdapter a = adapter;
        if (a == null || !leSupported) {
            return ADAPTER_UNSUPPORTED;
        }

        try {
            return mapAdapterState(a.getState());
        } catch (RuntimeException e) {
            return ADAPTER_OFF;
        }
    }

    /** Location services on (scans return nothing without them on Android 10 and 11). */
    public boolean isLocationEnabled() {
        Context c = context;
        if (c == null) {
            return false;
        }

        try {
            LocationManager manager = (LocationManager) c.getSystemService(Context.LOCATION_SERVICE);
            return manager != null && manager.isLocationEnabled();
        } catch (RuntimeException e) {
            return false;
        }
    }

    public int getSdkInt() {
        return Build.VERSION.SDK_INT;
    }

    /** BluetoothDevice.BOND_* code of {@code address}, or a negative E_ code (E_PERMISSION without BLUETOOTH_CONNECT). */
    public int getBondState(String address) {
        BluetoothAdapter a = adapter;
        String normalized = normalizeAddress(address);
        if (a == null || normalized == null) {
            return E_BAD_ARGUMENT;
        }

        try {
            return a.getRemoteDevice(normalized).getBondState();
        } catch (SecurityException e) {
            return E_PERMISSION;
        } catch (RuntimeException e) {
            return E_INTERNAL;
        }
    }

    /**
     * Replaces the running scan, if any, with one filtered on any of {@code serviceUuids} or any of {@code names} (exact
     * advertised name); both empty scans for everything. {@code scanMode} is a ScanSettings.SCAN_MODE_* value (ZSim uses
     * SCAN_MODE_LOW_LATENCY). Results arrive as "scan" events, a failure as "scanFailed". Every call is a scan start for
     * Android's limit of five starts per 30 s: the C# side throttles.
     */
    public int startScan(String[] serviceUuids, String[] names, int scanMode) {
        Handler h = handler;
        if (h == null || context == null) {
            return E_NOT_INITIALIZED;
        }

        if (adapter == null || !leSupported) {
            return E_UNSUPPORTED;
        }

        final ArrayList<ScanFilter> filters = new ArrayList<>();
        final ScanSettings settings;
        try {
            if (serviceUuids != null) {
                for (String uuid : serviceUuids) {
                    if (uuid != null && uuid.length() > 0) {
                        filters.add(new ScanFilter.Builder().setServiceUuid(ParcelUuid.fromString(uuid)).build());
                    }
                }
            }

            if (names != null) {
                for (String name : names) {
                    if (name != null && name.length() > 0) {
                        filters.add(new ScanFilter.Builder().setDeviceName(name).build());
                    }
                }
            }

            settings = new ScanSettings.Builder().setScanMode(scanMode).setReportDelay(0).build();
        } catch (IllegalArgumentException e) {
            return E_BAD_ARGUMENT;
        }

        h.post(new Runnable() {
            @Override
            public void run() {
                startScanNow(filters, settings);
            }
        });
        return OK;
    }

    public void stopScan() {
        Handler h = handler;
        if (h != null) {
            h.post(new Runnable() {
                @Override
                public void run() {
                    stopScanNow();
                }
            });
        }
    }

    /**
     * Opens connection number {@code connection} (chosen by the caller, unique per session) to {@code address}: a direct
     * connection (autoConnect false) over TRANSPORT_LE, never bonding. GATT status 133 before the link is up closes the
     * GATT object and tries again after {@code retryDelayMs}, at most {@code retries} more times, all within
     * {@code timeoutMs}. Ends with "connected" and, eventually, "disconnected"; or with "disconnected" alone.
     */
    public int connect(final int connection, String address, final int timeoutMs, final int retries, final int retryDelayMs) {
        Handler h = handler;
        if (h == null || context == null) {
            return E_NOT_INITIALIZED;
        }

        if (adapter == null || !leSupported) {
            return E_UNSUPPORTED;
        }

        final String normalized = normalizeAddress(address);
        if (normalized == null || connection <= 0 || timeoutMs <= 0) {
            return E_BAD_ARGUMENT;
        }

        h.post(new Runnable() {
            @Override
            public void run() {
                connectNow(connection, normalized, timeoutMs, Math.max(0, retries), Math.max(0, retryDelayMs));
            }
        });
        return OK;
    }

    /** Requests an ATT MTU; "done" carries the MTU in force afterwards (Android 14 and later always ask for 517 themselves). */
    public int requestMtu(int connection, int operation, int mtu) {
        if (mtu < 23 || mtu > 517) {
            return E_BAD_ARGUMENT;
        }

        return enqueue(connection, ZsimBleOp.mtu(operation, mtu));
    }

    /** Discovers every service; with {@code refreshCache} the stack's GATT cache is cleared first (hidden API, best effort). */
    public int discoverServices(int connection, int operation, boolean refreshCache) {
        return enqueue(connection, ZsimBleOp.discover(operation, refreshCache));
    }

    /** Writes the CCCD (0x2902) of a characteristic: NOTIFY_OFF (00 00), NOTIFY_NOTIFICATIONS (01 00) or NOTIFY_INDICATIONS (02 00). */
    public int setNotification(int connection, int operation, String service, String characteristic, int mode) {
        UUID serviceUuid = parseUuid(service);
        UUID characteristicUuid = parseUuid(characteristic);
        if (serviceUuid == null || characteristicUuid == null || mode < NOTIFY_OFF || mode > NOTIFY_INDICATIONS) {
            return E_BAD_ARGUMENT;
        }

        return enqueue(connection, ZsimBleOp.notification(operation, serviceUuid, characteristicUuid, mode));
    }

    public int read(int connection, int operation, String service, String characteristic) {
        UUID serviceUuid = parseUuid(service);
        UUID characteristicUuid = parseUuid(characteristic);
        if (serviceUuid == null || characteristicUuid == null) {
            return E_BAD_ARGUMENT;
        }

        return enqueue(connection, ZsimBleOp.read(operation, serviceUuid, characteristicUuid));
    }

    /** Writes {@code hex} with a Write Request ({@code withResponse}: WRITE_TYPE_DEFAULT) or a Write Command (WRITE_TYPE_NO_RESPONSE). */
    public int write(int connection, int operation, String service, String characteristic, String hex, boolean withResponse) {
        UUID serviceUuid = parseUuid(service);
        UUID characteristicUuid = parseUuid(characteristic);
        byte[] value = parseHex(hex);
        if (serviceUuid == null || characteristicUuid == null || value == null) {
            return E_BAD_ARGUMENT;
        }

        return enqueue(connection, ZsimBleOp.write(operation, serviceUuid, characteristicUuid, value, withResponse));
    }

    /** Closes the link (disconnect, then close); queued operations fail. "disconnected" follows with requested = 1. */
    public void disconnect(final int connection) {
        Handler h = handler;
        if (h == null) {
            return;
        }

        h.post(new Runnable() {
            @Override
            public void run() {
                ZsimBleLink link = links.get(connection);
                if (link != null) {
                    link.disconnect();
                } else {
                    emitDisconnected(connection, OK, true, false);
                }
            }
        });
    }

    Context context() {
        return context;
    }

    void emit(String line) {
        ZsimBleListener target = listener;
        if (target == null) {
            return;
        }

        try {
            target.onEvent(line);
        } catch (Throwable t) {
            Log.w(TAG, "listener failed", t);
        }
    }

    void emitDone(int connection, int operation, int status, int value, String data) {
        StringBuilder line = new StringBuilder(data != null ? 48 + data.length() : 48);
        line.append("done").append(SEP).append(connection).append(SEP).append(operation).append(SEP).append(status)
            .append(SEP).append(value).append(SEP);
        if (data != null) {
            line.append(data);
        }

        emit(line.toString());
    }

    void emitDisconnected(int connection, int status, boolean requested, boolean wasConnected) {
        emit(new StringBuilder(40).append("disconnected").append(SEP).append(connection).append(SEP).append(status)
            .append(SEP).append(requested ? 1 : 0).append(SEP).append(wasConnected ? 1 : 0).toString());
    }

    void log(int level, String message) {
        int priority = level == LOG_ERROR ? Log.ERROR : level == LOG_WARNING ? Log.WARN : level == LOG_INFO ? Log.INFO : Log.DEBUG;
        Log.println(priority, TAG, message);
        StringBuilder line = new StringBuilder(message.length() + 8).append("log").append(SEP).append(level).append(SEP);
        appendClean(line, message);
        emit(line.toString());
    }

    void removeLink(int connection, ZsimBleLink link) {
        if (links.get(connection) == link) {
            links.remove(connection);
        }
    }

    static String describeStatus(int status) {
        switch (status) {
            case OK: return "ok";
            case E_TIMEOUT: return "timeout";
            case E_ADAPTER_OFF: return "adapter off";
            case E_PERMISSION: return "permission missing";
            case E_DISCONNECTED: return "disconnected";
            case E_CLOSED: return "closed";
            case 8: return "status 8, supervision timeout";
            case 19: return "status 19, terminated by the peripheral";
            case 22: return "status 22, terminated by this phone";
            case 62: return "status 62, failed to establish";
            case 133: return "status 133, GATT_ERROR";
            default: return "status " + status;
        }
    }

    static String normalizeAddress(String address) {
        if (address == null) {
            return null;
        }

        String upper = address.trim().toUpperCase(Locale.ROOT).replace('-', ':');
        return BluetoothAdapter.checkBluetoothAddress(upper) ? upper : null;
    }

    static UUID parseUuid(String text) {
        if (text == null) {
            return null;
        }

        try {
            return UUID.fromString(text.trim());
        } catch (IllegalArgumentException e) {
            return null;
        }
    }

    /** Even number of hex digits, either case, no separators; the empty string is zero octets; null when malformed. */
    static byte[] parseHex(String hex) {
        if (hex == null || (hex.length() & 1) != 0) {
            return null;
        }

        byte[] value = new byte[hex.length() / 2];
        for (int i = 0; i < value.length; i++) {
            int high = Character.digit(hex.charAt(2 * i), 16);
            int low = Character.digit(hex.charAt((2 * i) + 1), 16);
            if (high < 0 || low < 0) {
                return null;
            }

            value[i] = (byte) ((high << 4) | low);
        }

        return value;
    }

    static void appendHex(StringBuilder line, byte[] value) {
        if (value == null) {
            return;
        }

        for (byte b : value) {
            line.append(HEX[(b >> 4) & 0x0F]).append(HEX[b & 0x0F]);
        }
    }

    /** Appends {@code text} with control characters (the separator among them) replaced by spaces. */
    static void appendClean(StringBuilder line, String text) {
        if (text == null) {
            return;
        }

        for (int i = 0; i < text.length(); i++) {
            char c = text.charAt(i);
            line.append(c < 0x20 || c == 0x7F ? ' ' : c);
        }
    }

    private static int mapAdapterState(int state) {
        switch (state) {
            case BluetoothAdapter.STATE_ON:
                return ADAPTER_ON;
            case BluetoothAdapter.STATE_TURNING_ON:
                return ADAPTER_TURNING_ON;
            case BluetoothAdapter.STATE_TURNING_OFF:
                return ADAPTER_TURNING_OFF;
            default:
                return ADAPTER_OFF;
        }
    }

    private static boolean isRandomStatic(String address) {
        try {
            return (Integer.parseInt(address.substring(0, 2), 16) & 0xC0) == 0xC0;
        } catch (RuntimeException e) {
            return false;
        }
    }

    @SuppressWarnings("deprecation")
    private static BluetoothDevice deviceExtra(Intent intent) {
        if (Build.VERSION.SDK_INT >= 33) {
            return intent.getParcelableExtra(BluetoothDevice.EXTRA_DEVICE, BluetoothDevice.class);
        }

        return intent.getParcelableExtra(BluetoothDevice.EXTRA_DEVICE);
    }

    private static void appendUuids(StringBuilder line, List<ParcelUuid> uuids) {
        if (uuids == null) {
            return;
        }

        for (int i = 0; i < uuids.size(); i++) {
            if (i > 0) {
                line.append(',');
            }

            line.append(uuids.get(i).toString());
        }
    }

    private static void appendServiceData(StringBuilder line, Map<ParcelUuid, byte[]> data) {
        if (data == null) {
            return;
        }

        boolean first = true;
        for (Map.Entry<ParcelUuid, byte[]> entry : data.entrySet()) {
            if (!first) {
                line.append(',');
            }

            first = false;
            line.append(entry.getKey().toString()).append('=');
            appendHex(line, entry.getValue());
        }
    }

    private void registerReceiver(Handler h) {
        IntentFilter filter = new IntentFilter();
        filter.addAction(BluetoothAdapter.ACTION_STATE_CHANGED);
        filter.addAction(BluetoothDevice.ACTION_BOND_STATE_CHANGED);
        BroadcastReceiver created = new BroadcastReceiver() {
            @Override
            public void onReceive(Context c, Intent intent) {
                onBroadcast(intent);
            }
        };
        try {
            // Both actions are protected system broadcasts; RECEIVER_EXPORTED keeps them arriving on every version.
            if (Build.VERSION.SDK_INT >= 33) {
                context.registerReceiver(created, filter, null, h, Context.RECEIVER_EXPORTED);
            } else {
                context.registerReceiver(created, filter, null, h);
            }

            receiver = created;
        } catch (RuntimeException e) {
            Log.w(TAG, "registerReceiver failed", e);
        }
    }

    // Handler thread.
    private void onBroadcast(Intent intent) {
        if (intent == null) {
            return;
        }

        String action = intent.getAction();
        if (BluetoothAdapter.ACTION_STATE_CHANGED.equals(action)) {
            int state = mapAdapterState(intent.getIntExtra(BluetoothAdapter.EXTRA_STATE, BluetoothAdapter.ERROR));
            if (state == ADAPTER_OFF || state == ADAPTER_TURNING_OFF) {
                // The stack ends scans and links with the radio; report it now rather than wait for callbacks that may not come.
                scan = null;
                for (ZsimBleLink link : new ArrayList<>(links.values())) {
                    link.finish(E_ADAPTER_OFF);
                }
            }

            emit(new StringBuilder(16).append("adapter").append(SEP).append(state).toString());
            log(LOG_INFO, "adapter state " + state);
        } else if (BluetoothDevice.ACTION_BOND_STATE_CHANGED.equals(action)) {
            BluetoothDevice device = deviceExtra(intent);
            if (device == null || device.getAddress() == null) {
                return;
            }

            int bond = intent.getIntExtra(BluetoothDevice.EXTRA_BOND_STATE, BluetoothDevice.ERROR);
            int previous = intent.getIntExtra(BluetoothDevice.EXTRA_PREVIOUS_BOND_STATE, BluetoothDevice.ERROR);
            for (ZsimBleLink link : links.values()) {
                if (link.address.equals(device.getAddress())) {
                    link.bondState = bond;
                }
            }

            emit(new StringBuilder(48).append("bond").append(SEP).append(device.getAddress()).append(SEP).append(bond)
                .append(SEP).append(previous).toString());
        }
    }

    // Handler thread.
    private void startScanNow(List<ScanFilter> filters, ScanSettings settings) {
        stopScanNow();
        BluetoothAdapter a = adapter;
        BluetoothLeScanner scanner = null;
        try {
            if (a != null && a.isEnabled()) {
                scanner = a.getBluetoothLeScanner();
            }
        } catch (RuntimeException ignored) {
            scanner = null;
        }

        if (scanner == null) {
            emitScanFailed(E_ADAPTER_OFF);
            return;
        }

        Scan started = new Scan();
        try {
            scanner.startScan(filters.isEmpty() ? null : filters, settings, started);
        } catch (SecurityException e) {
            log(LOG_ERROR, "startScan refused: " + e.getMessage());
            emitScanFailed(E_PERMISSION);
            return;
        } catch (RuntimeException e) {
            log(LOG_ERROR, "startScan failed: " + e);
            emitScanFailed(E_INTERNAL);
            return;
        }

        scan = started;
        log(LOG_INFO, "scan started (" + (filters.isEmpty() ? "no filter" : filters.size() + " filters") + ", mode " + settings.getScanMode() + ")");
    }

    // Handler thread.
    private void stopScanNow() {
        Scan running = scan;
        scan = null;
        if (running == null) {
            return;
        }

        try {
            BluetoothAdapter a = adapter;
            BluetoothLeScanner scanner = a != null && a.isEnabled() ? a.getBluetoothLeScanner() : null;
            if (scanner != null) {
                scanner.stopScan(running);
            }

            log(LOG_INFO, "scan stopped");
        } catch (RuntimeException e) {
            Log.w(TAG, "stopScan failed", e);
        }
    }

    // Handler thread.
    private void onScanResult(Scan from, ScanResult result) {
        if (from != scan || result == null || result.getDevice() == null) {
            return;
        }

        BluetoothDevice device = result.getDevice();
        String address = device.getAddress();
        if (address == null) {
            return;
        }

        seen.put(address, device);
        ScanRecord record = result.getScanRecord();
        StringBuilder line = new StringBuilder(192);
        line.append("scan").append(SEP).append(address).append(SEP).append(result.getRssi()).append(SEP)
            .append(result.isConnectable() ? 1 : 0).append(SEP);
        if (record != null) {
            appendClean(line, record.getDeviceName());
            line.append(SEP);
            appendUuids(line, record.getServiceUuids());
            line.append(SEP);
            appendServiceData(line, record.getServiceData());
        } else {
            line.append(SEP).append(SEP);
        }

        emit(line.toString());
    }

    private void emitScanFailed(int code) {
        emit(new StringBuilder(16).append("scanFailed").append(SEP).append(code).toString());
    }

    // Handler thread.
    private void connectNow(int connection, String address, int timeoutMs, int retries, int retryDelayMs) {
        if (links.containsKey(connection)) {
            emitDisconnected(connection, E_DUPLICATE, false, false);
            return;
        }

        BluetoothAdapter a = adapter;
        boolean on;
        try {
            on = a != null && a.isEnabled();
        } catch (RuntimeException e) {
            on = false;
        }

        if (!on) {
            emitDisconnected(connection, E_ADAPTER_OFF, false, false);
            return;
        }

        BluetoothDevice device;
        try {
            device = deviceFor(a, address);
        } catch (RuntimeException e) {
            log(LOG_ERROR, "no device for " + address + ": " + e);
            emitDisconnected(connection, E_BAD_ARGUMENT, false, false);
            return;
        }

        ZsimBleLink link = new ZsimBleLink(this, handler, connection, device, address, timeoutMs, retries, retryDelayMs);
        links.put(connection, link);
        link.start();
    }

    private BluetoothDevice deviceFor(BluetoothAdapter a, String address) {
        BluetoothDevice known = seen.get(address);
        if (known != null) {
            return known;
        }

        // Not scanned in this process (a remembered bike at start-up): the ZBikes use random static addresses (top bits 11).
        if (Build.VERSION.SDK_INT >= 33 && isRandomStatic(address)) {
            try {
                return a.getRemoteLeDevice(address, BluetoothDevice.ADDRESS_TYPE_RANDOM);
            } catch (RuntimeException ignored) {
                // Fall back to the stack's own guess below.
            }
        }

        return a.getRemoteDevice(address);
    }

    private int enqueue(final int connection, final ZsimBleOp operation) {
        Handler h = handler;
        if (h == null) {
            return E_NOT_INITIALIZED;
        }

        if (connection <= 0 || operation.id <= 0) {
            return E_BAD_ARGUMENT;
        }

        h.post(new Runnable() {
            @Override
            public void run() {
                ZsimBleLink link = links.get(connection);
                if (link == null) {
                    emitDone(connection, operation.id, E_NOT_CONNECTED, 0, null);
                } else {
                    link.enqueue(operation);
                }
            }
        });
        return OK;
    }

    // Handler thread: ends the scan and every link of the session without reporting them (the listener is unbound).
    private void closeAll() {
        ZsimBleListener bound = listener;
        listener = null;
        stopScanNow();
        for (ZsimBleLink link : new ArrayList<>(links.values())) {
            link.finish(E_CLOSED);
        }

        links.clear();
        listener = bound;
    }

    private final class Scan extends ScanCallback {
        @Override
        public void onScanResult(int callbackType, final ScanResult result) {
            final Scan self = this;
            Handler h = handler;
            if (h != null) {
                h.post(new Runnable() {
                    @Override
                    public void run() {
                        ZsimBle.this.onScanResult(self, result);
                    }
                });
            }
        }

        @Override
        public void onBatchScanResults(List<ScanResult> results) {
            if (results != null) {
                for (ScanResult result : results) {
                    onScanResult(ScanSettings.CALLBACK_TYPE_ALL_MATCHES, result);
                }
            }
        }

        @Override
        public void onScanFailed(final int errorCode) {
            final Scan self = this;
            Handler h = handler;
            if (h != null) {
                h.post(new Runnable() {
                    @Override
                    public void run() {
                        if (scan == self) {
                            scan = null;
                            log(LOG_WARNING, "scan failed (" + errorCode + ")");
                            emitScanFailed(errorCode);
                        }
                    }
                });
            }
        }
    }
}
