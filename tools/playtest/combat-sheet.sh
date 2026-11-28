#!/bin/sh
# Contact sheet for combat-run.sh frame strips: all eight frames of one capture around the crosshair, 4 × 2.
# Body hits and shield breaks are consecutive frames; kills are every fifth frame (≈ 0.65 s in all).
#   tools/playtest/combat-sheet.sh <burst-dir> <arena-weapon-event> <out.png> [crop-size]
set -e
DIR="$1"; NAME="$2"; OUT="$3"; SIZE="${4:-300}"
CROP="crop=$SIZE:$SIZE:(iw-$SIZE)/2:(ih-$SIZE)/2"
ARGS=""; FILTER=""
for i in 0 1 2 3 4 5 6 7; do ARGS="$ARGS -i $DIR/$NAME-$i.png"; FILTER="$FILTER[$i]$CROP[f$i];"; done
ffmpeg -loglevel error -y $ARGS -filter_complex "${FILTER}[f0][f1][f2][f3]hstack=4[top];[f4][f5][f6][f7]hstack=4[bottom];[top][bottom]vstack" "$OUT"
