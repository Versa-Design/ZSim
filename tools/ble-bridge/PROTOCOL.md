# ZSim BLE bridge — protocol version 1

**Status:** 16 October 2026, bridge 0.1.0. **Implements:** the Windows Bluetooth LE transport behind the core's `IBleScanner` / `IBleConnector` / `IGattClient`.

ZSim talks to Bluetooth LE on Windows through a **sidecar process**, `ZSim.BleBridge.exe`, that Unity starts and drives over **stdin/stdout**: one JSON object per line, requests answered by `id`, plus unsolicited events. A C++/WinRT DLL would need the Windows 10/11 SDK to build, and a program that listens on a socket triggers a Windows Defender Firewall prompt that blocks unattended runs. A C# process using the Windows Runtime projection from NuGet (`net8.0-windows10.0.19041.0`) needs neither, and pipes need no firewall rule.

| Piece | Where |
|---|---|
| Bridge executable: Windows Runtime back end, stdio host, console mode, `--trace` | `tools/ble-bridge/` |
| Protocol, both sides, platform independent and tested: `BridgeServer` (bridge side), `BridgeClient` + `BridgeBleScanner` / `BridgeBleConnector` / `BridgeGattClient` (core side), `IBridgeLink`, `IBridgeBackend` | `core/ZSim.Core/Devices/Bridge/`, tests in `core/ZSim.Core.Tests/Devices/Bridge/` |
| Unity adapter: `BridgeProcessLink` (child process, restart, kill on quit), `WindowsBleBridge` (host component) | `UnityProject/Assets/ZSim/Runtime/Devices/Windows/` |

## 1. Process

- Start: `ZSim.BleBridge.exe [--parent <pid>] [--trace <file>]`. No window, no admin rights, no sockets, no pairing. Unity passes its own pid as `--parent`.
- **stdin**: requests. **stdout**: answers and events. **stderr**: diagnostics for people (start, exit reason); never parsed.
- UTF-8 without BOM, LF line ends. A BOM at the start of stdin is ignored (Windows PowerShell and .NET Framework/Mono process writers send one). JSON escapes newlines, so no message spans lines. Blank lines are ignored.
- The bridge ends on `quit`, at the end of stdin (the host closed the pipe or died), when the `--parent` process exits, or on Ctrl+C. It always stops the scan and closes every link first; a request already running gets up to 1 s to finish (a brake release written just before the host quits still reaches the bike). Exit code 0; 1 for a bad command line.

## 2. Messages

| Kind | Shape |
|---|---|
| Request (host → bridge) | `{"id":<int64>,"op":"<name>", ...parameters}` — the id is unique among requests in flight (the core counts up from 1) |
| Answer (bridge → host) | `{"id":<same>,"ok":true, ...results}` or `{"id":<same>,"ok":false,"error":"<code>","message":"<text>"}` (plus `"att":<n>` for `protocolError`) |
| Event (bridge → host) | `{"event":"<name>", ...fields,"ts":<µs>}` |

Every request with a numeric id gets exactly one answer. A line that is not a JSON object, or has no numeric id, cannot be answered: the bridge logs it (`log`, level `warning`) and goes on. Unknown fields are ignored in both directions.

| Value | Format |
|---|---|
| UUID | Requests accept `"2ad9"`, `"0x2AD9"`, 32-bit aliases and the 128-bit form, any case; the bridge always writes the 128-bit lower-case form (`"00002ad9-0000-1000-8000-00805f9b34fb"`, `"db6d0001-a18d-44ae-90f1-38d01dec8f51"`) |
| Address | `"C8:10:2E:00:00:01"`, most significant octet first (`-` separators accepted). It is the core's `PlatformId` on Windows |
| Bytes | `hex`: lower-case hex digits, no separators, even length; `""` is zero octets |
| `ts` | Microseconds of `Stopwatch.GetTimestamp()` = QueryPerformanceCounter, the same counter in every process: compare it with the same clock in Unity to measure the pipeline. Taken first thing in the Windows callback |
| `properties` | The GATT characteristic properties octet (Core Vol 3 Part G 3.3.1.1): 0x02 read, 0x04 write without response, 0x08 write, 0x10 notify, 0x20 indicate |

## 3. Handshake

`hello` must come first; any other request before it answers `notReady`. The bridge reads the next line only after answering `hello`.

```json
> {"id":1,"op":"hello","protocol":1,"client":"ZSim.Core"}
< {"id":1,"ok":true,"protocol":1,"bridge":"0.1.0","os":"Microsoft Windows 10.0.26200","radio":"on","ts":192797928127}
```

A different `protocol` answers `{"ok":false,"error":"protocolMismatch","protocol":1,"bridge":"0.1.0",...}`; the client then fails every request with that error until the bridge restarts. `radio` is `on`, `off`, `unavailable` (no adapter, or no LE central support) or `unknown`. The client sends `hello` again after every bridge restart.

## 4. Requests

GATT requests carry `"conn"`, the number `connect` returned. On one connection they run one at a time, in arrival order (`disconnect` does not queue behind them). `subscribe`, `unsubscribe`, `read` and `write` name the characteristic by `service` + `characteristic` UUID, resolved in the connection's last `discover` (first match): discover first.

| op | Parameters | Results | Notes |
|---|---|---|---|
| `hello` | `protocol` (required), `client` | `protocol`, `bridge`, `os`, `radio`, `ts` | §3 |
| `scan.start` | `services` [UUID], `namePrefixes` [string] | — | Replaces the running scan. Active scanning (the ZBike Infinity's appearance is in its scan response); each advertisement is merged with the scan response of its address before filtering. Matches when it lists any service or its name starts with any prefix (ordinal, ignoring case); no criteria = everything. `radioOff` when Bluetooth is off. Anonymous advertisements (no address) are skipped |
| `scan.stop` | — | — | Idempotent |
| `connect` | `address` (required), `timeoutMs` (default 10000, at most 60000) | `conn`, `address`, `name`, `mtu`, `paired` | Direct connection, no pairing: `BluetoothLEDevice.FromBluetoothAddressAsync` (with the address type seen in advertisements), `GattSession.MaintainConnection = true`, then an uncached primary-service discovery, which makes Windows bring the link up. An address Windows does not know yet is waited for until it advertises. `timeout` when the link is not up in time |
| `disconnect` | `conn` | — | Releases the session, the services and the device (Windows then drops the link). The `disconnected` event (reason `local`) comes before the answer |
| `mtu.request` | `conn`, `mtu` (23–517) | `mtu` | Windows has no MTU request and negotiates it itself when the session opens: the answer is `GattSession.MaxPduSize`, after waiting up to 2 s while it still reads 23. May be smaller or larger than asked (public guide §9.4). Send it before any `subscribe` (public guide rule 2) |
| `discover` | `conn` | `services`: [{`uuid`, `characteristics`: [{`uuid`, `properties`}]}] | Characteristics of every service, `BluetoothCacheMode.Uncached`, so a stale cache cannot hide the Zycle service after a firmware update. A service Windows reserves (HID among them) is listed without characteristics; if Windows denies every service, `accessDenied` |
| `subscribe` | `conn`, `service`, `characteristic`, `indicate` (default false) | — | Registers the value handler, then writes the CCCD (`01 00` notify, `02 00` indicate). A notification can arrive before the answer. `notSupported` when the characteristic lacks that property. Subscribe the control point 0x2AD9 with `indicate` before writing it (public guide rule 4) |
| `unsubscribe` | `conn`, `service`, `characteristic` | — | Stops the handler, writes the CCCD back to `00 00` |
| `read` | `conn`, `service`, `characteristic` | `hex` | Uncached |
| `write` | `conn`, `service`, `characteristic`, `hex`, `withResponse` (default true) | — | `WriteValueWithResultAsync` with `GattWriteOption.WriteWithResponse` (FTMS control point) or `WriteWithoutResponse` (Zycle command 0x0005, BTP) |
| `cancel` | `request` (the id to cancel) | `found` | The cancelled request answers `cancelled`; the core sends it when a caller's token is cancelled or its own timeout expires |
| `quit` | — | — | Stops the scan and closes every link (each gets its `disconnected`), answers, exits |

## 5. Events

| event | Fields | When |
|---|---|---|
| `advertisement` | `address`, `addressType` (`public`/`random`), `name`, `rssi`, `services` [UUID], `serviceData` [{`uuid`, `hex`}], `manufacturerData` [{`company`, `hex`}], `appearance`, `connectable`, `ts` | Every advertising PDU or scan response that passes the filter, merged per address (fields absent when unknown) |
| `connected` | `conn`, `address`, `name`, `mtu`, `paired`, `ts` | Right after the `connect` answer (same fields; for logs and traces) |
| `disconnected` | `conn`, `address`, `reason`, `ts` | Once per connection, for any cause. `reason`: `local` (disconnect, quit, shutdown), `linkLoss`, `remote`, `error`, `unknown`. Windows does not say why a link dropped: an unrequested drop is `linkLoss` (bike off or out of range, supervision timeout). The link is not reused: the host connects again |
| `notification` | `conn`, `service`, `characteristic`, `hex`, `ts` | Every notification or indication of a subscribed characteristic |
| `log` | `level` (`debug`, `info`, `warning`, `error`), `message`, `conn` (when it concerns one), `ts` | Bridge diagnostics: malformed requests, radio switched on or off, a device paired in Windows Settings, MTU changes, sessions |
| `scan.stopped` | `reason` (`radioNotAvailable`, `disabledByUser`, ...), `ts` | Windows ended the scan by itself; the core starts it again after 2 s |

## 6. Errors

| Code | Meaning |
|---|---|
| `badRequest` | Missing or malformed parameter (address, UUID, hex, MTU, conn), duplicate id in flight, missing op |
| `unknownOp` | Not an operation of this version |
| `notReady` | Before `hello`, or after `quit` |
| `protocolMismatch` | `hello` with another version; the answer carries the bridge's `protocol` |
| `radioOff` / `radioUnavailable` | Bluetooth switched off / no LE adapter with central role |
| `notFound` | Characteristic or service not in the last discovery, discovery not done yet, device cannot be opened |
| `timeout` | The bridge's own deadline: `timeoutMs` for `connect`, 10 s per GATT operation, 30 s for `discover` |
| `cancelled` | Ended by `cancel`, or by `quit` / shutdown |
| `notConnected` | Unknown `conn`, or the link is down |
| `accessDenied` | Windows refused GATT access (`GattCommunicationStatus.AccessDenied` or E_ACCESSDENIED). On a ZBike the usual cause is a pairing entry in Windows Settings: the bikes refuse pairing, so the message tells the rider to remove the bike in Settings > Bluetooth & devices. `paired` in the `connect` answer flags the case in advance |
| `unreachable` | `GattCommunicationStatus.Unreachable`: off, out of range, link dropped |
| `protocolError` | An ATT error from the peripheral; `att` holds the code (for example 0x03 Write Not Permitted) |
| `notSupported` | `subscribe` with a mode the characteristic does not offer |
| `internal` | Anything else (the message has the Windows HRESULT) |
| `bridgeUnavailable`, `bridgeExited` | Core side only: no bridge process running / it ended before answering |

## 7. Order and threads

- One writer thread owns stdout: lines never interleave, and keep the order in which they were produced (Windows Runtime callbacks arrive on many threads).
- The answer to `connect` precedes every other line of that connection; after its `disconnected`, nothing more of that connection is sent.
- Notifications of one characteristic keep their arrival order.
- `hello` and `quit` are answered before the next request is read; every other request runs concurrently with the reading, GATT operations serialised per connection (one in flight, platform rule of the transport contract §4.8).
- Core side (`BridgeClient`): lines are parsed on the link's thread, then all handling, every callback (advertisements, values, `Disconnected`) and every task completion runs inside the `IDispatcher` (the dispatcher rule). Requests time out on the client too (15 s, `discover` 35 s, `connect` its timeout + 5 s; checked in `Tick()`), sending `cancel`; a late answer is dropped silently, and a late successful `connect` is closed again. A bridge exit fails what was pending (`bridgeExited`), raises `Disconnected` (Error) on every connection and keeps the scan subscriptions, which resume after the next handshake. Several scans share the bridge's one scan with the union of their filters; each gets only what matches its own filter.
- Unity side: `BridgeProcessLink` reads stdout on a background thread and posts every line (and the start and end of each bridge process) through `MainThreadQueue`, so the client runs on the main thread with `ImmediateDispatcher`; the device controllers still marshal through their own dispatcher. A bridge that dies is restarted after 1, 2, 4, 8 s (cap 8 s, reset after 30 s up); on application quit or domain reload its stdin is closed and it is killed after 2 s if still running.

## 8. Console mode and trace

```
ZSim.BleBridge.exe --console [--seconds 30] [--scan-seconds 30] [--name ZInfinity] [--trace ride.log]
ZSim.BleBridge.exe --console --scan-only [--seconds 10] [--trace scan.log]
```

The console mode runs the same protocol code as Unity (in-process `BridgeClient` ↔ `BridgeServer` ↔ Windows Runtime). The ride check scans for `ZInfinity` / `ZBike2.0` (FTMS 0x1826), connects to the first one, requests MTU 185, discovers (uncached), prints Device Information and the two range characteristics (0x2AD6, 0x2AD8: 0–20 / 0–2000 W on Infinity 1.40+), enables control point indications, Indoor Bike Data and Zycle Information notifications, writes Request Control and prints the indication, prints decoded telemetry (core codecs, raw hex in brackets) for 30 s, writes Set Target Resistance Level 0 (the bottom of the range read) and disconnects, then prints frame counts and rates. Ctrl+C ends early but still releases the brake and disconnects; a second Ctrl+C exits at once. Exit codes: 0 done, 2 bridge did not start, 3 radio off or missing, 4 no bike found, 5 connect failed, 6 GATT step failed, 130 cancelled. `--scan-only` lists every advertiser once, again when its content changes (`~`, usually its scan response).

`--trace <file>` (both modes) writes every frame and link event in the BLE trace format, `#` lines being comments (illustrative values: no bike trace exists yet):

```
# ZSim BLE trace v1; ZSim.BleBridge 0.1.0, console ride
192844919745 0 EV hello client ZSim.BleBridge console, radio on
192844960771 0 EV scan.start 1826,ZInfinity,ZBike2.0
192845001234 0 EV adv C8:10:2E:00:00:01 random -58 dBm name=ZInfinity services=1826,1818,fff0 data=fff0:0102 connectable
192845500000 1 EV connected C8:10:2E:00:00:01 mtu 185
192845600000 1 TX 2ad9 00
192845700000 1 RX 2ad9 80 00 01
192845800000 1 RX 2ad2 74 08 a8 0c b4 00 95 40 00 05 00 fa 00 2d 07
```

(`TX` writes, `RX` notifications, indications and read values (`(read)`), `EV` everything else; connection 0 is the adapter.)

## 9. Building and publishing

- Editor and console: `dotnet build tools/ble-bridge` → `tools/ble-bridge/bin/Debug/net8.0-windows10.0.19041.0/ZSim.BleBridge.exe` (needs the .NET 8 runtime; the editor finds the newest build there). Restores `Microsoft.Windows.SDK.NET.Ref` 10.0.19041.57 from NuGet; no Windows SDK install.
- Player: `powershell -NoProfile -ExecutionPolicy Bypass -File tools/ble-bridge/publish.ps1` publishes a self-contained, compressed single file for win-x64 into `UnityProject/Assets/StreamingAssets/BleBridge/` (git-ignored; run it before every Windows player build). **Size: 40.2 MB** (90.2 MB without single-file compression), starts in about 0.1 s, needs no .NET install. Trimming could shrink it further but is untested with the Windows Runtime projection.

## 10. Example session

From the core end-to-end test (emulated ZBike Infinity 1.41; the `discover` answer and later notifications shortened):

```json
> {"id":1,"op":"hello","protocol":1,"client":"ZSim.Core"}
< {"id":1,"ok":true,"protocol":1,"bridge":"9.9.9-test","os":"test","radio":"on","ts":0}
> {"id":2,"op":"connect","address":"C8:10:2E:00:00:01","timeoutMs":10000}
< {"id":2,"ok":true,"conn":1,"address":"C8:10:2E:00:00:01","name":"ZInfinity","mtu":23,"paired":false}
< {"event":"connected","conn":1,"address":"C8:10:2E:00:00:01","name":"ZInfinity","mtu":23,"paired":false,"ts":0}
> {"id":3,"op":"mtu.request","conn":1,"mtu":185}
< {"id":3,"ok":true,"mtu":185}
> {"id":4,"op":"discover","conn":1}
< {"id":4,"ok":true,"services":[{"uuid":"00001826-0000-1000-8000-00805f9b34fb","characteristics":[{"uuid":"00002ad2-0000-1000-8000-00805f9b34fb","properties":16},{"uuid":"00002ad9-0000-1000-8000-00805f9b34fb","properties":40}, ...]}, ...]}
> {"id":10,"op":"read","conn":1,"service":"00001826-0000-1000-8000-00805f9b34fb","characteristic":"00002ad6-0000-1000-8000-00805f9b34fb"}
< {"id":10,"ok":true,"hex":"000014000100"}
> {"id":12,"op":"subscribe","conn":1,"service":"00001826-0000-1000-8000-00805f9b34fb","characteristic":"00002ad9-0000-1000-8000-00805f9b34fb","indicate":true}
< {"id":12,"ok":true}
> {"id":13,"op":"subscribe","conn":1,"service":"00001826-0000-1000-8000-00805f9b34fb","characteristic":"00002ad2-0000-1000-8000-00805f9b34fb","indicate":false}
< {"id":13,"ok":true}
< {"event":"notification","conn":1,"service":"00001826-0000-1000-8000-00805f9b34fb","characteristic":"00002ad2-0000-1000-8000-00805f9b34fb","hex":"7408a80cb0009540000500b4002d07","ts":1000000}
> {"id":17,"op":"write","conn":1,"service":"db6dba4b-a18d-44ae-90f1-38d01dec8f51","characteristic":"db6d0005-a18d-44ae-90f1-38d01dec8f51","hex":"300601","withResponse":false}
< {"id":17,"ok":true}
```

## 11. Verified, and what is not

- Verified on the development laptop (Windows 11 26200, 16 Oct 2026): the projection restores and builds without a Windows SDK; active scanning sees and merges advertisements and scan responses (`--console --scan-only`); the stdio mode over real pipes (handshake, mismatch, malformed lines, scan, connect timeout to an absent address, `quit`, end of stdin); the published single file runs standalone. The protocol, both sides, is covered by the core tests, including `ZBikeDeviceController` configuring emulated Infinity 1.41 / 1.39 and ZBike 2.0 bikes through it.
- Not verified without a bike: connect, MTU (`MaxPduSize` behaviour, an open point of the transport contract §8), uncached discovery, subscriptions, writes, link loss and the paired-in-Settings path against real hardware; the Unity adapter in the editor and in a player (compiled against the Unity 6000.3.26f1 assemblies only).
