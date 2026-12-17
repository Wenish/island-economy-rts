# Workers of all players visible, trees/fields in multiplayer (DD-013)

Status: active
Created: 2026-12-17 · Updated: 2026-12-17
Next step: WP-2 (task-worker) multiplayer replay test

## Goal

User: all workers of other players must be visible, and everything (DD-011/DD-012 trees, fields, harvest
workers, planting, clearing) must work well in multiplayer.

## Acceptance criteria

- [x] Client draws workers of every player regardless of exploration (BuildingRenderer), smoke check adapted.
- [ ] In-process host/guest replay test: both players with foresters and crop farms; guest submits PlantCommand
      and ClearVegetationCommand (incl. natural tree in own territory); host runs long enough for several
      fell/harvest/regrow cycles; guest replica state == host state, 0 resyncs, guest's commands ack'd, host sees
      guest plants and guest sees host's HarvestPath workers. Also a late join / snapshot mid-trip.
- [ ] Same scenario through the TCP transport if TcpTransportTests offers a session harness (CLAUDE.md: test both).
- [ ] `dotnet test` green, client build, smoke, chains scenario test, tools/build/network-smoke.sh pass.

## Context pointers

- tests/IslandEconomyRTS.Tests/Networking/ReplayTests.cs:11-24 Join/Same helpers, :57 AI + saved state replay
- tests/IslandEconomyRTS.Tests/Networking/TcpTransportTests.cs (TCP harness?)
- tests/IslandEconomyRTS.Tests/TestUtil.cs:24 TwoHumans(multiplayer)
- src/IslandEconomyRTS.Simulation/Scenarios/ScenarioBuilder.cs (FoundNearShip, Place, PlantAround, CompleteConstruction)
- src/IslandEconomyRTS.Simulation/Systems/HarvestRules.cs, EconomyProduction.cs:94-170 (transient lists rebuilt per tick
  from serialized state: Status, HarvestPath, ProductionTicks — checked, looks deterministic)
- src/IslandEconomyRTS.Networking/Session/ReplayChecksum.cs (SHA256 of the full state JSON)
- client/scripts/Sim/SimDriver.cs:221,229-256 guest GridVersion bumps on snapshot fingerprint / replay grid changes

## Work packages

### WP-1 Worker visibility [x]
Inline. BuildingRenderer no longer hides workers on unexplored islands; SmokeTest check now "idle worker hidden".

### WP-2 Multiplayer replay test for trees and fields [ ]
Agent: task-worker
Files: tests/IslandEconomyRTS.Tests/Networking/HarvestReplayTests.cs (new). Simulation/networking code only if the
test exposes a real bug (then fix it minimally and describe it in Result).
Check: new tests green, full `dotnet test` green.
Result:

## Decisions

- 2026-12-17: DD-013 workers of all players are visible regardless of exploration — user request.
