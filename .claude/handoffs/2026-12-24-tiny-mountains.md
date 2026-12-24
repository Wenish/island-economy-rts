# Tiny mountains: heavy, soft, hand-designed mountain family

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

Mountains look like hand-made miniature mountains (heavy peaks with rounded edges, warm grey planes, light tops, a clear bank of rock at the edge) instead of draped grey
cloth. The style is developed in the art lab first, then every mountain of the game uses it (DD-097).

## Acceptance criteria

- [x] Six variants (small, tall, double, ridge, forest, snowy) read as one family on a comparison sheet from the engine
- [x] All mountains of Four Isles, generated maps and scenarios use the new system, the old code is gone
- [x] Footprints, mine sites, picking, navigation, ore and saves unchanged: no diff under `src/`
- [x] Nothing reaches past the rock tiles, no gaps, nothing floats, mines and quarries open and close on all sides
- [x] `dotnet test IslandEconomyRTS.slnx`, client build, smoke, chains and military scenario green
- [x] lategame benchmark and load of the 1000 x 1000 map not clearly slower
- [x] Art guides, checklist, matrix, GDD and reference pictures updated

## Constraints

- Presentation only. Everything procedural in C#, colours only from `ArtStyle` (DD-088)
- User 2026-12-24: height stays about 6 tiles with one main summit (DD-090). Foot with grass and bushes, no trees, no loose boulders
- Do not touch other buildings, vegetation, water or GUI

## Existing system (analysed)

- One path for all mountains, no prefabs: rock tiles come from the simulation (`MountainOutline`, `IslandPainter`, `tools/MapGen`)
- `client/scripts/World/Art/MountainField.cs`: smooth height function, sites. `TerrainHeights.cs`: corners, picking
- `client/scripts/World/TerrainBuilder.cs`: rock tiles on 8 x 8 points with smooth normals. This is why it looks like cloth
- `client/assets/shaders/terrain.gdshader`: rock paint with fake facets, ore, moss
- Users: `ScatterRenderer.Mountain` (ore stones), `SpringMeshes`, `BuildTool`, `CameraRig`, `PreviewRenderer`, `SmokeTest.CheckMountainNiches`

## Work packages

### WP-1 Record and baseline [x]
Result: DD-097. Before pictures and `bench-before.json` in the session scratchpad.

### WP-2 Experiment behind `--mountains=new` [x]
Result: treatment A (straight ridges) looked like tents, B (crooked ridges, grassy foot) too pointy, C (flared feet, crack noise) like marble.
Grass slope around the rock: unclear where a mountain starts.

### WP-3 Refine and approve the style [x]
Result: broad templates, bank of rock on the tile outline, ledges with grass and bushes, all bodies rounded (`Soften`). Checked from four sides and
at zoom 8 to 85.

### WP-4 Niches, springs, picking, ore, reefs [x]
Result: niches on all sides, neighbouring sites share one opening, placement preview, waterfalls, ore and reefs checked in pictures.

### WP-5 Migration: old code removed, all maps checked, smoke test extended [x]
Result: `MountainField` only keeps groups, sites and heights, `MountainModel` builds the mountains, the option `--mountains` is gone. The smoke test checks
Four Isles and two generated maps (nothing over the tiles, no holes, summit can be clicked). Run by hand on five more, and on the 1000 x 1000 map.
Late game benchmark, old and new alternately, two runs each: no slowdown (mountain view 189 -> 210 FPS on average). Loading the 1000 x 1000 map takes 0.3 to 0.7 s longer
(about 4.6 -> 5.1 s), because the shapes are built once.

### WP-6 Docs, matrix, reference pictures [x]
Result: art direction, production guide, technical guide, checklist, matrix, GDD; references 03, 05, 07, 13 renewed, 14 and 15 new.

### WP-7 Mines and quarries shape the mountain, fewer boulders at the coast [x]
Result (user feedback after WP-6: gaps and clipping behind mines and quarries, too many boulders): sites are part of the rock outline instead of niches cut into finished
bodies with a rock face behind. Bushes, ore and territory lines follow the new shape (`MountainField.Version`), the smoke test checks it. Coast boulders thinned.
Tests, smoke (also on the 1000 x 1000 map), chains and military green. References 03, 05, 06, 07, 11, 13, 15 renewed.

## Decisions

- 2026-12-24: DD-097 (user): miniature look, height of DD-090 stays, grass and bushes without trees and boulders
- 2026-12-24: DD-097 made more precise (user, after the first pictures): not pointy or sharp but heavy, massive and cosy like the rest of the game, and it must be
  clear where a mountain starts, so places for mountain buildings can be read

## Open questions

- none
