#!/bin/sh
# Records a camera path of the photo mode (F6, DD-170) as a video with a fixed frame rate, also larger than the computer can play live.
#   tools/build/trailer.sh <path.json> <output> [<client arguments>]
# Examples:
#   tools/build/trailer.sh "$APPDATA/Godot/app_userdata/<game>/camera-paths/harbour.json" harbour.avi --scenario chains
#   SIZE=3840x2160 tools/build/trailer.sh harbour.json harbour.mp4 --load=<save>
# The ending of <output> selects the format:
#   .avi  Motion JPEG with sound. The start of the match is still in it, the second to cut at is printed.
#   .mp4  The same, cut and converted. Needs ffmpeg.
#   .png  Lossless pictures <output>00000000.png and so on plus a .wav, without the start of the match. Needs a new or empty directory.
# SIZE (1920x1080), FPS (60), QUALITY (ultra), GODOT select other settings.
[ $# -ge 2 ] || { sed -n '2,13p' "$0"; exit 2; }
full() { d=$(cd "$(dirname "$1")" && pwd) || exit 1; if command -v cygpath >/dev/null 2>&1; then d=$(cygpath -m "$d"); fi; echo "$d/$(basename "$1")"; }
[ -f "$1" ] || { echo "No camera path: $1" >&2; exit 1; }
path=$(full "$1") || exit 1
mkdir -p "$(dirname "$2")" || exit 1
out=$(full "$2") || exit 1
shift 2
film=$out
case $out in
  *.avi) ;;
  *.mp4) command -v ffmpeg >/dev/null 2>&1 || { echo "MP4 needs ffmpeg, use .avi or .png" >&2; exit 1; }; film=${out%.mp4}.raw.avi ;;
  *.png) [ -z "$(ls -A "$(dirname "$out")")" ] || { echo "Pictures need an empty directory: $(dirname "$out")" >&2; exit 1; } ;;
  *) echo "Unknown format: $out" >&2; exit 1 ;;
esac
cd "$(dirname "$0")/../.." || exit 1
if [ -z "$GODOT" ]; then
  for g in tools/godot/Godot_v*_mono_win64/*_console.exe tools/godot/Godot_mono.app/Contents/MacOS/Godot tools/godot/Godot_v*_mono_linux*/Godot_v*.x86_64; do
    [ -x "$g" ] && GODOT=$g && break
  done
fi
fps=${FPS:-60}
size=${SIZE:-1920x1080}
# A recording takes its size from the project settings only, whatever the window does: override them for as long as it runs.
override=client/override.cfg
[ -e "$override" ] && { echo "$override exists already: another recording, or your own file" >&2; exit 1; }
trap 'rm -f "$override"' EXIT
trap 'exit 1' INT TERM
printf '[display]\n\nwindow/size/window_width_override=%s\nwindow/size/window_height_override=%s\n' "${size%x*}" "${size#*x}" > "$override"
log=$("$GODOT" --path client --write-movie "$film" --fixed-fps "$fps" -- --no-steam --no-gui --quality="${QUALITY:-ultra}" --photo-path="$path" "$@" 2>&1)
echo "$log" | grep -iE "error|exception|PHOTO:" | grep -vE "RID alloc|leaked|still in use" | cut -c1-220 | head -20
first=$(echo "$log" | sed -n 's/^PHOTO: path starts at frame \([0-9]*\).*/\1/p')
last=$(echo "$log" | sed -n 's/^PHOTO: path ends at frame \([0-9]*\).*/\1/p')
[ -n "$first" ] && [ -n "$last" ] || { echo "The path was not played to its end." >&2; exit 1; }
from=$(awk "BEGIN { printf \"%.3f\", $first / $fps }")
case $out in
  *.avi) echo "$out: cut everything before second $from" ;;
  *.mp4) ffmpeg -loglevel error -y -ss "$from" -i "$film" -c:v libx264 -crf 16 -preset slow -pix_fmt yuv420p -c:a aac -b:a 256k "$out" && rm "$film" && echo "$out" ;;
  *.png)
    # Only pictures this run has just written into the empty directory.
    n=0
    while [ "$n" -lt "$first" ]; do rm -f "$(printf '%s%08d.png' "${out%.png}" "$n")"; n=$((n + 1)); done
    echo "$out: pictures $first to $last, the sound of the .wav starts at second $from" ;;
esac
