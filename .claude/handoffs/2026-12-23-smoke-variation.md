# Smoke: no visible repetition, amount and shade fit the building

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none

## Goal

Many equal buildings smoke in step today. Every chimney gets its own rhythm that never repeats visibly, and amount and shade
show what burns there (white steam to sooty furnace). The look of the puffs stays.

## Acceptance criteria

- [x] Equal buildings side by side differ, and a later cycle does not repeat an earlier one
- [x] `SmokeKind` per source sets amount, density and shade; colours come from `ArtStyle`
- [x] A fire stays clearly darker and bigger than any working chimney
- [x] Still one MultiMesh, one draw call, no script work per frame
- [x] Client builds, `dotnet test` and the headless smoke test pass, art guides updated

## Constraints

- Presentation only. The big-mountains task runs in parallel: do not touch its files (maps, MapGen, MapTests)

## Work packages

- WP-1 shader, renderer, `SmokeKind`, model sources (orchestrator)
- WP-2 pictures, tuning, docs (orchestrator)

## Result

- Cause: all chimneys had the same speed and evenly spaced puffs, so they differed by 1.7 s at most and never drifted apart.
- Added to the plan: kind `Vent` for the ridge lantern of the cannon foundry.
- Numbers tuned in pictures, the values are in `SmokeRenderer.LookOf`.
- 150 smoking buildings, VSync off: about 1.5 ms per frame before and after, 201 draw calls both, 0.005 ms script.
- Tests on a clean export of 75bb1b2: 1547 passed. The client is not part of that suite; client build, headless smoke test and
  pictures cover it.
