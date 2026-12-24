# Figures hop out in front of buildings instead of walking through walls

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none

## Goal

No walker, cart or soldier is ever seen inside a wall. Figures appear and disappear in front of the building with a small, cute hop
and a puff of dust. Presentation only: paths, times, saves and protocol stay as they are.

## Acceptance criteria

- [x] Workers, carts and the fire cart shrink away before the wall and pop out in front of it, miners pop at the tunnel mouth
- [x] Soldiers (training, healing, ships) and market carts pop in and out with the same look, no pops right after loading
- [x] Chains scenario test checks that nothing visible stands on a building tile
- [x] Tests green, client builds, smoke, chains and military scenario pass, performance compared
- [x] DD-122, GDD §25.4, feature matrix, asset guide

## Constraints

- Client only, the simulation is not touched.
- Figures appear on the side where their path starts, not at the painted door (fixed doors would change simulated times).
- `SmokeTest.cs`, `Hud.cs`, `StockDropdown.cs`, `PopupLayer.cs`, `UI/Kit/README.md` hold uncommitted changes of another session: do not
  edit or stage them.

## Context pointers

- `client/scripts/World/BuildingRenderer.cs`: `FireCart`, `Miner` (all walkers)
- `client/scripts/World/CartRenderer.cs`, `UnitRenderer.cs`, `MarketCartRenderer.cs`
- `src/IslandEconomyRTS.Simulation/Systems/FootPaths.cs`: paths start in the centre of a footprint tile

## Work packages

### WP-1 Doorstep rule, puffs, workers, carts, scenario check [x]
Agent: inline
Files: `Doorstep.cs`, `PuffRenderer.cs`, `puff.gdshader`, `BuildingRenderer.cs`, `CartRenderer.cs`, `GameRoot.cs`, `ScenarioTest.cs`
Check: chains scenario test, pictures
Result: `Doorstep` (rule and pose), `PuffRenderer`, `--art-lab=doorstep`. Chains: 520 came out, 500 went in, no walker or cart on a building tile.
Performance (lategame, high): battle, town and far without regression. Smoke test passed.

### WP-2 Units and market carts [x]
Agent: inline
Check: military scenario test
Result: Units and market carts hop in and away, nothing pops when a match opens. Military scenario passed. The look of soldiers and market carts
leaving was not checked in a picture.

### WP-3 Docs: DD-122, GDD, matrix, asset guide [x]
Agent: inline
Result: DD-122, GDD §25.4 (0.76), feature matrix, asset guide. All 1,642 unit tests passed.

## Decisions

- 2026-12-25: pose follows the position, not a timer. Right after pausing, loading and scrolling without extra state.
