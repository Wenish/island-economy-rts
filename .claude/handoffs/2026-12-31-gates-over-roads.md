# Gates over roads, city gate 3×2 (DD-161)

Status: done
Created: 2026-12-31 · Updated: 2026-12-31
Next step: none

## Goal

Gates can stand on own roads and roads can be drawn through own gates, so carts, carriers and field workers of a walled town
pass them like own and allied units already do. The city gate becomes 3 wide × 2 deep with the road exactly in the middle.

## Acceptance criteria

- [x] Every gate can be placed on an own road (dirt, paved, plaza, quay); the road stays below it, also after the gate is gone
- [x] Carts, carriers, foresters, hunters and masons go through open own gates; a closed gate cuts the road for them
- [x] Own and allied units pass, enemies do not
- [x] City gate 3×2: only the middle column is a passage, new model joins walls on every side
- [x] Format 22 saves with a 2×2 city gate migrate to four 1×1 gates (only with a content mismatch allowed; the game rejects old saves by content hash)
- [x] Tests green, client builds, smoke test green, pictures checked

## Constraints

- User decisions: closed gate also blocks carts and workers; city gate 3×2, model reworked completely
- Costs and hit points unchanged. DD-088 style, colours only from `ArtStyle`
- Road and gate share the tile (`State.Roads` + building), no new saved field

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/GridIndex.cs` `PassageGate`, `IsClosedGate`, `BlocksWalker` – the shared rules
- `src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs`, `Systems/EconomyRoadPaths.cs`, `World/LandNavigation.cs`
- `client/scripts/World/Art/Buildings/BuildingModels.Military.cs` – models; `client/scripts/Game/ArtLab.cs` – scenes

## Work packages

### WP-1 Rules, placement, networks, walkers, tests [x]
Agent: inline · Check: `GateRoadTests`

### WP-2 City gate 3×2 in the data, save format 23 [x]
Agent: inline · Check: `GateRoadTests` (migration)
Result: 1930 tests green, client builds.

### WP-3 Client: model, build tool, doorstep, shore, art lab [x]
Agent: inline · Check: smoke test, scenario tests, pictures
Result: 1930 tests, client build, smoke test, chains and military scenario green. Pictures: sheet, walls, harbour, and carts driving
through all three gates in the running chains scenario. Network smoke green. Not run: benchmark, playing by hand; hunters share the walking rule but have no gate test of their own.

### WP-4 Docs: DD-161, GDD, specs, feature matrix [x]
Agent: inline

## Decisions

- 2026-12-31: old 2×2 city gates become four 1×1 gates on load — a 3×2 gate would overlap the walls beside it

## Open questions

- none
