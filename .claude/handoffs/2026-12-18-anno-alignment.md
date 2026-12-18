# Anno 1602 alignment: Kontor demolition, workers, market supply, Kontor tiers

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none (done). Follow-ups: balance of tier I storage (30), AI colony Trading Post upgrades.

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

### WP-1 Trading Post demolition (DD-026) [x]
Agent: task-worker
Files: `Commands/DemolishBuildingCommand.cs`, settlement removal logic it needs (territory, storage, settlement state, island ownership), tests in `tests/IslandEconomyRTS.Tests`. Client: only if the demolish UI hides the action for the Trading Post.
Do: allow demolishing the settlement core when the settlement has no other buildings (roads, quays, bridges, planted fields/trees count as buildings? → roads/plants are removed with it; any real building blocks). Removing it dissolves the settlement: territory freed, island inventory lost, trade route stops pointing at it handled safely (route skips/warns), ships docked are released. Refund per existing demolition rule (50 %). Check save continuation.
Check: new tests + `dotnet test IslandEconomyRTS.slnx --nologo`.
Result:
- `DemolishBuildingCommand`: the Trading Post is allowed when no other building of its settlement exists (under construction counts; new public `HasOtherBuildings`). Otherwise InvalidTarget "demolish all other buildings on this island first".
- Execute for the core calls `AbandonSettlement`, which removes the settlement's carts and jobs and its roads/quays/bridges, plus the owner's vegetation in its territory. Docked ships are undocked (set to Idle). Then the TP is removed, 50 % coins are refunded (no goods, since the inventory is lost), the settlement leaves `State.Settlements`, and territory is recomputed. Trade routes need no change: they already flag StopDemolished. Ships heading there drop the dock order via HarbourSystem.
- No new serialized fields, so save and protocol versions are unchanged.
- Client `client/scripts/Build/BuildTool.cs`: the demolish preview uses `HasOtherBuildings` and warns that demolishing abandons the island.
- Tests: new `tests/.../Construction/TradingPostDemolishTests.cs` (success incl. roads/tree/carts/territory/dock/re-found, rejection, route warning, save continuation after and replay from before). `RoadTerritoryDemolishTests.Demolish_RejectsTradingPostForeignAndUnknown` was adjusted.
- Verified: full `dotnet test IslandEconomyRTS.slnx` passed (698/698). Client build succeeded. Godot smoke test not run.
- Leftover: no dedicated "settlement abandoned" event (BuildingDemolished only). An AI's `HomeSettlementId` may now point to a missing settlement, which is safe because the AI never demolishes its TP and lookups use TryGetValue.

### WP-2 Worker counts (DD-032) [x]
Agent: task-worker
Depends on: WP-1 (sequential, shared test project)
Files: `Content/Data/buildings.json`, `Content/Definitions.cs`, `ContentValidator.cs`, population/statistics code, snapshot + protocol codec if the snapshot gains a field, client HUD population label.
Do: add `workers` per building (Anno 1602 values where the research docs or reliable sources give them; otherwise sensible small values, documented in `docs/research/Anno1602.md`). Total population = residents + workers of completed, existing buildings (disabled buildings still count). Expose in snapshot / player stats; HUD shows total. Unlocks, taxes, victory unchanged.
Check: tests for the total; protocol/snapshot round-trip test; client build.
Result:
- `BuildingDefinition.Workers` (content field `workers`, default 0). buildings.json: 1–5 per building. These are rework values because the research docs have no Anno worker numbers, documented in `docs/research/Anno1602.md` "Arbeiterzahlen". Residences, the storage extension and the quarry have 0.
- Validator: workers >= 0, residences 0, production/public (except quarry sites) > 0. Content hash changes.
- `PopulationRules.PlayerResidents/PlayerWorkers/PlayerTotalPopulation` in `Systems/EconomyPopulation.cs` count completed buildings, disabled ones included. Unlocks, taxes, victory and AI are untouched.
- Snapshot/protocol unchanged: the snapshot carries full state and workers come from content, so there was no protocol bump.
- Client `UI/Hud.cs`: "Population N" now shows the total, with a "x residents + y workers" tooltip.
- Tests: new `tests/.../Economy/WorkerPopulationTests.cs` (4). Full `dotnet test` 702/702 green; client build ok. Godot not run.
- Leftover: no statistics screen exists yet that could show the total; only the HUD does. The feature matrix row "Arbeiter" is left for WP-5.

### WP-3 Marketplace as the only goods source (DD-033) [x]
Agent: task-worker
Depends on: WP-2
Files: `Systems/EconomyPopulation.cs`, AI planner (`Ai/SettlementPlanner.cs`, `Ai/MediumAi.cs`), scenarios, tests, client tooltips mentioning goods supply.
Do: goods needs count as satisfied only if the residence is covered by a Marketplace of its settlement (use the existing coverage rule for the market service). Uncovered houses get no goods (and their happiness/growth reacts as for missing goods). Make sure the AI places Marketplaces so its houses are covered; fix scenarios (chains) and tests.
Check: tests (covered vs. uncovered house), AI growth test still green, full test run.
Result:
- New balance field `goodsSupplyServiceId` (default/data "marketplace", validator requires a provider; content hash changes). `PopulationRules.IsGoodsSupplied` = `IsCovered` for that service.
- `PopulationSystem`: per interval each residence's coverage is computed once; only covered residences count towards demand and consume; uncovered ones get goods satisfaction 0 (happiness/growth/decline as if goods were missing). Class summary updated. No new serialized state, so no save/protocol bump.
- AI (`MediumAi.BuildColony`): colony now builds a Marketplace after its residences and focuses further residences on it. Home flow unchanged (already covered).
- Scenarios: `TwoIslands` colony (maritime/save_resume) gets a Marketplace, residences focused on it. Other dev scenarios were already covered.
- Client `BuildingPanel`: residence shows "No Marketplace in range: goods cannot reach this house". No client text claimed warehouse supply.
- Tests: PopulationFinanceTests (covered grows, no-market gets nothing + declines, only covered residence supplied; existing tests now place a Marketplace), T1 integration adds Marketplace (480 s, 4 carts), AI asserts home residences covered + colony Marketplace, scenario theory "every residence covered" (6 scenarios), validator test.
- Verified: `dotnet test IslandEconomyRTS.slnx` 711/711 green; client build ok; Godot win64 headless chains `--scenario-test` PASSED. Smoke test not run.
- Leftover: performance scenario places residences in block slots around one Marketplace (ring 11), so some may be uncovered (perf only, not asserted).

### WP-4 Trading Post tiers I–IV (DD-028, DD-034) [x]
Agent: task-worker
Depends on: WP-3
Files: content (trading post tier data, unlocks, costs, base capacity 30/50/75/100), `SettlementState` (tier), capacity computation, new `UpgradeTradingPostCommand` (registered, serialized, host-validated), save format + save version, protocol version, snapshot, client building panel (upgrade button, tier display), AI (upgrade when unlocked and affordable), starting cargo / scenario balance for base 30.
Do: as in DD-034. Unlock counts Settlers over all islands (50/150/300). Upgrade is instant like residence upgrade. Existing saves: load old settlements as tier I — or, if that breaks them due to the lower capacity, bump save version and reject/migrate per `docs/technical` save policy.
Check: tests for success, rejection (locked, unaffordable, not owner), capacity per tier, save continuation; codec round trip; client build.
Result:
- Content: `balance.tradingPostTiers` (name, storageCapacity 30/50/75/100, upgradeCost, unlock settlers 50/150/300) replaces `baseStorageCapacity`. The validator checks non-empty, rising capacity, tier I without cost/unlock, and costs and unlock tiers. Content hash changes.
- `SettlementState.TradingPostTier` (1-based, default 1). New `Systems/TradingPostRules.cs` (Current/NextTier, BaseCapacity, CheckUpgrade, Upgrade). `RecomputeCapacity` = tier base + extensions. New `UpgradeTradingPostCommand(BuildingId)` ("upgradeTradingPost"): instant, host-validated (owner, TP, max tier → InvalidTarget, NotUnlocked, coins, unreserved goods). New event `TradingPostUpgraded` is appended to the end of the enum.
- Versions: save format 8→9 (7/8 still load with tier I; their content hash differs anyway), protocol 11→12. The docs/technical/Multiplayer.md note is left for WP-5.
- Founding at tier I keeps the excess cargo on the ship (standard start: 44 wood stays aboard). Dev sandboxes (`ScenarioCatalog.Founded`: economy/population/two-island/finance) start home at the highest tier through the documented `ScenarioBuilder.SetTradingPostTier` shortcut. Chains/quick play stay at tier I.
- AI (`MediumAi.ManageTradingPosts`): upgrades only the home TP, and only after its colony trade route exists, when some good is ≥90 % full, it stays above the coin reserve, and it keeps 12 wood/tools plus the colony bricks. Upgrading earlier, or upgrading the colony, starved the colony test of coins and bricks.
- Client: BuildingPanel shows the tier, base storage, next tier cost, the Settlers requirement (have/need) and an "Upgrade Trading Post" button that calls `UiActions.UpgradeTradingPost`. The HUD toasts the upgrade event.
- Tests: new `Construction/TradingPostTierTests.cs` (10: content values, validator, founding overflow standard/rich, capacity per tier + extension, success I→IV, rejections with unchanged state, command JSON, save continuation + replay, old JSON without tier → I) and an AI upgrade test. Fixtures gained `Sites.SetTradingPostTier/ToLargeStorage/FoundedLargeStorage`; old 100-capacity tests use them, and founding/placement tests now expect 30.
- Verified: `dotnet test` 722/722, client build ok, Godot win64 smoke test PASSED, chains `--scenario-test` PASSED (the editor rewrote icon.svg.import and MainMenu.cs whitespace; both restored).
- Balance concerns: tier I (30) caps early stock hard (chains P1 sits at 30 cloth/tools). Players must unload the start ship in steps. The AI's TP upgrades come late (after the colony). Starting cargo is unchanged.

### WP-5 Docs and final verification [x]
Agent: inline
Do: feature matrix rows, GDD/technical doc notes (save/protocol versions), full verify incl. Godot checks if available.
Result:
Feature matrix rows (Kontor abreißen, Arbeiter, Marktplatz, Lager, Kontor ausbauen) and docs/technical/Multiplayer.md (save 9, protocol 12) updated. Verified: dotnet test 722/722, client build, Godot smoke + chains test (WP-4), TCP two-process network smoke passed with the Windows binary. Steam transport not checked (no Steam session here).

## Decisions

- 2026-12-18: DD-034 Kontor tiers 30/50/75/100, Anno costs, unlock at 50/150/300 Settlers — user choice.
- 2026-12-18: DD-032 workers count only in the displayed total population — user choice.
- 2026-12-18: WPs run sequentially — they share the test project, content JSON and snapshot code.

## Open questions

- none yet
