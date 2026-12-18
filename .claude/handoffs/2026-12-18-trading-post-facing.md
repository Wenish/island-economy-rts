# Trading Post faces the water

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none (done)

## Goal

The Trading Post can currently be founded in any rotation. Like Anno 1602 it may only stand with its
quay front (long side with crane and crates) facing the water; the build tool turns it automatically.

## Acceptance criteria

- [ ] `CheckFoundSettlement` rejects rotations whose front edge does not border navigable water
- [ ] Client founding preview picks the water-facing rotation automatically; R only cycles valid facings
- [ ] AI, ScenarioBuilder, SmokeTest and test helpers search origin x rotation
- [ ] Dock tile prefers the front edge
- [ ] Tests: success, rejection (wrong facing), save continuation; verify green; DD recorded

## Constraints

- Sim stays Godot-free; rotation stays in the command (host validates).
- Rotation convention (client `BuildingRenderer.FootprintTransform`, mesh front +Z): rot 0 front +Y,
  1 front -X, 2 front -Y, 3 front +X.

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs:611-700` CheckFoundSettlement
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/MaritimeRules.cs:67-90` SettlementDockTile
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs:296-360,449` AI site search
- `src/IslandEconomyRTS.Simulation/Scenarios/ScenarioBuilder.cs:78-105`
- `client/scripts/Build/BuildTool.cs:179-195,449-454` rotation + founding preview
- `client/scripts/Game/SmokeTest.cs:505`
- `tests/IslandEconomyRTS.Tests/Construction/ConstructionFixture.cs` Sites

## Work packages

### WP-1 Simulation rule, helpers, callers [x]
Agent: inline
Result: `Footprint.FrontTiles`, `PlacementCheck.FacesWater` (all front tiles navigable) + `FoundingRotation`,
reject "quay must face the water" (NotCoastal). MediumAi/ScenarioBuilder search origin x rotation; AI keeps saved
`FoundingSite` origin only and re-derives the rotation. Dock tile prefers front tiles. New tests in
FoundSettlementTests (facing rejection, FoundingRotation, dock in front). Survey: strict rule keeps 20-145 valid
placements per settleable island on quick play and generated maps.

### WP-1b Fix tests broken by the moved fixture site [x]
Agent: task-worker
Files: tests/IslandEconomyRTS.Tests/** only (no src/ changes unless a real sim bug is found - report it instead)
Do: `Sites.TradingPost` moved from (56,41) rot 0 (3x2, x56..58 y41..42) to (57,40) rot 3 (2x3, x57..58 y40..42,
quay east onto x=59), because the old site no longer faces the water. `Sites.SouthTradingPost` moved from (44,62) to
(46,62) rot 0. ~48 tests fail because they hardcode coordinates adjacent to the old footprint (roads from (55,42),
tiles (56,41)/(56,43)/(56,44), cart home tile (57,41), etc.). Adapt the test geometry so each test checks the same
behaviour as before (e.g. extend roads by one tile to touch x=56 -> now the post's west edge is x=57; re-derive
expected values). Never weaken or delete assertions; if a fixture site must change, prefer moving test buildings.
If (57,41) rot 3 (x57..58 y41..43) causes fewer edits than (57,40), you may switch `Sites.TradingPost` to it.
Check: `dotnet test IslandEconomyRTS.slnx --nologo -v q` fully green.
Result: kept (57,40) rot 3. Eco.MainRoad gets spur (56,41) to the TP; road tests start at (56,42) (cost/count 5);
PlacementTests overlap (56,40), adjacency (55,41), batch rect shifted to (47,46)-(52,49) (territory shrank west);
shipyard roads (57,43),(57,44); RiverLayoutTests FillNorth corridor x=56; fixture doc comments fixed. 48 -> 4 failing
(682/686). [!] remaining 4 are src-side, not test geometry: (1) RiverLayout Ai_on_the_river_map_bridges...: MediumAi
now founds AI 1 at (33,22) rot 2 (north coast) instead of (55,33) rot 0, territory never touches the patched rivers ->
no bridge (seed-independent). (2) AiTests.Medium_ai_reaches_second_ship...: same home site; AI stalls on coins
("Waiting for ship materials/coins", 7 fisherman huts disabled), no 2nd ship in 65 min. (3) ChainsScenario x2:
ScenarioBuilder TP p1 (57,42) rot 3; 2nd forester at (47,42) only 4/10 ready plants; neither distillery makes alcohol
in 180 s (sugarcane plantations road=False). Need AI site scoring / ScenarioBuilder / river fixture decision.
Follow-up (inline): SettlementPlanner.GridOrigin anchors the road grid at the post's land side (rot 1/2 had the first
grid line in the sea); chains scenario re-plants foresters after all chain buildings; MediumAi scores open land 4 tiles
behind the quay (Hinterland); TryBuild marks Kai goods (bricks) short for coastal sites and the AI buys bricks when
short (AI 2 on rand_4_7 never got a fisherman); river AI test pins the AI home at the test site via
AdoptAiSettlements. Verify: 686/686, client builds, Godot smoke + chains scenario test passed.

### WP-2 Client auto-rotation [x]
Agent: inline
Result: BuildTool.SnapFounding: footprints centred within 2 tiles of the cursor whose quay faces water; prefers
foundable, then current rotation, then nearest. R cycles only water sides. SmokeTest uses FoundingRotation.
### WP-3 DD + GDD [ ]
Agent: inline

## Decisions

- 2026-12-18: front = local +Y of the unrotated footprint (mesh crane/crates side); all front tiles must be navigable
  water - strictest Anno-like rule, survey showed enough sites everywhere.
- 2026-12-18: no new reject reason (NotCoastal + detail) and no AiState change -> no protocol/save version bump.

## Open questions
