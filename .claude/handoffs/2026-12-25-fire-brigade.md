# Fire brigade goes from house to house

Status: active
Created: 2026-12-25 · Updated: 2026-12-25
Next step: WP-2

## Goal

With several houses on fire the fire cart drove home after every single one. It now goes straight on to the next fire, works 5 seconds
at each (the fire holds still meanwhile) and shows a small jet of water (DD-129).

## Acceptance criteria

- [ ] Cart goes from fire to fire, also from the way home, and never jumps
- [ ] Extinguishing takes `fireExtinguishSeconds`; no spread and no burn-down meanwhile
- [ ] Jet of water, cart turned to the house, fire fighter pumps; follows game speed and pause
- [ ] Tests, client build, smoke test, TCP smoke green; lategame benchmark not more than 10 % slower

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/FireSystem.cs`: rules, dispatch, `GetFireCart`
- `client/scripts/World/BuildingRenderer.cs`: `FireCart`
- `client/scripts/World/PuffRenderer.cs`: model for the jet

## Work packages

### WP-1 Simulation and tests [x]
Agent: inline
Files: `FireSystem.cs`, `BuildingState.cs`, balance (json, definition, validator), `Messages.cs`, `SaveGameSerializer.cs`, `Disasters` tests
Check: `verify sim`
Result: done, protocol 38, save format stays 20 (optional `FireCartWorkTicks`). New tests in `FireCartTests.cs`, all 1667 tests pass.

### WP-2 Client [ ]
Agent: inline
Files: `SprayRenderer.cs` (new), `spray.gdshader` (new), `BuildingRenderer.cs`, `WorkMotion.cs`, `Materials.cs`, `GameRoot.cs`, panels, `ArtLab.cs`
Check: art lab `fire`, scenario `disasters`, smoke test, benchmark
Result:

## Decisions

- 2026-12-25: 5 seconds, fire holds still while it is put out (user, DD-129)
- 2026-12-25: "next" is the closest to the cart by straight line, ties by ascending id; reach stays that of the station
