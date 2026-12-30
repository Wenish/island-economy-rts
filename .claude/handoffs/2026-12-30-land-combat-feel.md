# Combat like Age of Empires 2: land units (DD-154) and ships (DD-155)

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

Fights feel bad: after a kill an idle unit walks back to where it stood and ignores every enemy on the way. Units shall take the next
enemy at once and stay where the fight ends. Four AoE2 stances for units and ships, idle warships fight instead of drifting.

## Acceptance criteria

- [x] No unit walks away from enemies in sight unless ordered to
- [x] Stances Aggressive, Defensive, Stand ground, No attack for units and warships, kept by later orders
- [x] Trade ships, route ships, docked ships and ships with troops never chase on their own; pirates unchanged
- [x] Save format 21 and protocol 42 (once for WP-1 and WP-3), old saves load
- [x] All tests, client build, smoke and scenario tests, network smoke pass; battle checked in pictures

## Constraints

- Rules: DD-154 and DD-155 in `docs/DesignDecisions.md`, `docs/design/MilitarySystem.md`
- `UnitStance` and order kinds are saved as text: keep names, append only
- Packages run one after another (user preference)

## Context pointers

- `Systems/Land/LandCombatSystem.cs`, `UnitMovementSystem.cs`, `UnitRules.cs`, `Commands/UnitCommands.cs`
- `Systems/Maritime/NavalCombatSystem.cs`, `ShipMovementSystem.cs`, `Commands/ShipCommands.cs`
- `Ai/MediumAi.Offense.cs` (warships: stops `AttackShip`, looks at `Orders[0]` for `Patrol`)
- `client/scripts/UI/Panels/UnitPanel.cs`, `ShipPanel.cs`, `Game/SelectionTool.cs`

## Work packages

### WP-1 Simulation: land units [x]
Result: `LandCombatSystem` rates targets (`Find`), turns to better ones (`Reconsider`) and replaces fallen ones in the same tick. `setUnitStance`,
order kind `Return`, save format 21, protocol 42. `BattleScenarioTests.Nobody_walks_away_from_the_fight` fails on the old code. 1844 tests.

### WP-2 Client: unit panel [x]
Result: `StanceRow` in the unit panel instead of the Hold button, `UiActions.SetStance`.

### WP-3 Simulation: ships [x]
Result: `Systems/Maritime/ShipPursuitRules.cs` (chase as `Pursue` order in front of the orders), `attackMoveShips`, `setShipStance`, `sight`/`idleChaseDistance` in ships.json. Chases on patrol and attack move are not leashed (as on land). Tests: `Maritime/ShipPursuitTests.cs`, full suite 1862 passed.

### WP-4 Client: ship panel, V and H for ships [x]
Result: `StanceRow` and Attack move in `ShipPanel`, V and H for ships in `SelectionTool`, status texts, `LandBattleShots` (`--scenario battle --unit-shots=<dir>`). Smoke, chains and military scenario tests passed, pictures checked.

### WP-5 Docs, pictures, benchmark [x]
Result: MilitarySystem.md and feature matrix updated, land and sea battle checked in pictures. Full suite 1862 passed, smoke, chains, military
scenario and network smoke passed. Tick time old/new: land battle 0.16/0.21 ms, 200 warships at war 0.11/0.13 ms, release profile with 8000
buildings 0.82/0.93 ms (NavalCombat 0.081/0.090 ms).

## Decisions

- 2026-12-30: idle units stay where the fight ended, all four stances, warships default to Defensive (user)

- 2026-12-30: tests run in parallel shards on a Release build as in CI (about 60 s instead of 150 s), timing classes alone at the end

## Open questions

- none
