# Development scenario: all production chains, player and AI

Status: active
Created: 2026-12-17 · Updated: 2026-12-17
Next step: WP-1 (task-worker).

## Goal
New dev scenario 9 `chains` "Production Chains": the human player (west_isle) and one Medium AI (player 2, east_isle) each start with every production chain already built and running, so DD-008 (quarry/stonemason), DD-009 (carriers, producers without road) and DD-010 (diagonal walking) can be watched and tested. The AI keeps playing from there.

## Acceptance criteria
- [ ] ScenarioCatalog entry 9 `chains` (menu + `--scenario chains`), description in English like the others.
- [ ] Per player, home island: wood (forester), fish, cloth (sheep farm → weaver), bricks (quarry on rock + 2 stonemasons in walking range 7), food (grain farm → windmill → bakery; cattle farm → butcher), iron/tools (iron mine on surveyed iron rock with road at portal → iron smelter → tool smith), marketplace, residences upgraded to settlers so all unlocks hold (iron needs 120 settlers), chapel. Producers placed without roads where DD-009 allows, processors within FetchRadius of their producer.
- [ ] Sugar chain: player 1 gets a colony on sugar_isle with sugarcane plantation + distillery (only island with sugarcane fertility). AI gets the same chain only if a site exists without conflicting; otherwise document.
- [ ] Every processor has a source in reach (CarrierRules.FindSource) right after setup; after ~3 game minutes each chain has produced its end good (test).
- [ ] AI player 2 is a real AI slot (MatchConfigs.Singleplayer aiCount 1) and its MediumAi continues without rejected commands for a few minutes (test).
- [ ] ScenarioTests extended; dotnet test green; client build + smoke; check client ScenariosScreen lists it.

## Constraints
- Use ScenarioBuilder (commands + documented shortcuts), planner FindSite. Add builder helpers rather than ad-hoc state edits. Deterministic.
- Unlocks: Definitions.cs:147 BuildingUnlock MinResidents per tier; find how the check counts residents (PlacementCheck / unlock rules) and satisfy it via residences + UpgradeResidences + FillResidences.
- Don't change balance or content data.

## Context pointers
- src/IslandEconomyRTS.Simulation/Scenarios/ScenarioCatalog.cs (catalog, Founded, TwoIslands, BuildEconomy usage)
- src/IslandEconomyRTS.Simulation/Scenarios/ScenarioBuilder.cs (Place, FoundNearShip, UpgradeResidences, FillResidences)
- src/IslandEconomyRTS.Simulation/Ai/SettlementPlanner.cs (FindSite handles quarry, iron mine, FetchRadius reach), Ai/MediumAi.cs, Ai/AiContentIds.cs
- src/IslandEconomyRTS.Simulation/Systems/CarrierRules.cs, QuarryRules.cs
- tests/IslandEconomyRTS.Tests/Scenarios/ScenarioTests.cs
- client/scripts/Menu/ScenariosScreen.cs, client/scripts/Core/LaunchOptions.cs
- Map: Content/Maps/archipelago_01.json islands west_isle (start, grain, iron), east_isle (start, grain, iron), sugar_isle (grain, sugarcane), timber_isle.

## Work packages
### WP-1 Scenario [ ]
Agent: task-worker. Files: Scenarios/*, tests/Scenarios/*, client menu only if it hard-codes the scenario count.
Check: dotnet test; client build; smoke test; launch `--scenario chains` headless with --quit-after if supported.
Result:

## Decisions
## Open questions
