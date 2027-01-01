# Field cats

Status: done
Next step: none

## Goal
Rare little cats stroll and sleep on the fields of crop farms. A farmer who comes close wakes a sleeping cat, it gets up and walks on.
Presentation only (DD-178).

## Acceptance criteria
- About every 6th crop farm has a cat, out for about half of the time. None in rain.
- Look, place and sleep are the same for every client without a message. Only after waking they may differ for the rest of a slot.
- No section of the performance test gets more than 10 % slower.
- Tests, client build and smoke test are green, pictures checked.

## Context pointers
- Pattern: `client/scripts/World/Residents/StreetLife.cs` (pure), `ResidentRenderer.cs` (drawing), `World/AnimalBatch.cs`, `World/Art/AnimalModels.cs`
- Farmers: `src/IslandEconomyRTS.Simulation/Systems/HarvestRules.cs` (`GetWorker`)
- Godot on this PC: `tools/godot/Godot_v4.8-stable_mono_win64`

## Work packages
- [x] WP-1 DD-178, GDD, feature matrix row
- [x] WP-2 `World/FieldCats.cs` (no Godot) with `tests/.../World/FieldCatsTests.cs`
- [x] WP-3 Cat model, `FieldCatRenderer`, `GameRoot`, `--art-lab=cats`, pictures
- [x] WP-4 Smoke test, performance test, art guide, matrix to `umgesetzt`

## Result
- 2023 tests, client build and smoke test (`CheckCats`) green. Pictures: `--art-lab=cats`, `--scenario lategame`. Screenshots print where cats are.
- Performance (`lategame`, high, 50 farms with a cat): 0.04 ms per frame, 0.08 ms in the battle. Battle and zoom, median of four alternating
  runs: 6.33 / 6.46 and 5.30 / 5.39 ms per frame. p99 not worse. The first version took 0.25 ms in the battle, because it looked at all farms
  after every change of the map.
- Not checked: a real match between two PCs. That two clients see the same is covered by the unit and smoke tests.

## Decisions
- Stops follow from the field tiles, never from the growth: growth changes within a slot, a late client would see another cat.
- Cats sleep at the outer edge of the field, ripe grain is higher than a cat.
- A worker wakes a cat from 1.5 tiles and it gets up within 1.5 s (planned 1.1 and 2.2): otherwise he stands on it before it leaves.
- Slots of 200 s instead of 240: with the short ways around a grain farm a cat would be out for only a third of the time.
