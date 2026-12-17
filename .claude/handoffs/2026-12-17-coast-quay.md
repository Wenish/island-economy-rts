# Coast tiles reserved for coastal buildings and quay (DD-015)

Status: done
Created: 2026-12-17 · Updated: 2026-12-17
Next step: none – done. Optional follow-up: MediumAi.OpenLand still counts beach; windowed visual check of quay planks.

## Goal

As in Anno 1602, beach tiles are reserved for the coast: only coastal buildings (Trading Post,
Fisherman's Hut, Small Shipyard) and a new Kai (quay) may go there. Normal buildings and normal roads
are rejected on beach. Coastal buildings need at least one footprint tile directly adjacent to water
(the rest may extend onto beach or inland). The Kai is a road-like walkway placed tile by tile, only on
beach, and counts as road in the network (connection, carts, pedestrians). See DD-015 in
docs/DesignDecisions.md and GDD §9.2/§10.1.

## Acceptance criteria

- [x] Non-coastal buildings rejected if any footprint tile is beach (tile status shown red in preview)
- [x] Normal road rejected on beach; Kai accepted only on beach (own land, territory rules as roads)
- [x] Coastal buildings still need ≥1 tile orthogonally adjacent to water; may cover beach + land
- [x] Kai connects buildings like a road (IsFootprintConnected, carts, pathfinding)
- [x] Kai cost from content data (reference: 15 coins + 2 bricks per tile, Anno 1602); demolish works
- [x] Kai persisted in saves and snapshots/protocol (versions bumped as needed)
- [x] AI (SettlementPlanner/MediumAi) and ScenarioBuilder/ScenarioCatalog still build working settlements:
      routes crossing beach use Kai tiles
- [x] Client: Kai in build menu, preview, own visual distinct from road, minimap ok
- [x] Tests: success, rejection, save continuation; `dotnet test IslandEconomyRTS.slnx` green, client builds,
      Godot smoke test + chains scenario test green

## Constraints

- Simulation stays Godot-free; gameplay mutations only via commands, host validates ownership.
- Content data-driven (Simulation/Content/Data); content hash changes are expected.
- Review save + protocol versions for serialized changes; network change → test both transports.
- Stable iteration, no unseeded RNG.

## Context pointers

- src/IslandEconomyRTS.Simulation/World/TerrainType.cs:23-25 – IsBuildable includes Beach
- src/IslandEconomyRTS.Simulation/World/TileMap.cs:163 – IsCoastal (land orthogonally next to water)
- src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs:182-240 (buildings), ~573-646 (trading post founding), road placement further down
- src/IslandEconomyRTS.Simulation/Commands/RoadCommands.cs – PlaceRoadCommand
- src/IslandEconomyRTS.Simulation/State/BuildingState.cs:135 – RoadState
- src/IslandEconomyRTS.Simulation/Ai/SettlementPlanner.cs, Ai/MediumAi.cs – AI placement/road routing
- src/IslandEconomyRTS.Simulation/Scenarios/ScenarioBuilder.cs, ScenarioCatalog.cs:390-411
- client/scripts/Build/BuildTool.cs, client/scripts/World/RoadRenderer.cs
- Map: src/IslandEconomyRTS.Simulation/Content/Maps/archipelago_01.json (beach bands 1–3 tiles wide)
- tests/IslandEconomyRTS.Tests/Economy/VegetationTests.cs:238 places a road on beach (will need update)

## Work packages

### WP-0 Design [x]
Result:
**Road system map**
- State: `RoadState{Tile,OwnerId,SettlementId}` BuildingState.cs:135; `GameState.Roads` SortedDictionary GameState.cs:32.
- Grid: GridIndex.AddRoad/RemoveRoad :375/:384 (only creator of RoadState); Rebuild :54 fills `_roadOwner[]`; IsFree :87. Networks :262-330; IsConnected/IsFootprintConnected :232-282. None care about kind; neither do EconomyRoadPaths.cs:206, MiningRules.cs:27, FootPaths, CarrierRules, QuarryRules → Kai in State.Roads works as road with no change.
- Placement: CheckRoads/RoadTileStatus PlacementCheck.cs:365-422; CheckRemoveRoads :426; buildings AddBuildingItem :185 / TileStatusForBuilding :316 (coast :215, :239); founding :576 (no change).
- Commands: RoadCommands.cs (PlaceRoadCommand :12, cost Balance.RoadCost :29; RemoveRoadCommand refund :74-76). JSON via CommandSerializer, `$type` "placeRoad".
- Content: balance.json:9 roadCost; Definitions.cs:336; ContentValidator.cs:226.
- Save/snapshot: SaveGameSerializer JSON, strict FormatVersion == 5 at :53; snapshots reuse SerializeStateJson :93. Protocol version 8 (Networking Messages.cs:14); commands as JSON blobs.
- AI: SettlementPlanner.FindSite :120-222 (FootprintFree :459, BFS :486, RoadCost :534, ReconstructRoad :559, coin check :196-215), RoadToBuilding :387, GridRoadTiles :400, BlockSlots :417. MediumAi place :445, FixRoads :571. ScenarioBuilder.Place :135. ScenarioCatalog PlaceGridRoads :404, PickProduction :387.
- Client: BuildTool ToolMode :15-25, road preview :440, DrawRoads :663, SubmitRoads :803. Hud road button :251/:614, tooltip :451. RoadRenderer Rebuild :41. Minimap :129. GameText.TileStatus :57. Palette.Road :32. SimDriver hash :308-309. SmokeTest FindRoad :478. Input build_road project.godot:82.

**Design**
- (a) TileStatusForBuilding gets coastAllowed: Beach && !def.RequiresCoast && !mountainSite → new PlacementTileStatus.BeachReserved (append). Item fails InvalidPlacement, detail "beach is reserved for coastal buildings".
- (b) Already in place (coastal = any valid footprint tile IsCoastal). Tests only.
- (c) `enum RoadKind : byte { Road = 0, Quay = 1 }`; RoadState.Kind default Road. `PlaceRoadCommand(Tiles, RoadKind Kind = RoadKind.Road)`; missing JSON kind → Road. CheckRoads(..., kind). RoadTileStatus order: water → unbuildable → island → building → planned → HasRoad (own any kind = ExistingRoad, foreign = Occupied) → kind/terrain (Road on Beach = BeachReserved; Quay off beach = new QuayNeedsBeach) → territory. Helper PlacementCheck.RoadCost(content, kind) used by check, execute, refund (by road.Kind). GridIndex.AddRoad(..., kind).
- Versions: save 5→6, protocol 8→9; docs/technical/Multiplayer.md:119/:125. Content hash changes.
- Cost: `quayCost` in balance.json (see Decisions).
- AI: planner BFS walks through beach; reconstructed path split by terrain == Beach into Roads and Quays. Unaffordable Kai → continue to next site.

### WP-1 Simulation rules + Kai [x]
Agent: task-worker
Do: RoadKind + RoadState.Kind; BeachReserved + QuayNeedsBeach statuses (appended); TileStatusForBuilding beach rule; RoadTileStatus kind rule; RoadCost(kind) helper; PlaceRoadCommand Kind param (execute pays by kind, AddRoad with kind; remove refunds by road.Kind); `quayCost` in content (BalanceDefinition required, validator CheckCost); save 6, protocol 9, docs version notes. Fix core tests: PlacementTests:44-52 (expect BeachReserved), RoadTerritoryDemolishTests:79-86, VegetationTests:238 (Kind=Quay + funds). New tests: non-coastal building on beach rejected; fisherman on beach (58,46) ok; shipyard on beach+grass ok; fisherman on inner beach (57,34)/(57,52) → NotCoastal; road on beach rejected; Kai on grass rejected; Kai on beach charges quayCost and connects a fisherman; road drag over own Kai → ExistingRoad; Kai removal refund; foreign territory rejected; save round trip keeps Kind; command JSON round trip incl. old JSON without kind; codec/replay with Kai command.
Files: Simulation State/BuildingState.cs, World/PlacementCheck.cs, World/GridIndex.cs, Commands/RoadCommands.cs, Content/Definitions.cs, Content/ContentValidator.cs, Content/Data/balance.json, Save/SaveGameSerializer.cs, Networking Protocol/Messages.cs, docs/technical/Multiplayer.md, tests Construction/*, Economy/VegetationTests.cs, Save/SaveGameTests.cs, Networking/*.
Check: `dotnet test IslandEconomyRTS.slnx --nologo`. AI/scenario failures may remain for WP-2: list them in Result.
Result:
- RoadKind {Road,Quay} + RoadState.Kind; GridIndex.AddRoad(kind); PlacementTileStatus BeachReserved/QuayNeedsBeach appended; TileStatusForBuilding rejects Beach unless def.RequiresCoast (detail "beach is reserved for coastal buildings"); RoadTileStatus kind rule after HasRoad (own Kai/road = ExistingRoad); PlacementCheck.RoadCost(content, kind); CheckRoads(..., kind = Road).
- PlaceRoadCommand(Tiles, Kind = Road): validates Enum.IsDefined, pays by kind, refund by road.Kind. balance.json quayCost 15 coins + 2 bricks (required, validated). Save 5→6, protocol 8→9, Multiplayer.md notes.
- Tests: new Construction/CoastQuayTests.cs (15 cases: beach rejection, fisherman/shipyard coast, inner beach NotCoastal, road/Kai terrain, cost + connection, no bricks, ExistingRoad, removal refund, foreign/unclaimed, save continuation, JSON incl. legacy without kind, unknown kind), Networking/QuayReplayTests.cs (codec + guest-rejected/host Kai replay). Fixed PlacementTests, RoadDrag test, VegetationTests (Kai + bricks), EconomyFixture.RightResidences (56,52)→(56,38) (touched beach).
- Verify: 368/376 pass; client build ok. Remaining 8 failures for WP-2: AiTests.{Medium_ai_plants_fields_and_trees..., Ai_vs_ai_runs_without_exceptions_or_rejected_commands, Medium_ai_reaches_second_ship_colony_and_trade_route, Medium_ai_alone_founds_and_develops_a_producing_settlement_with_settlers (fisherman unconnected)}, ChainsScenarioTests.{Chains_scenario_gives_human_and_ai_every_chain..., Chains_scenario_produces_every_end_good...} + ScenarioTests.Scenario_builds_and_runs_60_seconds(9) ("no site for distillery in Cane Key"), ScenarioTests.Performance_sandbox_places_requested_counts (296 vs 300-310).
- Note: Shipyard{Route,Demolish}Tests still pass (road on (58,44) silently skipped) – WP-2 cleanup as planned.

### WP-2 AI, scenarios, existing tests [x]
Depends on: WP-1
Agent: task-worker
Do: SettlementPlanner FootprintFree :459 false on Beach unless wantCoast; GridRoadTiles :400 skip Beach; SitePlan.Quays; ReconstructRoad split by terrain; RoadToBuilding returns both; cost check :196-215 covers roads + Kais (coins + goods), continue on shortage; overlaps both lists. MediumAi :445 / FixRoads :584 issue road + quay commands. ScenarioBuilder.Place :135 both commands, fund Kai goods (EnsureGood). ScenarioCatalog perf PickProduction :387: fishermen on beach-ring tiles via own pass. Optional MediumAi OpenLand :317/:220 stop counting beach. Clean (58,44) in ShipyardRouteTests:21 / ShipyardDemolishTests:18. Fix AiTests, ChainsScenarioTests, GameModeIntegrationTests, Benchmark expectations.
Files: Ai/SettlementPlanner.cs, Ai/MediumAi.cs, Scenarios/ScenarioBuilder.cs, Scenarios/ScenarioCatalog.cs, tests Ai/AiTests.cs, Scenarios/ChainsScenarioTests.cs, Maritime/Shipyard*Tests.cs.
Check: dotnet test green; new test: AI settlement and chains scenario have no non-coastal building on beach and every beach road is a Quay; benchmark profile still builds its layout.
Result:
- SettlementPlanner: FootprintFree rejects beach unless coastal building; GridRoadTiles skips beach; BFS tracks new beach tiles (`_quays`) → SitePlan.Quays, ReconstructRoad splits by terrain; score += 8/Kai (QuayPenalty); affordability covers roads + Kai coins + Kai goods (with building goods), unaffordable Kai site → continue; `FindSite(..., ignoreQuayCost)` for setup code; RoadToBuilding returns (Roads, Quays). Fallback pass routes over any tile when grid-line routing yields no candidate (Cane Key: TP's only grid exit was beach into foreign territory).
- MediumAi TryBuild/FixRoads issue road + quay commands (FixRoads validates the Kai first). ScenarioBuilder.Place funds and places Kai. Benchmark Pacing places Kai.
- ScenarioCatalog perf: fishermen on road-connected beach ring tiles (BeachFishermanSites); islands per side total/64 (was /70) so 8000 still places 8147 (500→508, 2000→2032).
- Tests: new Ai/CoastLayoutTests.cs (AI 2-player 15 min + chains scenario invariant, planner Kai split/no-bricks, fisherman reconnection via Kai); MineAccessTests adapted to tuple; Shipyard{Route,Demolish}Tests drop beach road (58,44).
- Verify: dotnet test 380/380 green; `dotnet run -c Release --project tools/Benchmark -- --profile` runs. No client files touched (client build not rerun by me).
- Leftover: MediumAi OpenLand still counts beach (optional, untouched).

### WP-3 Client [x]
Depends on: WP-1
Agent: task-worker
Do: BuildTool ToolMode.Quay + SelectQuay(); preview via CheckRoads(kind: Quay), label, submit with Kind. Hud Kai button next to Road (:251) with tooltip, pressed state (:614); optional hotkey build_quay (check conflicts). Building tooltip: coastal "on the coast", others "not on beach". GameText texts for BeachReserved, QuayNeedsBeach. Palette.Quay (timber); RoadRenderer Kai tiles own colour/plank look; Minimap Kai colour; SimDriver hash adds kind; SmokeTest FindRoad still finds a valid path.
Files: client/scripts/Build/BuildTool.cs, UI/Hud.cs, Core/GameText.cs, Core/Palette.cs, World/RoadRenderer.cs, UI/Minimap.cs, Sim/SimDriver.cs, Game/SmokeTest.cs, client/project.godot.
Check: client build, Godot headless build, --smoke-test, --scenario chains --scenario-test.
Result:
- BuildTool: ToolMode.Quay + SelectQuay(); preview/submit share the road path with CurrentRoadKind (CheckRoads kind, PlaceRoadCommand Kind); label "Quay" + hint "Only on beach · connects like a road"; hotkey `build_quay` = K (free; added in project.godot).
- Hud: "Quay" tool button after Road with tooltip, pressed state, help line "K: quay"; building tooltip now "On the coast: must touch water, may cover beach" / "Not on beach (reserved for coastal buildings)".
- GameText: BeachReserved, QuayNeedsBeach texts. Palette.Quay/QuayEdge (timber). RoadRenderer: Kai tiles in second MultiMesh with plank patch mesh (built locally via MeshKit). Minimap: Kai pixel colour. SimDriver hash includes road Kind.
- Files: client/scripts/Build/BuildTool.cs, UI/Hud.cs, Core/GameText.cs, Core/Palette.cs, World/RoadRenderer.cs, UI/Minimap.cs, Sim/SimDriver.cs, client/project.godot. SmokeTest unchanged (FindRoad still finds a valid inland path).
- Verify: client dotnet build ok (0 warnings); Godot headless build ok; --smoke-test PASSED (7 roads). Chains scenario test FAILS as expected until WP-2: "no site for distillery in Cane Key".
- Leftover: no smoke step exercising the Quay tool; not checked visually in a windowed run.

## Decisions

- 2026-12-17: Kai cost = 15 coins + 2 bricks per tile (user, DD-015). AI must skip sites needing a Kai it cannot pay (continue, not break).

- 2026-12-17: DD-015 recorded (user chose: new Kai piece; coastal building needs water contact, may extend inland).
- 2026-12-17: Anno 1602 research: manual p.30 confirms Kontor only on coast; fan wiki confirms Fischerhütte only on coast;
  fan data lists Pier/Kai, shipyards, fisher as water related; Kai usable as road (fan FAQ). Watchtowers only recommended at coast (manual p.58) → not coast-only.

## Open questions


## Final verification (2026-12-17)

- dotnet test 380/380, client build 0 errors, Godot headless build, --smoke-test PASSED, chains --scenario-test PASSED, tools/build/network-smoke.sh PASSED (TCP). Steam transport not checked.
