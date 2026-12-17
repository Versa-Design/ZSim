"""Analyse a ZSim BLE trace (ZSim.BleBridge --trace, format).

Usage:
  python tools/ble-bridge/analyze_trace.py <trace.log> [--vectors out.json] [--csv telemetry.csv] [--selftest]

Trace lines: "<microseconds> <conn> <TX|RX|EV> <characteristic or event> <hex or text>"; "#" lines are comments.
Output: a Markdown summary on stdout (timeline, per-characteristic rates, control-point round trips, decoded
telemetry statistics, firmware generation guess), optionally a vector JSON (one entry per distinct characteristic
and control-point exchange, in the shape of testdata/protocol/*.json) and a telemetry CSV.
"""

import json
import statistics
import sys


def hexbytes(text):
    text = text.strip().replace(" ", "")
    if len(text) % 2 or any(c not in "0123456789abcdefABCDEF" for c in text):
        return None
    return bytes.fromhex(text)


def u16le(b, o): return b[o] | (b[o + 1] << 8)
def s16le(b, o):
    v = u16le(b, o); return v - 0x10000 if v & 0x8000 else v
def u24le(b, o): return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16)
def u16be(b, o): return (b[o] << 8) | b[o + 1]
def u32be(b, o): return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]


def classify(name):
    n = name.lower().replace("-", "").replace("0x", "")
    if "2ad2" in n: return "IBD"
    if "2ad9" in n: return "CP"
    if "2ada" in n: return "STATUS"
    if "2a63" in n: return "CPM"
    if "db6d0001" in n or "zycle.information" in n or n.endswith("0001") and "db6d" in n: return "ZINF"
    if "db6d0005" in n: return "ZCMD"
    if "db6d0004" in n: return "ROSE"
    if "db6d0002" in n: return "ZPAIR"
    if "db6d0003" in n: return "ZCAL"
    if "2acc" in n: return "FEATURE"
    if "2ad6" in n: return "RES_RANGE"
    if "2ad8" in n: return "PWR_RANGE"
    if "2a65" in n: return "CPS_FEATURE"
    if "2a26" in n: return "DIS_FW"
    if "2a24" in n: return "DIS_MODEL"
    if "2a25" in n: return "DIS_SERIAL"
    if "2a29" in n: return "DIS_MANUF"
    if "f03ee002" in n: return "BTP"
    if "2a37" in n: return "HRM"
    return name


def decode_ibd(b):
    if len(b) < 2:
        return None
    flags = u16le(b, 0)
    o = 2
    out = {"flags": "0x%04X" % flags}
    if not (flags & 0x0001):  # more data bit clear -> instantaneous speed present
        if len(b) >= o + 2: out["speed_kmh"] = u16le(b, o) / 100.0; o += 2
    if flags & 0x0002:
        if len(b) >= o + 2: out["avg_speed_kmh"] = u16le(b, o) / 100.0; o += 2
    if flags & 0x0004:
        if len(b) >= o + 2: out["cadence_rpm"] = u16le(b, o) / 2.0; o += 2
    if flags & 0x0008:
        if len(b) >= o + 2: out["avg_cadence_rpm"] = u16le(b, o) / 2.0; o += 2
    if flags & 0x0010:
        if len(b) >= o + 3: out["total_distance_m"] = u24le(b, o); o += 3
    if flags & 0x0020:
        if len(b) >= o + 2: out["resistance_level"] = s16le(b, o); o += 2
    if flags & 0x0040:
        if len(b) >= o + 2: out["power_w"] = s16le(b, o); o += 2
    if flags & 0x0080:
        if len(b) >= o + 2: out["avg_power_w"] = s16le(b, o); o += 2
    if flags & 0x0100:
        o += 5  # expended energy (3 fields)
    if flags & 0x0200:
        if len(b) >= o + 1: out["heart_rate_bpm"] = b[o]; o += 1
    if flags & 0x0400:
        o += 1
    if flags & 0x0800:
        if len(b) >= o + 2: out["elapsed_time_s"] = u16le(b, o); o += 2
    if flags & 0x1000:
        if len(b) >= o + 2: out["remaining_time_s"] = u16le(b, o); o += 2
    return out


def decode_zinf(b):
    if len(b) < 15:
        return None
    mode = b[8]
    out = {"power_w": u16be(b, 0), "cadence_rpm": u16be(b, 2), "odometer_m": u32be(b, 4), "bike_mode": mode,
           "parameter1": b[9], "parameter2": b[10], "balance_left_percent": u16be(b, 11) / 10.0,
           "smoothness_percent": u16be(b, 13) / 10.0}
    if mode == 0x04:
        out["chainring_index"], out["sprocket_index"] = b[9], b[10]
    elif mode == 0x02:
        out["target_power_w"] = b[9] | (b[10] << 8)
    elif mode == 0x01:
        out["resistance_internal"] = b[9]
    return out


def decode_cp_response(b):
    if len(b) == 3 and b[0] == 0x80:
        names = {1: "Success", 2: "Op Code not supported", 3: "Invalid Parameter", 4: "Operation Failed", 5: "Control not permitted"}
        return {"request_op_code": "0x%02X" % b[1], "result": "0x%02X %s" % (b[2], names.get(b[2], "?"))}
    return None


def decode_status(b):
    if not b:
        return None
    op = b[0]
    if op == 0x07 and len(b) >= 2: return {"op": "0x07 target resistance changed", "level": b[1]}
    if op == 0x08 and len(b) >= 3: return {"op": "0x08 target power changed", "watts": s16le(b, 1)}
    if op == 0x12 and len(b) >= 7:
        return {"op": "0x12 simulation changed", "wind_mps": s16le(b, 1) / 1000.0, "grade_percent": s16le(b, 3) / 100.0,
                "crr": b[5] / 10000.0, "cw": b[6] / 100.0}
    return {"op": "0x%02X" % op}


def decode_range(b):
    if len(b) >= 6:
        return {"minimum": u16le(b, 0), "maximum": u16le(b, 2), "increment": u16le(b, 4)}
    return None


def parse(path):
    entries = []
    comments = []
    with open(path, encoding="utf-8", errors="replace") as f:
        for raw in f:
            line = raw.rstrip("\n")
            if not line.strip():
                continue
            if line.startswith("#"):
                comments.append(line)
                continue
            parts = line.split(None, 4)
            if len(parts) < 4:
                continue
            try:
                t = int(parts[0]) / 1e6
            except ValueError:
                continue
            conn, kind, name = parts[1], parts[2].upper(), parts[3]
            payload = parts[4] if len(parts) > 4 else ""
            entries.append({"t": t, "conn": conn, "kind": kind, "name": name, "payload": payload,
                            "bytes": hexbytes(payload) if kind in ("TX", "RX") else None, "cls": classify(name)})
    return comments, entries


def pct(values, p):
    if not values:
        return None
    values = sorted(values)
    k = min(len(values) - 1, int(round((p / 100.0) * (len(values) - 1))))
    return values[k]


def analyse(path, vectors_out=None, csv_out=None):
    comments, entries = parse(path)
    md = []
    md.append("# BLE trace analysis: %s" % path)
    for c in comments[:4]:
        md.append("> " + c.lstrip("# "))
    if not entries:
        md.append("\nNo trace entries found.")
        return "\n".join(md)
    t0 = entries[0]["t"]
    md.append("\n## Timeline (events and control writes)\n")
    md.append("| t (s) | kind | item | payload |\n|---|---|---|---|")
    for e in entries:
        if e["kind"] == "EV" or (e["kind"] == "TX") or e["cls"] in ("CP", "STATUS", "DIS_FW", "DIS_MODEL", "DIS_SERIAL", "RES_RANGE", "PWR_RANGE", "FEATURE", "ZCMD"):
            if e["cls"] in ("IBD", "ZINF", "CPM", "ROSE") and e["kind"] == "RX":
                continue
            md.append("| %.3f | %s | %s | %s |" % (e["t"] - t0, e["kind"], e["cls"], e["payload"][:60]))

    # Rates per characteristic
    md.append("\n## Notification rates\n")
    md.append("| characteristic | frames | first -> last (s) | mean interval (ms) | p95 interval (ms) |\n|---|---|---|---|---|")
    by = {}
    for e in entries:
        if e["kind"] == "RX" and e["bytes"] is not None:
            by.setdefault(e["cls"], []).append(e)
    for cls, items in sorted(by.items(), key=lambda kv: -len(kv[1])):
        ts = [i["t"] for i in items]
        gaps = [(b - a) * 1000 for a, b in zip(ts, ts[1:])]
        md.append("| %s | %d | %.1f -> %.1f | %s | %s |" % (
            cls, len(items), ts[0] - t0, ts[-1] - t0,
            "%.0f" % statistics.mean(gaps) if gaps else "-", "%.0f" % pct(gaps, 95) if gaps else "-"))

    # Control point round trips: TX to 2AD9 followed by RX 80 op result
    md.append("\n## Control-point round trips\n")
    md.append("| t (s) | write | response | round trip (ms) |\n|---|---|---|---|")
    pending = None
    rtts = []
    for e in entries:
        if e["kind"] == "TX" and e["cls"] == "CP" and e["bytes"]:
            pending = e
        elif e["kind"] == "RX" and e["cls"] == "CP" and e["bytes"] and pending is not None:
            resp = decode_cp_response(e["bytes"])
            rtt = (e["t"] - pending["t"]) * 1000
            rtts.append(rtt)
            md.append("| %.3f | %s | %s | %.0f |" % (pending["t"] - t0, pending["payload"], (resp or {}).get("result", e["payload"]), rtt))
            pending = None
    if rtts:
        md.append("\nRound trip: mean %.0f ms, max %.0f ms." % (statistics.mean(rtts), max(rtts)))

    # Telemetry statistics and generation guess
    ibd = [decode_ibd(e["bytes"]) for e in by.get("IBD", [])]
    ibd = [d for d in ibd if d]
    zinf = [decode_zinf(e["bytes"]) for e in by.get("ZINF", [])]
    zinf = [d for d in zinf if d]
    md.append("\n## Telemetry\n")
    if ibd:
        powers = [d.get("power_w", 0) for d in ibd]
        cads = [d.get("cadence_rpm", 0) for d in ibd]
        speeds = [d.get("speed_kmh", 0) for d in ibd]
        res = [d.get("resistance_level", 0) for d in ibd]
        md.append("- Indoor Bike Data: %d frames; flags %s; power %d-%d W (mean %.0f); cadence %.1f-%.1f rpm; speed %.1f-%.1f km/h; resistance level %d-%d" % (
            len(ibd), ibd[0]["flags"], min(powers), max(powers), statistics.mean(powers), min(cads), max(cads), min(speeds), max(speeds), min(res), max(res)))
    if zinf:
        modes = sorted({d["bike_mode"] for d in zinf})
        gears = sorted({(d.get("chainring_index"), d.get("sprocket_index")) for d in zinf if "chainring_index" in d})
        md.append("- Zycle Information: %d frames; modes %s; gears seen %s; odometer %d -> %d m; balance %.1f-%.1f %%" % (
            len(zinf), ["0x%02X" % m for m in modes], gears, zinf[0]["odometer_m"], zinf[-1]["odometer_m"],
            min(d["balance_left_percent"] for d in zinf), max(d["balance_left_percent"] for d in zinf)))
    ranges = {}
    for e in entries:
        if e["kind"] == "RX" and e["cls"] in ("RES_RANGE", "PWR_RANGE") and e["bytes"]:
            ranges[e["cls"]] = decode_range(e["bytes"])
    fw = [e for e in entries if e["cls"] == "DIS_FW" and e["kind"] == "RX"]
    if fw:
        try:
            md.append("- Firmware revision string: %s" % bytes.fromhex(fw[-1]["payload"].replace(" ", "")).decode("utf-8", "replace"))
        except ValueError:
            md.append("- Firmware revision: %s" % fw[-1]["payload"])
    if ranges:
        md.append("- Ranges: %s" % json.dumps(ranges))
        rmax = (ranges.get("RES_RANGE") or {}).get("maximum")
        if rmax == 20:
            md.append("- Generation guess: firmware 1.40+ (resistance 0-20).")
        elif rmax == 200:
            md.append("- Generation guess: firmware 1.39 or ZBike 2.0 (resistance 0-200).")
    # Gear change latency: BTP notification vs next ZINF showing a new gear
    btp = [e for e in by.get("BTP", [])]
    if btp:
        md.append("- BTP command notifications: %d (page 0x%02X first)" % (len(btp), btp[0]["bytes"][0]))

    if csv_out and ibd:
        with open(csv_out, "w", encoding="utf-8") as f:
            f.write("t_s,power_w,cadence_rpm,speed_kmh,resistance_level,distance_m,elapsed_s\n")
            for e, d in zip(by.get("IBD", []), ibd):
                f.write("%.3f,%s,%s,%s,%s,%s,%s\n" % (e["t"] - t0, d.get("power_w", ""), d.get("cadence_rpm", ""), d.get("speed_kmh", ""),
                                                      d.get("resistance_level", ""), d.get("total_distance_m", ""), d.get("elapsed_time_s", "")))
        md.append("\nTelemetry CSV written to %s" % csv_out)

    if vectors_out:
        vectors = []
        seen = set()
        for e in entries:
            if e["kind"] not in ("TX", "RX") or e["bytes"] is None:
                continue
            key = (e["cls"], e["kind"], e["bytes"][:1] if e["cls"] in ("CP", "STATUS", "ZCMD", "BTP") else b"")
            if key in seen:
                continue
            seen.add(key)
            decoded = None
            if e["cls"] == "IBD": decoded = decode_ibd(e["bytes"])
            elif e["cls"] == "ZINF": decoded = decode_zinf(e["bytes"])
            elif e["cls"] == "CP" and e["kind"] == "RX": decoded = decode_cp_response(e["bytes"])
            elif e["cls"] == "STATUS": decoded = decode_status(e["bytes"])
            elif e["cls"] in ("RES_RANGE", "PWR_RANGE"): decoded = decode_range(e["bytes"])
            vectors.append({"id": "%s_%s_%d" % (e["cls"].lower(), e["kind"].lower(), len(vectors) + 1), "characteristic": e["name"],
                            "direction": "write" if e["kind"] == "TX" else "notification/read",
                            "hex": " ".join("%02X" % x for x in e["bytes"]), "length": len(e["bytes"]), "decoded": decoded,
                            "captured_at_s": round(e["t"] - t0, 3)})
        json.dump({"title": "Vectors captured from a real bike", "source": path, "vectors": vectors},
                  open(vectors_out, "w", encoding="utf-8"), indent=2)
        md.append("\n%d distinct frames written to %s (review and rename ids before adding to testdata)." % (len(vectors), vectors_out))
    return "\n".join(md)


def selftest():
    sample = """# ZSim BLE trace v1; selftest
0 1 EV connected name=ZInfinity mtu=185
100000 1 RX 2A26 56312E3431202D204F637420313520323032362D2031323A30303A3030
200000 1 RX 2AD6 000014000100
210000 1 RX 2AD8 0000D0070100
300000 1 TX 2AD9 00
345000 1 RX 2AD9 800001
400000 1 TX 2AD9 110000F4013333
470000 1 RX 2AD9 801101
471000 1 RX 2ADA 120000F4013333
1000000 1 RX 2AD2 7408A80CB40095400005 00FA002D07
1200000 1 RX 2AD2 7408A80CB400954000050 0FA002D07
1400000 1 RX DB6D0001 00FA005A0012D68704010702000 2DE
1600000 1 RX F03EE002 374C1DFF8F0C4635
"""
    sample = sample.replace("7408A80CB40095400005 00FA002D07", "7408A80CB4009540000500FA002D07").replace("7408A80CB400954000050 0FA002D07", "7408A80CB4009540000500FA002D07").replace("00FA005A0012D68704010702000 2DE", "00FA005A0012D6870401070200" + "02DE")
    import tempfile, os
    path = os.path.join(tempfile.gettempdir(), "zsim_selftest_trace.log")
    open(path, "w").write(sample)
    print(analyse(path, vectors_out=os.path.join(tempfile.gettempdir(), "zsim_selftest_vectors.json")))


if __name__ == "__main__":
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except AttributeError:
        pass
    args = sys.argv[1:]
    if "--selftest" in args:
        selftest(); sys.exit(0)
    if not args:
        print(__doc__); sys.exit(2)
    vec = args[args.index("--vectors") + 1] if "--vectors" in args else None
    csv = args[args.index("--csv") + 1] if "--csv" in args else None
    print(analyse(args[0], vectors_out=vec, csv_out=csv))
