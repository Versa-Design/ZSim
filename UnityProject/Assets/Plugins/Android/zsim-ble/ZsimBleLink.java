package eu.zycle.zsim.ble;

import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothGatt;
import android.bluetooth.BluetoothGattCallback;
import android.bluetooth.BluetoothGattCharacteristic;
import android.bluetooth.BluetoothGattDescriptor;
import android.bluetooth.BluetoothGattService;
import android.bluetooth.BluetoothProfile;
import android.bluetooth.BluetoothStatusCodes;
import android.os.Build;
import android.os.Handler;
import android.os.SystemClock;

import java.lang.reflect.Method;
import java.util.ArrayDeque;
import java.util.List;
import java.util.UUID;

/**
 * One connection of {@link ZsimBle}: the BluetoothGatt, its callback (delivered on the plugin's handler thread, where
 * every method of this class runs) and the strictly serialised operation queue. Lifecycle: CONNECTING, CONNECTED,
 * DISCONNECTING, CLOSED; {@link #finish} closes the GATT object exactly once and reports "disconnected".
 */
final class ZsimBleLink extends BluetoothGattCallback {
    private static final UUID CCCD = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb");
    private static final int GATT_SUCCESS = BluetoothGatt.GATT_SUCCESS;
    private static final int GATT_ERROR = 133;
    private static final int DEFAULT_MTU = 23;

    // A bonded peripheral may send Service Changed right after the link comes up; discovering earlier can return a
    // stale or empty database (the delay Nordic's Android library uses).
    private static final long BONDED_DISCOVERY_DELAY_MS = 1600;

    // Results of begin() besides the negative E_ codes.
    private static final int STARTED = 1;
    private static final int DONE = 2;

    private static final int CONNECTING = 0;
    private static final int CONNECTED = 1;
    private static final int DISCONNECTING = 2;
    private static final int CLOSED = 3;

    final int id;
    final String address;
    int bondState = BluetoothDevice.BOND_NONE;

    private final ZsimBle owner;
    private final Handler handler;
    private final BluetoothDevice device;
    private final int timeoutMs;
    private final int retries;
    private final int retryDelayMs;
    private final ArrayDeque<ZsimBleOp> queue = new ArrayDeque<>();
    private BluetoothGatt gatt;
    private ZsimBleOp current;
    private int state = CONNECTING;
    private int attempts;
    private boolean requested;
    private boolean everConnected;
    private int mtu = DEFAULT_MTU;
    private boolean mtuExchanged;
    private long connectedAt;

    private final Runnable connectTimeout = new Runnable() {
        @Override
        public void run() {
            onConnectTimeout();
        }
    };

    private final Runnable operationTimeout = new Runnable() {
        @Override
        public void run() {
            onOperationTimeout();
        }
    };

    private final Runnable disconnectTimeout = new Runnable() {
        @Override
        public void run() {
            if (state == DISCONNECTING) {
                finish(ZsimBle.OK);
            }
        }
    };

    private final Runnable retry = new Runnable() {
        @Override
        public void run() {
            attempt();
        }
    };

    ZsimBleLink(ZsimBle owner, Handler handler, int id, BluetoothDevice device, String address, int timeoutMs, int retries, int retryDelayMs) {
        this.owner = owner;
        this.handler = handler;
        this.id = id;
        this.device = device;
        this.address = address;
        this.timeoutMs = timeoutMs;
        this.retries = retries;
        this.retryDelayMs = retryDelayMs;
    }

    void start() {
        handler.postDelayed(connectTimeout, timeoutMs);
        attempt();
    }

    void enqueue(ZsimBleOp operation) {
        if (state != CONNECTED) {
            owner.emitDone(id, operation.id, ZsimBle.E_NOT_CONNECTED, 0, null);
            return;
        }

        queue.addLast(operation);
        next();
    }

    /** Local request: aborts an attempt at once, else disconnects and closes on the callback or after the disconnect timeout. */
    void disconnect() {
        if (state == CLOSED) {
            return;
        }

        requested = true;
        if (state == CONNECTING) {
            finish(ZsimBle.OK);
            return;
        }

        if (state == DISCONNECTING) {
            return;
        }

        state = DISCONNECTING;
        try {
            gatt.disconnect();
        } catch (RuntimeException e) {
            finish(ZsimBle.OK);
            return;
        }

        handler.postDelayed(disconnectTimeout, owner.disconnectTimeoutMs);
    }

    /** Ends the link once: closes the GATT object, fails the queue, reports "disconnected". */
    void finish(int status) {
        if (state == CLOSED) {
            return;
        }

        state = CLOSED;
        handler.removeCallbacks(connectTimeout);
        handler.removeCallbacks(operationTimeout);
        handler.removeCallbacks(disconnectTimeout);
        handler.removeCallbacks(retry);
        BluetoothGatt closing = gatt;
        gatt = null;
        if (closing != null) {
            try {
                closing.disconnect();
            } catch (RuntimeException ignored) {
                // Already down.
            }

            closeQuietly(closing);
        }

        ZsimBleOp failed = current;
        current = null;
        if (failed != null) {
            owner.emitDone(id, failed.id, ZsimBle.E_DISCONNECTED, 0, null);
        }

        while (!queue.isEmpty()) {
            owner.emitDone(id, queue.pollFirst().id, ZsimBle.E_DISCONNECTED, 0, null);
        }

        owner.removeLink(id, this);
        owner.emitDisconnected(id, status, requested, everConnected);
        owner.log(requested || status == ZsimBle.E_CLOSED ? ZsimBle.LOG_INFO : ZsimBle.LOG_WARNING,
            (everConnected ? "disconnected from " : "no connection to ") + address + " (" + ZsimBle.describeStatus(status)
                + (requested ? ", requested" : "") + ")");
    }

    @Override
    public void onConnectionStateChange(BluetoothGatt g, int status, int newState) {
        if (g != gatt || state == CLOSED) {
            if (g != gatt) {
                closeQuietly(g);
            }

            return;
        }

        if (newState == BluetoothProfile.STATE_CONNECTED && status == GATT_SUCCESS) {
            if (state == CONNECTING) {
                handler.removeCallbacks(connectTimeout);
                state = CONNECTED;
                everConnected = true;
                connectedAt = SystemClock.elapsedRealtime();
                bondState = readBondState();
                owner.emit(new StringBuilder(32).append("connected").append(ZsimBle.SEP).append(id).append(ZsimBle.SEP)
                    .append(bondState).append(ZsimBle.SEP).append(attempts).toString());
                owner.log(bondState == BluetoothDevice.BOND_BONDED ? ZsimBle.LOG_WARNING : ZsimBle.LOG_INFO,
                    "connected to " + address + " (attempt " + attempts + (bondState == BluetoothDevice.BOND_BONDED
                        ? ", bonded in Android settings: ZSim never bonds, the ZBikes refuse pairing" : "") + ")");
            }

            return;
        }

        if (newState == BluetoothProfile.STATE_CONNECTED) {
            // Up with an error status: not usable.
            finish(status);
            return;
        }

        if (newState != BluetoothProfile.STATE_DISCONNECTED) {
            return;
        }

        if (state == CONNECTING && !requested && status == GATT_ERROR && attempts <= retries) {
            closeQuietly(g);
            gatt = null;
            owner.log(ZsimBle.LOG_WARNING, "GATT 133 connecting to " + address + ": closed, retry in " + retryDelayMs + " ms");
            handler.postDelayed(retry, retryDelayMs);
            return;
        }

        finish(status);
    }

    @Override
    public void onMtuChanged(BluetoothGatt g, int newMtu, int status) {
        if (g != gatt) {
            return;
        }

        if (status == GATT_SUCCESS) {
            mtu = newMtu;
            mtuExchanged = true;
        }

        ZsimBleOp operation = current;
        if (operation != null && operation.kind == ZsimBleOp.MTU) {
            complete(operation, status, status == GATT_SUCCESS ? newMtu : mtu, null);
        } else if (status == GATT_SUCCESS) {
            owner.emit(new StringBuilder(24).append("mtu").append(ZsimBle.SEP).append(id).append(ZsimBle.SEP).append(newMtu).toString());
        }
    }

    @Override
    public void onServicesDiscovered(BluetoothGatt g, int status) {
        if (g != gatt) {
            return;
        }

        ZsimBleOp operation = current;
        if (operation != null && operation.kind == ZsimBleOp.DISCOVER) {
            List<BluetoothGattService> services = status == GATT_SUCCESS ? g.getServices() : null;
            complete(operation, status, services != null ? services.size() : 0, services != null ? describe(services) : null);
        }
    }

    // Android 13 and later call this one (the value is passed, not left on the shared characteristic object).
    @Override
    public void onCharacteristicRead(BluetoothGatt g, BluetoothGattCharacteristic characteristic, byte[] value, int status) {
        onRead(g, characteristic, value, status);
    }

    // Android 12 and earlier.
    @Override
    @SuppressWarnings("deprecation")
    public void onCharacteristicRead(BluetoothGatt g, BluetoothGattCharacteristic characteristic, int status) {
        onRead(g, characteristic, characteristic != null ? characteristic.getValue() : null, status);
    }

    @Override
    public void onCharacteristicWrite(BluetoothGatt g, BluetoothGattCharacteristic characteristic, int status) {
        if (g != gatt) {
            return;
        }

        ZsimBleOp operation = current;
        if (operation != null && operation.kind == ZsimBleOp.WRITE && matches(operation, characteristic)) {
            complete(operation, status, 0, null);
        }
    }

    @Override
    public void onDescriptorWrite(BluetoothGatt g, BluetoothGattDescriptor descriptor, int status) {
        if (g != gatt || descriptor == null || !CCCD.equals(descriptor.getUuid())) {
            return;
        }

        ZsimBleOp operation = current;
        if (operation != null && operation.kind == ZsimBleOp.NOTIFY && matches(operation, descriptor.getCharacteristic())) {
            complete(operation, status, 0, null);
        }
    }

    // Android 13 and later.
    @Override
    public void onCharacteristicChanged(BluetoothGatt g, BluetoothGattCharacteristic characteristic, byte[] value) {
        onChanged(g, characteristic, value);
    }

    // Android 12 and earlier: the value sits on the characteristic object, set just before this call.
    @Override
    @SuppressWarnings("deprecation")
    public void onCharacteristicChanged(BluetoothGatt g, BluetoothGattCharacteristic characteristic) {
        onChanged(g, characteristic, characteristic != null ? characteristic.getValue() : null);
    }

    // API 37 deprecates the Handler overload in favour of connectGatt(BluetoothGattConnectionSettings, Executor, callback);
    // the Handler form is the one that exists from API 26 (ZSim's minimum is 29) and still works there.
    @SuppressWarnings("deprecation")
    private void attempt() {
        if (state != CONNECTING) {
            return;
        }

        attempts++;
        BluetoothGatt created;
        try {
            created = device.connectGatt(owner.context(), false, this, BluetoothDevice.TRANSPORT_LE, BluetoothDevice.PHY_LE_1M_MASK, handler);
        } catch (SecurityException e) {
            owner.log(ZsimBle.LOG_ERROR, "connectGatt refused: " + e.getMessage());
            finish(ZsimBle.E_PERMISSION);
            return;
        } catch (RuntimeException e) {
            owner.log(ZsimBle.LOG_ERROR, "connectGatt failed: " + e);
            finish(ZsimBle.E_INTERNAL);
            return;
        }

        if (created == null) {
            finish(ZsimBle.E_INTERNAL);
            return;
        }

        gatt = created;
        owner.log(ZsimBle.LOG_DEBUG, "connecting to " + address + " (attempt " + attempts + ")");
    }

    private void onConnectTimeout() {
        if (state == CONNECTING) {
            finish(ZsimBle.E_TIMEOUT);
        }
    }

    private void onOperationTimeout() {
        ZsimBleOp operation = current;
        if (operation != null) {
            owner.log(ZsimBle.LOG_WARNING, operation.describe() + " on " + address + ": no callback in time, queue moves on");
            complete(operation, ZsimBle.E_TIMEOUT, 0, null);
        }
    }

    // Starts queued operations until one is under way: Android allows one GATT operation per connection at a time.
    private void next() {
        while (current == null && state == CONNECTED && !queue.isEmpty()) {
            ZsimBleOp operation = queue.pollFirst();
            current = operation;
            int result;
            try {
                result = begin(operation);
            } catch (SecurityException e) {
                owner.log(ZsimBle.LOG_ERROR, operation.describe() + " refused: " + e.getMessage());
                result = ZsimBle.E_PERMISSION;
            } catch (RuntimeException e) {
                owner.log(ZsimBle.LOG_ERROR, operation.describe() + " failed: " + e);
                result = ZsimBle.E_INTERNAL;
            }

            if (result == STARTED) {
                handler.postDelayed(operationTimeout, operation.kind == ZsimBleOp.DISCOVER ? owner.discoveryTimeoutMs : owner.operationTimeoutMs);
                return;
            }

            current = null;
            if (result != DONE) {
                owner.emitDone(id, operation.id, result, 0, null);
            }
        }
    }

    private void complete(ZsimBleOp operation, int status, int value, String data) {
        if (current != operation) {
            return;
        }

        current = null;
        handler.removeCallbacks(operationTimeout);
        owner.emitDone(id, operation.id, status, value, data);
        next();
    }

    private int begin(ZsimBleOp operation) {
        BluetoothGatt g = gatt;
        if (g == null) {
            return ZsimBle.E_NOT_CONNECTED;
        }

        switch (operation.kind) {
            case ZsimBleOp.MTU:
                if (mtuExchanged) {
                    // One exchange per connection (Android 14 and later do not repeat it): report the MTU in force.
                    owner.emitDone(id, operation.id, ZsimBle.OK, mtu, null);
                    return DONE;
                }

                return g.requestMtu(operation.number) ? STARTED : ZsimBle.E_BUSY;
            case ZsimBleOp.DISCOVER:
                return beginDiscovery(g, operation);
            case ZsimBleOp.NOTIFY:
                return beginNotification(g, operation);
            case ZsimBleOp.READ:
                return beginRead(g, operation);
            case ZsimBleOp.WRITE:
                return beginWrite(g, operation);
            default:
                return ZsimBle.E_BAD_ARGUMENT;
        }
    }

    private int beginDiscovery(BluetoothGatt g, final ZsimBleOp operation) {
        if (operation.flag) {
            owner.log(ZsimBle.LOG_DEBUG, "GATT cache refresh " + (refresh(g) ? "done" : "not available"));
        }

        long wait = bondState == BluetoothDevice.BOND_BONDED ? BONDED_DISCOVERY_DELAY_MS - (SystemClock.elapsedRealtime() - connectedAt) : 0;
        if (wait <= 0) {
            return g.discoverServices() ? STARTED : ZsimBle.E_BUSY;
        }

        owner.log(ZsimBle.LOG_DEBUG, "bonded peripheral: discovery in " + wait + " ms");
        handler.postDelayed(new Runnable() {
            @Override
            public void run() {
                if (current != operation || gatt == null) {
                    return;
                }

                boolean started;
                try {
                    started = gatt.discoverServices();
                } catch (RuntimeException e) {
                    started = false;
                }

                if (!started) {
                    complete(operation, ZsimBle.E_BUSY, 0, null);
                }
            }
        }, wait);
        return STARTED;
    }

    @SuppressWarnings("deprecation")
    private int beginNotification(BluetoothGatt g, ZsimBleOp operation) {
        BluetoothGattCharacteristic characteristic = find(g, operation);
        if (characteristic == null) {
            return ZsimBle.E_NOT_FOUND;
        }

        int properties = characteristic.getProperties();
        if ((operation.number == ZsimBle.NOTIFY_NOTIFICATIONS && (properties & BluetoothGattCharacteristic.PROPERTY_NOTIFY) == 0)
            || (operation.number == ZsimBle.NOTIFY_INDICATIONS && (properties & BluetoothGattCharacteristic.PROPERTY_INDICATE) == 0)) {
            return ZsimBle.E_NOT_PERMITTED;
        }

        BluetoothGattDescriptor cccd = characteristic.getDescriptor(CCCD);
        if (cccd == null) {
            return ZsimBle.E_NOT_FOUND;
        }

        if (!g.setCharacteristicNotification(characteristic, operation.number != ZsimBle.NOTIFY_OFF)) {
            return ZsimBle.E_BUSY;
        }

        byte[] value = operation.number == ZsimBle.NOTIFY_INDICATIONS ? BluetoothGattDescriptor.ENABLE_INDICATION_VALUE
            : operation.number == ZsimBle.NOTIFY_NOTIFICATIONS ? BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE
            : BluetoothGattDescriptor.DISABLE_NOTIFICATION_VALUE;
        operation.target = characteristic;
        if (Build.VERSION.SDK_INT >= 33) {
            int code = g.writeDescriptor(cccd, value);
            if (code == BluetoothStatusCodes.SUCCESS) {
                return STARTED;
            }

            owner.log(ZsimBle.LOG_WARNING, "CCCD write refused by the stack (code " + code + ")");
            return ZsimBle.E_BUSY;
        }

        cccd.setValue(value);

        // A descriptor write is always a Write Request; very old stacks used the parent's write type instead.
        int writeType = characteristic.getWriteType();
        characteristic.setWriteType(BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT);
        boolean started = g.writeDescriptor(cccd);
        characteristic.setWriteType(writeType);
        return started ? STARTED : ZsimBle.E_BUSY;
    }

    private int beginRead(BluetoothGatt g, ZsimBleOp operation) {
        BluetoothGattCharacteristic characteristic = find(g, operation);
        if (characteristic == null) {
            return ZsimBle.E_NOT_FOUND;
        }

        if ((characteristic.getProperties() & BluetoothGattCharacteristic.PROPERTY_READ) == 0) {
            return ZsimBle.E_NOT_PERMITTED;
        }

        operation.target = characteristic;
        return g.readCharacteristic(characteristic) ? STARTED : ZsimBle.E_BUSY;
    }

    @SuppressWarnings("deprecation")
    private int beginWrite(BluetoothGatt g, ZsimBleOp operation) {
        BluetoothGattCharacteristic characteristic = find(g, operation);
        if (characteristic == null) {
            return ZsimBle.E_NOT_FOUND;
        }

        int properties = characteristic.getProperties();
        if ((properties & (BluetoothGattCharacteristic.PROPERTY_WRITE | BluetoothGattCharacteristic.PROPERTY_WRITE_NO_RESPONSE)) == 0) {
            return ZsimBle.E_NOT_PERMITTED;
        }

        int writeType = operation.flag ? BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT : BluetoothGattCharacteristic.WRITE_TYPE_NO_RESPONSE;
        operation.target = characteristic;
        if (Build.VERSION.SDK_INT >= 33) {
            int code = g.writeCharacteristic(characteristic, operation.value, writeType);
            if (code == BluetoothStatusCodes.SUCCESS) {
                return STARTED;
            }

            owner.log(ZsimBle.LOG_WARNING, "write refused by the stack (code " + code + ")");
            return ZsimBle.E_BUSY;
        }

        characteristic.setWriteType(writeType);
        if (!characteristic.setValue(operation.value)) {
            return ZsimBle.E_BAD_ARGUMENT;
        }

        return g.writeCharacteristic(characteristic) ? STARTED : ZsimBle.E_BUSY;
    }

    private void onRead(BluetoothGatt g, BluetoothGattCharacteristic characteristic, byte[] value, int status) {
        if (g != gatt) {
            return;
        }

        ZsimBleOp operation = current;
        if (operation == null || operation.kind != ZsimBleOp.READ || !matches(operation, characteristic)) {
            return;
        }

        String data = null;
        if (status == GATT_SUCCESS) {
            StringBuilder hex = new StringBuilder(value != null ? value.length * 2 : 0);
            ZsimBle.appendHex(hex, value);
            data = hex.toString();
        }

        complete(operation, status, 0, data);
    }

    private void onChanged(BluetoothGatt g, BluetoothGattCharacteristic characteristic, byte[] value) {
        if (g != gatt || characteristic == null || state == CLOSED) {
            return;
        }

        BluetoothGattService service = characteristic.getService();
        StringBuilder line = new StringBuilder(96 + (value != null ? value.length * 2 : 0));
        line.append("notify").append(ZsimBle.SEP).append(id).append(ZsimBle.SEP);
        if (service != null) {
            line.append(service.getUuid().toString());
        }

        line.append(ZsimBle.SEP).append(characteristic.getUuid().toString()).append(ZsimBle.SEP);
        ZsimBle.appendHex(line, value);
        owner.emit(line.toString());
    }

    private static BluetoothGattCharacteristic find(BluetoothGatt g, ZsimBleOp operation) {
        BluetoothGattService service = g.getService(operation.service);
        return service != null ? service.getCharacteristic(operation.characteristic) : null;
    }

    private static boolean matches(ZsimBleOp operation, BluetoothGattCharacteristic characteristic) {
        if (characteristic == null) {
            return false;
        }

        if (characteristic == operation.target) {
            return true;
        }

        BluetoothGattService service = characteristic.getService();
        return characteristic.getUuid().equals(operation.characteristic) && service != null && service.getUuid().equals(operation.service);
    }

    /** service=characteristic/properties,...;service=... (the format AndroidBleProtocol.TryParseServices reads). */
    private static String describe(List<BluetoothGattService> services) {
        StringBuilder text = new StringBuilder(64 * services.size() + 16);
        for (int i = 0; i < services.size(); i++) {
            BluetoothGattService service = services.get(i);
            if (i > 0) {
                text.append(';');
            }

            text.append(service.getUuid().toString()).append('=');
            List<BluetoothGattCharacteristic> characteristics = service.getCharacteristics();
            for (int j = 0; j < characteristics.size(); j++) {
                if (j > 0) {
                    text.append(',');
                }

                BluetoothGattCharacteristic characteristic = characteristics.get(j);
                text.append(characteristic.getUuid().toString()).append('/').append(characteristic.getProperties());
            }
        }

        return text.toString();
    }

    private int readBondState() {
        try {
            return device.getBondState();
        } catch (RuntimeException e) {
            return BluetoothDevice.BOND_NONE;
        }
    }

    // BluetoothGatt.refresh() is hidden API: reflection, best effort; false where the platform blocks it.
    private static boolean refresh(BluetoothGatt g) {
        try {
            Method method = g.getClass().getMethod("refresh");
            Object result = method.invoke(g);
            return result instanceof Boolean && (Boolean) result;
        } catch (Exception e) {
            return false;
        }
    }

    private static void closeQuietly(BluetoothGatt g) {
        if (g == null) {
            return;
        }

        try {
            g.close();
        } catch (RuntimeException ignored) {
            // Nothing left to release.
        }
    }
}
