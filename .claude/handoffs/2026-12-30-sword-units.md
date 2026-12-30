# Sword fighters and grounded land units (DD-152)

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

Infantry and cavalry fight with the swords they are trained with, the infantry has no shield. All five land units get moving limbs, feet
that stay on the ground and attacks that can be read. Today every unit is one rigid mesh that bobs.

## Acceptance criteria

- [x] Infantry and cavalry with sword, native warrior keeps spear and shield
- [x] Legs follow the distance walked, the standing foot stays on the ground, no hop upwards
- [x] Blow lands on the tick of the damage, right at every speed and while paused
- [x] Racks, dummies, swordsmith and deck soldiers show swords, no shields
- [x] Tests, client build, smoke and military scenario test green, pictures checked, `battle` benchmark at most 10 % slower

## Constraints

- Presentation only: no change to simulation, content, save or protocol
- Land units only: no workers, carts or animals (user)
- Public methods of `UnitRenderer` stay (selection, health bars, projectiles)
- Colours only from `ArtStyle`, moving bodies use `Materials.Creature`

## Context pointers

- `client/scripts/World/UnitRenderer.cs`, `client/scripts/World/Art/FigureKit.cs` (`Unit`)
- `client/scripts/World/WagonBatch.cs`: model for MultiMesh parts and the trot
- `client/scripts/World/WorkerFigure.cs` `Pose`: legs from distance, sinking hips
- `src/.../Systems/Land/LandCombatSystem.cs` `Act`: `AttackCooldownTicks` is the attack clock

## Work packages

### WP-1 Parts, motion and drawing [x]
Files: `Art/FigureKit.cs`, `Art/FigureKit.Units.cs`, `UnitMotion.cs`, `UnitBatch.cs`, `UnitRenderer.cs`, `Game/UnitShots.cs`, `SmokeTest.cs`
Result: units are drawn from parts (`UnitParts`, `UnitFigure`, `UnitBatch`), `UnitMotion` holds gait, blows, drill, flinch and death. `UnitShots`
takes picture sheets, `CheckUnits` in the smoke test guards sliding feet, jumping poses, late blows and equal fights.

### WP-2 Racks, dummies, swordsmith, deck soldiers [x]
Files: `BuildingKit.Props.cs`, `BuildingModels.Workshops.cs`, `Ships/ShipLoad.cs`
Result: racks show swords and a cloth in the owner's colour, dummies have no shield, the swordsmith has five swords, soldiers on deck carry swords.

### WP-3 Docs and final checks [x]
Result: DD-152, GDD 1.01, MilitarySystem, feature matrix and both art guides. 1825 tests, smoke and military scenario test green. Benchmark
lategame high: battle 191 to 184 FPS, CPU 4.13 to 4.35 ms (+5 %), p95 +5 %, draws 436 to 571; town unchanged.

## Decisions

- 2026-12-30: land units only; natives keep spear and shield; decoration changes to swords (user)
- 2026-12-30: one MultiMesh per part and colour, nodes would be too many (99 units per player, 6 to 10 parts each)

## Open questions

- none
