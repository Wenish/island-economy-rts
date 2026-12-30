# Scenario "Land Battle"

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

Development scenario 16 `battle`: two armies drawn up in battle order, war declared, nobody fights yet. The user gives the order to attack
and can test fighting, animations and capture at once.

## Acceptance criteria

- [x] All four unit types on both sides in formation, facing each other, at war, out of sight of each other
- [x] Nothing happens until the player attacks: enemy AI paused, its troops defend themselves
- [x] Camera starts on the battlefield, castle at home for reinforcements, transport at the beach
- [x] Attack leads to a real fight, the player can win and capture the Kontor
- [x] Tests, client build and a picture of the start checked

## Work packages

### WP-1 Scenario, start camera, tests, docs [x]
Files: `Scenarios/ScenarioCatalog.cs`, `ScenarioCatalog.Battle.cs`, `GameRoot.cs`, `BattleScenarioTests.cs`, `ScenarioTests.cs`, `GettingStarted.md`, feature matrix
Result: 41 units against 33, the front rows 11 tiles apart. A plain attack-move wins in about 20 s with roughly 25 units left and captures the
Kontor after a minute. `OpeningView` puts the camera on the field.

## Decisions

- Battlefield on `sugar_isle`: 12 x 24 open tiles. The AI's home stays on its own island and unlocks castle and tower.
