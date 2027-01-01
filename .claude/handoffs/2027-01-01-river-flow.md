# Rivers: visible current, always from a lake or a mountain spring

Status: done
Created: 2027-01-01 · Updated: 2027-01-01
Next step: none

## Goal

Rivers look static and some just cross an island from coast to coast. Every river now comes from a lake or a mountain spring, may fork,
and the water shows where it flows. Lakes get natural shapes. Rules: DD-166. Style: DD-088.

## Acceptance criteria

- [x] No river without a lake or plain mountain as source, on generated maps and Four Isles. The validator rejects it
- [x] Forks, lakes with 1 and more outflows and mountain > lake > sea occur (the last only on Large and Huge)
- [x] Mean share of river and lake tiles at most: Tiny 2.5 %, Small 4.0, Medium 3.8, Large 3.2, Huge 3.4 (before: 1.5, 3.1, 3.4, 2.9, 3.1)
- [x] At least 90 % of the islands from Small up have a river, Tiny 35 to 45 %
- [x] Lakes: at least 12 tiles, no full rectangle, not nearly round, nowhere one tile wide, fit to mountain and coast
- [x] Generation does not fail more often and is not noticeably slower
- [x] Direction readable in a still picture and in motion, around bends and at forks, no flicker from far away
- [x] No bench section more than 10 % slower
- [x] Tests, client build, smoke test, chains scenario and network smoke green

## Constraints

- Deterministic: `SimRandom` only, no trigonometry in the generator, row-major scans
- Generator version g6 > g7. Terrain is not saved (map id only): no bump of save format or protocol
- Four Isles: the start islands keep their number of green tiles, or their fertile ground moves (`SoilMap`)
- Colours only from `ArtStyle`, pictures for every visual change
- Worktree `.claude/worktrees/river-flow`, branch `river-flow`, pushed to `main` after a rebase. GODOT must point to the main checkout

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/RiverCarver.cs`, `IslandPainter.cs` (`CarveRivers`, `LakesFor`, `RiversFor`), `ProceduralIsles.cs`
- `src/IslandEconomyRTS.Simulation/Content/ContentValidator.cs` (`ValidateRivers`), `tools/MapGen/Program.cs`
- `client/assets/shaders/inland_water.gdshader`, `client/scripts/World/Art/TerrainMaps.cs`, `TerrainBuilder.cs` (`BuildInlandWater`)
- `client/scripts/World/ScatterRenderer.cs`, `Art/NatureMeshes.cs`, `Art/SpringMeshes.cs`, `Game/ArtLab.cs`

## Work packages

### WP-1 Decision and docs [x]

### WP-2 Map generator, validator, Four Isles, g7, tests [x]

Result: measured on 4,800 islands of 120 maps (share, islands with a river): Tiny 1.3 %, 37 %; Small 2.9 %, 96 %; Medium 3.2 %, 99 %;
Large 2.8 %, 100 %; Huge 2.8 %, 100 %. No river without a source, 20 to 28 % of the lakes have more than one outflow, forks, inflows and
three outflows occur. `LakeOutline.cs` draws the lakes. Generation as fast as before (median 56 ms, was 58), no failures.
Four Isles: rivers and lakes are fixed data in MapGen. Cane Key (lake at the gold mountain) and Timberfall were searched by script so that
mines, colonies (`chains`) and the battle scenario keep their room. All 1,956 tests, smoke test and chains scenario green.

### WP-3 `client/scripts/World/RiverFlow.cs` (no Godot, linked into the tests) [x]

Result: every joint runs from the side with the source to the side with the mouth, checked on Four Isles and four generated maps.

### WP-4 `flow_map` and water shader [x]

Result: comet strokes along the river, still lakes with a deep middle, rapids and foam that drifts out at the mouth. Lesson: a drifting
pattern along a direction that changes from place to place tears into hairs on big maps, so the foam takes its direction from `flow_map`.

### WP-5 Reeds, gravel, stones, mill wheel, `--art-lab=rivers` [x]

Result: springs, bridges at forks and the minimap needed no change. The wheel has two model variants, one per direction.

### WP-6 Docs, feature matrix, bench, pictures [x]

Result: bench on `--art-lab=rivers` (RTX 4070 Ti, two runs each, before > after): GPU 0.96 > 0.99 ms close, 0.99 > 1.02 middle, 0.82 > 0.84 far,
whole frame at most 6 % slower. Loading the 1000x1000 map: terrain and water 2.65 > 2.60 s, nature 0.76 > 0.78 s. Pictures by day, golden
hour, night, rain and storm, from four sides, near and far. All 1,968 tests, smoke, chains, network smoke (reconnect, spectator) green.
Not checked: native Steam, macOS and Linux, weak graphics cards.

## Decisions

- 2027-01-01: Tiny islands get lakes of 12 tiles, islands may be split under the old rules, Four Isles changes too (user, DD-166)

## Open questions

- none
