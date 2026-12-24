# Ship sails to the founding site on its own

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-1

## Goal

A click with the "Found settlement" tool on a site out of range sends the ship there; it founds as soon as it is in range (DD-109). Missing coins or cargo are reported at once, at any distance.

## Acceptance criteria

- [ ] Ship out of range sails and founds, cost paid once, at founding
- [ ] Any other ship order cancels it, shift-queued orders continue after founding
- [ ] Missing coins or goods are rejected at any distance with the exact amounts, the ship keeps its orders
- [ ] Site lost on the way: voyage ends with a message
- [ ] Tests, client build and smoke test green

## Constraints

- AI and pirates found as before (they only pick sites in range through `PlacementCheck.CheckFoundSettlement`).
- No founding in `ShipMovementSystem.Step`: the client prediction runs it too (`ShipMotionPreview`).

## Context pointers

- `src/IslandEconomyRTS.Simulation/Commands/FoundSettlementCommand.cs`, `World/PlacementCheck.cs` `CheckFoundSettlement`
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/FoundingVoyageSystem.cs` (new)
- `client/scripts/Build/BuildTool.cs` founding mode

## Work packages

### WP-1 Simulation: order kind, command, system, versions, tests [ ]
Agent: inline

### WP-2 Client: preview, messages, ship panel, smoke test [ ]
Agent: inline

### WP-3 Matrix and handoff [ ]
Agent: inline
