# Handoff: residence-looks

Status: done
Started: 2026-12-24
**Next step:** none

## Goal
Every residence tier is recognisable at first sight and looks richer than the one before. Five different house shapes per
tier. Which one is built is random, but the same for every player.

## User decisions (2026-12-24)
- Materials follow Anno 1602, painted in our miniature style (DD-088).
- The five variants of a tier differ in shape. Wall material and roof colour stay the same, so the tier can be read.

| Tier | Wall | Roof | Ridge height |
|---|---|---|---|
| Pioneers | logs, boards | thatch | 0.9 to 1.1 |
| Settlers | half-timbered on a fieldstone base | brown shingles | 1.3 to 1.5 |
| Citizens | stone and brick | red tiles | 1.6 to 1.9 |
| Merchants | light stone and plaster, stepped or curved gables | dark red tiles | 2.0 to 2.3 |
| Aristocrats | white palace, columns, cornices | slate and copper green | 2.2 to 2.6 |

Houses A to E per tier:
- Pioneers: log house / gable hut with porch / two small huts at an angle / long hut with open wood shed / hut with stone chimney block and lean-to
- Settlers: cross gable / gable house with jettied upper floor / L shape / wide house with porch / catslide roof with annexe
- Citizens: outside stairs / round arches, brick above / L shape with terrace / gable house with oriel / round stair tower
- Merchants: stepped gable with hoist beam / curved gable / double house with two gables / corner house with turret / counting house wing with shop gate
- Aristocrats (redrawn after feedback, see Decisions): chateau with round towers / rotunda with copper dome / manor with onion-dome tower / villa with lookout tower / forecourt with two round pavilions

## Constraints
- Presentation only: no change to simulation, protocol, content hash or save.
- Variant = hash of building id, tile and visual id. The id is given out by the simulation, synchronised and saved, and
  stays the same on upgrade and downgrade. The placement preview shows variant 0, the id does not exist yet.
- Stay inside 2 x 2. Colours only from `ArtStyle`. About 4,000 triangles per house. All four sides get openings.
- `pirate:` and `native:` huts have their own models and stay as they are.
- No original artwork of Anno 1602 in the repo, only building shapes as inspiration.

## Work packages
- [x] WP-1 Choice and tools: `BuildingMeshFactory.VariantOf`, `--art-lab=residences`, `sheet:<id>#<variant>`, smoke test checks every variant
- [x] WP-2 Kit parts: log walls, stepped and curved gable, outside stairs, oriel
- [x] WP-3 Pioneers and Settlers
- [x] WP-4 Citizens and Merchants
- [x] WP-5 Aristocrats
- [x] WP-6 Whole town, benchmark, DD-120, GDD, matrix, art docs, reference pictures

## Decisions
- One package after another in the main thread: the models are judged side by side in pictures.
- User, 2026-12-24: the first aristocrat houses were too square and looked industrial, house shapes should be more exciting.
  Aristocrats redrawn with towers, domes and courts, merchants got a stair tower and swung cross gables.

## Results
- `VariantOf` in `BuildingMeshFactory`, models in `BuildingModels.<Tier>.cs`, new parts in `BuildingKit.Houses.cs`.
- Smoke test checks footprint of every look, five looks per tier, even spread. Network smoke compares the looks of host and guest.
- Steam not tested separately, the protocol did not change.
- Benchmark, old and new build in turn, three rounds, median: town 271 -> 263 FPS, town_wide 272 -> 276 FPS, CPU unchanged.
  GPU time rose: town 1.27 -> 1.61 ms, town_wide 1.32 -> 1.54 ms (0.46 -> 0.62 M and 0.61 -> 0.75 M triangles). That is above the
  10 % goal of the plan for GPU time alone, frame rate stays within it. Runs differ by about 10 % by themselves.
