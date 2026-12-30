# Fishing boats, fishers out of step (DD-151)

Status: active
Created: 2026-12-30 · Updated: 2026-12-30
Next step: performance comparison (`--scenario lategame --bench`), then close

## Goal

Two thirds of all fishing huts (player, pirate, native) send their fisher out in a small boat with his rod while they produce. The rest
fish from the landing. No two huts run in step. Every client sees the same without any network traffic.

## Acceptance criteria

- [ ] Boat or shore, route, stops and casts are pure functions of building id, `Tick - ProductionTicks` and the map
- [ ] No new state, no change to save, protocol or output
- [ ] Three boat types; idle huts keep their boat at the landing
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke and chains scenario tests pass, pictures checked

## Constraints

- Simulation must not reference Godot. Only `+ - * /` and square root where the route is chosen (same result on all platforms).
- Every production cycle starts and ends at the landing, otherwise a full store makes the boat jump.
- Pirates without rum advance every other tick, so their seed is the building id alone.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/HuntingTrips.cs`: model for display-only logic
- `client/scripts/World/WorkerFigure.cs` case `Trade.Angler`, `WorkMotion.cs` `Cast`
- `client/scripts/World/HullWaterRenderer.cs`, `WakeRenderer.cs`: own instances for the boats

## Work packages

### WP-1 Trips and tests [x]
Files: `Systems/FishingTrips.cs`, `tests/.../Economy/FishingTripTests.cs`
Result: `FishingTrips` + 8 tests. Routes are steered with a fixed bend radius, the boat drifts round while he fishes. 1,714 of 1,726 coast places of a generated map have a route.

### WP-2 Boats, motion and display [x]
Files: `Art/Ships/`, `WorkMotion.cs`, `FishingBoats.cs`, `WorkerFigure.cs`, `BuildingRenderer.cs`, `GameRoot.cs`, `ArtLab.cs`
Result: three boats (`ShipModels.Boats.cs`), `FishingBoats.cs`, trades `Rower` and `Boatman`, lab scene `fishing[:seconds]`. The fixed dugout of the native hut is gone, the canoe replaces it. Smoke and chains scenario tests pass (13 of 13 boats out).

### WP-3 Docs and final checks [~]
Result: 1,825 tests pass.

## Decisions

- 2026-12-30: two thirds with a boat, all three factions with their own boat, rod instead of net (user)
- 2026-12-30: display only, no cycle counter in the state (no save or protocol change)

## Open questions

- none
