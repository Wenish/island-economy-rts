# Cannonballs do their damage on impact (DD-156)

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

Cannon shots deal damage at once today, the ball is only a picture. The ball itself must do the damage where it lands: it leads
moving targets, can miss a target that turns or stops, and has a small splash that fades outwards. It has to feel balanced.

## Acceptance criteria

- [x] No damage before the impact; standing and steadily moving targets take the same damage as before
- [x] A unit or ship that turns or stops after the shot can avoid the full hit
- [x] Splash hits enemies only, full in the middle, fading outwards
- [x] Cannoneers are not better against units than musketeers of the same cost
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke, scenario and network tests pass

## Constraints

- All cannons: cannoneers, ships, towers, pirate towers and fortress. Muskets and melee still hit at once.
- Buildings take damage from direct hits only. Every ball of a broadside counts (1 to 4). About 10 tiles/s.
- No random numbers. Balls are saved state: save format 22, protocol 43.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/CannonballRules.cs`, `CannonballSystem.cs` – aiming and impact
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/NavalCombatSystem.cs`, `Systems/Land/LandCombatSystem.cs` – firing
- `client/scripts/World/ProjectileRenderer.cs` – drawing

## Work packages

### WP-1 Simulation and tests [x]
Agent: inline
Check: `CannonballTests`, full suite
Result: `CannonballState`, `CannonballRules` (lead, broadside), `CannonballSystem` (impact) before naval combat; naval and land combat only
fire. `UnitState.Speed` saved, save 22, protocol 43. Splash 0.5 tiles / 15 % at the edge after measuring: 3 cannoneers against 5
musketeers (300 coins each) in 20 s: 606 to 630 against a dense block, 276 to 630 against loose infantry, 485 to 1125 against
cavalry. Before DD-156 it was 180. The planned 0.8 tiles / 20 % gave up to 1034.

### WP-2 Client [x]
Depends on: WP-1
Agent: inline
Check: client build, smoke test, military scenario, battle pictures
Result: `ProjectileRenderer` draws `State.Cannonballs` by match time, smoke and bang at the muzzle, dust or a water splash on impact.
Pictures showed that only a small circle in the middle of a ship was hit, so ships now have a real hull (`hullLength`, `hullBeam`,
compared with the models by the smoke test). Full suite 1879 passed; smoke, network smoke and military scenario passed.

### WP-3 Specs, matrix, network and performance checks [x]
Depends on: WP-2
Agent: inline
Result: MilitarySystem.md, GDD 1.04, feature matrix, Multiplayer.md and ships.md updated. `Benchmark --profile` (2,000 and 8,000
buildings): tick time unchanged within noise, but that scenario has no fight. `lategame --bench`, section `battle`, 4 runs each from equal
worktrees in balanced order: 193 FPS before, 185 after (single runs 175 to 202 and 175 to 193), below the 10 % limit. Runs from the
repository folder looked 11 % slower than from a fresh worktree, also in untouched renderers: compare only equal copies.
Not looked at in the window: pause and 4x speed (balls are drawn by match time).

## Decisions

- 2026-12-30: splash hits enemies only, every ball of a broadside counts, medium flight speed — user
- 2026-12-30: hostility is checked again on impact, so peace or a white flag stops balls in the air

- 2026-12-30: splash radius 0.5 instead of the planned 0.8 — cannoneers beat musketeers of the same cost otherwise

## Open questions

- none
