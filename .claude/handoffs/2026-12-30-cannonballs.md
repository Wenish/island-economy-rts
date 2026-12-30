# Cannonballs do their damage on impact (DD-156)

Status: active
Created: 2026-12-30 · Updated: 2026-12-30
Next step: WP-1 simulation

## Goal

Cannon shots deal damage at once today, the ball is only a picture. The ball itself must do the damage where it lands: it leads
moving targets, can miss a target that turns or stops, and has a small splash that fades outwards. It has to feel balanced.

## Acceptance criteria

- [ ] No damage before the impact; standing and steadily moving targets take the same damage as before
- [ ] A unit or ship that turns or stops after the shot can avoid the full hit
- [ ] Splash hits enemies only, full in the middle, 20 % at the edge
- [ ] Cannoneers are not better against units than musketeers of the same cost
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke, scenario and network tests pass

## Constraints

- All cannons: cannoneers, ships, towers, pirate towers and fortress. Muskets and melee still hit at once.
- Buildings take damage from direct hits only. Every ball of a broadside counts (1 to 4). About 10 tiles/s.
- No random numbers. Balls are saved state: save format 22, protocol 43.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/CannonballRules.cs`, `CannonballSystem.cs` – aiming and impact
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/NavalCombatSystem.cs`, `Systems/Land/LandCombatSystem.cs` – firing
- `client/scripts/World/ProjectileRenderer.cs` – drawing

## Work packages

### WP-1 Simulation and tests [ ]
Agent: inline
Check: `CannonballTests`, full suite
Result:

### WP-2 Client [ ]
Depends on: WP-1
Agent: inline
Check: client build, smoke test, military scenario, battle pictures
Result:

### WP-3 Specs, matrix, network and performance checks [ ]
Depends on: WP-2
Agent: inline
Result:

## Decisions

- 2026-12-30: splash hits enemies only, every ball of a broadside counts, medium flight speed — user
- 2026-12-30: hostility is checked again on impact, so peace or a white flag stops balls in the air

## Open questions

- none
