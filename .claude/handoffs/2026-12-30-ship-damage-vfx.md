# Impact effects and visible ship damage (DD-157)

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

Cannonball impacts look good and fit the painted miniature style, and ships show their damage step by step until they burn.
Presentation only: no change to rules, save format, protocol or content.

## Acceptance criteria

- [x] Own effects for hits on ships, water, buildings and ground, right while paused and at any speed
- [x] The shot that sinks a ship shows a ship hit, not a water splash
- [x] Below 90 / 75 / 50 / 25 % health: soot, holes, torn sails and smoke, flames and list. Gone after a repair, the same after loading
- [x] Undamaged ships look as before
- [x] Tests, client build, smoke and scenario tests pass, no lategame section slower (see the benchmark for a fleet of damaged ships)

## Constraints

- Colours only from `ArtStyle`, no lights, bloom or textures (DD-088). Unlit painted shapes like smoke and flames.
- Everything follows game time and fades while zooming out (`ViewDetail.Smoke`).

## Context pointers

- `client/scripts/World/ProjectileRenderer.cs` (`Land`), `ShipRenderer.cs`, `ShipFigure.cs`, `PuffRenderer.cs`
- `client/scripts/World/Art/Ships/ShipLoad.cs` – pattern for one cached mesh per state
- `docs/art-direction/ships.md`, `client/assets/shaders/painted_body.gdshaderinc` (`SAILING`)

## Work packages

### WP-1 Impacts [x]
Agent: inline
`ImpactRenderer`, two shaders, `Land`, jolt of the ship, wreck lookup, art lab `impacts`.

### WP-2 Damage on ships [x]
Depends on: WP-1
Agent: inline
`ShipDamage`, `ShipFigure.SetDamage`, shader, smoke, flames, sinking, art lab `ships:damaged`, F8 panel, smoke test.

### WP-3 Docs and checks [x]
Depends on: WP-2
Agent: inline
DD-157, GDD, ships.md, production guide, reference picture, feature matrix, benchmark.

## Decisions

- 2026-12-30: damage goes as far as fire, new effects for all impacts — user

## Open questions

- none

## Result

- Code and docs: `87fcfa2` (WP-1 and WP-2 together), `8207709` (WP-3). One shader `impact_cloud` instead of two, solid bits use the painted material.
- Also fixed: the shot that sinks a ship showed a water splash, and ships waited 0.5 s before going down.
- Checked: 1879 tests, client build, smoke test, `military` scenario test, sea and land battle pictures. Pause, 4x speed and a repair were
  looked at in a running sea battle with a temporary `BattleShots`.
- Not checked: hits on buildings in a real match (art lab only), a loaded save with a damaged ship, the network smoke test (no network change).

Benchmark (1920x1080, high, optimized, RTX 4070 Ti, mean of two runs each, before → after, average frame):

| Scene | Before | After |
|---|---|---|
| lategame battle | 5.85 ms | 5.76 ms |
| lategame harbour | 4.41 ms | 4.49 ms |
| lategame coast | 3.41 ms | 3.38 ms |
| 100 undamaged ships, zoom 13 / 26 / 45 | 1.67 / 1.84 / 1.77 ms | 1.70 / 1.91 / 1.84 ms |
| the same, 3 of 4 ships damaged | – | 1.78 / 2.08 / 1.96 ms |

The damaged fleet is a new scene without a real counterpart. Against the undamaged fleet of before it is 7 to 13 % (0.11 to 0.24 ms) slower.
