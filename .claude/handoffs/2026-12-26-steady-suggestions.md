# Steady building suggestions of the guide

Status: done
Created: 2026-12-26 · Updated: 2026-12-26
Next step: none

## Goal

New players are confused: after each building the guide marks another site, after half a road another way. A suggestion
has to stay until it is built, and the missing road comes before the next building (DD-132).

## Acceptance criteria

- [x] Forester built: only its road is marked, no second Forester unless the guide asks for one or the player picks it again
- [x] Half a road built from either end: exactly the rest stays marked
- [x] Houses: up to 4 fixed sites, then their road, then the next group
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test green, pictures checked

## Constraints

- The AI must plan as before: only `RoadToBuilding(alongGrid: true)` changes.
- `client/scripts/UI/Guide/*` rules stay free of Godot, the tests link them.

## Context pointers

- `client/scripts/Build/BuildTool.Suggest.cs` – shows the suggestions
- `client/scripts/UI/Guide/GuideSites.cs` – finds sites and roads
- `client/scripts/UI/Hud/HudGuide.cs` – pointer, passes the guide's wish to the tool
- `src/IslandEconomyRTS.Simulation/Ai/SettlementPlanner.cs` – `RoadToBuilding`, `ComputeRoadDistances`

## Work packages

### WP-1 Road search uses started roads [x]
Agent: inline
Check: GuidePlanTests

### WP-2 GuidePlan remembers the suggestion, tool and HUD use it [x]
Agent: inline
Check: GuidePlanTests, GuideCitizensTests, smoke test, `--guide-shots`

## Decisions

- 2026-12-26: The building stays in hand after placing, houses come in groups of 4 with the road after each group (user, DD-132)

## Result

- `RoadToBuilding(alongGrid: true)` goes on from roads the player started, the AI plans as before.
- `client/scripts/UI/Guide/GuidePlan.cs` remembers sites and roads, `BuildTool.Suggest.cs` and `HudGuide.cs` use it.
- Verified 2026-12-26 on Windows: 1706 tests, client build, headless smoke test, guide pictures 08d to 09d. Not played by hand, no multiplayer guest run.
