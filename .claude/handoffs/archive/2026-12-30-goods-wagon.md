# Goods wagon
Status: done
Created: 2026-12-30
Next step: Complete.

## Goal
Give goods transport a lively horse and rolling cart matching the other figures.
## Acceptance criteria
- [x] Visible coordinated gait, wheel and cargo motion checked in Godot.
- [x] Client builds, smoke and tests green.
## Constraints
Presentation only, ArtStyle, preserve other horse users.
## Context pointers
FigureKit.cs, CartRenderer.cs, ArtLab figures.
## Work packages
### WP-0 Explore [x]
Explore existing movement conventions, pitfalls and feature matrix reference. Read-only except result below. No builds or commits.
Result:
Herd.cs:415 and HerdRenderer.cs:182-214 advance gait by distance, ease swing, rotate diagonal pairs at hips and bob twice each cycle. Use Materials.Creature for stable moving paint. Preserve Doorstep transforms and tint. FigureKit.Wagon is shared with MarketCartRenderer (tilt), Horse with cavalry. ArtLab figures places static carts, so check motion separately. Matrix rows Marktkarren (156) and Marktwagen (203, if changed).
### WP-1 Model and movement [x]
Inline. Build and inspect figures, verify performance, smoke and tests.
Result: Shared WagonBatch and articulated FigureKit meshes. Checked ArtLab figures and live chains frames.
Verification: 1814 tests passed, optimized client and Godot headless builds passed. Smoke and chains (240 s) passed.
Godot reported teardown resource warnings. Checked four views, zoom 26 and 60 frames of live deliveries.
First benchmark exceeded thresholds. Removed separate shadows on small parts. Paired run showed +12% p95
in battle and town, with cart CPU in town 0.018 to 0.029 ms/frame. Full repeat against the same baseline
passed all sections. Large run-to-run variance even on the original build.
## Decisions
- Share motion across goods and covered carts and leave cavalry unchanged.
## Open questions
None.
