# Two-column lobby layout

Status: done
Created: 2026-12-21 · Updated: 2026-12-21
Next step: optional windowed visual check by the user (host, guest, singleplayer)

## Goal

Make the match setup / lobby screen (singleplayer, direct host, Steam host, guest, save lobby) easy to use:
replace the single long scroll column with a wide two-column layout. Left: players (slot table) and lobby
(members, chat). Right: map (settings, preview) and rules grouped into cards. Fixed status strip (MP) on top,
validation errors always visible above the footer. All labels English.

## Acceptance criteria

- [x] Two independently scrolling columns, slot table and chat visible together
- [x] Rules grouped into Start / Victory / World events / Multiplayer cards
- [x] MP status strip with lobby state, connection summary, max connections, Steam invite
- [x] Guests can still chat and use seat buttons while settings are locked
- [x] Client build, Godot headless build, smoke test and dotnet test green

## Constraints

Pure presentation change in `client/scripts/Menu`; no simulation, protocol or save changes. Keep all existing
control wiring (`Sync*`, `Validate`, `ApplyConfig`, `LockControls`). Windows Godot path
`tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe`.

## Context pointers

- `client/scripts/Menu/MenuScreen.cs` base (Body scroll, Footer, Row/Section helpers)
- `client/scripts/Menu/MainMenu.cs:73` panel height
- `client/scripts/Menu/MatchSetupScreen.cs` `Build()`, `AddSlot`
- `client/scripts/Menu/MatchSetupScreen.Lobby.cs` `BuildLobby`, `RefreshLobby`, `LockControls`

## Work packages

### WP-1 Layout (orchestrator, single package)
Files: MenuScreen.cs, MainMenu.cs, MatchSetupScreen.cs, MatchSetupScreen.Lobby.cs
Result: done. `MenuScreen` got `PreferredHeight`, `ScrollBody` and a `Card` helper; `MainMenu` uses
`PreferredHeight`. `MatchSetupScreen` is 1220x760 with two scroll columns (Players + Lobby card left; Map,
Start, Victory, World events, Multiplayer cards right), compact slot table with fixed cells for the hidden AI
difficulty and seat button, errors above the footer. Lobby status strip (info, connection summary, max
connections, Steam invite) on top; `LockControls` skips the strip and lobby card. Verified: client build,
Godot headless build, Quick Play smoke, two-process TCP lobby smoke (both PASSED), 1426 tests green. Not
done: windowed visual check.
