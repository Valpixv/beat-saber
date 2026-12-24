#!/bin/bash
# Bot playtest of a PC build. Usage: QA/v3/playtest.sh <exe> <out folder> [extra game options]
# Never opens the webcam: runs with -desktop unless -poseimage is given.
EXE=$1; OUT=$2; shift 2
MODE=-desktop; [[ " $* " == *" -poseimage "* ]] && MODE=-motion
rm -rf "$OUT"; mkdir -p "$OUT"
timeout 420 "$EXE" -playtest $MODE -bot human -out "$(cygpath -w "$(realpath "$OUT")")" -screen-width 1280 -screen-height 720 -screen-fullscreen 0 \
  -logFile "$(cygpath -w "$(realpath "$OUT")")\\player.log" "$@"
echo "exit=$?"; ls "$OUT"
