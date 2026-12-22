# UI rebuild leftovers

Status: done
Created: 2026-12-22 · Updated: 2026-12-22
Next step: none.

## Goal

Close the five open points of the UI rebuild (`2026-12-22-ui-rebuild.md`): host seats a spectator, lobby name
for guests, lobby browser map marks in player colours, selection panels with tabs 420 wide, minimap shows a
section around the camera (frames H01 to S05).

## Acceptance criteria

- [x] Host row menu on a spectator offers "Seat in slot N" for every free player slot; tests for success and refusals
- [x] Guests (Steam and TCP) see the host's lobby name; protocol 26; codec tests
- [x] Lobby browser details preview shows start marks in player colours, open seats white
- [x] Every selection panel is exactly 420 wide (`--selection-shots`)
- [x] Small minimap shows a zoomed section around the camera, wheel zoom up to the whole map, large map unchanged
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke, chains, network smoke (with spectator)

## Constraints

- Packages run one after another (memory: sequential agents). Commit + push after each green package.
- Protocol change: bump `ProtocolVersion`, save version stays (session data only).
- Player facing texts English, no em dashes, semicolons, middle dots or arrows.
- Back up/restore `client` user settings.cfg around smoke runs, revert `.import` churn before committing.

## Context pointers

- `src/IslandEconomyRTS.Networking/Session/HostSession.cs:185-212` lobby host actions (MoveToSpectators, KickMember)
- `src/IslandEconomyRTS.Networking/Session/LobbyState.cs:135` TakeSlot validation, `:280` ToMessage
- `src/IslandEconomyRTS.Networking/Protocol/Messages.cs:27` ProtocolVersion, `:253` LobbyStateMessage; `Protocol/MessageCodec.cs`
- `client/scripts/Menu/MatchSetupScreen.Players.cs:455-518` AddSpectators row menu
- `client/scripts/Menu/MatchSetupScreen.Lobby.cs:96` LobbyTitle
- `client/scripts/Menu/MultiplayerScreen.cs:322-390` ShowDetails, `MatchSetupScreen.cs:435` RefreshMarks, `MenuWidgets.cs:101` MapPreviewBox
- `client/scripts/UI/Panels/SelectionWidgets.cs:110` Sel.Inner 388, `SelectionPanel.cs:19` Width 420
- `client/scripts/UI/Minimap.cs:441-506` PxFor / MapTransform / DrawBase, `:689` HandleMapInput, `:731` LargeMapOverlay

## Work packages

### WP-1 Host seats a spectator [x]
Agent: inline
Files: HostSession.cs, MatchSetupScreen.Players.cs, Networking tests
Do: `HostSession.SeatMember(memberId, slotIndex)` via `LobbyState.TakeSlot`, system chat line. Spectator row
menu (host) gets "Seat in slot N" per free Human slot before Kick.
Check: new tests, dotnet test, client build.
Result: `HostSession.SeatMember` (refuses unknown member, taken or non-player slot via LobbyState.TakeSlot, system
chat "The host seated X in slot N."). Spectator row menu: `SpectatorActions` in MatchSetupScreen.Players.cs, disabled
entry with reason when no slot is open. Test `Host_can_seat_a_spectator_in_a_free_slot` (both transports).
1537/1537 tests, client build ok.

### WP-2 Lobby name for guests [x]
Agent: inline
Files: LobbyState.cs, Messages.cs, MessageCodec.cs, MatchSetupScreen(.Lobby).cs, codec/lobby tests
Do: `LobbyState.Name` sent in `LobbyStateMessage.LobbyName`, protocol 25 to 26, guest LobbyTitle prefers it.
Check: codec tests, network smoke (TCP, SPECTATOR=1). Steam not checked (no second account).
Result: `LobbyState.Name` (trimmed, max 48, change bumps Version), `LobbyStateMessage.LobbyName` trailing string,
`LobbyView.LobbyName`, protocol 26 (Multiplayer.md note). Host sets `lobby.Name = LobbyTitle()` in OpenLobby, guest
LobbyTitle prefers the shared name and the title refreshes on every lobby view. Tests: codec round trip, 
`Guests_see_the_lobby_name_the_host_gave` (both transports). 1539/1539, client + Godot build, network smoke plain and
SPECTATOR=1 exit 0. Steam path not run live.

### WP-3 Lobby browser map marks [x]
Agent: inline
Files: MultiplayerScreen.cs, MenuWidgets.cs
Do: SetMarks from the lobby config (k-th active slot = k-th start), free seats white, unused starts grey.
Check: client build, `--menu-shots` frame 02.
Result: `MultiplayerScreen.StartMarks` (k-th active slot = k-th start, "(free)" seats white, rest grey) passed to
`MapPreviewBox.SetMarks` in ShowDetails. Client build ok, `--menu-shots` 02 shows Mara blue, Tomasz red, open white.

### WP-4 Selection panels 420 wide [x]
Agent: task-worker
Files: client/scripts/UI/Panels/*
Do: find the child that forces 394 instead of 388 inner width in tabbed panels, fix at the source.
Check: `--selection-shots`, every panel 420.
Result: Cause was not the tabs or holds but `StockGridView` (Trading Post stock, also warehouse stock): 3 fixed
124 px GoodsCells + 2x8 gaps = 388, plus the 6 px vertical scroll bar the ScrollContainer adds to its minimum = 394.
Fix in BuildingPanel.Storage.cs: cells get `CellMinWidth = 120` and ExpandFill, so the grid (min 376) fills what the
scroll container leaves (382 with the bar, 388 without). Measured with a temporary tree dump (removed): production,
residence, residences, tradingpost, ship, cart all 420 (units skipped, none in chains). Screenshot ok. Client build
ok, headless smoke SMOKE TEST PASSED. settings.cfg restored, .import churn reverted.

### WP-5 Minimap section around the camera [x]
Agent: task-worker
Files: client/scripts/UI/Minimap.cs, AppSettings.cs, Hud/MapCluster.cs (tooltip)
Do: zoom + focus for the small minimap only (focus = camera ground centre, clamped to the map), default span
about 160 tiles, wheel zoom up to whole map (saved), focus frozen while left-dragging, large map unchanged.
Check: client build, smoke, chains (`RightClickAt`), HUD screenshot.
Result: Minimap.cs: `MapView` (transform, px, icon scale, Small) replaces MapTransform; `WholeView` (large map, as
before) and `SmallView` (px = max(whole fit, MapSize / span), rotation about `CameraRig.Focus` clamped by half the span,
map centre when the whole map fits). Base, markers, routes, pirates, fertility, units, input and `RightClickAt` all take
the view; camera polygon unclamped on the small view. Wheel = `ZoomSmall` (x1.5 steps, 64 tiles to whole map, stored
as 5000), accepted. Focus frozen from left press to release. MarkersKey includes focus and span. Tooltip mentions the
wheel (MapCluster has no minimap tooltip). AppSettings `MinimapSpan` ([map] minimap_span, default 160, sanitized).
Verify: client build ok, smoke PASSED, chains PASSED, military scenario (uses RightClickAt) PASSED, windowed shots:
chains map fits whole (small map), proc_isles_g5_fair_ns_4_1234_a_tl shows a zoomed section with the view rectangle.
Wheel zoom not exercised by an automated run. settings.cfg restored, .import churn reverted.

### WP-6 Docs and closing [x]
Agent: inline
Do: feature matrix rows (lobby, minimap), GDD §26 notes, old handoff follow-ups, INDEX done, full verify.

## Decisions

- Seating spectators needs no wire change: the host owns LobbyState and broadcasts every change.
- Lobby name travels in LobbyStateMessage (not only Steam lobby data) so TCP guests and invites see it too.
- Final verify: 1539/1539 tests, solution + client + Godot headless build, smoke PASSED, chains PASSED, network smoke
  plain and SPECTATOR=1 exit 0. Steam lobby name path not run live (no second Steam account). Minimap wheel zoom not
  exercised by a test.
