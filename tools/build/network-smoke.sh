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
"$editor" "${args[@]}" --direct-host "$port" >"$logs/host" 2>&1 &
pid=$!
for ((attempt=0; attempt<200; attempt++)); do
    grep -q "hosting on TCP" "$logs/host" && break
    kill -0 "$pid" 2>/dev/null || { cat "$logs/host"; exit 1; }
    sleep 0.1
done
failed=0
"$editor" "${args[@]}" --direct-join "127.0.0.1:$port" >"$logs/guest" 2>&1 || failed=1
wait "$pid" || failed=1
cat "$logs/host" "$logs/guest"
grep -q "NETWORK SMOKE PASSED player=1" "$logs/host"
grep -q "NETWORK SMOKE PASSED player=2" "$logs/guest"
if [[ "${RECONNECT:-0}" == 1 ]]; then
    grep -q "NETWORK RECONNECT PASSED player=1" "$logs/host"
    grep -q "NETWORK RECONNECT PASSED player=2" "$logs/guest"
fi
exit "$failed"
