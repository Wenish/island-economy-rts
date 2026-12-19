# Update the development scenarios for the new features

Status: active
Created: 2026-12-19 · Updated: 2026-12-19
Next step: WP-2 (chains route) and WP-4 (AI skirmish stability) in parallel, then WP-3 Godot checks.

## Goal

User: "Go through the develop scenarios and update them so they show the added features and work again as
intended." Since the scenarios were written, the game changed a lot: houses 2/6/15/25/40 (DD-045), five tiers and
Anno unlock thresholds (DD-046), downgrades after 180 s (DD-047), all Anno chains incl. hunter, vineyard, cotton,
cocoa, tailor, gold, weapons (DD-044), climate mode, Kontor tiers, market-only supply (DD-033).

## Acceptance criteria

- [ ] Each scenario does what its description in `ScenarioCatalog.All` says, after 5+ game minutes: no unintended
      house downgrades/collapse, producers not stuck for missing unlocks/inputs, no failed required placements.
- [ ] Scenario purposes updated for new features (descriptions + GettingStarted check table rows 1–9):
  1 exploration: survey shows fertilities incl. new crops and iron/gold mountains (check the map has them near the start).
  2 economy: basic sandbox incl. hunter; works with 2-resident pioneer houses (enough houses to look like a town).
  3 population: showcase of tiers — pioneers, settlers, citizens, merchants, aristocrat houses with their services
    (tavern, school, church, public bath, college, theatre) and supply, so needs, growth, upgrade AND downgrade
    (e.g. one house deliberately lacking a service, so it shows the countdown and drops) can be watched.
  4 maritime: two islands + route still sensible (colony sugar/alcohol), trader nearby; colony houses supplied.
  5 finance: low treasury, heavy upkeep, tax sliders across several tiers make a difference; recovery possible.
  6 performance: residences across tiers; still runs, counts honoured.
  7 skirmish: target default 140 settlers reachable; AI plays.
  8 save_resume: running economy with carts, consumption, ship cargo, route; ideally a house with a running downgrade timer so save/load covers it.
  9 chains: (already updated 2026-12-18) add a trade route that ships colony goods (tobacco products, spices, alcohol/wine, cocoa, wool/cloth, gold/jewelry as relevant) home so the town doesn't collapse after the seeded stock (~12 min); keep existing tests green.
- [ ] Tests in T/Scenarios/ScenarioTests.cs extended: per scenario a run of ≥ 5 game minutes asserting no downgrade events where none are intended (population: exactly the intended one), no rejected scenario setup, plus feature-specific asserts above. ChainsScenarioTests: run ≥ 15 min without downgrades (or document the limit) once the route exists.
- [ ] dotnet test green, client build, Godot smoke + chains scenario test pass; each scenario launches headless (`--scenario <id> --quit-after` …).

## Constraints

- Scenarios are dev setups: they may seed stock, upgrade houses and complete construction via ScenarioBuilder, but gameplay keeps running through normal rules afterwards. Don't change game rules or content to make a scenario work; fix the setup.
- Keep `ScenarioCatalog` numbering/ids (1–9) stable; client menu and LaunchOptions use them.
- Chains layout is fragile (home islands nearly full, see `.claude/handoffs/2026-12-18-anno-tiers.md` WP-4 Result). Change chains only by adding the route/ship and stock policy unless needed.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Scenarios/ScenarioCatalog.cs` (All :37-48, Build :61, Founded :88, Economy :103, Population :110, TwoIslands :124, Maritime :172, Finance :180, Skirmish :191, SaveResume :199+, Performance, Chains/BuildChains later in file).
- `src/IslandEconomyRTS.Simulation/Scenarios/ScenarioBuilder.cs` (BuildEconomy, Place/PlaceMany, UpgradeResidences, EnsureGood, CompleteConstruction, SetTradingPostTier, FoundWithSpawnedShip).
- Tests: `tests/IslandEconomyRTS.Tests/Scenarios/ScenarioTests.cs`, `ChainsScenarioTests.cs`.
- Rules: tiers.json (needs, downgradeToleranceSeconds), buildings.json (unlocks), `Systems/EconomyPopulation.cs` (PopulationRules.EntryRequirementsMet), events ResidenceDowngraded.
- Docs: `docs/GettingStarted.md:107-135` (launch + check table).
- Client: `client/scripts/Game/ScenarioTest.cs` (chains client test only), dev scenario menu uses `ScenarioCatalog.All`.

## Work packages

### WP-1 Audit + fix scenarios 1–8 [x]
Agent: task-worker
Files: ScenarioCatalog.cs (all but BuildChains internals), ScenarioBuilder.cs, T/Scenarios/ScenarioTests.cs, docs/GettingStarted.md rows 1–8.
Do: first write a temporary probe test that builds each scenario and runs 5–10 game minutes, logging residences per tier at start/end, downgrade events, producer status counts (missing input / locked / full), treasury, rejected commands. Record findings briefly in Result. Then fix each scenario per Acceptance criteria, turn the probe into real asserts, delete the temp probe.
Check: dotnet test green; new per-scenario asserts.
Result: Probe (8–10 min each) before fix: no downgrades/rejections anywhere, but scenarios were stale: 2 only 8 pioneer houses (16 res), no hunter; 3 only pioneers + 4 settlers, no tavern/school, settlers could never upgrade; 4/8 colony had no plantation (30 seeded cane shipped home, nothing produced); 5 pioneers only; 6 pioneers only, 2 of 3 islands starved (no fishermen); 1 fine (iron on west_isle, gold on sugar_isle, all 7 fertilities present); 7 AI peaks ~122 settlers at min 21 then oscillates 50–110, never reaches 140 in 45 min (AI behaviour, not a setup bug, not fixed).
Fixes (ScenarioCatalog.cs only; ScenarioBuilder unchanged): 2 = 16 houses + 3rd fisherman + hunting lodge. 3 = 15 houses temporarily to merchants (unlocks), all 8 services, then tier mix by entry-service coverage (1 aristocrat, 4 merchants, 3 citizens, 3 settlers, rest pioneers, auto-upgrade on pioneers/settlers except one pioneer), 3 storages, goods seeded ~20+ min, plus one citizen house lacking a service (drops to settlers at ~4 min). TwoIslands (4/8) = home 8 settler houses (48 settlers unlock), +2 fishermen + hunter, chapel on; colony sugarcane plantation + distillery; route food/wood out, alcohol home. 8 = one citizen house without tavern/school, timer running at warmup end. 5 = 2 settler + 6 pioneer houses, extra fisherman/hunter/storage/marketplace: default tax -7/min, max +45/min, min into debt. 6 = 1/3 residences settlers, TP max tier, food to capacity + 100 cloth. Descriptions 1–8 + GettingStarted rows 1–6, 8 updated.
Tests (ScenarioTests.cs): 6-min run per scenario 1–8 (no rejected human commands; downgrades exactly 0, population 1, save_resume 1), population tiers/services/upgrade/single downgrade, exploration map iron/gold/fertilities, maritime distillery + alcohol home, finance tax sliders both tiers, save_resume timer round-trip identical + drop, skirmish target 140, perf settler+pioneer. Temp probe deleted. `dotnet test` 847/847 green, client build OK.
Leftover: skirmish 140-settler target not reached by Medium AI in 45 min (AI plateaus ~108); needs an AI/balance change outside WP scope.

### WP-2 Chains: home trade route for colony goods [ ]
Depends on: WP-1 (same file)
Agent: task-worker
Files: ScenarioCatalog.cs (Chains part), T/Scenarios/ChainsScenarioTests.cs, client/scripts/Game/ScenarioTest.cs (if needed), docs/GettingStarted.md row 9.
Do: route(s) with ship(s) per player bringing colony goods home and building material out; verify ≥ 15 game min without downgrades for the human; AI keeps playing (AI may own its route or not — report).
Check: dotnet test green.
Result:

### WP-4 Medium AI reaches the skirmish target [ ]
Agent: task-worker
Files: src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs (+ SettlementPlanner.cs if needed), AI tests.
Problem (WP-1 probe): in scenario 7 / Economic Skirmish (target 140 settlers, DD-045 small houses, DD-047 downgrades) the Medium AI peaks at ~122 settlers at minute 21, then oscillates 50–110 and never reaches 140 in 45 min. Find the cause (likely supply of food/cloth vs upgraded houses, downgrades, marketplace/chapel coverage, treasury) and fix the AI so it reaches 140 settlers in a skirmish within ~35 game minutes on the scenario-7 setup and on a few generated maps, without weakening existing AI tests. Don't change content json or game rules.
Check: dotnet test green; new test: skirmish AI reaches the target (or a stated settler count) within N minutes, deterministic seed.
Result:

### WP-3 Godot checks [ ]
Agent: inline (orchestrator)
Do: Godot headless build, smoke, chains scenario test, launch each scenario headless with --quit-after.
Result:

## Decisions

## Open questions
