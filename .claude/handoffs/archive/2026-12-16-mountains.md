# Mountain mining and exploration
Status: done
Created: 2026-12-16 · Updated: 2026-12-16
Next step: No outstanding implementation steps.
## Goal
DD-006. Larger mountain ranges. Quarry requires a mountain face, iron mine an actual iron-bearing mountain face. Worker walks to rock, extracts and returns. Sailing to an island reveals deposits and farming fertility to that player.
## Acceptance criteria
- [x] Tested positive and rejected placements, worker cycle, independent surveys and persistence, UI and smoke.
## Constraints
Original game. No direct UI mutations. No commits by agents, report results to parent for handoff. Coordinate directly with others.
## Context pointers
src/IslandEconomyRTS.Simulation, client/scripts, tools/MapGen
## Work packages
### WP-1 Mountains [x]
Worker map. Own Simulation/World/{TileMap,MapDefinition,ProceduralMaps,TerrainType}.cs, Simulation/Content/Maps, tools/MapGen, tests/World/MapTests.cs. Generate larger contiguous mountains with both iron and noniron mountains, reachable from starts. Preserve test sites wherever practical. Provide TileMap.HasIron(TilePos) and TileMap.IronDeposits(string islandId) returning IReadOnlyList<TilePos> of representative coordinates, one per ore mountain. Rock terrain stays rock. Check generator reproducibility and map tests. Coordinate with mining and ui.
Result: Generated connected rock ranges with validated ore markers. MapGen output matched embedded map byte for byte. All 296 tests and client build passed in integration.
### WP-2 Mining [x]
Worker mining. Own World/{PlacementCheck,GridIndex}.cs, Systems/EconomyProduction.cs, new Systems/MiningRules.cs, Ai/SettlementPlanner.cs, Content/Data/buildings.json, Content/{Definitions,ContentValidator}.cs, tests/Content and new mining tests. Place 2×2 entrance against orthogonally adjacent mountain (iron requires HasIron). Worker round trip drives extraction using existing production ticks (no new persistent fields). Expose deterministic worker travel and target to UI. No disclosure before ExplorationRules.IsExplored(GameSimulation sim,int playerId,string islandId), in Systems namespace implemented by parent. Gate fertility too. Check test rejection, success and continuation. Coordinate directly.
Result: Adjacent rock and survey rules, AI planning and production-driven worker trips. 298 tests green including mining save and placement checks.
### WP-3 UI [x]
Worker ui. Own client only. Substantial mountains, visible animated walking mining NPC linked to production, survey status and fertility on island inspection and planting, reveal ore on surveyed mountains only. Use Systems.ExplorationRules.IsExplored(GameSimulation sim,int playerId,string islandId), ExplorationRules.SurveyRadius (int). Coordinate with mining and map. Check Godot build and smoke.
Result: Raised terrain, height-aware mountain inspection, ore veins, map and fertility hints, worker animations and tunnel. Godot editor and Quick Play passed with worker and picking checks.
### WP-4 Exploration and integration [x]
Parent. Ship proximity survey per player + owned settlements, save/protocol, AI, integration, docs. Run full checks.
Result: Ship movement triggers surveys within 8 tiles. Save format 2 and protocol 4 retain individual discovery ticks. Both transport tests and the two-process TCP smoke test passed. Updated the play guide and save/protocol documentation. AI scouts unknown islands.
## Decisions
DD-006. Automatic survey on approach.
## Open questions
Windowed visuals and live Steam remain unverified.
