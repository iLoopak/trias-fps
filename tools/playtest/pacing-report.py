#!/usr/bin/env python3
"""Frame pacing from view-run.sh per-frame traces (trace.csv) and machine state (machine.log).

    python3 tools/playtest/pacing-report.py <out-dir> [label ...]

Only focused frames count, and the first 3 s of the trace (arena load, first spawn) are left out. T is the display refresh interval from the frame log's `display` line, or the -trias-fps cap.
- dt: Unity's unscaled delta time per frame (what the simulation and camera see).
- miss: frames with dt > 1.5 T (at least one refresh repeated), miss2: dt > 2.5 T.
- short: frames with dt < 0.5 T, the other half of an uneven pair.
- present: interval between present calls of consecutive completed frames (FrameTimingManager, same frame as
  the main/render/GPU times on that row). A late present is classed by that frame's own work: gpu, render,
  main (only without vsync), otherwise present (work fitted in T but the frame still missed the refresh).
- load: mean CPU % of all other processes and the highest macOS thermal state seen during the run.
"""
import csv
import re
import statistics
import sys
from pathlib import Path

DISPLAY = re.compile(r"^  display mode=(\S+) window=(\d+)x(\d+) display=(\d+)x(\d+) refresh_hz=([\d.]+)")


def pct(values, q):
    if not values:
        return float("nan")
    values = sorted(values)
    return values[min(len(values) - 1, int(q * len(values)))]


def run(folder):
    log = (folder / "frames.log").read_text() if (folder / "frames.log").exists() else ""
    mode, size, hz = "?", "?", 60.0
    vsync = "vsync=0" not in log
    for line in log.splitlines():
        if m := DISPLAY.match(line):
            mode, size, hz = m.group(1), f"{m.group(2)}x{m.group(3)}", float(m.group(6)) or 60.0
    # With -trias-fps the frame interval is the cap, not the refresh.
    cap = re.search(r"fps_target=(\d+)", log)
    if cap and int(cap.group(1)) > 0:
        hz = float(cap.group(1))
    T = 1000 / hz
    rows, unfocused = [], 0
    trace = folder / "trace.csv"
    if trace.exists():
        with trace.open() as f:
            start = None
            for r in csv.DictReader(f):
                start = float(r["t_s"]) if start is None else start
                if float(r["t_s"]) - start < 3:
                    continue
                if r["focused"] != "1":
                    unfocused += 1
                    continue
                if r["phase"] in ("dead",):
                    continue
                rows.append(r)
    dt = [float(r["dt_ms"]) for r in rows]
    present = [(float(r["present_interval_ms"]), r) for r in rows if float(r["present_interval_ms"]) > 0]
    causes = {}
    for interval, r in present:
        if interval <= 1.5 * T:
            continue
        gpu, render, main, wait = (float(r[k]) for k in ("gpu_ms", "render_ms", "main_ms", "wait_ms"))
        budget = 0.93 * T
        cause = "gc" if r["gc"] == "1" else "gpu" if gpu > budget else "render" if render > budget \
            else "main" if not vsync and main - wait > budget else "present"
        causes[cause] = causes.get(cause, 0) + 1
    # Hitch spacing: are misses periodic (a timer, a background job) or clustered (thermal, load)?
    times = [float(r["t_s"]) for r in rows if float(r["dt_ms"]) > 1.5 * T]
    gaps = [b - a for a, b in zip(times, times[1:])]
    # Per-10-s hitch rate, to compare the start of a run with its end.
    buckets = {}
    for r in rows:
        b = int(float(r["t_s"]) // 10)
        n, m = buckets.get(b, (0, 0))
        buckets[b] = (n + 1, m + (float(r["dt_ms"]) > 1.5 * T))
    rate = [100 * m / n for _, (n, m) in sorted(buckets.items()) if n > 200]
    other, thermal = [], []
    machine = folder / "machine.log"
    if machine.exists():
        for line in machine.read_text().splitlines()[1:]:
            parts = line.split()
            if len(parts) >= 5:
                other.append(float(parts[3])); thermal.append(int(parts[2]))
    return dict(mode=mode, size=size, hz=hz, T=T, n=len(dt), unfocused=unfocused, dt=dt, present=[p for p, _ in present],
                causes=causes, gaps=gaps, rate=rate, other=other, thermal=thermal)


def main():
    out = Path(sys.argv[1])
    labels = sys.argv[2:] or sorted(p.name for p in out.iterdir() if (p / "trace.csv").exists())
    print("| run | mode | window | Hz | frames | unfocused | dt median | dt p99 | dt p99.9 | dt max | miss >1.5T | miss2 >2.5T | short <0.5T | present p99 | late presents by cause | miss spacing median s | miss % per 10 s (first → last) | other CPU % | thermal max |")
    print("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|")
    for label in labels:
        r = run(out / label)
        if not r["dt"]:
            print(f"| {label} | {r['mode']} | {r['size']} | | 0 | {r['unfocused']} | | | | | | | | | | | | | |")
            continue
        dt, T, n = r["dt"], r["T"], r["n"]
        miss = sum(d > 1.5 * T for d in dt); miss2 = sum(d > 2.5 * T for d in dt); short = sum(d < 0.5 * T for d in dt)
        causes = " ".join(f"{k}={v}" for k, v in sorted(r["causes"].items(), key=lambda kv: -kv[1])) or "-"
        spacing = f"{statistics.median(r['gaps']):.2f}" if r["gaps"] else "-"
        rate = " ".join(f"{x:.1f}" for x in r["rate"]) or "-"
        other = f"{statistics.mean(r['other']):.0f}" if r["other"] else "-"
        thermal = max(r["thermal"]) if r["thermal"] else "-"
        print(f"| {label} | {r['mode']} | {r['size']} | {r['hz']:.0f} | {n} | {r['unfocused']} | {statistics.median(dt):.2f} | {pct(dt, .99):.2f} | {pct(dt, .999):.2f} | {max(dt):.1f} | {miss} ({100 * miss / n:.2f}%) | {miss2} | {short} | {pct(r['present'], .99):.2f} | {causes} | {spacing} | {rate} | {other} | {thermal} |")


if __name__ == "__main__":
    main()
