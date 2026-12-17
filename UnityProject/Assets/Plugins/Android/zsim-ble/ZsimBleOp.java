package eu.zycle.zsim.ble;

import android.bluetooth.BluetoothGattCharacteristic;

import java.util.UUID;

/** One queued GATT operation of a {@link ZsimBleLink}; {@code id} is the caller's operation number, echoed in "done". */
final class ZsimBleOp {
    static final int MTU = 1;
    static final int DISCOVER = 2;
    static final int NOTIFY = 3;
    static final int READ = 4;
    static final int WRITE = 5;

    final int kind;
    final int id;
    final UUID service;
    final UUID characteristic;

    /** MTU: the requested MTU; NOTIFY: the ZsimBle.NOTIFY_* mode. */
    final int number;

    /** WRITE: with response; DISCOVER: refresh the GATT cache first. */
    final boolean flag;

    final byte[] value;

    /** The characteristic the operation was started on, to match its callback. */
    BluetoothGattCharacteristic target;

    private ZsimBleOp(int kind, int id, UUID service, UUID characteristic, int number, boolean flag, byte[] value) {
        this.kind = kind;
        this.id = id;
        this.service = service;
        this.characteristic = characteristic;
        this.number = number;
        this.flag = flag;
        this.value = value;
    }

    static ZsimBleOp mtu(int id, int mtu) {
        return new ZsimBleOp(MTU, id, null, null, mtu, false, null);
    }

    static ZsimBleOp discover(int id, boolean refreshCache) {
        return new ZsimBleOp(DISCOVER, id, null, null, 0, refreshCache, null);
    }

    static ZsimBleOp notification(int id, UUID service, UUID characteristic, int mode) {
        return new ZsimBleOp(NOTIFY, id, service, characteristic, mode, false, null);
    }

    static ZsimBleOp read(int id, UUID service, UUID characteristic) {
        return new ZsimBleOp(READ, id, service, characteristic, 0, false, null);
    }

    static ZsimBleOp write(int id, UUID service, UUID characteristic, byte[] value, boolean withResponse) {
        return new ZsimBleOp(WRITE, id, service, characteristic, 0, withResponse, value);
    }

    /** For logs: "write 00002ad9-...", "mtu 185". */
    String describe() {
        switch (kind) {
            case MTU: return "mtu " + number;
            case DISCOVER: return "discovery";
            case NOTIFY: return "cccd " + number + " " + characteristic;
            case READ: return "read " + characteristic;
            case WRITE: return (flag ? "write " : "write-command ") + characteristic;
            default: return "operation " + kind;
        }
    }
}
