# Vendored Steamworks binaries

Source: Steamworks.NET **2025.165.0** standalone release,
`https://github.com/rlabrecque/Steamworks.NET/releases/download/2025.165.0/Steamworks.NET-Standalone_2025.165.0.zip`
(downloaded 2026-12-15). Files are unchanged copies from that archive.

| Path | From archive | Notes |
|---|---|---|
| `managed/win-x64/Steamworks.NET.dll` | `Windows-x64/Steamworks.NET.dll` | P/Invokes `steam_api64` |
| `managed/osx-linux-x64/Steamworks.NET.dll` | `OSX-Linux-x64/Steamworks.NET.dll` | P/Invokes `steam_api` (macOS + Linux) |
| `win-x64/steam_api64.dll` | `Windows-x64/steam_api64.dll` | Windows x86_64 |
| `linux-x64/libsteam_api.so` | `OSX-Linux-x64/libsteam_api.so` | Linux x86_64 |
| `osx/libsteam_api.dylib` | `OSX-Linux-x64/steam_api.bundle/Contents/MacOS/libsteam_api.dylib` | universal: x86_64 + arm64 |

`IslandEconomyRTS.Steam.csproj` references the managed build matching the target `RuntimeIdentifier`
(`win*` → win-x64, otherwise osx-linux-x64; without RID: the build host OS; override with
`-p:SteamworksFlavor=win-x64|osx-linux-x64`) and copies the native libraries to the output.
Windows x86 (32-bit) is not a target and is not vendored.

`steam_appid.txt` is intentionally not vendored: `SteamService` passes the App ID (default 480,
Valve's Spacewar test app) through the `SteamAppId` environment variable. Never ship a
`steam_appid.txt` to customers.

## Licences

- **Steamworks.NET** (managed wrapper): MIT, Copyright (c) 2013-2022 Riley Labrecque. Full text in
  `LICENSE-Steamworks.NET.txt`; keep it with every distribution.
- **Steam API native libraries** (`steam_api64.dll`, `libsteam_api.so`, `libsteam_api.dylib`):
  Copyright Valve Corporation. They are the Steamworks SDK "redistributables" and may be shipped with
  a game under the Steamworks SDK Access Agreement (https://partner.steamgames.com/documentation/sdk_access_agreement).
  They are not open source; do not modify them. Distribution outside Steam (e.g. itch.io builds) must
  still comply with that agreement; builds can run without Steam because `SteamService` fails gracefully
  when the library or client is missing.

To update: download the new standalone zip, replace the five files above, update the version here and
in the handoff/ADR, and check the Steamworks.NET changelog for API changes.
