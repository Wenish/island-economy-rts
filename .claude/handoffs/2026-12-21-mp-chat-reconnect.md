# Multiplayer chat and reconnect

Status: active
Created: 2026-12-21 · Updated: 2026-12-21
Next step: WP-1 protocol

## Goal

In-game chat (All, Team, Private) over the game protocol plus Steam lobby chat, and a reconnect flow that
feels good and is easy to understand: reserved slots, reconnect token, lobby option to pause while a player is
away, automatic client retries with a clear overlay, player status list (DD-078).

## Acceptance criteria

- [ ] Chat All/Team/Private works host<->client, sender identity from the session, limits enforced
- [ ] Dropped client reconnects automatically into its own slot (TCP token, Steam id), host pauses per lobby option
- [ ] Host can extend the wait or continue without the player; slot stays reserved
- [ ] Steam lobby chat
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test green
- [ ] Feature matrix §15, Multiplayer.md, Platforms.md updated

## Constraints

- Simulation must not reference Godot; chat and presence are session data (Networking), not sim state.
- Identity always from the connection, never from the payload.
- Protocol 20 -> 21; save format 16 -> 17 (MatchConfig fields). Append-only enums.
- UI strings in English (client convention). Docs in German.
- Steam code isolated in `src/IslandEconomyRTS.Steam` / `client/scripts/Steam`.
- Plan: `C:/Users/Jonas/.cursor/plans/multiplayer_chat_reconnect_02bf5207.plan.md` (do not edit).

## Context pointers

- `src/IslandEconomyRTS.Networking/Protocol/Messages.cs` – message records, enums, ProtocolVersion
- `src/IslandEconomyRTS.Networking/Protocol/MessageCodec.cs` – explicit encoding
- `src/IslandEconomyRTS.Networking/Session/HostSession.cs` – peers, FindFreeSlot (~445), RemovePeer, Kick
- `src/IslandEconomyRTS.Networking/Session/ClientSession.cs` – client state machine
- `src/IslandEconomyRTS.Simulation/State/MatchConfig.cs` – lobby options (PirateMode pattern)
- `client/scripts/Sim/SimDriver.cs` – WaitingForPlayers hold (~165), ConnectionLost (~260)
- `client/scripts/Game/MatchControls.cs` – toasts, banner, ReturnToMenu on connection loss
- `client/scripts/Core/MatchLauncher.cs` – MatchSession, StartHost/StartClient
- `client/scripts/Menu/ConnectScreen.cs`, `SteamLobbyScreen.cs`, `MatchSetupScreen.cs`
- `src/IslandEconomyRTS.Steam/SteamLobbyService.cs`

## Work packages

### WP-1 Protocol 21 [ ]
Agent: inline
Files: Messages.cs, MessageCodec.cs, protocol tests
Do: `ChatChannel {All=0,Team=1,Private=2}`, `PresenceState {Connected=0,Reconnecting=1,Away=2,Left=3}`;
`MessageType.ChatSend=13, Chat=14, SessionStatus=15`; `ChatSendMessage(Channel, TargetPlayerId, Text)`,
`ChatMessage(SenderPlayerId, Channel, TargetPlayerId, Text)`, `SessionStatusMessage(Entries, HoldingForReconnect, SecondsRemaining)`
with `PresenceEntry(PlayerId, Name, State, RttMs)`; `ReconnectToken` (byte[16]) on Hello and Welcome.
Check: codec round-trip tests.
Result:

### WP-2 MatchConfig disconnect policy [ ]
Agent: inline
Files: MatchConfig.cs, save format, MatchSetupScreen.cs, tests
Do: `DisconnectPolicy {PauseAndWait=0, KeepRunning=1}`, `DisconnectWaitSeconds=90`; save 17; lobby option + tooltip.
Check: save round trip test, old saves default.
Result:

### WP-3 Host chat [ ]
Agent: inline
Files: Session/ChatRouter.cs, HostSession.cs, ClientSession.cs, tests
Do: normalize (trim, strip control chars, max 200), rate limit 5/5s, route All/Team/Private, system replies.
Check: ChatRouter + session tests.
Result:

### WP-4 Host presence/reconnect [ ]
Agent: inline
Files: Session/PresenceTracker.cs, HostSession.cs, ClientSession.cs, tests
Do: reserved slots, token reclaim, kick revokes, hold ticks (PauseAndWait), ExtendWait/ContinueWithout,
SessionStatus broadcast (on change + 1/s while holding), system chat lines; ClientSession.CanReconnect.
Check: tests over InProcess and TCP.
Result:

### WP-5 Client reconnect UX [ ]
Files: SimDriver.cs, MatchControls.cs, MatchLauncher.cs, new ReconnectOverlay, MainScreen (Rejoin)
Result:

### WP-6 Client chat UI [ ]
Files: new client/scripts/Hud/ChatPanel.cs, player list, waiting banner, host decision dialog
Result:

### WP-7 Steam lobby chat [ ]
Files: SteamLobbyService.cs, SteamLobbyScreen.cs
Result:

### WP-8 Docs + verify [ ]
Files: Anno1602-FeatureMatrix.md, Multiplayer.md, Platforms.md
Result:

## Decisions

- 2026-12-21: DD-078 recorded (chat channels All/Team/Private, disconnect policy lobby option, reserved slots) — user decision.
- 2026-12-21: Chat and presence live in Networking only; host hold uses the same mechanism as WaitingForPlayers (no sim pause command), so determinism and saves stay untouched.

## Open questions

- none
