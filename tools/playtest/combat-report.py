#!/usr/bin/env python3
"""Summarise combat-run.sh output: authoritative outcomes per weapon, elimination timing, mixer drops and how far
each combat cue stands out of the recorded mix.

    python3 tools/playtest/combat-report.py <out-dir> [label ...]

Audio: for every logged event, the loudest 10 ms RMS in the 0-160 ms after it (where its cue plays) is compared with
the median 10 ms RMS of the 300-60 ms before it (what was already sounding). `lift` is that difference in dB; a cue
that does not rise above what is already playing has a lift near 0. The same lift is also measured above 4 kHz
(Butterworth high-pass), where short confirmation transients live. `peak` is the cue window's sample peak in dBFS.
Times in the CSV and the WAV share Unity's unscaled clock (mix.wav.txt records the tap's start).
"""
import array
import csv
import math
import statistics
import sys
import wave
from collections import Counter, defaultdict
from pathlib import Path

CUES = ["fire", "body-hit", "shield-hit", "shield-break", "headshot", "kill", "echo-fire", "collapse-fx", "elimination-fx"]


def load_audio(folder):
    path = folder / "mix.wav"
    meta = folder / "mix.wav.txt"
    if not path.exists() or not meta.exists():
        return None
    start = float(meta.read_text().split()[0].split("=")[1])
    with wave.open(str(path)) as w:
        rate, channels = w.getframerate(), w.getnchannels()
        data = array.array("h", w.readframes(w.getnframes()))
    mono = [(data[i] + data[i + 1]) / 65534 for i in range(0, len(data) - 1, channels)] if channels == 2 else [x / 32767 for x in data]
    return start, rate, mono


def rms(samples):
    return math.sqrt(sum(x * x for x in samples) / max(1, len(samples))) if samples else 0.0


def db(x):
    return 20 * math.log10(max(x, 1e-6))


def highpass(samples, rate, cutoff=4000.0):
    """Second-order Butterworth high-pass (RBJ biquad)."""
    w = 2 * math.pi * cutoff / rate
    alpha = math.sin(w) / math.sqrt(2)
    c = math.cos(w)
    b0, b1, b2 = (1 + c) / 2, -(1 + c), (1 + c) / 2
    a0, a1, a2 = 1 + alpha, -2 * c, 1 - alpha
    out, x1, x2, y1, y2 = [], 0.0, 0.0, 0.0, 0.0
    for x in samples:
        y = (b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0
        out.append(y); x2, x1, y2, y1 = x1, x, y1, y
    return out


def lift(segment, rate, i0):
    hop = rate // 100
    after = [rms(segment[j:j + hop]) for j in range(i0, i0 + int(.16 * rate), hop)]
    before = [rms(segment[j:j + hop]) for j in range(0, i0 - int(.06 * rate), hop)]
    # The background is floored at -60 dBFS so a cue after near-silence does not report an absurd lift.
    return db(max(after)) - max(-60.0, db(statistics.median(before)))


def cue_level(audio, t):
    start, rate, mono = audio
    i = int((t - start) * rate)
    lead = int(.3 * rate)
    if i - lead < 0 or i + int(.16 * rate) >= len(mono):
        return None
    segment = mono[i - lead:i + int(.16 * rate)]
    peak = max(abs(x) for x in segment[lead:])
    return lift(segment, rate, lead), db(peak), lift(highpass(segment, rate), rate, lead)


def main():
    out = Path(sys.argv[1])
    labels = sys.argv[2:] or sorted(p.name for p in out.iterdir() if (p / "combat.csv").exists())
    for label in labels:
        folder = out / label
        rows = list(csv.DictReader((folder / "combat.csv").open()))
        print(f"## {label}\n")
        print("| weapon | mode | fired | body hits | shield hits | shield breaks | headshots | kills | echo shots / hits / kills | confirm ms p50 |")
        print("|---|---|---|---|---|---|---|---|---|---|")
        table = defaultdict(Counter)
        confirm = defaultdict(list)
        for r in rows:
            if r["weapon"] in ("-", "") or r["event"] in ("step", "mix", "elimination-fx", "collapse-fx"):
                continue
            key = (r["weapon"], "alt" if r["alt"] == "1" else "primary")
            table[key][r["event"]] += 1
            if "echo" in r["detail"].split():
                table[key]["echo-" + r["event"]] += 1
            for part in r["detail"].split():
                if part.startswith("confirm_ms=") and "echo" not in r["detail"]:
                    confirm[key].append(float(part.split("=")[1]))
        for (weapon, mode), c in sorted(table.items()):
            ms = statistics.median(confirm[(weapon, mode)]) if confirm[(weapon, mode)] else float("nan")
            echo = f"{c['echo-fire']} / {c['echo-body-hit'] + c['echo-shield-hit'] + c['echo-shield-break'] + c['echo-kill']} / {c['echo-kill']}"
            print(f"| {weapon} | {mode} | {c['fire']} | {c['body-hit']} | {c['shield-hit']} | {c['shield-break']} | {c['headshot']} | {c['kill']} | {echo} | {ms:.0f} |")
        elim = [float(r["value"]) for r in rows if r["event"] == "elimination-fx"]
        kills = [r for r in rows if r["event"] == "kill"]
        collapse = [r for r in rows if r["event"] == "collapse-fx"]
        print(f"\nKills: {len(kills)}. Immediate collapse effects at the kill event: {len(collapse)}. Settle effect after the kill event: " + (f"median {statistics.median(elim):.0f} ms, range {min(elim):.0f}-{max(elim):.0f} ms ({len(elim)} effects)" if elim else "none logged"))
        mix = [r["detail"] for r in rows if r["event"] == "mix"]
        played = sum(int(m.split()[0].split("=")[1]) for m in mix)
        dropped = sum(int(m.split()[1].split("=")[1]) for m in mix)
        peak = max((int(m.split()[2].split("=")[1]) for m in mix), default=0)
        stolen = sum(int(m.split()[3].split("=")[1]) for m in mix)
        print(f"Confirmation sounds: {played} played, {dropped} dropped by the telemetry voice. Spatial voices: peak {peak} of 20, {stolen} stolen.")
        audio = load_audio(folder)
        if audio:
            print("\n| cue | events | lift dB p50 | lift dB min | lift >4 kHz dB p50 | peak dBFS p50 |")
            print("|---|---|---|---|---|---|")
            for cue in CUES:
                levels = [cue_level(audio, float(r["t_s"])) for r in rows if r["event"] == cue]
                levels = [x for x in levels if x]
                if levels:
                    lifts = [x[0] for x in levels]
                    print(f"| {cue} | {len(levels)} | {statistics.median(lifts):.1f} | {min(lifts):.1f} | {statistics.median(x[2] for x in levels):.1f} | {statistics.median(x[1] for x in levels):.1f} |")
        print()


if __name__ == "__main__":
    main()
