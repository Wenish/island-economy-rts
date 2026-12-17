# Diagonal walking for pedestrians

Status: done
Created: 2026-12-17 · Updated: 2026-12-17
Next step: none. In-game look at diagonal walkers.

## Goal
DD-010: carriers (DD-009) and stonemasons (DD-008) walk in 8 directions, no corner cutting, diagonal cost 14 vs 10, cheapest-time path. Stonemason range 7 measured in this metric.

## Acceptance criteria
- [x] Shared Systems/FootPaths.cs (Dijkstra, deterministic (cost, seq) order, step legality, path cost, tick timing, position).
- [x] QuarryRules + CarrierRules use it; timing by path cost; blocking checks include diagonal corners.
- [x] Client renderer heading works for diagonal steps.
- [x] Tests: diagonal path used, no corner cutting, diagonal step slower than straight, existing tests green. Client build + smoke.

## Work packages
### WP-1 Implement [x]
Inline. Files: Systems/FootPaths.cs (new), QuarryRules.cs, CarrierRules.cs, client/scripts/World/BuildingRenderer.cs, tests/Economy/FootPathTests.cs.
Result: FootPaths.cs shared Dijkstra; QuarryRules + CarrierRules use it; renderer heading from movement; protocol 7. 325 tests, client + Godot build, smoke, TCP network smoke green.

## Decisions
- Leaving the building is one straight step (10) to path[0]. Reaching a target = orthogonally next to it.
- Save format unchanged: paths are still tile lists; only timing changes. Saves made mid-trip with the old timing would resume with new timing, acceptable (format 4 only existed today).
