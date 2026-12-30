# Paved roads, plazas and marketplace floor as part of the ground

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none, the user may still decide about the speed factors

## Goal

Paved roads and plazas look laid on top of the ground. The marketplace floor is one dull slab. Make all of them part of the
terrain, prettier, and give the big market square an interesting floor. Also answer whether plazas are 2x faster in Anno 1602.

## Acceptance criteria

- [x] No visible slab edge on paved roads, plazas and the marketplace, edges grow into grass and earth
- [x] Three clearly different, pretty plaza patterns, also on one-tile streets and large areas
- [x] Marketplace floor has its own design around the fountain, right in all four rotations
- [x] No flicker at zoom 26 and 50, client build and smoke test green

## Constraints

- Presentation only, speed values stay as in DD-058 until the user decides
- Colours only from `ArtStyle`, patterns fade with `resolved` (technical-art-guide)

## Work packages

### WP-1 Paint all finishes in the terrain shader [x]
Agent: inline
Files: terrain.gdshader, paving.gdshaderinc, TerrainMaps.cs, RoadRenderer.cs, RoadMeshes.cs, BuildingModels.Public.cs, ArtLab.cs
Check: art shots `--art-lab=paving`, `--art-lab=coast`, smoke test
Result:
- New `paving.gdshaderinc` (cobbles, arched setts, flagstones, brick ornament, market floor), `laid_map` written by `TerrainMaps.Lay`
- Plaza meshes and the marketplace slab are gone, plaza bridges use `Surface.Flagstones`, new lab scene `--art-lab=paving`
- 1805 tests, smoke test and chains scenario test passed. Bench lategame: GPU -2 to +5 %, nothing over the 10 % limit

## Decisions

- 2026-12-30: Finishes are painted by the terrain shader from a second tile map, no meshes: only that way they share edges with grass and earth

## Open questions

- User: keep 1.5x and 2x? Sources confirm that paving is faster in Anno 1602, none gives the factor
