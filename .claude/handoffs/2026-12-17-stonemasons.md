# Quarry work sites and travelling stonemasons
Status: done
Created: 2026-12-17 · Updated: 2026-12-17
Next step: none. Steam transport not checked live.
## Goal
DD-008. Place a quarry on one rock tile at the mountain edge. Two nearby workshops may each send one worker to mine and bring stone back for bricks. No independent quarry production or stone carts.
## Acceptance criteria
- [x] Quarry rock placement, route, two-slot capacity, release, save and cart pickup tests. UI, smoke, AI.
## Constraints
Use normal commands, stable tick logic. No worker commits, report to parent. Quarry occupies one rock tile, any mountain, use MiningRules.Entrance(origin,rotation) for a reserved open pedestrian entrance. No road needed at quarry. Iron unaffected. Parent supplies BuildingDefinition.QuarrySlots (2 quarry, else 0), QuarryRange (7 stonemason, else 0), both int. Neither has Mining. Stonemason has road requirement and 20s recipe producing one bricks with no inputs. Quarry no recipe. Parent updates save/protocol versions.
## Context pointers
src/IslandEconomyRTS.Simulation, client/scripts
## Work packages
### WP-1 Workers [x]
Worker land owns new Systems/QuarryRules.cs, Systems/EconomyProduction.cs, State/BuildingState.cs, tests/Economy/QuarryTests.cs. Authoritative path search over walkable free land/roads inside same settlement from workshop perimeter to quarry entrance (at most 7 steps from workshop, no crossing buildings). Persist assigned quarry id and trip as needed; manage two slots, release, deterministic reassignment and no output until return. Avoid starvation, huge per-tick scans. API QuarryRules.GetWorker(sim, workshop) returns MiningWorker? with quarry tile target, QuarryRules.Occupancy(sim, quarry) int. Provide planner/preview API for reachable quarry from proposed workshop; agree with parent+ui. Test two workers, third waits, release, unreachable and save. 
### WP-2 UI [x]
Worker ui owns client only. Quarry on rock 1×1, auto-facing rotatable walking entrance, terrain selection, model. Show slots and range/availability in UI, animated stonemasons walk from workshops, extract, carry load back. Distinguish two workers. Verify headless build/smoke. Coordinate API directly with land.
### WP-3 Integration [x]
Parent content, placement, MiningRules, AI, legacy tests, save and protocol, docs, verify.
## Decisions
DD-008. One worker per workshop, 7 tile walking distance, processing on return.
## Open questions
Check AI expansion with new chain.

## Result
Codex implemented WP-1 to WP-3 but stopped before tests and commit. Claude added tests/Economy/QuarryTests.cs (two slots, third waits, disable release, returning load, range and blocked route, save continuation, rock without road), updated save/protocol docs. dotnet test 307 green, client build, Godot build, smoke test and TCP network smoke passed. Steam not checked.
