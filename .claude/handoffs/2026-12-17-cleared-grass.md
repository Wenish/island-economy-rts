# Cleared forest becomes grass (DD-014)

Status: done
Created: 2026-12-17 · Updated: 2026-12-17
Next step: none (done)

## Goal

DD-014 (docs/DesignDecisions.md): a forest-terrain tile without a tree (in `GameState.ClearedForestTiles`, i.e.
cleared by demolish/building/road) behaves and looks like grass: grass ground colour in the 3D terrain and the
minimap, fields may be planted, counts as pasture. Planting a tree there turns it back into forest (already: Plant
removes it from ClearedForestTiles). A felled natural tree that regrows stays forest.

## Acceptance criteria

- [x] Sim: `GridIndex.TerrainAt(idx)` / `TerrainAt(TilePos)` returns Grass for cleared forest, else map terrain; used
      for field planting (PlacementCheck ~532), resource/pasture counting (GridIndex ~136), AI IsPlantable
      (SettlementPlanner ~270). Tests: field on cleared forest ok, pasture counts it, replanted tree → forest again.
- [x] Client: terrain chunks recolour cleared forest tiles to grass when ClearedForestTiles changes (rebuild only the
      affected 32×32 chunks on GridVersion change); minimap pixels likewise; planting a tree restores forest floor.
- [x] dotnet test green, client build, Godot build, smoke, chains scenario test.

## Context pointers

- client/scripts/World/TerrainBuilder.cs:14-62 static chunk build (ChunkSize 32), GameRoot.cs:46-47 creates it once
- client/scripts/World/TerrainHeights.cs:105-121 TileColor (forest floor vs grass), :33-34 heights (keep heights as is)
- client/scripts/UI/Minimap.cs:47-80 terrain image + Bake on GridVersion change
- client/scripts/Sim/SimDriver.cs:53 GridVersion; guests bump it on grid changes; GridFingerprint includes ClearedForestTiles.Count
- `Sim.Grid.IsStandingForest(idx)` = forest terrain && not cleared (client can use `Sim.State.ClearedForestTiles`)

## Work packages

### WP-1 Sim effective terrain [x]
Inline (orchestrator).
Result: GridIndex.TerrainAt(idx|pos) (cleared forest → Grass) used in pasture/resource counting, field planting and
SettlementPlanner.IsPlantable. Test VegetationTests.ClearedForest_BecomesGrass_ForFieldsAndPasture_UntilReplanted. 359 green.

### WP-2 Client ground colour [x]
Agent: task-worker
Files: client/scripts/World/TerrainBuilder.cs, TerrainHeights.cs, GameRoot.cs (only to keep a reference / node),
client/scripts/UI/Minimap.cs, optionally a new client/scripts/World/TerrainRenderer.cs. Do not touch src/ or tests/.
Do: TileColor takes cleared state into account (grass colour incl. the beach blend rule); a terrain node keeps its
chunks and rebuilds the chunks whose cleared tiles changed when GridVersion changes (compare a per-chunk hash/count of
cleared tiles; cheap check); minimap updates changed pixels on bake. Works for guests (driver.Sim may be replaced on
snapshot — always read through the driver).
Check: client build, Godot headless build, smoke test, chains scenario test; if possible a windowed screenshot run
showing a cleared patch next to forest (e.g. extend ScenarioTest only if trivial, otherwise describe a manual check).
Result: TileColor(x, y, clearedForest) colours cleared forest as grass (incl. beach blend). TerrainBuilder now exposes
BuildChunk/BuildSeabed; new World/TerrainRenderer.cs node ("Terrain", created in GameRoot) keeps chunk meshes and on
GridVersion change compares a per-chunk signature (count + order-independent hash of ClearedForestTiles), rebuilding
only changed chunks (reads via driver.Sim, so guests work). Minimap keeps a set of baked cleared tiles and recolours
only diffed pixels on Bake. ScenarioTest PASSED line now also prints cleared forest count + terrain chunk rebuilds.
Verify: client build ok, Godot build ok, smoke PASSED, chains PASSED (cleared forest 101, chunk rebuilds 2).
Manual check: in Quick Play demolish/overbuild a forest tree in own territory -> ground and minimap pixel turn grass;
plant a tree there -> forest floor returns. No windowed screenshot taken. dotnet test not run (src/tests untouched).

## Verification

- 2026-12-17: 359 tests, client + Godot build, smoke PASSED; chains scenario test now clears a natural tree in own territory and checks terrain chunk rebuild + minimap pixel + effective terrain, then replants and checks forest again: PASSED.
