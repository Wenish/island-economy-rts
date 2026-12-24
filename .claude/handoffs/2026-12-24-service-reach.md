# Service reach: one touching tile is enough, served houses marked green

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

The player sees which houses a building serves: green while placing it and again when it is selected. A house counts as soon as
one of its tiles lies in the reach shown on the map, for every service building (DD-099).

## Acceptance criteria

- [x] Coverage, fire station, doctor, marketplace and AI use the same tile rule as the drawn area
- [x] Placing and selecting a service building marks the houses it serves in green, houses without a shared road in amber
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test passes, checked in pictures

## Constraints

- One rule in the simulation (`ServiceReach`), the client only draws it. No serialized state changes.
- The rule is code, not content, so the content hash does not see it: new protocol version.
- Carrier, harvest and natural resource areas already count single tiles, they stay as they are. So does the plague spread.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/EconomyPopulation.cs` `IsCovered`, `Covers` (centre to centre before)
- `src/IslandEconomyRTS.Simulation/Systems/FireSystem.cs` `FireRules.Covers`
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs` `InMarketRange`, `ClearBlockForService`
- `client/scripts/World/CoverageOverlay.cs`, `client/scripts/Build/BuildTool.cs` `DrawBuildings`, `client/scripts/World/SelectionRenderer.cs`

## Work packages

### WP-1 Rule in the simulation [x]
Agent: inline
Check: new `ServiceReachTests`, full test run

### WP-2 Green houses in the client [x]
Agent: inline
Check: client build, smoke test, `--selection-shots` pictures

## Decisions

- 2026-12-24: DD-099, see `docs/DesignDecisions.md`
- 2026-12-24: amber for houses in reach without a shared road, because green must mean "is served"
- 2026-12-24: the scenario towns (`chains`, `economy2`) are planned with a margin (house centre in reach), because their layout steps are
  tuned to it. With the bare rule they ended in a worse town plan (too few merchants for the goldsmith)

## Result

`ReachMarks` draws the marks for the build preview and the selection, the info card counts them. All 1568 tests, smoke test, chains
scenario test and TCP network smoke pass (Windows, headless). Pictures checked with `--scenario chains --selection-shots`: chapel
selected and placed, fire station placed. Not run: Steam transport, benchmark. Protocol is 29, saves are unchanged.
