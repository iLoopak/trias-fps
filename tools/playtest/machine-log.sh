#!/bin/sh
# Machine state beside a playtest run, so frame pacing can be separated from thermal throttling and other load.
#   tools/playtest/machine-log.sh <out-file> [seconds]
# Every 2 s: epoch, 1-minute load average, macOS thermal state (0 nominal … 3 critical), total CPU % of all
# processes except the TRIAS player, the player's CPU %, and the three busiest other processes.
OUT="$1"; SECONDS_TO_RUN="${2:-120}"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
BIN="${TMPDIR:-/tmp}/trias-thermal-state"
[ -x "$BIN" ] && [ "$BIN" -nt "$ROOT/tools/playtest/thermal-state.swift" ] || swiftc -O -o "$BIN" "$ROOT/tools/playtest/thermal-state.swift" 2> /dev/null
THERMAL="$OUT.thermal"
"$BIN" > "$THERMAL" &
TPID=$!
trap 'kill $TPID 2> /dev/null; exit 0' INT TERM
sleep 1
END=$(( $(date +%s) + SECONDS_TO_RUN ))
echo "epoch load1 thermal other_cpu trias_cpu top_other" > "$OUT"
while [ "$(date +%s)" -lt "$END" ]; do
  LOAD=$(sysctl -n vm.loadavg | awk '{print $2}')
  STATE=$(tail -n 1 "$THERMAL" 2> /dev/null | awk '{print $2}')
  ps -Ao pcpu=,comm= | awk -v t="$(date +%s)" -v l="$LOAD" -v s="${STATE:--1}" '
    { name=$2; for (i=3;i<=NF;i++) name=name" "$i; n=split(name, p, "/"); base=p[n]
      if (base == "TRIAS") trias += $1; else { other += $1; cpu[base] += $1 } }
    END { top=""; for (k=0;k<3;k++) { best=""; bv=-1; for (c in cpu) if (cpu[c] > bv) { bv=cpu[c]; best=c }
            if (best != "") { delete cpu[best]; gsub(/ /, "_", best); top=top best "=" bv ";" } }
          printf "%s %s %s %.0f %.0f %s\n", t, l, s, other, trias, top }' >> "$OUT"
  sleep 2
done
kill "$TPID" 2> /dev/null
