# Worker animations: felling, harvesting, shearing, fisher and hunter

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none

## Goal

A tree or field stays full size until the worker has finished (today the simulation fells it on arrival). Every worker gets a
motion that fits the trade, a shepherd shears a sheep now and then, fisher and hunter get a visible figure.

## Acceptance criteria

- [x] Plant changes at walk + work, `ReadyTick` as before (yields unchanged), tests cover it
- [x] Own motion and tool per trade, tree shakes with each blow and topples at the end
- [x] Shepherd shears sheep, shorn sheep are thin, wool grows back in about 60 s
- [x] Fisher on his landing, hunter in the wood, presentation only
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke, chains scenario and network smoke green
- [ ] `lategame --bench` at most 10 % slower per section: met by all but `battle` (+11 % CPU, 211 -> 192 FPS, six runs each)

## Constraints

- Colours only from `ArtStyle`, check every look in a picture (`tools/build/art-shots.sh`)
- Poses follow the simulation ticks (pause, speed, loading), DD-122 doorstep hop stays
- No change to the save format. Do not commit `client/icon.svg.import` (was changed before this task)
- Run packages one after another

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/EconomyProduction.cs` `AdvanceHarvest`, `HarvestRules.cs` – felling moment
- `client/scripts/World/BuildingRenderer.cs` `Miner` – the walker figure, one arm motion for all
- `client/scripts/World/NatureRenderer.cs` – tree chunks · `Herd.cs`, `HerdRenderer.cs` – sheep
- `client/scripts/Game/SmokeTest.cs` `CheckHerds`, `CheckMiningRig` · `ArtLab.cs` lab scenes

## Work packages

### WP-1 Simulation: plant changes at the end of the work [x]
Agent: inline
Result: `Fell`/`Plant` at walk + work, growth counted from the start of the work, protocol 36, tests in `HarvestTests`, whole suite green.
### WP-2 Worker figure with a motion per trade, lab scene `--art-lab=workers` [x]
Agent: inline
Result: `WorkerFigure.cs` (was `Miner`), `WorkMotion.cs` (poses, spots, strokes end with the work), ten tools in `FigureKit`, smoke check of all trades, chains scenario green.
### WP-3 Tree shakes and topples [x]
Agent: inline
Result: `FellingRenderer.cs` draws the trees under the axe, `NatureRenderer.Lift` leaves them out of the forest, chains scenario requires a toppled tree, lab scene shows the fall.
### WP-4 Shepherd and shorn sheep [x]
Agent: inline
Result: `HerdShepherd.cs` (behaviour), thin body and shrinking fleece in `AnimalModels`/`HerdRenderer`, smoke check (shorn within five minutes, wool back in a minute, home while paused), lab `herds` shows shearing and carrying.
### WP-5 Fisher and hunter [x]
Agent: inline
Result: `HuntingTrips.cs` (read-only way for the hunter, four tests), fisher on `BuildingModels.FisherSpot`, line and fish, musket and bow. Chains scenario requires both to be seen, whole suite and TCP smoke green.
### WP-6 DD-124, GDD, matrix, art guide, final checks [x]
Agent: inline
Result: docs recorded. 1656 tests, smoke, chains and TCP smoke green. Figures were made cheaper after the bench (cached node state, no nodes for empty
hands, waiting fishers, single trees hidden instead of a new chunk). The simulation profile is unchanged. Not checked: Steam.

## Decisions

- 2026-12-25 (user): the tree stays full size, shakes with every blow and topples at the end, then the sapling shows.
- 2026-12-25 (user): shorn sheep are visibly thin, the wool grows back in about a minute.
- 2026-12-25 (user): fisher and hunter get a figure, presentation only.
- 2026-12-25: growth still counts from the start of the work, so yields and balancing stay exactly the same.

## Open questions

- none
