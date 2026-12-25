# Fire brigade goes from house to house

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none

## Goal

With several houses on fire the fire cart drove home after every single one. It now goes straight on to the next fire, works 5 seconds
at each (the fire holds still meanwhile) and shows a small jet of water (DD-129).

## Acceptance criteria

- [x] Cart goes from fire to fire, also from the way home, and never jumps
- [x] Extinguishing takes `fireExtinguishSeconds`; no spread and no burn-down meanwhile
- [x] Jet of water, cart turned to the house, fire fighter pumps; follows game speed and pause
- [x] Tests, client build, smoke test, TCP smoke green; lategame benchmark not more than 10 % slower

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

### WP-2 Client [x]
Agent: inline
Files: `SprayRenderer.cs` (new), `spray.gdshader` (new), `BuildingRenderer.cs`, `WorkMotion.cs`, `Materials.cs`, `GameRoot.cs`, panels, `ArtLab.cs`
Check: art lab `fire`, scenario `disasters`, smoke test, benchmark
Result: done. Pictures checked: art lab `fire` from two sides, picture series of `disasters` (now with two covered fires) from house to
house. 1667 tests, client build, headless smoke test and TCP network smoke passed. Lategame benchmark (town, town_wide, widest), old and new
in turns, twice each: no section slower. A single baseline measured while other work was running was up to 34 % off, do not use one.
Not checked: Steam, the panel texts in a picture.

## Decisions

- 2026-12-25: 5 seconds, fire holds still while it is put out (user, DD-129)
- 2026-12-25: "next" is the closest to the cart by straight line, ties by ascending id; reach stays that of the station
