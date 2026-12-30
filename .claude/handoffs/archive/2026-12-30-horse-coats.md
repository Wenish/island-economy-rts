# Draught horse coats
Status: done
Created: 2026-12-30
Next step: Complete.
## Goal
Give both wagon types varied stable coats without additional network traffic.
## Acceptance criteria
- [x] Same cart ID always shows the same coat, verified visually.
- [x] Client checks pass.
## Constraints
Presentation only. Keep tack and markings distinct.
## Context pointers
WagonBatch, FigureKit, ArtStyle, cart renderers.
## Work packages
### WP-0 Explore [x]
Read-only check replicated IDs, existing deterministic variation conventions and test hooks. No builds or code edits. Record result here.
Result:
Both cart types use GameState.AllocateEntityId (EconomyLogistics.cs:100, MarketCartRules.cs:150).
HostSession.cs:634 already serializes GameState, including both cart maps. Use cart.Id even after ownership changes.
TerrainHeights.Hash01:226 is deterministic for a fixed salt. ArtStyle.SheepTints and Herd.cs:206 show palette choice.
For selective tint, painted_body.gdshaderinc:90 uses INSTANCE_CUSTOM.rgb on marked vertices. Keep tack unmarked.
SmokeTest.cs:506 near CheckHerds is a client hook. ArtLab.cs:447-453 places both cart types on the figures sheet.
### WP-1 Implementation [x]
Inline. Implement, check art and determinism, verify.
Result: Six coats visible in the figures sheet. Two fresh Godot runs produced byte-identical PNGs.
Optimized client, headless editor and smoke including CheckPonyCoats passed. Godot reported resource warnings at exit.
Two comparisons to a baseline from over two hours earlier exceeded 10% in town_wide and mountain.
Back-to-back full benchmarks of clean HEAD and updated client passed. No simulation or network changes.
## Decisions
- Hash replicated IDs with integer arithmetic to spread adjacent carts over the palette. Cache by slot occupant.
- Mark only coat surfaces with InstancePlain so markings and tack keep their original paint.
## Open questions
None.
