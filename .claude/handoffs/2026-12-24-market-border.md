# Marketplace over the territory border

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

A Marketplace needs only 3 footprint tiles in the own territory. The others must be free and unclaimed (DD-106).

## Acceptance criteria

- [x] 3 own tiles are enough, 2 are not, foreign or occupied tiles block, other buildings are unchanged
- [x] Preview is green over the border and marks the served houses
- [x] Tests, client build, smoke test and network smoke green

## Constraints

- The AI planner keeps looking for sites fully inside its territory (`SettlementPlanner.FootprintFree`).

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs` `AddBuildingItem`, `TerritoryStatus`: the rule
- `src/IslandEconomyRTS.Simulation/Content/Data/buildings.json`: `minTerritoryTiles`
- `client/scripts/Build/BuildTool.cs` `DrawReach`, `ProblemText`

## Work packages

### WP-1 Rule, client, tests, docs [x]
Agent: inline
Result: 1593 tests passed, client builds, `--smoke-test` (Marketplace over the border) and `network-smoke.sh` passed.

## Decisions

- 2026-12-24: 3 tiles is our own value. No source confirms the exact rule of Anno 1602.
