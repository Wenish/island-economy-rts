# Menu features from DD-085

Status: active
Created: 2026-12-22 · Updated: 2026-12-22
Next step: WP-1 docs amendment, then WP-2 lobby protocol.

## Goal

Implement DD-085 in the existing menu UI (no Penpot redesign/theme yet, user 2026-12-22): guest ready
state, guest colour pick, Steam lobby browser details, Natives lobby option, Display settings.

## Acceptance criteria

- [ ] Guests toggle "I'm ready"; host sees who is ready, can always start, start confirm names unready guests.
      Ready resets on slot change only.
- [ ] Guests pick their own slot colour; colours used by other active slots are locked; host can change all.
- [ ] Steam browser: map, victory, players, ping; incompatible lobbies greyed with reason; details view
      (map preview, rules, occupied slots) with Join.
- [ ] Natives option Off/Few/Normal/Many in the lobby (unless natives WP-9 already did it).
- [ ] Display: window mode, resolution, monitor, VSync, FPS limit, 3D render scale, UI scale Auto or
      80-150 %, menu content column max 1600 px for 21:9.
- [ ] `dotnet test` green, client builds, Godot smoke test passes, protocol bumped.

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

### WP-5 Steam lobby browser details [ ]
Depends on: WP-3 (shares MatchSetupScreen.Lobby.cs). Lobby data keys, SetMatchInfo, incompatible
lobbies listed with reason, ping via ping location, browser list + details view with map preview.

### WP-6 Display settings [ ]
AppSettings fields + migration + Apply, MenuScreen max content width 1600, Settings "Display" section.

### WP-7 Verify and close [ ]
dotnet test, client build, Godot headless build + smoke, matrix rows umgesetzt, close handoff.

## Decisions

- 2026-12-22: Implement in the existing UI style, Penpot redesign later (user).
- 2026-12-22: DD-085 wins over the first plan answers: host can always start, ready resets on slot change only.

## Open questions
