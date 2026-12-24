# Beginner guide in normal matches

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-5, last checks (resume, question in multiplayer), feature matrix, close

## Goal

New players get an optional step by step guide in singleplayer and multiplayer, from the first ship to the first Settler house (DD-118).

## Acceptance criteria

- [ ] A new match asks once per player whether to start the guide, with "Don't show this again", and Settings switches the question back on
- [ ] A card on the right shows the step, its tasks and hints, pointers mark the next control or place in the world
- [ ] The guide ends after one house became a Settler house and shows the new needs
- [ ] Skip, stop, start from the match menu, continue after load or rejoin
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test and network smoke pass, checked in pictures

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

### WP-5 Pictures, smoke test, feature matrix [ ]
Agent: inline

## Decisions

- 2026-12-24: DD-118, see `docs/DesignDecisions.md`
- 2026-12-24: no node groups for the pointer targets. `UI/Hud/HudGuide.cs` finds the next control through small finder methods of the panels, so the panels stay free of guide names
- 2026-12-24: folding the card up also hides the pointers
