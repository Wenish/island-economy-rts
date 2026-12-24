# Tiny mountains: faceted, hand-designed mountain family

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-2, build the new mountains beside the old ones behind `--mountains=new`

## Goal

Mountains look like hand-made miniature mountains (angular peaks, ridges, warm grey faces, light tops, grassy foot) instead of draped grey
cloth. The style is developed in the art lab first, then every mountain of the game uses it (DD-097).

## Acceptance criteria

- [ ] Six variants (small, tall, double, ridge, forest, snowy) read as one family on a comparison sheet from the engine
- [ ] All mountains of Four Isles, generated maps and scenarios use the new system, the old code is gone
- [ ] Footprints, mine sites, picking, navigation, ore and saves unchanged: no diff under `src/`
- [ ] Nothing reaches past the rock tiles, no gaps, nothing floats, mines and quarries open and close on all sides
- [ ] `dotnet test IslandEconomyRTS.slnx`, client build, smoke, chains and military scenario green
- [ ] lategame benchmark and load of the 1000 x 1000 map not clearly slower
- [ ] Art guides, checklist, matrix, GDD and reference pictures updated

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

### WP-2 Experiment behind `--mountains=new` [ ]
Files: `Art/MountainShapes.cs`, `Art/MountainMeshes.cs`, `Art/MountainField.cs`, `mountain.gdshader`, `ArtLab.cs`
Do: templates, composer, meshes, material, grass foot; lab views `peaks` and `range`; compare at least three treatments
Check: pictures next to the concept art
Result:

### WP-3 Refine and approve the style [ ]
Check: zoom 10, 26, 50, 85 from four sides, comparison sheet
Result:

### WP-4 Niches, springs, picking, ore, reefs [ ]
Check: `--art-lab=mountain`, `--place=`
Result:

### WP-5 Migration: old code removed, all maps checked, smoke test extended [ ]
Result:

### WP-6 Docs, matrix, reference pictures [ ]
Result:

## Decisions

- 2026-12-24: DD-097 (user): faceted miniature look, height of DD-090 stays, grassy foot without trees and boulders

## Open questions

- none
