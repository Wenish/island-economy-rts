# Sheep and cows graze around their farms

Status: active
Created: 2026-12-23 · Updated: 2026-12-23
Next step: WP-2 animal models

## Goal

Sheep and cows wander on the pasture around their farms, more with a better site, never crowded. Pure ambience, cute, in the
miniature style, fluffy sheep. Rules: DD-091.

## Acceptance criteria

- [ ] 6 sheep or 4 cows at 100 % `BuildingState.Efficiency`, fewer below, a lamb or calf from 80 %
- [ ] Paused, burning or ruined farm: herd walks home. Full storage: herd stays
- [ ] Yard animals are animated, no baked ones in the farm models
- [ ] Nobody on roads, fields, buildings or water. No flicker in the paint of a walking animal
- [ ] Tests, client build, smoke test and chains scenario test green, below 0.3 ms per frame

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

### WP-2 Animal models and look [ ]
Files: `AnimalModels.cs`, `ArtStyle.cs`, `Materials.cs`, `painted_body.gdshaderinc`, `ArtLab.cs`
Check: pictures with `--art-lab=herds`
Result:

### WP-3 Herds [ ]
Files: `HerdRenderer.cs`, `Herd.cs`, `GameRoot.cs`, farm models, `SmokeTest.cs`
Check: smoke test, chains scenario test, pictures in motion, `--profile-frames`
Result:

### WP-4 Docs [ ]
Production guide, matrix row `umgesetzt`, reference picture.

## Decisions

- 2026-12-23: herd size follows the pasture yield, not the utilization shown in the panel, because a full storage must not send the herd home
