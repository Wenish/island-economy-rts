# Deer and wild boar in the forests

Status: active
Created: 2026-12-31 · Updated: 2026-12-31
Next step: WP-2 models

## Goal

Small shy groups of deer and wild boar live at the edges of the forests, rare and for the atmosphere only. A hunter shoots a
visible animal when one is near. Rules: DD-163.

## Acceptance criteria

- [ ] About one group per 150 forest tiles, only in woods from 40 tiles on, 8 tiles away from buildings and roads
- [ ] Nobody on roads, fields, buildings or water
- [ ] Groups flee from people within 4 tiles into the wood and come back after 40 to 90 s
- [ ] The hunter aims at a near adult and it falls at his shot. At most one per group in 3 minutes, never the young ones or the last two adults
- [ ] Looks (species, size, coat) are the same for every client, as in DD-162
- [ ] Yield, saves, content and protocol unchanged
- [ ] Tests, client build, smoke test and chains scenario test green, below 0.1 ms per frame

## Constraints

- Client only. `HuntingTrips` stays as it is
- `docs/art-direction/asset-production-guide.md`, colours from `ArtStyle`, no node per animal, at most 600 triangles per animal

## Context pointers

- `client/scripts/World/HerdRenderer.cs`, `Herd.cs`, `Art/AnimalModels.cs`: pasture animals (DD-091)
- `client/scripts/World/WorkerFigure.cs` `TryHunt`: walk, aim and shot of the hunter
- `client/scripts/Game/ArtLab.cs`, `SmokeTest.cs` `CheckHerds`

## Work packages

### WP-1 Decision and docs [x]
DD-163, GDD §25.4, matrix.

### WP-2 Models [ ]
Files: `AnimalModels.cs`, `ArtStyle.cs`, `FigureKit.cs`

### WP-3 Shared drawing and movement [ ]
Files: `AnimalBatch.cs`, `HerdRenderer.cs`, `Herd.cs`
Check: `CheckHerds`, pictures of `--art-lab=herds` before and after

### WP-4 Groups [ ]
Files: `WildGroup.cs`, `WildlifeRenderer.cs`, `GameRoot.cs`, `ArtLab.cs`, `SmokeTest.cs`

### WP-5 People and hunting [ ]
Files: `WorkerFigure.cs`, `BuildingRenderer.cs`

### WP-6 Docs and performance [ ]

## Decisions

- 2026-12-31: DD-162 was taken by the black sheep while this was planned, so the decision is DD-163
- 2026-12-31: the numbers not given by the user are starting values, tuned with pictures

## Open questions

None.
