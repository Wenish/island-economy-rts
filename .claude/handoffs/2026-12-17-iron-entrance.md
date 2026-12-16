# Iron mine inside mountain
Status: active
Created: 2026-12-17 · Updated: 2026-12-17
Next step: Integrate portal placement and cart access.
## Goal
DD-007. The iron mine must occupy surveyed iron rock itself, and ore collection must use a road directly at the portal. Quarry unchanged.
## Acceptance criteria
- [ ] Placement on rock only, correct portal road, cart pickup and recovery tested, preview, visual and smoke verified.
## Constraints
Original models, deterministic. No worker commits, report to parent. One rock tile 1×1 on the edge, entrance points to road tile. Use MiningRules.Entrance(TilePos origin, int rotation) returning TilePos, rotation 0 east, 1 south, 2 west, 3 north. Existing Rotation persists. No other building may build on rock. Mine may be built before road. Require own territory at mine and entrance, reject obstructed entrance.
## Context pointers
src/IslandEconomyRTS.Simulation, client/scripts. DD-006 already has iron map and worker.
## Work packages
### WP-1 Placement [ ]
Worker land. Own Systems/MiningRules.cs, World/PlacementCheck.cs, Content/Data/buildings.json, Content/ContentValidator.cs, tests/Economy/MiningTests.cs and tests/Content/ProductionChainTests.cs. Implement 1×1, entry API, worker walks between mouth and rock, placement and tests. Use sim.Grid.IsMineConnected(origin, rotation, playerId) from parent for preview. Keep FindTarget returned rock. Confirm with ui. Adapt old tests, add rock rejection. Parent handles AI and direct cart tests.
### WP-2 Client [ ]
Worker ui. Own client only. Build preview and picking on actual rock slopes. Show exact required road tile, visible tunnel, worker. Prefer easy auto choice of valid facing on first hover, allow R to select alternate sides. Ensure click selects placed mine on rock, and build hints. Headless checks.
### WP-3 Logistics and integration [ ]
Parent handles GridIndex, EconomyRoadPaths, AI planner, road/cart integration tests, docs, verification.
## Decisions
DD-007
## Open questions
Confirm road disconnection behavior.
