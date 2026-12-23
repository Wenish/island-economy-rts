# Big mountains, mines and quarry built into the rock

Status: active
Created: 2026-12-23 · Updated: 2026-12-23
Next step: WP-5 Four Isles outlines (`archipelago_01.json`)

## Goal

Mountains look like the big Anno 1602 massifs (about 6 tiles high, peaks, ribbed faces), mines and quarries sit in the rock instead of
floating, and mountain outlines offer good sites for them (DD-090).

## Acceptance criteria

- [x] Peaks and steep ribbed faces on the pictures, from all four sides; nothing floats or is buried
- [x] Mine and quarry stand at `LandLevel` in a niche; demolition closes the mountain
- [ ] Site counts of DD-090 on generated maps and Four Isles, start guarantees over many seeds
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test, chains and military scenario tests green
- [ ] Load time of the 1000 x 1000 map not clearly worse

## Constraints

- WP-2 and WP-3 are presentation only. Colours only from `ArtStyle` (DD-088)
- Placement rules (DD-082) and ore reserve rule (DD-056) stay. Tests may get new seeds, never weaker checks
- Generator version `g6`; old saves are rejected with a clear message

## Context pointers

- `client/scripts/World/TerrainHeights.cs`: corners, picking, `FootprintBase` (1x1 rock case = cause of the floating mines)
- `client/scripts/World/Art/TerrainField.cs`: `RockBlocks`, `SetDocks` (pattern for the terrain cut); `Art/ShoreDocks.cs`: `Collect`
- `client/scripts/World/TerrainBuilder.cs`, `TerrainRenderer.cs`: chunk meshes and rebuild (`Around`)
- `client/scripts/World/Art/Buildings/BuildingModels.Farms.cs`: `Quarry`, `IronMine`, `GoldMine`, `Massif`
- `src/IslandEconomyRTS.Simulation/World/IslandPainter.cs`: `AddRidge` x2; `ProceduralIsles.cs`: `Decorate`, `DecorateContinent`, `IslesGuarantees`

## Work packages

### WP-1 Decision and before pictures [x]
Result: DD-090, GDD 0.42. Before pictures taken in the session scratchpad.

### WP-2 Mountain shape (client) [x]
Result: `MountainField` (peaks, ribs, buttresses at the foot), `RockBlocks` removed. Commit 5ee0ef5.

### WP-3 Niche, models, picking, ghost (client) [x]
Result: `FootprintBase` = `LandLevel` on rock, `MountainField.SetSites` cuts niches (`TerrainRenderer.CollectSites`), `BuildTool.SnapToFace`
puts mines and quarries on the nearest valid straight face, ghost visible through the rock. Smoke test `CheckMountainNiches` covers
4 rotations and closing again. Views: `--art-lab=mountain`, `--place=<building>` with `--camera`. Smoke, chains and military green.

### WP-4 Bigger massifs with straight faces, g6 [x]
Result: `MountainOutline` (three sizes, redrawn until the sites of DD-090 fit), `IslandPainter.AddMountain` replaces both `AddRidge`,
start guarantee 3 iron and 2 quarry sites. Large islands: largest mountain 44 to 105 tiles, average 68. AI colonies on 32 random maps
unchanged (54 of 64 with g5 and g6), one AI test got a new seed. Load of the 1000 x 1000 map: terrain 1.77 s to 2.0 s (debug build).

### WP-5 Four Isles outlines [ ]
### WP-6 Smoke test, art guides, matrix, GettingStarted [ ]

## Decisions

- 2026-12-23: DD-090 (user): 6 tiles high, bigger massifs, outlines that suit mines; losing old saves accepted with the plan

## Open questions
