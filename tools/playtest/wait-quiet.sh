#!/bin/sh
# Waits until the machine is quiet enough for a frame pacing run: 1-minute load average below MAX_LOAD
# (default 4), other processes under MAX_CPU % in total (default 150) and macOS thermal state nominal.
#   tools/playtest/wait-quiet.sh [max-load] [max-cpu] [timeout-seconds]
# Prints the state it waited for; exits 1 on timeout so a runner can mark the run as loaded.
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
MAX_LOAD="${1:-4}"; MAX_CPU="${2:-150}"; TIMEOUT="${3:-1800}"
END=$(( $(date +%s) + TIMEOUT ))
SAMPLE="${TMPDIR:-/tmp}/trias-wait-quiet.$$"
while :; do
  "$ROOT/tools/playtest/machine-log.sh" "$SAMPLE" 3 > /dev/null 2>&1
  LINE=$(tail -n 1 "$SAMPLE")
  set -- $LINE
  if awk -v l="$2" -v t="$3" -v c="$4" -v ml="$MAX_LOAD" -v mc="$MAX_CPU" 'BEGIN { exit !(l < ml && t == 0 && c < mc) }'; then
    echo "quiet: load1=$2 thermal=$3 other_cpu=$4"; rm -f "$SAMPLE" "$SAMPLE.thermal"; exit 0
  fi
  if [ "$(date +%s)" -ge "$END" ]; then echo "still busy: load1=$2 thermal=$3 other_cpu=$4 top=$6"; rm -f "$SAMPLE" "$SAMPLE.thermal"; exit 1; fi
  sleep 20
done
