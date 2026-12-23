#!/usr/bin/env bash
# Reproducible release export of the Godot client (macOS / Linux hosts; Windows: export.ps1).
#
# Usage: tools/build/export.sh [options] [windows] [macos] [linux]   (no platform = all three)
#   --version <v>         version in artifact names (default: config/version from client/project.godot
#                         + "-dev.<git short sha>"; the build workflow passes the tag without "v")
#   --install-templates   download + install the pinned export templates (~1.2 GB) if missing
#   --check               only validate: Godot found, presets parse, templates present (no export)
#   --require-steam       fail if the Steam native library is missing from an export (default: warn;
#                         checks the managed binding for every export)
# Env: GODOT=<path to Godot .NET editor binary> (default: tools/godot/Godot_mono.app on macOS, else
#      `godot` in PATH). Output: build/export/<platform>/ (raw) and build/dist/ (archives).
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=../versions.env
source "$ROOT/tools/versions.env"

VERSION=""
INSTALL_TEMPLATES=0
CHECK_ONLY=0
REQUIRE_STEAM=0
PLATFORMS=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="$2"; shift 2 ;;
    --install-templates) INSTALL_TEMPLATES=1; shift ;;
    --check) CHECK_ONLY=1; shift ;;
    --require-steam) REQUIRE_STEAM=1; shift ;;
    windows|macos|linux) PLATFORMS+=("$1"); shift ;;
    -h|--help) sed -n '2,14p' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done
[[ ${#PLATFORMS[@]} -eq 0 ]] && PLATFORMS=(windows macos linux)

log() { echo "[export] $*"; }
die() { echo "[export] ERROR: $*" >&2; exit 1; }

# --- Godot binary -------------------------------------------------------------------------------
if [[ -z "${GODOT:-}" ]]; then
  if [[ "$(uname -s)" == "Darwin" && -x "$ROOT/tools/godot/Godot_mono.app/Contents/MacOS/Godot" ]]; then
    GODOT="$ROOT/tools/godot/Godot_mono.app/Contents/MacOS/Godot"
  elif command -v godot >/dev/null 2>&1; then
    GODOT="$(command -v godot)"
  else
    die "Godot .NET editor not found. Set GODOT=/path/to/Godot (version ${GODOT_VERSION}-${GODOT_STATUS} mono)."
  fi
fi
GODOT_REPORTED="$("$GODOT" --version 2>/dev/null | tail -n1 || true)"
[[ "$GODOT_REPORTED" == "${GODOT_VERSION}.${GODOT_STATUS}.mono."* ]] \
  || die "Godot at $GODOT reports '$GODOT_REPORTED', expected ${GODOT_VERSION}.${GODOT_STATUS}.mono.*"
log "Godot: $GODOT ($GODOT_REPORTED)"

# --- Version --------------------------------------------------------------------------------------
if [[ -z "$VERSION" ]]; then
  base="$(sed -n 's/^config\/version="\(.*\)"/\1/p' "$ROOT/client/project.godot")"
  sha="$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo nogit)"
  VERSION="${base:-0.0.0}-dev.${sha}"
fi
log "Version: $VERSION"

# --- Export templates -----------------------------------------------------------------------------
case "$(uname -s)" in
  Darwin) TEMPLATES_ROOT="$HOME/Library/Application Support/Godot/export_templates" ;;
  *) TEMPLATES_ROOT="${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates" ;;
esac
TEMPLATES_DIR="$TEMPLATES_ROOT/$GODOT_TEMPLATES_DIR_NAME"
if [[ ! -f "$TEMPLATES_DIR/version.txt" ]]; then
  if [[ $INSTALL_TEMPLATES -eq 1 ]]; then
    tmp="$(mktemp -d)"
    log "Downloading $GODOT_TEMPLATES_FILE (~1.2 GB) ..."
    curl -fL --retry 3 -o "$tmp/templates.tpz" "$GODOT_RELEASE_URL/$GODOT_TEMPLATES_FILE"
    mkdir -p "$tmp/x" && unzip -q "$tmp/templates.tpz" -d "$tmp/x"
    mkdir -p "$TEMPLATES_ROOT" && rm -rf "$TEMPLATES_DIR" && mv "$tmp/x/templates" "$TEMPLATES_DIR"
    rm -rf "$tmp"
  elif [[ $CHECK_ONLY -eq 0 ]]; then
    die "export templates missing at $TEMPLATES_DIR (run with --install-templates)"
  fi
fi
if [[ -f "$TEMPLATES_DIR/version.txt" ]]; then
  log "Templates: $TEMPLATES_DIR"
else
  log "Templates: MISSING at $TEMPLATES_DIR"
fi

preset_name() {
  case "$1" in
    windows) echo "Windows x86_64" ;;
    macos) echo "macOS universal" ;;
    linux) echo "Linux x86_64" ;;
  esac
}
export_file() {
  case "$1" in
    windows) echo "$ROOT/build/export/windows-x86_64/IslandEconomyRTS.exe" ;;
    macos) echo "$ROOT/build/export/macos-universal/IslandEconomyRTS.zip" ;;
    linux) echo "$ROOT/build/export/linux-x86_64/IslandEconomyRTS.x86_64" ;;
  esac
}

# --- Preset check ---------------------------------------------------------------------------------
for p in "${PLATFORMS[@]}"; do
  name="$(preset_name "$p")"
  grep -q "^name=\"$name\"$" "$ROOT/client/export_presets.cfg" || die "preset '$name' missing in client/export_presets.cfg"
done

# Import resources + build the C# solution once (fresh clones have no .godot/ cache).
log "Importing project and building C# ..."
"$GODOT" --headless --path "$ROOT/client" --import >/dev/null 2>&1 || true
build_log="$(mktemp)"
if ! "$GODOT" --headless --editor --path "$ROOT/client" --build-solutions --quit >"$build_log" 2>&1; then
  grep -iE "error" "$build_log" | head -20 >&2
  rm -f "$build_log"
  die "Godot C# build failed (run: dotnet build client/IslandEconomyRTS.Client.csproj)"
fi
rm -f "$build_log"

if [[ $CHECK_ONLY -eq 1 ]]; then
  log "Check finished (no export)."
  exit 0
fi

# --- Export + package -----------------------------------------------------------------------------
LICENSE_FILES=("$ROOT/tools/build/THIRD_PARTY_NOTICES.md" "$ROOT/src/IslandEconomyRTS.Steam/native/LICENSE-Steamworks.NET.txt")
DIST="$ROOT/build/dist"
mkdir -p "$DIST"

steam_check() { # $1 = platform, $2 = listing of exported files
  local lib
  case "$1" in windows) lib="steam_api64.dll" ;; macos) lib="libsteam_api.dylib" ;; linux) lib="libsteam_api.so" ;; esac
  grep -Fq 'IslandEconomyRTS.Client.dll' <<<"$2" || die "$1: missing client assembly"
  local flavor=osx-linux-x64
  if [[ "$1" == windows ]]; then flavor=win-x64; fi
  local binding="$ROOT/src/IslandEconomyRTS.Steam/native/managed/$flavor/Steamworks.NET.dll"
  if [[ "$1" == macos ]]; then
    for arch in arm64 x86_64; do
      unzip -p "$out" "*/data_*_macos_$arch/Steamworks.NET.dll" | cmp -s "$binding" - || die "wrong macOS $arch binding"
    done
  else
    cmp -s "$binding" "$outdir"/data_*/Steamworks.NET.dll || die "wrong $1 Steamworks.NET binding"
  fi
  if grep -q "$lib" <<<"$2"; then
    log "$1: Steam native library $lib included"
  elif [[ $REQUIRE_STEAM -eq 1 ]]; then
    die "$1: $lib missing from export"
  else
    log "WARNING $1: $lib not in export"
  fi
}

for p in "${PLATFORMS[@]}"; do
  name="$(preset_name "$p")"
  out="$(export_file "$p")"
  outdir="$(dirname "$out")"
  rm -rf "$outdir" && mkdir -p "$outdir"
  log "Exporting '$name' -> $out"
  "$GODOT" --headless --path "$ROOT/client" --export-release "$name" "$out"
  [[ -e "$out" ]] || die "export of '$name' produced no output"

  mkdir -p "$outdir/licenses" && cp "${LICENSE_FILES[@]}" "$outdir/licenses/"
  test_file=performance-test.sh
  if [[ "$p" == windows ]]; then test_file=performance-test.cmd; fi
  cp "$ROOT/tools/build/$test_file" "$outdir/"
  case "$p" in
    windows)
      steam_check "$p" "$(ls -R "$outdir")"
      archive="$DIST/IslandEconomyRTS-$VERSION-windows-x86_64.zip"
      rm -f "$archive" && (cd "$outdir" && zip -qry "$archive" .)
      ;;
    macos)
      # Godot writes the zipped, ad-hoc signed .app; append licences next to the .app.
      steam_check "$p" "$(unzip -l "$out")"
      archive="$DIST/IslandEconomyRTS-$VERSION-macos-universal.zip"
      cp "$out" "$archive" && (cd "$outdir" && zip -qry "$archive" licenses "$test_file")
      ;;
    linux)
      steam_check "$p" "$(ls -R "$outdir")"
      chmod +x "$out"
      archive="$DIST/IslandEconomyRTS-$VERSION-linux-x86_64.tar.gz"
      # tar keeps the executable bit; top-level folder so extraction stays tidy.
      tar -czf "$archive" -C "$(dirname "$outdir")" --transform "s,^linux-x86_64,IslandEconomyRTS-$VERSION-linux-x86_64," linux-x86_64 2>/dev/null \
        || tar -czf "$archive" -C "$(dirname "$outdir")" -s ",^linux-x86_64,IslandEconomyRTS-$VERSION-linux-x86_64," linux-x86_64
      ;;
  esac
  log "Packaged $archive"
done
log "Done. Archives in $DIST"
