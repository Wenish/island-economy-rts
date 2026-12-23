# Sheep and cows graze around their farms

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none

## Goal

Sheep and cows wander on the pasture around their farms, more with a better site, never crowded. Pure ambience, cute, in the
miniature style, fluffy sheep. Rules: DD-091.

## Acceptance criteria

- [x] 6 sheep or 4 cows at 100 % `BuildingState.Efficiency`, fewer below, a lamb or calf from 80 %
- [x] Paused, burning or ruined farm: herd walks home. Full storage: herd stays
- [x] Yard animals are animated, no baked ones in the farm models
- [x] Nobody on roads, fields, buildings or water. No flicker in the paint of a walking animal
- [x] Tests, client build, smoke test and chains scenario test green, below 0.3 ms per frame

## Constraints

- Client only: no change to simulation, content, saves or protocol
- `docs/art-direction/asset-production-guide.md`, colours from `ArtStyle`, no node per animal
- A second session works on `big-mountains` in the main folder (Materials, ArtLab, SmokeTest, Farms). This task runs in its own
  git worktree (branch `grazing-herds`) and pushes to `main`

## Context pointers

- `client/scripts/World/Art/FigureKit.cs`: figures from parts with the joint in the origin
- `client/scripts/World/CartRenderer.cs`: MultiMesh of moving things
- `src/IslandEconomyRTS.Simulation/World/GridIndex.cs` `IsUsableResourceTile`: which tiles count as pasture
- `client/assets/shaders/painted_body.gdshaderinc`: `v_seed` depends on the world position, so moving things flicker

## Work packages

### WP-1 Decision and docs [x]
DD-091, GDD §25.4, matrix row `geplant`.

### WP-2 Animal models and look [x]
Files: `AnimalModels.cs`, `ArtStyle.cs`, `Materials.cs`, `painted_body.gdshaderinc`, `ArtLab.cs`
Check: pictures with `--art-lab=herds`
Result: sheep about 600 and cow about 850 triangles with legs (planned 500, cheap as MultiMesh). `Surface.Fleece`,
`Materials.Creature`. The planned close-up row of all poses was not needed, the lab farms show them.

### WP-3 Herds [x]
Files: `HerdRenderer.cs`, `Herd.cs`, `GameRoot.cs`, farm models, `SmokeTest.cs`
Check: smoke test, chains scenario test, pictures in motion, `--profile-frames`
Result: `CheckHerds` in the smoke test runs six farms for several minutes. 0.08 ms per frame in `chains`. Herds walk home in straight
lines, through the gate if its front tile is pasture, otherwise they disappear at the nearest wall.

### WP-4 Docs [x]
Production guide, matrix row `umgesetzt`, reference picture.

## Decisions

- 2026-12-23: herd size follows the pasture yield, not the utilization shown in the panel, because a full storage must not send the herd home
