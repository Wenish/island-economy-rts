# Workers of all players visible, trees/fields in multiplayer (DD-013)

Status: done
Created: 2026-12-17 · Updated: 2026-12-17
Next step: none (done)

## Goal

User: all workers of other players must be visible, and everything (DD-011/DD-012 trees, fields, harvest
workers, planting, clearing) must work well in multiplayer.

## Acceptance criteria

- [x] Client draws workers of every player regardless of exploration (BuildingRenderer), smoke check adapted.
- [x] In-process host/guest replay test: both players with foresters and crop farms; guest submits PlantCommand
      and ClearVegetationCommand (incl. natural tree in own territory); host runs long enough for several
      fell/harvest/regrow cycles; guest replica state == host state, 0 resyncs, guest's commands ack'd, host sees
      guest plants and guest sees host's HarvestPath workers. Also a late join / snapshot mid-trip.
- [x] Same scenario through the TCP transport if TcpTransportTests offers a session harness (CLAUDE.md: test both).
- [x] `dotnet test` green, client build, smoke, chains scenario test, tools/build/network-smoke.sh pass.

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

### WP-2 Multiplayer replay test for trees and fields [x]
Agent: task-worker
Files: tests/IslandEconomyRTS.Tests/Networking/HarvestReplayTests.cs (new). Simulation/networking code only if the
test exposes a real bug (then fix it minimally and describe it in Result).
Check: new tests green, full `dotnet test` green.
Result: New HarvestReplayTests.cs (3 tests, ~1.5 s). Setup: TwoHumans(multiplayer) and ScenarioBuilder per player
(found, BuildEconomy with foresters and grown trees, settlers via UpgradeAllResidences for the grain unlock, grain farm
with ripe fields). DevMode is on only during setup. (1) In-process: guest plant on the host's territory is rejected
(ack false, no vegetation or coin change); guest trees, fields and clearing of an own field plus a natural tree are
ack'd and applied. 10k ticks: for each player at least one tree and one field is felled or harvested and grows back,
grain and wood stock rise, both states hold the other player's HarvestPath workers. Same state, 0 resyncs.
(2) Late join while workers are mid-trip (snapshot), 3k ticks, Same, 0 resyncs. (3) TCP variant through a local
Listen/Connect harness (SessionTests pattern; TcpTransportTests has no session harness), 2k ticks, Same, 0 resyncs.
No desync or sim bug found; no src changes. Full `dotnet test`: 358 passed.

## Decisions

- 2026-12-17: DD-013 workers of all players are visible regardless of exploration — user request.

## Verification

- 2026-12-17: 358 tests, client + Godot build, smoke, chains scenario test, tools/build/network-smoke.sh PASSED. Steam transport not checked.
