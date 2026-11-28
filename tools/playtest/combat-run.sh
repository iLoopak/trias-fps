#!/bin/sh
# Combat laboratory run: starts the Game Feel Lab server (port 3035) and a development player that joins it
# with the scripted drill (-trias-combat-drill), frame strips at first hits, shield breaks and kills, the audio
# mix and the usual frame log. Build the player with TRIAS_NATIVE_DEVELOPMENT=1 (the lab is development-only).
#   tools/playtest/combat-run.sh <player.app> <out-dir> <label> [seconds] [extra player flags...]
# Summarise with python3 tools/playtest/combat-report.py <out-dir> [labels].
set -e
APP="$1"; OUT="$2"; LABEL="$3"; SECONDS_TO_RUN="${4:-112}"
shift 4 || shift $#
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
DIR="$OUT/$LABEL"
mkdir -p "$DIR/burst"
node "$ROOT/tools/game-feel-lab.mjs" > "$DIR/lab.log" 2>&1 &
LAB=$!
"$ROOT/tools/playtest/machine-log.sh" "$DIR/machine.log" $((SECONDS_TO_RUN + 4)) > /dev/null 2>&1 &
MACHINE=$!
sleep 2
"$APP/Contents/MacOS/TRIAS" -screen-width "${TRIAS_VIEW_WIDTH:-1600}" -screen-height "${TRIAS_VIEW_HEIGHT:-900}" -screen-fullscreen 0 \
  -logFile "$DIR/player.log" -trias-lab -trias-combat-drill "$DIR/combat.csv" -trias-combat-burst "$DIR/burst" \
  -trias-audio "$DIR/mix.wav" -trias-frame-log "$DIR/frames.log" -trias-quit-after "$SECONDS_TO_RUN" "$@" > /dev/null 2>&1 || true
kill "$LAB" "$MACHINE" 2> /dev/null || true
wc -l < "$DIR/combat.csv" 2> /dev/null || echo "no combat log"
