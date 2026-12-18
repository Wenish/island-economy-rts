# Anno 1602 alignment: Kontor demolition, workers, market supply, Kontor tiers

Status: active
Created: 2026-12-18 · Updated: 2026-12-18
Next step: WP-1 (task-worker)

## Goal

Implement the design decisions that align the rework with Anno 1602: DD-026 (demolish the Trading Post on an
otherwise empty island), DD-032 (worker counts per production building, shown in the total population only),
DD-033 (residences get goods only from a Marketplace in range), DD-028/DD-034 (Trading Post tiers I–IV with base
storage 30/50/75/100 per good, +50 per storage extension). Then update the feature matrix.

## Acceptance criteria

- [ ] Trading Post can be demolished when the player has no other building on that island; rejected otherwise. Tests for success, rejection, save continuation.
- [ ] Every production/public building has a `workers` value in content; total population (residents + workers of completed buildings) appears in the snapshot and HUD. Unlocks, taxes and victory still use residents only.
- [ ] Goods needs of a residence are satisfied only if it is covered by a Marketplace (market supply service) of its settlement; Trading Post and storage extensions no longer supply. AI still grows (builds Marketplaces near houses).
- [ ] Trading Post tiers I–IV (command to upgrade, costs and unlocks per DD-034), base storage 30/50/75/100, +50 per storage extension; save and protocol versions bumped where serialized state changes; client shows the upgrade action and the tier.
- [ ] Starting cargo / scenarios / AI still work with base storage 30 (excess stays on the ship or is rebalanced).
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test and chains scenario test pass (if Godot is available on this Windows machine; otherwise record that it was skipped).
- [ ] Feature matrix rows updated (Kontor abreißen, Arbeiter, Marktplatz als Warenquelle, Lager, Kontor ausbauen).

## Constraints

- CLAUDE.md: Simulation must not reference Godot; mutations only via commands in `GameSimulation`; register commands, validate ownership on host; tests for success, rejection, save continuation; balance in `Simulation/Content/Data`; review save and protocol versions for every serialized change; stable iteration, no wall-clock.
- Decisions: `docs/DesignDecisions.md` DD-026, DD-028, DD-032, DD-033, DD-034. GDD §4.2, §5.1, §6.4, §7.4.
- Subagents don't commit. Orchestrator commits per WP.
- Windows machine: Godot path in CLAUDE.md is macOS; check `tools/godot` for a Windows binary before skipping Godot checks.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Commands/DemolishBuildingCommand.cs:11,23` – rejects `IsSettlementCore` today.
- `src/IslandEconomyRTS.Simulation/Systems/EconomyPopulation.cs:27-31` – class summary: goods distributed by any warehouse; service coverage model (Marketplace, Chapel); `:233` service need satisfaction via `PopulationRules.IsCovered`.
- `src/IslandEconomyRTS.Simulation/State/SettlementState.cs:24-25` – `Capacity` (base + storage extensions), recomputed when buildings change.
- `baseStorageCapacity` in `Content/Data/balance.json:8`; used in `Commands/FoundSettlementCommand.cs`, `Systems/ConstructionRules.cs`, `Content/Definitions.cs`, `Content/ContentValidator.cs`, `tests/.../Content/ContentTests.cs`.
- `Commands/EconomyCommands.cs:10` – `UpgradeResidenceCommand`, a model for an in-place upgrade command.
- Protocol version: `src/IslandEconomyRTS.Networking/Protocol/Messages.cs:14` (= 11).
- Anno data: `docs/research/Anno1602.md:20,103-105` (Kontor I–IV costs).
- AI: `src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs`, `Ai/SettlementPlanner.cs`.
- Starting cargo: `Content/Data/starting_conditions.json`.

## Work packages

### WP-1 Trading Post demolition (DD-026) [ ]
Agent: task-worker
Files: `Commands/DemolishBuildingCommand.cs`, settlement removal logic it needs (territory, storage, settlement state, island ownership), tests in `tests/IslandEconomyRTS.Tests`. Client: only if the demolish UI hides the action for the Trading Post.
Do: allow demolishing the settlement core when the settlement has no other buildings (roads, quays, bridges, planted fields/trees count as buildings? → roads/plants are removed with it; any real building blocks). Removing it dissolves the settlement: territory freed, island inventory lost, trade route stops pointing at it handled safely (route skips/warns), ships docked are released. Refund per existing demolition rule (50 %). Check save continuation.
Check: new tests + `dotnet test IslandEconomyRTS.slnx --nologo`.
Result:

### WP-2 Worker counts (DD-032) [ ]
Agent: task-worker
Depends on: WP-1 (sequential, shared test project)
Files: `Content/Data/buildings.json`, `Content/Definitions.cs`, `ContentValidator.cs`, population/statistics code, snapshot + protocol codec if the snapshot gains a field, client HUD population label.
Do: add `workers` per building (Anno 1602 values where the research docs or reliable sources give them; otherwise sensible small values, documented in `docs/research/Anno1602.md`). Total population = residents + workers of completed, existing buildings (disabled buildings still count). Expose in snapshot / player stats; HUD shows total. Unlocks, taxes, victory unchanged.
Check: tests for the total; protocol/snapshot round-trip test; client build.
Result:

### WP-3 Marketplace as the only goods source (DD-033) [ ]
Agent: task-worker
Depends on: WP-2
Files: `Systems/EconomyPopulation.cs`, AI planner (`Ai/SettlementPlanner.cs`, `Ai/MediumAi.cs`), scenarios, tests, client tooltips mentioning goods supply.
Do: goods needs count as satisfied only if the residence is covered by a Marketplace of its settlement (use the existing coverage rule for the market service). Uncovered houses get no goods (and their happiness/growth reacts as for missing goods). Make sure the AI places Marketplaces so its houses are covered; fix scenarios (chains) and tests.
Check: tests (covered vs. uncovered house), AI growth test still green, full test run.
Result:

### WP-4 Trading Post tiers I–IV (DD-028, DD-034) [ ]
Agent: task-worker
Depends on: WP-3
Files: content (trading post tier data, unlocks, costs, base capacity 30/50/75/100), `SettlementState` (tier), capacity computation, new `UpgradeTradingPostCommand` (registered, serialized, host-validated), save format + save version, protocol version, snapshot, client building panel (upgrade button, tier display), AI (upgrade when unlocked and affordable), starting cargo / scenario balance for base 30.
Do: as in DD-034. Unlock counts Settlers over all islands (50/150/300). Upgrade is instant like residence upgrade. Existing saves: load old settlements as tier I — or, if that breaks them due to the lower capacity, bump save version and reject/migrate per `docs/technical` save policy.
Check: tests for success, rejection (locked, unaffordable, not owner), capacity per tier, save continuation; codec round trip; client build.
Result:

### WP-5 Docs and final verification [ ]
Agent: inline
Do: feature matrix rows, GDD/technical doc notes (save/protocol versions), full verify incl. Godot checks if available.
Result:

## Decisions

- 2026-12-18: DD-034 Kontor tiers 30/50/75/100, Anno costs, unlock at 50/150/300 Settlers — user choice.
- 2026-12-18: DD-032 workers count only in the displayed total population — user choice.
- 2026-12-18: WPs run sequentially — they share the test project, content JSON and snapshot code.

## Open questions

- none yet
