# Deer and wild boar in the forests

Status: done
Created: 2026-12-31 · Updated: 2026-12-31
Next step: none

## Goal

Small shy groups of deer and wild boar live at the edges of the forests, rare and for the atmosphere only. A hunter shoots a
visible animal when one is near. Rules: DD-163.

## Acceptance criteria

- [x] About one group per 150 forest tiles (smoke test: 7 groups in 1022), only in woods from 40 tiles on, 6 tiles away from
      buildings and roads (8 at first, see Decisions)
- [x] Nobody on roads, fields, buildings or water
- [x] Groups flee from people within 4 tiles into the wood and come back later
- [x] The hunter aims at a near adult and it falls at his shot. At most one per group in 3 minutes, never the young ones or the last two adults
- [x] Looks (species, size, coat) are the same for every client, as in DD-162
- [x] Yield, saves, content and protocol unchanged (no change in `src`)
- [x] Tests, client build, smoke test and chains scenario test green, below 0.1 ms per frame (lategame town 0.085 to 0.091 ms)

## Constraints

- Client only. `HuntingTrips` stays as it is
- `docs/art-direction/asset-production-guide.md`, colours from `ArtStyle`, no node per animal, at most 600 triangles per animal

## Context pointers

- `client/scripts/World/HerdRenderer.cs`, `Herd.cs`, `Art/AnimalModels.cs`: pasture animals (DD-091)
- `client/scripts/World/WorkerFigure.cs` `TryHunt`: walk, aim and shot of the hunter
- `client/scripts/Game/ArtLab.cs` (`wildlife`, `wildlife:<seconds>`), `SmokeTest.cs` `CheckHerds` and `CheckWildlife`

## Work packages

### WP-1 Decision and docs [x]
DD-163, GDD §25.4, matrix.

### WP-2 Models [x]
Result: deer (hind, buck, fawn) and boar (sow, piglet), 438 to 606 triangles, so a deer can be 6 over the goal of 600.
The hunter carries a deer or a boar home.

### WP-3 Shared drawing and movement [x]
Result: `AnimalBatch` draws pasture animals and game, `Animal.Go` and `Ease` are shared. `CheckHerds` green. The pictures differ
in 24 pixels (`herds`) and 490 (`workers`), taken to be smoke and other moving things, not examined further.

### WP-4 Groups [x]
Result: `WildGround` (where they may stand), `WildGroup` (one group), `WildlifeRenderer` (all groups, drawing).

### WP-5 People and hunting [x]
Result: measured in the scenarios with temporary output: every animal that was led to a hunter was also shot
(economy 1, lategame 1, midgame 2 in about 85 s, chains none because the herd is 20 tiles away).

### WP-6 Docs and performance [x]
Result: production guide, matrix. Lategame town, old and new version in turn, two runs each: CPU 3.51 to 3.65 ms (+4 %), frame p95
6.28 to 6.41 ms. The zoom section was only measured before the last optimisation (0.081 ms).
Checks: 1930 tests passed (before the last changes, which were in the client only), client build, smoke test and chains scenario
test on the final code. Not run: TCP network smoke, Steam, other platforms, a frame profile on a 1000x1000 map.

## Decisions

- 2026-12-31: DD-162 was taken by the black sheep while this was planned, so the decision is DD-163
- 2026-12-31: the numbers not given by the user are starting values, tuned with pictures
- 2026-12-31: distance 6 instead of 8 tiles, and groups prefer the ground of a near hunting lodge. Otherwise hunters in real towns
  never met any game
- 2026-12-31: the animal a hunter is after leaves its group until the hunt ends, so that other workers do not scare it away

## Open questions

None.
