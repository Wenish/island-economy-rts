# Fishing huts no longer clip into the coast

Status: done

## Goal
The bank of the coast tile must not cover the steps and the landing of a fishing hut (player, pirates, natives).

## Cause
`ShoreDocks.Front` kept 155 of 255 land on hut tiles. Since DD-089 (steep coast) and DD-095 (island level) this rest is a slope
that swallows the landing. All other harbour buildings and quays open their front tiles completely.

## Plan
1. `ShoreDocks`: huts open their tile like all others (0), so the per-building amount goes away.
2. Models: the whole tile is open now, so each hut needs a solid body behind its front wall (player hut has one, gets flagstones
   over all of it; pirate and native hut get one).
3. Check `--art-lab=coast` from all four sides, a generated map, client build, smoke test, unit tests.
4. Docs: production guide, reference pictures if they show huts.

## Result
Done as planned. Checked in pictures: `--art-lab=coast` (all three huts, several sides), `--scenario chains` (straight coast, inner and
outer corners, beside quays and a trading post). Client build, smoke test and all 1565 unit tests pass. Reference pictures 06
and 11 are new. Presentation only: rules, saves and protocol are unchanged.
