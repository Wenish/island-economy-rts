# Update the development scenarios for the new features

Status: done
Created: 2026-12-19 · Updated: 2026-12-19
Next step: none (done). Follow-ups in Open questions.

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

### WP-2 Chains: home trade route for colony goods [x]
Depends on: WP-1 (same file)
Agent: task-worker
Files: ScenarioCatalog.cs (Chains part), T/Scenarios/ChainsScenarioTests.cs, client/scripts/Game/ScenarioTest.cs (if needed), docs/GettingStarted.md row 9.
Do: route(s) with ship(s) per player bringing colony goods home and building material out; verify ≥ 15 game min without downgrades for the human; AI keeps playing (AI may own its route or not — report).
Check: dotnet test green.
Result: Probe: routes alone can't sustain the town. ~400 merchants eat ~20–25/min of each of food, alcohol, cocoa, spices and tobacco, while one plantation makes ~1.3/min. So the only lever is stock policy. ScenarioCatalog `HomeRoutes`/`HomeRoute` (after GoldChain, chains layout untouched) give each colony TP max tier plus 2 storage extensions (cap 150–200) and seed it with its goods + food. Each colony gets one route using its founding ship, which starts at the colony: sugar route carries alcohol/tobacco_products/jewelry/food, spice route carries spices/cocoa/cloth/food (4 slots). Nothing goes out, since colonies have no houses. Ship 1 stays free.
AI: the scenario sets `AiStates[2].TradeRouteId` to its sugar route, so the AI does not create its own route (checked in a test). Its first ship stays the main ship.
Probe outcome: human first downgrade at ~min 23 (was ~15). AI at ~min 19–20, earlier because its auto-upgrade adds 9 aristocrat houses. Limit documented (description, GettingStarted row 9, doc comments).
Tests: ChainsScenarioTests now assert 2 routes per player with one ship each and the AI route id; the run continues to 15 game min with no ResidenceDowngraded (both players); colony goods arrive home (spices > 200, jewelry > 40 peak); the AI log has no "Created trade route". Client ScenarioTest unchanged.
Verify: chains tests 2/2 green; full run 847/851. The 4 failures are AI tests (GameModeIntegration skirmish, Generated/LargeGeneratedMap AI) that don't use the chains scenario, most likely WP-4's in-progress MediumAi.cs.

### WP-4 Medium AI reaches the skirmish target [x]
Agent: task-worker
Files: src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs (+ SettlementPlanner.cs if needed), AI tests.
Problem (WP-1 probe): in scenario 7 / Economic Skirmish (target 140 settlers, DD-045 small houses, DD-047 downgrades) the Medium AI peaks at ~122 settlers at minute 21, then oscillates 50–110 and never reaches 140 in 45 min. Find the cause (likely supply of food/cloth vs upgraded houses, downgrades, marketplace/chapel coverage, treasury) and fix the AI so it reaches 140 settlers in a skirmish within ~35 game minutes on the scenario-7 setup and on a few generated maps, without weakening existing AI tests. Don't change content json or game rules.
Check: dotnet test green; new test: skirmish AI reaches the target (or a stated settler count) within N minutes, deterministic seed.
Result: Root cause is cloth. Weavers were capped at 4 and planned at 1.7 cloth/min, but the recipe allows at most 1.33/min, and pasture overlapping the town gives far less. Upgrades capped at 4×1.7 committed more settler houses than the cloth fed, so the houses shrank and regrew together (122 at min 21, then 50–110). Coins also bound upgrades: taxes stayed at 100–110 % at happiness 95+.
Fix (MediumAi.cs only, no rules/content): the cloth rate comes from content via `ClothSupplyFor`, 1.2/min (90 %). Up to `MaxWeavers` 7; while tools are short, only committed houses are planned. The weaver and farm only go in when goods are in stock, so they don't block houses. If a farm has no site, the next weaver moves on. Marketplace expansion also runs for farms (max 4).
Coins: taxes go up one step while short of coins and happiness ≥ threshold+10. Coins go to waiting upgrades before new pioneer houses.
Shipyard: at most 30 home houses. Weavers 5+ wait until the shipyard exists, and houses wait once it is unlocked; it now needs cost + reserve/2.
Settler curve (scenario 7, seed 1): before 0@m5, 54@m9, 128@m22, then 50–110, never 140 in 45 min. After 12@m6, 56@m9, 89@m12, 105@m20, 120@m24, 136@m26, ≥140 at ~m27 (won), 0 downgrades. Generated maps (2 AIs, fair 11/3333, rand 222/4242, seed 1/2) win at 27–32 min.
Tests: new Ai/SkirmishAiTests.cs (cloth rate from content; scenario 7 AI wins ≤35 min with 0 downgrades; fair 3333 and rand 222 reach target ≤35 min). Weakest AIs on the 6- and 10-AI 20-min gate maps: 44 residents (> 40).
Verify: `dotnet test` 851/851 green, including ChainsScenarioTests with the other agent's working tree. Temp probes deleted. Client untouched.
Leftover: after the target, the pasture-limited town still runs low on cloth and oscillates (as at HEAD). Sheep farms lose pasture to houses, trees and neighbouring farms (efficiency 0.2–0.8). I tried pasture-aware capping (honest cap, pasture penalty in the planner, ring farms), but it stalled growth at 60–100 settlers and was dropped. Real fix: land-use planning (keep farm grass free).

### WP-3 Godot checks [x]
Agent: inline (orchestrator)
Do: Godot headless build, smoke, chains scenario test, launch each scenario headless with --quit-after.
Result: 2026-12-19 dotnet test 851/851; Godot build OK; smoke PASSED; chains scenario test PASSED; scenarios 1–8 launch headless (300 frames) with exit 0 and no errors.

## Decisions

## Open questions
- Consumption per resident is far above Anno (merchants ~0.085 food/min vs Anno ~0.012); 400 merchants need ~20–25/min of each luxury good while a plantation makes ~1.3/min. Chains scenario therefore lives on seeded colony stock (human first downgrade ~min 23, AI ~min 19). Needs a balance pass (user decision).
- AI towns limited by pasture still swing after reaching the target (sheep farms lose grass); needs land-use planning in SettlementPlanner.
