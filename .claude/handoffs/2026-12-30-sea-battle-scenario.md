# Scenario "Sea Battle"

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

Development scenario 17 `sea_battle`, the counterpart of `battle` on the water: two fleets drawn up, war declared, nobody fights until the
user gives the order. Shows impacts and ship damage (DD-157) at once.

## Acceptance criteria

- [x] Large and small warships with all cannons on both sides, in line, at war, out of sight of each other
- [x] Nothing happens until the player attacks: enemy AI paused, its ships defend themselves
- [x] Camera starts between the fleets, shipyard with material for repairs close by
- [x] Attack leads to a real fight that the player can win, a damaged survivor can be repaired
- [x] Tests, client build and pictures checked

## Result

Files: `ScenarioCatalog.SeaBattle.cs`, `ScenarioCatalog.cs`, `OpeningView` with zoom, `BattleShots` (also with `--scenario sea_battle
--ship-shots=<dir>`), `SeaBattleScenarioTests.cs`, `GettingStarted.md`, feature matrix.
8 ships against 7 between the home island and `sugar_isle`, front lines 17 tiles apart. A plain attack-move wins in about 25 s with most of
the ships left, several of them badly damaged.
