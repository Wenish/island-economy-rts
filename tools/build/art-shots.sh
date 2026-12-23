#!/bin/sh
# Renders the game in a window without GUI and saves one PNG per camera position.
#   tools/build/art-shots.sh <output dir> "<x,y,zoom[,quarter turns];x,y,zoom>" <client arguments>
# Examples:
#   tools/build/art-shots.sh /tmp/shots "24,19,30;38,24,13" --art-lab=island
#   tools/build/art-shots.sh /tmp/shots "38,38,11" --art-lab=sheet:church,tavern,windmill
#   tools/build/art-shots.sh /tmp/shots "60,60,26" --scenario chains
#   tools/build/art-shots.sh /tmp/shots "19,19,34,0;19,19,34,2" --art-lab=coast
# Prints lab positions, models outside their footprint and errors. GODOT selects another editor binary.
cd "$(dirname "$0")/../.." || exit 1
if [ -z "$GODOT" ]; then
  for g in tools/godot/Godot_v*_mono_win64/*_console.exe tools/godot/Godot_mono.app/Contents/MacOS/Godot tools/godot/Godot_v*_mono_linux*/Godot_v*.x86_64; do
    [ -x "$g" ] && GODOT=$g && break
  done
fi
out=$1; camera=$2; shift 2
mkdir -p "$out"
if command -v cygpath >/dev/null 2>&1; then out=$(cygpath -m "$(cd "$out" && pwd)"); else out=$(cd "$out" && pwd); fi
# A match that fails to start leaves the menu open: give up after a while instead of waiting for ever.
limit=""
command -v timeout >/dev/null 2>&1 && limit="timeout ${TIME_MAX:-60}"
$limit "$GODOT" --path client -- --no-steam --no-gui --shot-size="${SIZE:-1600x900}" --camera="$camera" --screenshot="$out" "$@" 2>&1 |
  grep -iE "error|exception|at .*cs:|ART LAB|CAMERA|^map .*:" | grep -vE "RID alloc|leaked|still in use" | cut -c1-220 | head -"${LINES_MAX:-40}"
