#!/usr/bin/env python3
"""Summarise view-run.sh frame logs: per-phase crosshair and camera statistics plus frame pacing.

    python3 tools/playtest/view-report.py <out-dir> [label ...]

Windows with more than half of their frames unfocused are left out of the frame-time summary, because
macOS throttles an unfocused player, and windows with fewer than 150 frames (a 30 fps cap gives 300). Per-phase values only exist while the pilot is alive and the view is
captured, so they are not affected by focus.
"""
import re
import sys
from pathlib import Path

FRAME = re.compile(r"^\w+ frames=(\d+) median_ms=([\d.]+) p95_ms=([\d.]+) p99_ms=([\d.]+) max_ms=([\d.]+) .*?unfocused=(\d+).*?spikes25=(\d+).*?local_judder=(-?[\d.]+)% remote_judder=(-?[\d.]+)%")
VIEW = re.compile(r"^  view ([\w-]+) frames=(\d+) reticle_off_px mean=([\d.]+) p95=([\d.]+) max=([\d.]+) reticle_jump_px p50=([\d.]+) p95=([\d.]+) max=([\d.]+) eye_ahead_cm p50=([\d.]+) p95=([\d.]+) roll_max=([\d.]+) fov=([\d.]+)-([\d.]+)(?: aim_m=[\d.]+ cam_judder=(-?[\d.]+)% cam_speed=([\d.]+) cam_samples=(\d+))?(?: hull_jump_cm p50=([\d.]+) p95=([\d.]+) max=([\d.]+) hull_judder=(-?[\d.]+)% hull_samples=(\d+))?")
HULL = re.compile(r"remote_hull_judder=(-?[\d.]+)% remote_hull_speed=([\d.]+)/([\d.]+) remote_hull_samples=(\d+)")
CORR = re.compile(r"^  corrections count=(\d+) mean_cm=([\d.]+) max_cm=([\d.]+)")
GPU = re.compile(r"^  gpu_ms median=([\d.]+) p95=([\d.]+)")
PHASES = ["still", "rotate", "pitch", "strafe", "track", "run", "echo", "board", "drive", "drive-turn", "drive-boost"]


def summarise(path):
    frames, views, corr, gpu = [], {}, [0, 0.0, 0.0], []
    hulls = [0.0, 0.0, 0.0, 0]
    for line in path.read_text().splitlines():
        if (h := HULL.search(line)) and int(h.group(4)) > 0:
            n = int(h.group(4)); hulls[0] += float(h.group(1)) * n; hulls[1] += float(h.group(2)) * n; hulls[2] += float(h.group(3)) * n; hulls[3] += n
        if m := FRAME.match(line):
            n, med, p95, p99, mx, unf, spikes, lj, rj = m.groups()
            if int(unf) <= int(n) / 2 and int(n) >= 150:
                frames.append((int(n), float(med), float(p95), float(p99), float(mx), int(spikes), float(lj)))
        elif m := VIEW.match(line):
            phase, n = m.group(1), int(m.group(2))
            v = [float(x) for x in m.groups()[2:13]]
            cj, cs, cn = m.group(14), m.group(15), m.group(16)
            agg = views.setdefault(phase, {"n": 0, "mean": 0, "p95": 0, "max": 0, "jump95": 0, "jumpmax": 0, "ahead": 0, "ahead95": 0, "roll": 0, "fov": 0, "cj": 0.0, "cs": 0.0, "cn": 0, "hj": 0.0, "hjmax": 0.0, "hn": 0, "hd": 0.0, "hdn": 0})
            agg["mean"] += v[0] * n; agg["p95"] += v[1] * n; agg["max"] = max(agg["max"], v[2])
            agg["jump95"] += v[4] * n; agg["jumpmax"] = max(agg["jumpmax"], v[5])
            agg["ahead"] += v[6] * n; agg["ahead95"] += v[7] * n
            agg["roll"] = max(agg["roll"], v[8]); agg["fov"] = max(agg["fov"], v[10] - v[9])
            agg["n"] += n
            if cn and int(cn) > 0:
                agg["cj"] += float(cj) * int(cn); agg["cs"] += float(cs) * int(cn); agg["cn"] += int(cn)
            if m.group(17) is not None:
                agg["hj"] += float(m.group(18)) * n; agg["hjmax"] = max(agg["hjmax"], float(m.group(19))); agg["hn"] += n
                if int(m.group(21)) > 0:
                    agg["hd"] += float(m.group(20)) * int(m.group(21)); agg["hdn"] += int(m.group(21))
        elif m := CORR.match(line):
            c = int(m.group(1)); corr[0] += c; corr[1] += float(m.group(2)) * c; corr[2] = max(corr[2], float(m.group(3)))
        elif m := GPU.match(line):
            gpu.append(float(m.group(1)))
    return frames, views, corr, gpu, hulls


def main():
    out = Path(sys.argv[1])
    labels = sys.argv[2:] or sorted(p.name for p in out.iterdir() if (p / "frames.log").exists())
    print("| run | frames | median ms | p95 ms | p99 ms (worst window) | spikes >25 ms | 1% low fps | local judder | GPU median ms | corrections (mean / max cm) |")
    print("|---|---|---|---|---|---|---|---|---|---|")
    tables, remote = {}, {}
    for label in labels:
        frames, views, corr, gpu, hulls = summarise(out / label / "frames.log")
        tables[label] = views
        remote[label] = hulls
        if frames:
            total = sum(f[0] for f in frames)
            med = sum(f[1] * f[0] for f in frames) / total
            p95 = sum(f[2] * f[0] for f in frames) / total
            p99 = max(f[3] for f in frames)
            spikes = sum(f[5] for f in frames)
            judder = [f[6] for f in frames if f[6] >= 0]
            low = 1000 / (sum(f[3] * f[0] for f in frames) / total)
            print(f"| {label} | {total} | {med:.2f} | {p95:.2f} | {p99:.2f} | {spikes} | {low:.0f} | {sum(judder) / max(1, len(judder)):.1f}% | {sum(gpu) / max(1, len(gpu)):.1f} | {corr[1] / max(1, corr[0]):.1f} / {corr[2]:.1f} |")
        else:
            print(f"| {label} | 0 focused windows | | | | | | | | |")
    print()
    print("Crosshair offset from screen centre and frame-to-frame jump (screen px), eye lead of the latest prediction over the shown eye (cm), max roll (deg), FOV span (deg), camera judder (mean frame-to-frame change of the camera's ground speed relative to it, above 2 m/s), camera speed (m/s), and for the hull we drive: its frame-to-frame movement in view space (cm, 0 = rigid with the camera) and its ground-speed judder:")
    print()
    print("| run | phase | frames | offset mean | offset p95 | offset max | jump p95 | jump max | eye lead p50 | roll max | FOV span | camera judder | camera speed | hull in view p95 cm | hull in view max cm | hull judder |")
    print("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|")
    for label, views in tables.items():
        for phase in PHASES:
            if phase not in views:
                continue
            a = views[phase]; n = a["n"]
            print(f"| {label} | {phase} | {n} | {a['mean'] / n:.1f} | {a['p95'] / n:.1f} | {a['max']:.1f} | {a['jump95'] / n:.1f} | {a['jumpmax']:.1f} | {a['ahead'] / n:.1f} | {a['roll']:.2f} | {a['fov']:.1f} | {(f"{a['cj'] / a['cn']:.1f}%" if a['cn'] else "-")} | {(f"{a['cs'] / a['cn']:.1f}" if a['cn'] else "-")} | {(f"{a['hj'] / a['hn']:.1f}" if a['hn'] else "-")} | {(f"{a['hjmax']:.1f}" if a['hn'] else "-")} | {(f"{a['hd'] / a['hdn']:.1f}%" if a['hdn'] else "-")} |")
    print()
    print("Other players' driven hulls (bots): frame-to-frame change of the shown ground speed relative to the server speed, above 3 m/s.")
    print()
    print("| run | samples | remote hull judder | shown / server speed m/s |")
    print("|---|---|---|---|")
    for label, h in remote.items():
        print(f"| {label} | {h[3]} | " + (f"{h[0] / h[3]:.1f}% | {h[1] / h[3]:.1f} / {h[2] / h[3]:.1f} |" if h[3] else "- | - |"))


if __name__ == "__main__":
    main()
