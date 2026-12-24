# Ship sails to the founding site on its own

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

A click with the "Found settlement" tool on a site out of range sends the ship there; it founds as soon as it is in range (DD-109). Missing coins or cargo are reported at once, at any distance.

## Acceptance criteria

- [x] Ship out of range sails and founds, cost paid once, at founding
- [x] Any other ship order cancels it, shift-queued orders continue after founding
- [x] Missing coins or goods are rejected at any distance with the exact amounts, the ship keeps its orders
- [x] Site lost on the way: voyage ends with a message
- [x] Tests, client build and smoke test green

## Constraints

- AI and pirates found as before (they only pick sites in range through `PlacementCheck.CheckFoundSettlement`).
- No founding in `ShipMovementSystem.Step`: the client prediction runs it too (`ShipMotionPreview`).

## Context pointers

- `src/IslandEconomyRTS.Simulation/Commands/FoundSettlementCommand.cs`, `World/PlacementCheck.cs` `CheckFoundSettlement`
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/FoundingVoyageSystem.cs` (new)
- `client/scripts/Build/BuildTool.cs` founding mode

## Work packages

### WP-1 Simulation: order kind, command, system, versions, tests [x]
Agent: inline
Result: 1607 tests passed (10 new in `FoundingVoyageTests`). Save format 20, protocol 34.

### WP-2 Client: preview, messages, ship panel, smoke test [x]
Agent: inline
Result: client builds, `--smoke-test` (missing cargo, voyage out of range) and `network-smoke.sh` passed, preview checked in pictures. Steam not checked.

### WP-3 Matrix and handoff [x]
Agent: inline
