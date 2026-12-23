# Workers and carts move smoothly, at the pace of Anno 1602

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none

## Goal

Workers jump from tick to tick (20 Hz, no interpolation) and turn on the spot, carts race through town. Both should move
smoothly at every frame rate and as fast as in Anno 1602.

## Research: Anno 1602 speeds

`figuren.cod` as read by two independent reimplementations (open1602 `figure_table.hpp`, skypher/anno `figuren.rs`):
tiles per second = 0.16 × `Speed` / `Wegspeed`, road = 32.

| Figure | `Speed` | On a road | Here before | Here now |
|---|---|---|---|---|
| Carrier (TRAEGER) | 220 | 1.1 | 1.43 (14 ticks) | 1.11 (18 ticks) |
| Cart (KARREN) | 300 | 1.5 | 2.5 | 1.5 |
| Woodcutter, reaper, picker, mason | 220 | 1.1 | 1.0 | 1.0 (unchanged) |

Without disasters the seed changes nothing in an AI match, so compare maps, not seeds. Over 8 maps the early milestones move by a few
minutes, the late ones scatter with either setting (aristocrats within 200 min on 2 of 8 maps before and after). On the standard map the
slower carts alone keep the AI from reaching aristocrats within 240 minutes; with the original loads (cart 6, carrier 4, `Maxtrag`) it gets there in
minute 152 instead of 142.

## Acceptance criteria

- [x] Position, heading, height and limbs change every frame, also at 144 Hz and at higher game speed
- [x] Legs follow the distance walked, no sliding when the speed changes
- [x] Cart 1.5, carrier 1.1 tiles per second, tests, GDD, DD and matrix updated
- [x] All tests, client build and headless smoke test pass

## Constraints

- Another task has uncommitted changes in terrain files, `DesignDecisions.md` and the art guide: stage own hunks only

## Work packages

- WP-1 simulation: render positions between ticks, speeds, tests (orchestrator)
- WP-2 client: `BuildingRenderer.Miner`, `FireCart`, `CartRenderer` (orchestrator)
- WP-3 checks, docs (orchestrator)

## Result

- Cause of the jitter: `BuildingRenderer.Miner` and `FireCart` used the plain tick position (20 Hz), turned within one frame and moved
  their legs by the tick clock. Goods carts were interpolated but turned at once.
- Drawn positions logged in the client (chains scenario, 45 s, temporary logging): walkers move in more than 99 % of the walking frames at 60
  and at 144 fps. What is left are the turning point and the first frame of a trip in the doorway.
- `AiChainTests`: the AI now prefers fishing huts on the standard map while there is free coast, the butcher comes in minute 115 instead
  of 47. Food stays positive, residents are equal (498 and 500 at 130 min). The test waits for the food chain up to 130 min.
- Tests: 1550 passed in Release (in parallel groups about 1 min). Headless smoke test and chains scenario test passed.
- Not changed: harvest workers and masons (1.0, original 1.1), market carts (2.0, the original's carts 1.5).
