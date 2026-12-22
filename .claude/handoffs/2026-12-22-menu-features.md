# Menu features from DD-085

Status: done
Created: 2026-12-22 · Updated: 2026-12-22
Next step: none. Manual checks open (see Open questions): Steam browser/details/ping with two accounts,
window mode/resolution/monitor switching in a windowed run.

## Goal

Implement DD-085 in the existing menu UI (no Penpot redesign/theme yet, user 2026-12-22): guest ready
state, guest colour pick, Steam lobby browser details, Natives lobby option, Display settings.

## Acceptance criteria

- [x] Guests toggle "I'm ready"; host sees who is ready, can always start, start confirm names unready guests.
      Ready resets on slot change only.
- [x] Guests pick their own slot colour; colours used by other active slots are locked; host can change all.
- [x] Steam browser: map, victory, players, ping; incompatible lobbies greyed with reason; details view
      (map preview, rules, occupied slots) with Join. (Steam run not tested, manual check open.)
- [x] Natives option Off/Few/Normal/Many in the lobby (unless natives WP-9 already did it).
- [x] Display: window mode, resolution, monitor, VSync, FPS limit, 3D render scale, UI scale Auto or
      80-150 %, menu content column max 1600 px for 21:9.
- [~] `dotnet test` green, client builds, protocol bumped. Godot `--smoke-test` fails at `CheckMiningRig`
      (pre-existing, not caused by this handoff); TCP lobby two-process smoke passes.

## Constraints

- Existing UI style (UiTheme, MenuScreen helpers). No new theme.
- Host-authoritative: lobby actions take the member from the connection, never from the payload.
- Natives handoff (active, next WP-9 client) also edits MatchSetupScreen.cs; check git log before WP-4.

## Context pointers

- `src/IslandEconomyRTS.Networking/Protocol/Messages.cs:25,73,242-256`, `MessageCodec.cs:210-212`
- `src/IslandEconomyRTS.Networking/Session/LobbyState.cs`, `HostSession.cs:~655`, `ClientSession.cs:~174`
- `src/IslandEconomyRTS.Steam/SteamLobbyService.cs` (lobby data keys, OnLobbyList, ReadInfo ~327)
- `client/scripts/Menu/MatchSetupScreen.cs`, `MatchSetupScreen.Lobby.cs`, `SteamBrowserScreen.cs`,
  `SettingsScreen.cs`, `MenuScreen.cs`; `client/scripts/Core/AppSettings.cs`

## Work packages

### WP-1 Docs [x]
Amend DD-085: Display also gets monitor selection and 3D render scale; matrix row + GDD §26.13 line.
Result: done (DesignDecisions DD-085 amendment, matrix row, GDD §26.13 line).

### WP-2 Lobby protocol: ready and colour [x]
LobbyActionKind SetReady/SetColor (value in SlotIndex field), LobbyMemberEntry.IsReady, protocol bump,
LobbyState SetReady/NotReadyMembers/SetColor/ColorTaken, HostSession/ClientSession, tests.
Result: protocol 24. `LobbyMember.SlotIndex` setter clears `IsReady` on every change (take, leave, auto-assign,
config change). `LobbyState.SetReady`, `CountsAsReady` (host always), `NotReadyMembers`, `ColorTaken`,
`SetColor` (no saves/spectators/taken colours). `ClientSession.SetReady/SetColor`. Tests: LobbyStateTests (3 new),
LobbyTests ready/colour over both transports, codec samples. Full test run 1528/1528 green.

### WP-3 Client lobby UI [x]
Depends on: WP-2. I'm ready toggle, ready markers + "x / y ready", start confirm names unready guests,
guest colour dropdown enabled for own slot, taken colours disabled.
Result: guest footer button = "I'm Ready"/"Not Ready" (spectators: waiting, disabled); member list "ready/not ready",
slot name "(ready)", summary "x / y ready"; start confirm lists unready guests, button "Start Anyway".
`SyncColorControls` (host all colours for new matches, guest own slot only, taken colours disabled; LockControls skips
colour dropdowns), `ColorPicked`, host `AdoptLobbyColors` keeps guest picks in its published config.
Verify: client build OK; manual 2-process TCP lobby (PowerShell, bash is WSL here) both NETWORK SMOKE PASSED.
Godot `--smoke-test` fails at `CheckMiningRig` "Iron placement preview missing" also without these changes (pre-existing).

### WP-4 Natives lobby option [x]
OptionButton in World events card, BuildConfig/ApplyConfig.
Result: "Natives" Off/Few/Normal/Many (default Normal) with tooltip in World events; BuildConfig/ApplyConfig.
Natives handoff WP-9 notes the lobby part as done. Client build OK.

### WP-5 Steam lobby browser details [x]
Depends on: WP-3 (shares MatchSetupScreen.Lobby.cs).
Agent: task-worker
Files: `src/IslandEconomyRTS.Steam/SteamLobbyService.cs`, `client/scripts/Menu/SteamBrowserScreen.cs`,
new `client/scripts/Menu/SteamLobbyDetailsScreen.cs`, `client/scripts/Menu/MatchSetupScreen.Lobby.cs`
(SetMatchInfo calls only), map preview helper extracted from `MatchSetupScreen.cs` (~lines 500-590,
new file e.g. `client/scripts/Menu/MapPreview.cs`). Do NOT touch AppSettings/SettingsScreen/MenuScreen (WP-6).
Do:
- SteamLobbyService: new lobby data keys `map` (display name), `victory` (display name), `mode` ("new"/"save"),
  `seated`, `slots` (player slots), `seats` (slot names, e.g. "1:Ann;2:(free)"), `config` (MatchConfig JSON for
  the details view; Steam lobby data values are limited to 8 KB, skip the key if bigger) and `pingloc`
  (`SteamNetworkingUtils.GetLocalPingLocation` + `ConvertPingLocationToString`; init relay access if needed).
  Owner-only `SetMatchInfo(...)`. `SteamLobbyInfo`: append the new fields plus `IncompatibleReason` (null when
  compatible) and `PingMs` (-1 unknown, via `ParsePingLocationString` + `EstimatePingTimeFromLocalHost`).
  `OnLobbyList` keeps incompatible lobbies of this game (GameKey must still match) with the reason; the join
  check in `OnLobbyEntered` stays.
- Host (MatchSetupScreen.Lobby.cs, SteamHost mode only): call SetMatchInfo once the Steam lobby exists, after
  PublishLobbyConfig and on seat changes in LobbyTick, only when a signature string changed. Use
  `GameText.MapName` and the victory condition name from Content.
- SteamBrowserScreen (existing UI style: MenuScreen helpers, UiTheme): scrolling list, one row per lobby with
  name/host, map, victory, players seated/slots, ping ("?" if unknown); incompatible rows greyed with the reason
  (text + tooltip) and not joinable; full lobbies not joinable; sort compatible + free slots first. Clicking a row
  opens the details screen.
- SteamLobbyDetailsScreen: map preview (from `config` via the extracted helper; hide if no config), rules summary
  (map, victory + target, start conditions, speed, disasters, peaceful, pirates, natives), occupied slots, primary
  "Join" -> `new SteamLobbyScreen(joinId: ...)` as the browser does today.
Check: `dotnet build IslandEconomyRTS.slnx`, `dotnet build client/IslandEconomyRTS.Client.csproj`, Godot headless
build (`tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe --headless --editor --path client --build-solutions --quit`).
Steam itself can't be tested headless; note that as a manual check.
Result: SteamLobbyService: keys map/victory/mode/seated/slots/seats/config/pingloc (old unused SetSlotConfig removed,
`slots` now = player slot count), owner-only `SetMatchInfo` (writes changed values only, config dropped at >= 8 KB),
`PingLocationPending`, pingloc set on create or later; list filter only game+state, `SteamLobbyInfo` gets the new fields,
`IncompatibleReason` (version/protocol/content), `PingMs`, `IsCompatible/IsFull/IsSave`. Host `PublishSteamInfo` in LobbyTick
(signature of lobby id, seats, published JSON; AI slots listed as "(AI)"). New `MapPreview.cs` (extracted from
MatchSetupScreen), `SteamLobbyDetailsScreen.cs` (preview, rules, seats, Join), `SteamBrowserScreen` column rows, sorted,
incompatible greyed + disabled with reason, full rows open details with Join disabled.
Verify: Steam project + client build OK, dotnet test 1528/1528, Godot headless build and `--quit-after 2` without errors
(icon.svg.import reverted). Manual check open: real Steam browser/details/ping with two accounts.

### WP-6 Display settings [x]
Agent: task-worker
Files: `client/scripts/Core/AppSettings.cs`, `client/scripts/Menu/SettingsScreen.cs`, `client/scripts/Menu/MenuScreen.cs`,
plus callers of `AppSettings.Fullscreen` (grep). Do NOT touch Steam/browser/MatchSetupScreen files (WP-5).
Do:
- AppSettings: `WindowMode` enum (Fullscreen = exclusive, Borderless = borderless fullscreen, Windowed),
  `WindowSize` (Vector2I, default 1600x900), `Monitor` (-1 = current/primary), `VSync` (bool, default true),
  `MaxFps` (0 = unlimited, default 0), `RenderScale` (0.5-1.0, default 1.0), `UiScaleAuto` (default true) and
  `UiScale` clamped to 0.8-1.5. Save under `display/*`; migrate the old `display/fullscreen` bool (true -> Borderless)
  when `display/window_mode` is missing. Replace `Fullscreen` usages.
- `Apply(tree)`: UI scale (Auto: screen height / 1080 clamped 0.8-1.5, else UiScale) -> `ContentScaleFactor`;
  `Engine.MaxFps`; `tree.Root.Scaling3DScale = RenderScale`; skip window calls in headless; monitor via
  `WindowSetCurrentScreen` (if valid); mode via `WindowSetMode` (ExclusiveFullscreen / Fullscreen / Windowed);
  windowed: `WindowSetSize` clamped to the screen's usable rect and centred; `WindowSetVsyncMode`.
  Check whether a `--max-fps` command line arg exists (network smoke passes `--max-fps 100`): don't override an
  explicit command line value.
- MenuScreen: content column max 1600 px wide, centred, backdrop keeps full width (DD-084 21:9 rule). Keep the
  existing look otherwise.
- SettingsScreen: "Display" section in the existing style: window mode, resolution (1280x720, 1600x900, 1920x1080,
  2560x1080, 2560x1440, 3440x1440, 3840x2160, filtered to the selected monitor size; enabled only for Windowed),
  monitor (only shown with more than one screen), VSync, FPS limit (30/60/120/144/Unlimited), render scale (50-100 %),
  UI scale Auto checkbox + manual 80-150 %. Apply saves and calls `AppSettings.Apply(GetTree())`.
Check: `dotnet build client/IslandEconomyRTS.Client.csproj`, Godot headless build (path see WP-5) and
`--headless --path client --quit-after 2` launch without errors.
Result: AppSettings: `DisplayWindowMode` enum (int in cfg), WindowSize/Monitor/VSync/MaxFps/RenderScale/UiScaleAuto/UiScale
(0.8-1.5) under `display/*`, old `display/fullscreen` migrated (true -> Borderless); `Fullscreen` removed (only SettingsScreen used it).
`Apply`: ContentScaleFactor, Scaling3DScale, Engine.MaxFps unless `--max-fps` in `OS.GetCmdlineArgs()`, VSync; window geometry
(monitor, mode, windowed size clamped to usable rect + centred) only when mode/size/monitor changed, so unrelated saves never move the window.
Deviation: UI scale Auto = factor 1.0, because project stretch `canvas_items` (base 1600x900) already scales the UI with window height;
height/1080 on top would double-scale (4K = 4.8x). MenuScreen: `MaxContentWidth` 1600, `ContentWidth` caps the column (backdrop untouched).
SettingsScreen: Display section (mode, monitor only with >1 screen, resolution filtered + only Windowed, VSync, FPS, render 50-100 %, UI auto + 80-150 %).
Verify: client build OK, Godot headless editor build OK, `--quit-after 2` clean, `--smoke-test` passes the menu screens (incl. Settings)
and fails later at the pre-existing `CheckMiningRig`. Not checked: real window/monitor switching (needs a windowed manual run).

### WP-7 Verify and close [x]
dotnet test, client build, Godot headless build + smoke, matrix rows umgesetzt, close handoff.
Result: solution + client build, `dotnet test` 1528/1528, Godot headless build OK, manual 2-process TCP lobby smoke
(PowerShell) both PASSED. Matrix: 4 DD-085 rows + "Lobby-Option Eingeborene" set to `umgesetzt`.

## Decisions

- 2026-12-22: Implement in the existing UI style, Penpot redesign later (user).
- 2026-12-22: DD-085 wins over the first plan answers: host can always start, ready resets on slot change only.
- 2026-12-22: UI scale "Automatic" = factor 1.0 because the project stretch mode (canvas_items, base 1600x900)
  already scales with the window height; height/1080 on top would scale twice.

## Open questions

- Manual Steam check: browser rows, ping estimate, details view and join with two Steam accounts.
- Manual windowed check: window mode, resolution and monitor switching.
- Godot `--smoke-test` fails at `CheckMiningRig` ("Iron placement preview missing"), independent of this work.
