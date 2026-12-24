# Mid-game dev scenario

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

Dev scenario 15 "midgame": open it after a code change and see at once how the game looks and plays in the middle of
a match. 6 players on a randomly generated map with the default match settings. The player owns 3 islands with working
trade routes and an economy that carries itself, and has free land on the main island to build and try things.

## Acceptance criteria

- [x] `--scenario midgame` and the scenario screen start it; 1 human + 5 Medium AIs, `IslesMode.Random`
- [x] Match settings equal the match setup defaults (pirates, natives, disasters on, standard start)
- [x] Human: 3 settlements on 3 islands, trade routes with ships that really carry goods
- [x] Runs 30 game minutes on its own: no player input, positive balance, town keeps its tiers, stock does not run dry
- [x] Free buildable land in the home territory, coins and goods to build with
- [x] AIs have mid-game towns and keep playing
- [x] Works on other seeds too; `dotnet test IslandEconomyRTS.slnx` green, client builds, scenario starts headless

## Constraints

- Everything through commands / `ScenarioBuilder`, always built from the current content (no stored save)
- Simulation must not reference Godot, deterministic

## Context pointers

- `src/IslandEconomyRTS.Simulation/Scenarios/ScenarioCatalog.LateGame.cs` – closest template (Isles map, colonies, AI adoption)
- `src/IslandEconomyRTS.Simulation/Scenarios/ScenarioCatalog.cs` – catalog, chains helpers, `HomeRoute`
- `client/scripts/Menu/ScenariosScreen.cs`, `client/scripts/Menu/MatchSetupScreen.Settings.cs` – options, defaults
- `tests/IslandEconomyRTS.Tests/Scenarios/` – catalog and late game tests

## Work packages

### WP-1 Scenario in the simulation [x]
Agent: inline
Files: `ScenarioCatalog.MidGame.cs`, `ScenarioCatalog.cs`
Check: balance report over 30+ game minutes on several seeds
Result: map seeds 1 to 8 measured over 30 game minutes each with pirates, natives and disasters on: about +200 to +670
coins per minute, tiers hold, no good runs out, 320 to 700 free tiles at home. Builds in 1 to 4 s.

### WP-2 Tests, menu, docs [x]
Agent: inline
Files: `MidGameScenarioTests.cs`, `ScenarioTests.cs`, `ScenariosScreen.cs`, feature matrix, GettingStarted
Check: `verify` skill, start of the scenario
Result: menu option "Map seed", `--scenario-seed`, scenario started in a window and checked in screenshots (Windows).

## Decisions

- 2026-12-24: fixed default map seed 1, others by option, so two runs before and after a change are comparable
- 2026-12-24: route ships stay unarmed, armed ones fought pirates, sank and ended the route
- 2026-12-24: first pirate crew arrives at the start, as about 30 minutes into a normal match
- 2026-12-24: plantations without a workshop (spices, cocoa, grapes) get a road, carts do not collect there otherwise (DD-054)

## Open questions

- none
