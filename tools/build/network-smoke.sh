#!/usr/bin/env bash
# Run after the Godot client build. Both processes must report matching authoritative tax changes.
set -euo pipefail
cd "$(dirname "$0")/../.."
editor="${GODOT:-tools/godot/Godot_mono.app/Contents/MacOS/Godot}"
port="${1:-27960}"
logs="$(mktemp -d)"
trap 'rm -rf "$logs"' EXIT
args=(--headless --quit-after 6000 --max-fps 100)
if [[ -n "${GAME_BINARY:-}" ]]; then
    editor="$GAME_BINARY"
else
    args+=(--path client)
fi
args+=(-- --no-steam --network-smoke)
# RECONNECT=1: the guest additionally drops its socket and must reclaim its slot (DD-078).
[[ "${RECONNECT:-0}" == 1 ]] && args+=(--network-reconnect)
# SPECTATOR=1: a third process joins the running match as a spectator (DD-079).
[[ "${SPECTATOR:-0}" == 1 ]] && args+=(--network-spectator)
wait_for() {
    for ((attempt=0; attempt<300; attempt++)); do
        grep -q "$2" "$logs/$1" && return 0
        kill -0 "$pid" 2>/dev/null || { cat "$logs/$1"; exit 1; }
        sleep 0.1
    done
    cat "$logs/$1"
    exit 1
}
# The host opens a lobby and starts as soon as the guest took the free player slot.
# The generated map has native villages: buildings from the first tick on, whose looks host and guest compare (DD-120).
"$editor" "${args[@]}" --direct-host "$port" --map proc_isles_g6_rand_ns_2_5_a_tl >"$logs/host" 2>&1 &
pid=$!
wait_for host "hosting on TCP"
failed=0
"$editor" "${args[@]}" --direct-join "127.0.0.1:$port" >"$logs/guest" 2>&1 &
guest=$!
if [[ "${SPECTATOR:-0}" == 1 ]]; then
    wait_for host "Lobby: match started"
    "$editor" "${args[@]}" --direct-join "127.0.0.1:$port" >"$logs/spectator" 2>&1 || failed=1
fi
wait "$guest" || failed=1
wait "$pid" || failed=1
cat "$logs/host" "$logs/guest"
grep -q "NETWORK SMOKE PASSED player=1" "$logs/host"
grep -q "NETWORK SMOKE PASSED player=2" "$logs/guest"
# DD-120: host and guest draw the same house looks.
looks="$(grep -o "NETWORK LOOKS [1-9].*" "$logs/host")"
grep -qF "$looks" "$logs/guest" || { echo "Host and guest draw different buildings"; exit 1; }
if [[ "${RECONNECT:-0}" == 1 ]]; then
    grep -q "NETWORK RECONNECT PASSED player=1" "$logs/host"
    grep -q "NETWORK RECONNECT PASSED player=2" "$logs/guest"
fi
if [[ "${SPECTATOR:-0}" == 1 ]]; then
    cat "$logs/spectator"
    grep -q "NETWORK SPECTATOR HOSTED" "$logs/host"
    grep -q "NETWORK SPECTATOR PASSED" "$logs/spectator"
fi
exit "$failed"
