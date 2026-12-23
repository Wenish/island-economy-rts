# Steep coast: the island stands clearly above the sea

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none

## Goal

The shore must read like Anno 1602: the sea lies visibly lower than the island and a distinct, steep shoreline (no sand beach)
drops into the water, so players see at once that normal buildings cannot stand there. Develop the DD-088 style further (DD-089).

## Acceptance criteria

- [x] Sea clearly below building land from all four camera directions and at zoom 14, 26, 60
- [x] Coast tile = grass edge, earth and rock face, narrow stony foot, water. No sand strip
- [x] Rivers and lakes stay near land level and drop to the sea at the mouth
- [x] Harbour buildings, quays, free trader, pirates, native fishers: no floating piles, no gaps
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test and scenario tests pass
- [x] Art docs, reference pictures, feature matrix, GDD §25 updated

## Constraints

- Presentation only: terrain types, placement rules, content hash and saves stay as they are
- Colours only from `ArtStyle`, art guide in `docs/art-direction/`
- Heights are used by picking, markers, carts, units: change them only through `TerrainHeights` / `TerrainField`

## Context pointers

- `client/scripts/World/Art/TerrainField.cs` height profile; `ArtStyle.cs` levels; `TerrainHeights.cs` game heights
- `client/assets/shaders/terrain.gdshader`, `water.gdshader`; `TerrainBuilder.cs` meshes; `ShoreDocks.cs` harbour ground
- `ProceduralIsles.BeachPass`: beach is always exactly the ring of tiles that touch the sea

## Work packages (inline, one after another: every step is judged in pictures)

### WP-1 Terrain shape, sea level, inland water surface [x]
Result: `ArtStyle.SeaLevel` -0.68 (was 0), bank profile in `TerrainField.Level`, `TerrainBuilder.BuildInlandWater`

### WP-2 Ground, sea and river shaders [x]
Result: Earth face, rubble, thin foam, new `inland_water.gdshader` with rapids

### WP-3 Harbour models, quays, trader, shore rocks [x]
Result: `HarbourBase` between land and sea, piles down to `HarbourDepth`, mills keep `MillBase`. Test stage `--art-lab=coast`

### WP-4 Docs, reference pictures, full verification [x]
Result: 1,539 tests, smoke, chains, pirates and military runs passed. Terrain build on 1000 x 1000: 1.1 s to 1.7 s


## Decisions

- 2026-12-23: lower the sea instead of raising the land. Buildings, mountains, springs and bridges keep their heights
- 2026-12-23: rivers and lakes get their own water mesh, because one plane cannot serve two levels

## Open questions

- none
