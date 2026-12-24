# Beginner guide in normal matches

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

New players get an optional step by step guide in singleplayer and multiplayer, from the first ship to the first Settler house (DD-118).

## Acceptance criteria

- [x] A new match asks once per player whether to start the guide, with "Don't show this again", and Settings switches the question back on
- [x] A card on the right shows the step, its tasks and hints, pointers mark the next control or place in the world
- [x] The guide ends after one house became a Settler house and shows the new needs
- [x] Skip, stop, start from the match menu, continue after load or rejoin
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test and network smoke pass, checked in pictures

## Constraints

- Client only: reads the simulation, sends no commands, no change to save format or protocol.
- `GuideProgress.cs` stays free of Godot, so the test project can link it (like `AtmosphereSchedule.cs`).
- UI texts in English, numbers and names from the content data.
- Never ask in automated runs, for spectators or in development scenarios.

## Context pointers

- `client/scripts/UI/Hud.cs`: HUD root, windows, notifications
- `client/scripts/Game/MatchControls.cs`: match menu, local pause
- `client/scripts/UI/Hud/BuildPanel.cs`, `BuildDock.cs`, `UI/Panels/SelectionPanel.cs`: pointer targets
- `client/scripts/UI/Panels/EconomyWindow.cs` `HouseMarkers`: markers projected from the world
- `src/IslandEconomyRTS.Simulation/Systems/EconomyPopulation.cs` `PopulationRules`: supply, upgrade blockers

## Work packages

### WP-1 DD-118, GDD §26.14, handoff [x]
Agent: inline

### WP-2 GuideProgress and tests [x]
Agent: inline

### WP-3 Card, question at the start, settings, match menu [x]
Agent: inline

### WP-4 Pointers for UI and world [x]
Agent: inline

### WP-5 Pictures, smoke test, feature matrix [x]
Agent: inline

## Decisions

- 2026-12-24: DD-118, see `docs/DesignDecisions.md`
- 2026-12-24: no node groups for the pointer targets. `UI/Hud/HudGuide.cs` finds the next control through small finder methods of the panels, so the panels stay free of guide names
- 2026-12-24: folding the card up also hides the pointers

## Verified

- 1639 tests, including one that follows the guide with normal commands and the start cargo to the first Settler house, then gets tools from the trader's ship
- Client build, headless build, `--smoke-test`, `network-smoke.ps1` plain and `-Reconnect` (Windows, TCP)
- Pictures with `--guide-shots=<dir>` at 1920x1080 and 1280x720. The tall list of ten players is simulated there
- Real start with an early save: the question opens and the match waits

## Open, not part of this task

- Steam and a match with two players at the screen were not tried
- Solved afterwards: `network-smoke.ps1 -Spectator` (the host missed a spectator that had already left)
- Solved afterwards: Finance and Goods tab were wider than their window at 1280x720
