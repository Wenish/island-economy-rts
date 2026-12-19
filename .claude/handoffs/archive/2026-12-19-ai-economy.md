# AI economy catch-up (medium AI follows the Anno 1602 economy)

Status: done
Created: 2026-12-19 · Updated: 2026-12-19
Next step: None.

## Goal

The medium AI keeps up with the economy that now follows Anno 1602: it handles ruins, fire station and
doctor (DD-049). It also builds the meat, bread and tool chains, provides the next tier's services, and
moves from settlers to citizens with cash crops and a colony chosen by fertility. Follow-up to
2026-12-19-fire-plague.

## Acceptance criteria

- [x] AI ignores ruins in its census/upgrades/roads/carrier context and demolishes ruins (no rejected commands)
- [x] AI builds fire stations once unlocked so its houses are covered; doctor after 50 citizens, earlier if plague hits uncovered houses
- [x] AI builds cattle farm + butcher and grain farm + windmill + bakery for food; iron mine + smelter + toolsmith when iron exists
- [x] AI builds tavern and school when unlocked and needed
- [x] AI reaches citizens (≥ 60 citizen residents in ~60–70 simulated min on a standard map) with alcohol + spices or tobacco supplied
- [x] Colony island chosen by missing crop fertility (climate north/south); trade route cargo derived from chains
- [x] Rejections stay ≤ 1/50 commands, determinism + save/load tests also with disasters on, skirmish 35-min gate still green
- [x] Feature matrix row "KI-Wirtschaft" (section 12) updated
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds

## Constraints

- Deterministic: content-list or id order, no new RNG, ties to lowest id; same commands as humans; validate before issuing
- Cheap: one Census per settlement per decision, coverage checks only for missing services, ≤ MaxParallelConstructions placements + 3 demolitions per decision
- Unlock checks via `Unlocked()` (data), never hardcoded thresholds; derive goods from tiers.json where possible
- AiState changes are save-format changes (avoid unless needed; WP-4 only)

## Context pointers (src/IslandEconomyRTS.Simulation/Ai/)

- `AiSystem.cs:15-26` new MediumAi per decision; `State/WorldStates.cs:24-53` AiState (Memory cooldowns, "short:", "nosite:")
- `MediumAi.cs:491-518` Develop step order; `:580` BuildHome; `:617-700` NextHomeBuilding (weaver pair pattern :645-673, chapel :674, marketplace :687); `:527-575` TryBuild; `:520` Unlocked
- `SettlementPlanner.cs:413-456` carrier context places processors near producers by recipe; `:83` ConditionalWeakTable cache pattern; `:364` fertility check
- `MediumAi.cs:1217-1298` Census (food/cloth hardcoded :1259-1275; ruins counted :1239-1251)
- `MediumAi.cs:850-890` ManageUpgrades (cloth tier only; SetAutoUpgrade on ruins :871 → rejection); `:901` MaxHomeResidences
- `MediumAi.cs:702-721` BuildColony (sugar only), `:276-280` + `:1184` colony island ranking by sugarcane, `:1010-1026` route cargo, `:1036-1076` ManageMainShip buys tools/wood/bricks, `:916` ClothSupplyFor, `:1094` ColonyBricks, `:757` FixRoads
- Fire/plague APIs: `Systems/FireSystem.cs:104` FireRules.Covers, `Systems/PlagueSystem.cs:24` PlagueRules.IsInfected, `Systems/EconomyPopulation.cs:92` PopulationRules.IsCovered
- Tests: `tests/IslandEconomyRTS.Tests/Ai/AiTests.cs` (settlers 15 min :36, colony+route :140, AI vs AI no rejections :161, determinism :178, save/load :190), `SkirmishAiTests.cs:24`, `GeneratedMapAiTests.cs:82,104`; all use `.Calm()` (`TestUtil.cs:26`)

## Work packages

### WP-1 Ruins, fire station, doctor, generic demand [x]
Agent: task-worker
Do: Census skips IsRuin and collects `Ruins`; `ClearRuins` after FixRoads (≤ 3 per decision, lowest id, home + colony, DemolishBuildingCommand); ManageUpgrades, FixRoads, CollectCarrierContext skip ruins. Replace hardcoded food/cloth demand with `Demand[good]` from tiers.json needs (current tier + next tier per house). `ServiceGaps` via IsCovered. `ManageSafety`: fire station for the lowest-id uncovered residence once unlocked (cap 1 + Residences/20); doctor likewise, prioritised when an infected house is uncovered.
Tests: hand-placed ruin demolished within 2 decisions without rejection; AI-only with disasters ON (seed 3, 30 min): fire station built, settler houses covered, rejections ≤ 1/50; existing AI tests green.
Result:
- MediumAi.cs: Census excludes ruins from Buildings/counts (so FixRoads, TendPlants, ManageUpgrades, BuildColony skip them) and lists `Ruins`; `ClearRuins` (home after FixRoads, colony in BuildColony, ≤ 3 total, validated). Census `Demand`/`CommittedDemand` per need key from tiers.json (next-tier goods only if the current tier lacks them, so food/cloth values are identical); `ServiceGap(serviceId)` lazy + cached via IsCovered. `ManageSafety` before BuildHome, only when `Match.DisastersEnabled` (calm tests unchanged): urgent doctor (uncovered infected house, no reserve), fire station, doctor; services by ServiceId + Unlocked, cap 1 + Residences/20, waits while one is under construction, keeps reserve/4.
- SettlementPlanner.cs: CollectCarrierContext skips ruins.
- New tests/IslandEconomyRTS.Tests/Ai/AiDisasterTests.cs (2 tests). Ai filter 43/43, full suite 961/961 green.
- Finding (out of scope, needs a decision): with disasters on the plague is endemic for settlers. Seed 3: outbreak at min 10, all 30 houses infected by min 12, reinfected right after recovering (spread 0.25 per 10 s, radius 6), residents 121 -> 30 (1 per house) until min 30, treasury goes negative. The doctor unlocks only at 50 citizens, so neither the AI nor a human can stop it. Rebalance DD-049 (e.g. immunity after recovery, lower spread, or an earlier doctor) before WP-3's citizens goal is reachable with disasters on.

### WP-1b Plague rebalance (DD-050) [x]
Agent: task-worker
Files: Systems/PlagueSystem.cs, ResidenceState (State/BuildingState.cs), balance.json + BalanceDefinition + ContentValidator, Save/SaveGameSerializer.cs comment, tests/.../Disasters/PlagueTests.cs, Scenarios/ScenarioCatalog.cs (disasters scenario), tests/.../Scenarios/DisastersScenarioTests.cs, tests/.../Ai/AiDisasterTests.cs
Do: per DD-050 (docs/DesignDecisions.md top): `plagueSpreadChance` 0.05; new `plagueImmunitySeconds` 900 → new ResidenceState field (e.g. `PlagueImmuneTicks`, JsonIgnore default) set on recovery/heal, counted down, immune houses can't be infected; outbreak and spread only to houses whose owner has the doctor unlocked (ConstructionRules.IsUnlocked on the doctor building def) AND whose tier is citizens or higher (tier order from tiers.json, not hardcoded index if avoidable; tier id "citizens" may come from the doctor's unlock tier). Save format: field is optional; keep format 11 (introduced today, unreleased) but update the version comment. Make the disasters dev scenario still show plague (its infected houses must be citizens+ and the player must have the doctor unlocked; adjust scenario setup). Add tests: immunity blocks reinfection, pioneers/settlers never infected, no outbreak before doctor unlock. Re-check the AI disaster test (seed 3, 30 min) and note resident numbers.
Check: dotnet test green, client build.
Result: plagueSpreadChance 0.05, new plagueImmunitySeconds 900 (balance.json, BalanceDefinition, validator >= 0).
ResidenceState.PlagueImmuneTicks (optional JSON, format 11 kept, comment updated) set in PlagueRules.End, counted down per
check; CanBeInfected requires 0 (FireSystem ruin resets it). New PlagueRules.DoctorDefinition/MinTierOrder (doctor unlock
tier order)/DoctorUnlocked/IsSusceptible; spread sources, targets and outbreaks only susceptible houses (owner-unlock cached
per check, no draws when none). Disasters scenario: the 2 plague houses + 3 uncovered neighbours are citizens (75 res.),
alcohol stocked, fires avoid them. Tests: PlagueTests Town uses full citizen houses + 3 new tests (immunity, pioneers/
settlers, no outbreak before unlock); DisasterSetupTests values; DisastersScenarioTests asserts susceptibility. Client
BuildingPanel shows remaining immunity. dotnet test 964/964 green, client build ok. AI disaster test (seed 3, 30 min):
fires 2, burned 0, plague outbreaks 0, settlers 180 + pioneers 5, rejected 0/220. Leftover: feature matrix plague row (DD-050) not updated.

### WP-2 Data-driven chains: food, tools, services [x]
Depends on: WP-1
Agent: task-worker
Do: static `AiEconomyModel` per ContentDatabase (ProducersOf, UpstreamOf, RatePerMinute); `NextChainBuilding(good, wantedRate)` with the producer/processor pairing pattern; second food chain (cattle+butcher, then grain+windmill+bakery) when fishers are capped or have no site; tool chain when iron exists (smelter at mine entrance, extra forester, toolsmith), lower trader tool purchases once toolsmiths produce; services of the next tier (tavern, school) where ServiceGaps > 0.
Tests: AI-only 45 min: meat or bread chain produces food, toolsmith produces when map has iron; tavern and school appear after unlock; regression gates.
Result: New Ai/AiEconomyModel.cs (cached per ContentDatabase, precomputed and read-only: ProducersOf, ChainHeadsOf sorted shortest chain first so butcher comes before bakery, ChainMembers, IsMaterial = good appears in build costs, RatePerMinute, IslandSupports, UnitsFor with slack 0.15).
MediumAi: Census.PlannedDemand (auto-upgrade houses planned at their next tier's full size). After the colony exists (or a colony attempt failed), the end of NextHomeBuilding goes to NextEconomyBuilding: food chains while PlannedDemand food > FoodSupply, then the tool chain (MaxToolMakers 1, island has iron and is explored), then NextService (tier services except market, chapel, fire, doctor; cap 1+Res/15). The generic `Chain()` builds upstream for one more unit next to the newest consumer, then the processor next to its newest upstream (smelter at the mine entrance). Material inputs such as wood get a producer near the processor only when no producer or warehouse is in reach (memory key "feed:<id>:<good>"). Ready() waits for coins and goods and marks "short:" so the ship buys them.
Fishers still come first, up to MaxFishers 8, on their own supply only. The residence growth gate uses the total food supply. Once own tool makers produce, the ship buys tools below 6 (or below 12 when short) up to 20. Economy buildings without a site retry after 300 s, and EconomyWaitsForSite also triggers Marketplace expansion.
Tests: new Ai/AiChainTests.cs (model; seed 3 AI-only 45 min, ~5 s: butcher produces food, mine, smelter and tool smith produce, tavern and school built, 0 rejections; determinism plus save/load with disasters on, 28+8 min). Two tests fail only because the bounded 64-entry log fills with tax lines. AiTests colony test and ChainsScenarioTests now scan the log during the run; no thresholds changed. Ai filter 49/49, full suite 967/967, client build ok.
Leftovers for WP-3: cloth starves from about min 39 on seed 3 (baseline too). Sheep farms run at 0.39 and 0.11 pasture efficiency, but the weaver plan assumes full pasture, so settlers swing between 120 and 180. Seed 3's home island fills up, so no 3rd tavern, school or Marketplace fits. The smelter gets about 1 ore/min from one mine, enough for the tool smith.

### WP-3 Settlers → citizens, cash crops, colony by fertility [x]
Depends on: WP-2
Agent: task-worker
Do: generic upgrade gate (supply ≥ demand for the target tier's growth goods, upgrade materials in stock, required services cover the house); alcohol + spices or tobacco (pick the target whose crop fertility is available); crop choice home vs. colony; colony island ranking by missing crops; BuildColony over colony crops; trade route stops from the model (UpdateTradeRouteCommand when the crop set changes); raise MaxHomeResidences once citizens unlock; stonemason count by brick demand.
Tests: AI-only standard map ~60–70 min: ≥ 60 citizens, no downgrades; north/south climate: colony on an island with the missing crop; doctor after 50 citizens.
Result:
- Reconciled the partial implementation: `MediumAi.Citizens.cs` derives cash-crop groups and chain choices from content, plans home/colony production by fertility, ranks and surveys colony islands by missing crops, merges crop cargo into existing routes, raises the residence cap for citizens, gates upgrades by production/stock/services, and adds pasture-aware cloth plus demand-based stonemasons.
- MediumAi/SettlementPlanner integration adds bounded service placement, minimum pasture efficiency, demand-aware home chains, colony cash-crop construction and stronger route/colony selection. AiCitizensTests covers 60 citizens in 60 min with no downgrades/rejections, doctors with disasters, and north/south crop-driven colonies.
- Verification: WP-3 focused tests 3/3, all AI tests 49/49, ChainsScenarioTests 2/2. `git diff --check` clean.

### WP-4 Merchants/aristocrats (optional, later) [ ]
Cocoa, cotton→weaver, tailor, gold→goldsmith, church, bathhouse, college, theatre. A second colony needs AiState.ColonySettlementIds (save format). Decide with the user before starting.

### WP-5 Docs [x]
Agent: inline
Do: feature matrix section 12 "KI-Wirtschaft", close handoff.
Result: KI-Wirtschaft row now documents food, tools, safety, services, citizens, fertility-based colony/crops, route cargo and the merchant/aristocrat gap. Full verification: 970/970 tests; client build 0 warnings/errors.

## Decisions

- 2026-12-19: Plan from the Plan agent accepted: WP-1..3 now, WP-4 only after asking the user.

## Open questions

- WP-4 scope (merchants/aristocrats, second colony) — ask the user after WP-3.
