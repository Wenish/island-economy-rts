#!/bin/sh
# Performance test of Island Economy RTS (DD-094): plays a camera tour through a large late game match in every graphics
# preset, about three minutes. Do not use the PC meanwhile. The result shows in the window and is saved as a file without
# personal data. Nothing is sent.
cd "$(dirname "$0")" || exit 1
for game in ./IslandEconomyRTS.x86_64 ./*.app/Contents/MacOS/*; do
  [ -x "$game" ] && exec "$game" -- --scenario lategame --bench --quality=all --no-steam "$@"
done
echo "Game not found next to this file." >&2
exit 1
