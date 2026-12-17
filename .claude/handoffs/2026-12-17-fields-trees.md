# Planted fields and regrowing trees (DD-011)

Status: done
Created: 2026-12-17 · Updated: 2026-12-17
Next step: none (done)

## Goal

Implement DD-011 (docs/DesignDecisions.md): like Anno 1602, the forester's worker walks to a grown tree in
range, fells it and carries wood back; every tree tile (natural or planted) then regrows by itself. The player
can plant trees on free tiles for coins. Crop farms (grain farm, sugarcane plantation; future crops data-driven)
need player-placed fields of their crop in range; the farmer walks to a ripe field, harvests, carries goods
back, the field regrows. Sheep/cattle farms keep grazing free grass. Generated maps start without fields;
scenarios may pre-place fields.

## Acceptance criteria

- [ ] Sim: tile vegetation state (tree / crop field with crop id + growth progress) is part of GameState,
      saved, in snapshots/protocol; versions bumped.
- [ ] Commands `PlantTree` and `PlaceField` (crop) with host validation: own territory, free buildable tile,
      fertility for the crop, coins; demolish/clear of a field or tree. Tests: success, rejection, save continuation.
- [ ] Forester: worker walks (FootPaths, diagonal per DD-010) to a grown tree in radius, fells it (wood +1 when
      back), tile becomes stump/sapling and regrows over time. No grown tree → building idles with a clear status.
- [ ] Grain farm / sugarcane plantation: farmer walks to a ripe field of the matching crop in radius, harvests,
      returns; field regrows. Fields no longer = free grass. Sheep/cattle unchanged.
- [ ] Building on trees/fields clears them (trees no longer permanently gone only via construction).
- [ ] Balance values (plant cost, growth seconds, harvest seconds) in Content/Data, validated, content hash updated.
- [ ] AI places fields (and trees if forest runs low) so medium AI still builds working chains.
- [ ] Chains scenario pre-places fields for player and AI; scenario tests (sim + client) still pass.
- [ ] Client: build menu entries "Tree" and per-crop "Field" (drag/paint over tiles like roads), visuals for
      tree growth stages and field growth stages, walking forester/farmer figures, building panel status.
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test + chains scenario test pass.

## Constraints

- Simulation pure C#, no Godot; deterministic, stable iteration, no wall clock (CLAUDE.md).
- UI only submits commands; AI uses the same commands.
- Review save + protocol versions for every serialized change; network change through both transports.
- GDD §8.1, §8.18, §10.1 (DD-011); DD-009 carriers, DD-010 diagonal walking, DD-008 stonemason walker model.
- Values are provisional balance proposals (user accepted defaults): tree plant ~5 coins, field ~5 coins
  (Anno 1602 research docs/research/Anno1602.md:57).

## Technical design (binding for all WPs)

- **State**: `GameState.Vegetation : SortedDictionary<int, VegetationState>` keyed by tile index (like Roads).
  `VegetationState { Tile, Kind (Tree|Field), Crop (string?, field only), OwnerId (int?, null for natural), ReadyTick (long) }`.
  Growth is implicit: mature when `Tick >= ReadyTick`; no per-tick updates, no Grid.Version churn from growing.
  Natural forest terrain without an entry = grown tree (keeps saves/snapshots small). `ClearedForestTiles`
  stays for forest tiles cleared by construction. Felling a natural tree adds a Tree entry with a future ReadyTick.
  Planting a tree on a cleared forest tile removes it from ClearedForestTiles and adds an entry.
- **GridIndex**: vegetation cache rebuilt in Rebuild(); helpers `HasGrownTree(idx, tick)`, `TreeAt`, `FieldAt(idx)`,
  `IsRipeField(idx, crop, tick)`; Add/Remove call `Changed()` only on plant/fell/harvest/clear (not on growth).
  AddBuilding/AddRoad clear any vegetation on their tiles. Vegetation tiles are walkable and count as "free" for
  buildings/roads (placing over them clears them), but not free for pasture counting (fields/planted trees take grass).
- **Content**: `crops.json` (id, name, fertility, resource, growthSeconds, plantCost{coins}); balance
  `treePlantCost`, `treeGrowthSeconds`. Building `harvest: { target: "tree"|"field", crop?: string, radius, workSeconds }`
  replaces `naturalResource` on forester, grain_farm, sugarcane_plantation. Validator: harvest xor naturalResource,
  crop exists, crop fertility == building requiredFertility, cycleSeconds sufficient. Provisional values:
  tree 5 coins / 240 s growth; grain field 5 coins / 200 s; sugarcane field 5 coins / 600 s; workSeconds 3–5.
- **Commands**: `[GameCommand("plant")] PlantCommand(IReadOnlyList<TilePos> Tiles, string? Crop)` (Crop null = tree),
  `[GameCommand("clearVegetation")] ClearVegetationCommand(Tiles)` for own planted trees/fields (no refund).
  Validation via `PlacementCheck.CheckPlanting` modelled on CheckRoads (per-tile status, partial success, cost):
  own territory, buildable land, no building/road/vegetation, not a standing natural tree; fields need grass/beach?
  (grass only) + explored island fertility. New PlacementTileStatus / CommandRejectReason values appended only.
- **Workers**: `HarvestRules` modelled on QuarryRules + the QuarryRange branch in ProductionSystem: one worker per
  building, Dijkstra via FootPaths to nearest mature target in `harvest.radius` (per-tile reservation so two workers
  never target the same tile), trip inside the recipe cycle (cycle = max(recipe, walk+work+walk)); on starting work
  the target tile is felled/harvested (ReadyTick = now + growth); output credited only on completed return.
  No target → status MissingResource (panel: "No grown trees in range" / "No ripe fields in range").
  `HarvestRules.GetWorker(sim, b)` returns a render pose like QuarryRules.GetWorker.
- **Versions**: save format 4→5, ProtocolVersion 7→8, update docs/technical/Multiplayer.md version history.

## Context pointers

From WP-0 (S=src/IslandEconomyRTS.Simulation, T=tests/IslandEconomyRTS.Tests, C=client/scripts):
- S/World/GridIndex.cs:19-57 caches+Rebuild, :85-160 forest/resource counting, :309-362 AddBuilding/AddRoad/ClearForest/Changed
- S/Systems/EconomyProduction.cs:36-56 efficiency/fertility, :87-168 quarry walker branch + Advance (template), :171-185 Evaluate
- S/Systems/QuarryRules.cs (template), S/Systems/FootPaths.cs:88-135 Search
- S/World/PlacementCheck.cs:12-33 tile status, :229-267 fertility/natural resource, :346-404 CheckRoads (template)
- S/Commands/RoadCommands.cs (command template, auto-registered by [GameCommand]); S/Commands/CommandResult.cs reasons (append only)
- S/Save/SaveGameSerializer.cs:53 format version; src/IslandEconomyRTS.Networking/Protocol/Messages.cs:14 protocol version
- S/Content/Definitions.cs:134-196, :292-329; S/Content/ContentValidator.cs:97-123; S/Content/ContentLoader.cs:86-117
- S/Ai/MediumAi.cs:14-35 ids, :413-533 TryBuild/NextHomeBuilding/BuildColony; S/Ai/SettlementPlanner.cs:113-218 FindSite (requires usable NaturalResource > 0)
- S/Scenarios/ScenarioBuilder.cs:124-204, S/Scenarios/ScenarioCatalog.cs:235-298 (grain farms :259, plantation :293)
- C/World/NatureRenderer.cs (trees, rebuild key), C/World/RoadRenderer.cs (overlay template), C/World/BuildingRenderer.cs:86-121,228 walkers
- C/Build/BuildTool.cs:16-26,382-439,603-626,707-741; C/UI/Hud.cs:245-248,360; C/UI/Panels/BuildingPanel.cs:172-210; C/Core/GameText.cs:136-144
- C/Sim/SimDriver.cs:293-315 GridFingerprint (must include vegetation)
- Tests to adapt: T/Economy/ResourceLandTests.cs:13, T/Construction/PlacementTests.cs:135-155, T/Economy/ProductionLogisticsTests.cs:30-216 (forester timing), T/Economy/EconomyIntegrationTests.cs:40, T/Content/ProductionChainTests.cs, T/World/MapTests.cs:157, T/Ai/AiTests.cs:45, T/Scenarios/*; T/Economy/QuarryTests.cs = walker test template

## Work packages

### WP-0 Explore [x]
Result: see Context pointers.

### WP-1 Sim: vegetation state, content, planting commands [x]
Agent: task-worker
Files: S/State/*, S/World/GridIndex.cs, S/World/PlacementCheck.cs, S/Commands/ (new PlantCommands.cs), S/Commands/CommandResult.cs,
S/Content/{Definitions,ContentLoader,ContentValidator}.cs, S/Content/Data/{crops.json(new),balance.json}, S/Save/SaveGameSerializer.cs,
Networking Messages.cs, docs/technical/Multiplayer.md, tests (new T/Economy/VegetationTests.cs, content tests).
Do: everything under State/GridIndex/Content/Commands/Versions of the Technical design. Do NOT yet change forester/farm
production (keep naturalResource on them for now; harvest definitions may be added but unused) — WP-2 does that.
Check: tests for plant success (tree, field), rejections (foreign territory, no fertility, occupied, no coins, field on forest),
building/road clears vegetation, clearVegetation, save round-trip; `dotnet test IslandEconomyRTS.slnx` green.
Result: State/VegetationState.cs (new: `VegetationKind {Tree,Field}`, `VegetationState.IsReady(tick)`), `GameState.Vegetation`.
GridIndex: `VegetationAt(idx|pos)`, `TreeAt(idx)`, `FieldAt(idx|pos)`, `HasTree(idx)`, `HasGrownTree(idx,tick)`, `IsRipeField(idx,crop,tick)`,
`Plant(tile,crop?,owner?,readyTick)`, `ResetGrowth(idx,readyTick)` (fell/harvest; adds ownerless entry for natural forest), `RemoveVegetation(idx)`;
vegetation ops only bump `Version` (no network/logistics resync). Building/road clear vegetation. IsFree/pasture counting unchanged (WP-2).
PlacementCheck: `CheckPlanting(sim,p,tiles,crop?,preview)`, `CheckClearVegetation`, `PlantCost(content,crop?)`; tile statuses appended
`OccupiedByVegetation, UnsuitableTerrain, NoVegetation`; no new reject reasons. Commands/PlantCommands.cs: `PlantCommand(Tiles, Crop?)` "plant",
`ClearVegetationCommand(Tiles)` "clearVegetation". Content: crops.json, `CropDefinition`, `db.Crops/FindCrop`, `HarvestDefinition {Target, Crop?, Radius,
WorkSeconds}` + `BuildingDefinition.Harvest` (validated, unused; buildings.json untouched), balance `treePlantCost`/`treeGrowthSeconds`.
Save format 5, protocol 8, Multiplayer.md updated. Tests: T/Economy/VegetationTests.cs (13). `dotnet test IslandEconomyRTS.slnx`: 343 passed; client build OK.
Leftover for WP-2: validator rejects harvest+naturalResource together, so swap them in buildings.json in one step.

### WP-2 Sim: forester and farmer walk, fell/harvest, regrow [x]
Depends on: WP-1
Agent: task-worker
Files: S/Systems/HarvestRules.cs (new), S/Systems/EconomyProduction.cs, S/State/BuildingState.cs, buildings.json (harvest replaces
naturalResource on forester/grain_farm/sugarcane_plantation), natural_resources.json (drop "field"), S/World/PlacementCheck.cs
(preview counts harvest targets), ContentValidator, tests (T/Economy/HarvestTests.cs new; adapt existing forester/farm tests and fixtures).
Do: Workers section of the Technical design. Pasture counting excludes vegetation tiles. Demolish drops the worker.
Check: tests forester fells nearest grown tree → wood on return, tile regrows after growth; farmer only harvests ripe fields of
its crop; no target → MissingResource; two foresters never share a tree; save during trip continues identically; diagonal walk.
Scenario/AI tests may fail here only if they need fields — then mark them as expected for WP-3 and list them (do not delete).
Result: S/Systems/HarvestRules.cs (new): `InArea`, `IsPlant`, `IsReady`, `CountTargets(sim,player,def,origin,rot,readyOnly)`, `FindPath(sim,b,reserved?)`,
`WalkTicks`, `WorkTicks`, `CycleTicks`, `IsLoaded`, `GetWorker(sim,b) -> MiningWorker?` (Target, Extracting=working, Returning; null at home).
Trip in ProductionTicks: walk out W → fell/harvest at W (Grid.ResetGrowth) → work K → return → rest until cycle end (max(recipe, 2W+K)); output at cycle end.
State: `BuildingState.HarvestPath` (target = path[^1]). ProductionSystem: per-tick tile reservation, retry once/s, MissingResource without target.
buildings.json: forester/grain_farm/sugarcane_plantation use `harvest` (radius 4/2/3, work 4/3/4 s), "field" natural resource dropped. Placement never
rejects harvest buildings; preview `HarvestTiles`/`HarvestReadyTiles` (-1 otherwise). Pasture skips vegetation tiles. Test helper `Eco.PlantRipe(sim, building)`.
Tests: T/Economy/HarvestTests.cs (9) + adapted Content/Map/Placement/ResourceLand/ProductionChain/Vegetation tests. `dotnet test`: 338 passed, 5 failed (WP-3);
client build OK (no client change needed). Left failing for WP-3 (planner/scenario use forester/farm NaturalResource, now null, so foresters land
without trees and plantations block distillery sites): ChainsScenarioTests (both), ScenarioTests.Scenario_builds_and_runs_60_seconds(9),
AiTests.Medium_ai_alone_founds_and_develops_a_producing_settlement_with_settlers, AiTests.Medium_ai_reaches_second_ship_colony_and_trade_route.

### WP-3 AI and scenarios [x]
Depends on: WP-2
Agent: task-worker
Files: S/Ai/MediumAi.cs, S/Ai/SettlementPlanner.cs, S/Scenarios/*, T/Ai/*, T/Scenarios/*
Do: planner scores crop farms by plantable fertile tiles in radius; after a farm the AI submits PlantCommand for enough fields
(≈ growth/cycle, capped by money); AI plants trees around foresters when grown trees are too few. Chains scenario (and
other scenarios with farms/foresters) pre-place fields via PlantCommand with ReadyTick mature (scenario may set state directly
before tick 0 or run plant then fast-forward). Generated maps get no fields.
Check: all T/Ai and T/Scenarios tests green, chains scenario still produces every end good.
Result: SettlementPlanner: `WantedPlants(sim,def)` = ceil(growth/cycle)+2 (tree 10, grain 12, sugarcane 16), `HarvestSupply` (trees in range /
fields + plantable tiles), `IsPlantable`, `PlantTiles(s,b,count)` (nearest, off grid lines first, deterministic); FindSite scores harvest buildings
by supply (crop farms skipped at 0); FootprintFree never builds over planted vegetation (OwnerId != null). MediumAi.TendPlants (home + colony):
PlantCommand for missing trees/fields per harvest building, capped by (treasury - reserveCoins)/plantCost. ScenarioBuilder.PlantAround (PlantCommand,
then ResetGrowth to current tick = documented scenario shortcut); used for foresters (BuildEconomy), grain farms (Chains), plantation (SugarColony);
perf scenario forester check via HarvestRules.CountTargets. The distillery "no site" failure went away with harvest-aware plantation siting.
Tests: AiTests.Medium_ai_plants_fields_and_trees_for_its_harvest_buildings_within_its_coins (new), ChainsScenarioTests asserts ripe pre-placed fields.
`dotnet test IslandEconomyRTS.slnx`: 353 passed, 0 failed. No client change.

### WP-4 Client [x]
Depends on: WP-2 (can run parallel to WP-3; does not touch Simulation)
Agent: task-worker
Files: C/Build/BuildTool.cs, C/UI/Hud.cs, C/World/NatureRenderer.cs, C/World/FieldRenderer.cs (new), C/World/BuildingRenderer.cs,
C/UI/Panels/BuildingPanel.cs, C/Core/GameText.cs, C/Sim/SimDriver.cs, C/Game/ScenarioTest.cs (forester/farmer walker checks)
Do: build bar "Tree" tool and one "Field: <crop>" tool per crop (rectangle drag like residences, cost preview, tile colours,
fertility hint); remove/clear mode for planted vegetation; trees render with growth stages (sapling→grown by ReadyTick),
planted trees on grass too; fields render as tilled tiles with crop height by growth; forester/farmer walker figures; panel
status texts; GridFingerprint includes vegetation (count + hash of ReadyTicks). Growth visuals update over time without
needing Grid.Version (e.g. rebuild every ~2 s or when a stage bucket changes).
Check: client build, Godot headless build, smoke test, chains scenario test PASSED.
Result: BuildTool: `ToolMode.Plant` (appended) + `PlantCrop`/`SelectPlant(crop?)`, rectangle drag (RectangleFill 1×1) with CheckPlanting
colours/cost/growth time/fertility+survey hint → `PlantCommand`; Demolish on own vegetation switches to rectangle clear (CheckClearVegetation →
`ClearVegetationCommand`); harvest buildings preview tint plants in range + "Trees in range: N (M grown)" / "Grain fields: N (M ripe)".
Hud: "Tree" + one "Field: <resource>" button per crop from content, harvest tooltip line. BuildingPanel: harvest counts, worker activity,
"No grown trees/ripe fields in range" status. GameText: 3 new tile statuses. NatureRenderer: natural forest + tree entries scaled by growth
(10 stages, sapling tint), rebuild on GridVersion or stage change checked every 2 s game time; new World/FieldRenderer.cs (child of Nature):
tilled soil + 3×3 crop tufts, height/colour by ripeness, per-crop colour map with fallback. BuildingRenderer: forester (green)/farmer (straw)
walker via HarvestRules.GetWorker. SimDriver.GridFingerprint hashes vegetation. ScenarioTest: hard check harvester figure seen, 5th shot "forester".
Verify: client build OK, Godot headless build OK, smoke PASSED, chains scenario PASSED (headless + windowed, 5 screenshots: fields and saplings look right).

### WP-5 Final verify, docs, close [x]
Inline: full verify, GettingStarted/README mention of tree/field tools if there is a controls list, handoff done.
Result: 353 tests, client + Godot build, smoke, chains scenario test (harvester visible) and TCP network smoke PASSED. Steam transport not checked. GettingStarted: new 'Trees and fields' section. Leftover: SmokeTest has no planting step; balance values provisional.

## Decisions

- 2026-12-17: Sheep/cattle stay on free grass; only the player plants trees; harvest by a walking worker;
  only scenarios pre-place fields — user answers, recorded as DD-011.

## Open questions

- none yet
