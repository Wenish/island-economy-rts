# Consumption and production rates as in Anno 1602

Status: done
Created: 2026-12-19 · Updated: 2026-12-19
Next step: none (done). Follow-ups in Open questions.

## Goal

User: "Adjust consumption and production times to be as close as possible to Anno 1602." Decision DD-048
(docs/DesignDecisions.md top). Today consumption is ~7–17× Anno per resident (rescaled per house in DD-045)
and cycle times are our own, so e.g. 400 merchants need 20–25/min of each luxury good.

## Acceptance criteria

- [ ] tiers.json: consumption per resident per minute = Anno table / 80 (table below). Upgrade-only goods (***) keep a
      tiny consumption only as required by the validator (or validator allows upgrade-only good needs with 0 consumption — prefer that if simple, it matches Anno's "1 unit to upgrade").
- [ ] buildings.json: every producer's output per minute ≈ Anno rate (table below), input ratios as Anno. Integer
      amounts per cycle are fine (e.g. 0.75/min → 1 per 80 s; 1.95 cloth/min from 3.9 wool → 2 wool → 1 cloth every ~31 s).
      Harvest plantations/farms/foresters: with the Anno field/tree/pasture count in range they reach the Anno rate (tune crop growthSeconds in crops.json, tree regrowth, harvest work time); fewer fields → proportionally less.
      Natural-resource producers (fisher, hunter): rate at the minimum required tiles.
- [ ] Taxes per resident retuned (Anno unknown): goal — at default tax a fully supplied town is clearly profitable but production upkeep (Anno values, already in buildings.json) matters; the skirmish AI still reaches 140 settlers (SkirmishAiTests) and AI tests stay green; financial sandbox still behaves (scenario 5 tests). State the chosen values and reasoning.
- [ ] A sanity test: "one building supplies ≈ Anno inhabitants" for fisher (63), weaver chain (283), distillery chain (363), tobacco (355), spices/cocoa (248), goldsmith (1000) within ±20 %.
- [ ] Scenarios (ScenarioTests, ChainsScenarioTests) and AI still pass; adjust seeded stock/house counts or AI planning numbers that hardcode rates (e.g. MediumAi cloth planning reads content — check others).
- [ ] Docs: docs/research/Anno1602.md production table + consumption table with sources, feature matrix rows (Verbrauch, production rows), GettingStarted if it quotes rates.
- [ ] dotnet test green, client build, Godot smoke + chains scenario test.

## Anno data (anno-capsu.netlify.app/1602: population_per_industry, production_efficiency, production_links)

Consumption, per 80 inhabitants per minute (→ divide by 80 per resident):
| Tier | Food | Cloth | Alcohol | Spices | Tobacco pr. | Cocoa | Clothes | Jewelry |
|---|---|---|---|---|---|---|---|---|
| Pioneers | .95 | *** | | | | | | |
| Settlers | .95 | .45 | .35 | *** | *** | | | |
| Citizens | .95 | .5 | .45 | .35 | .35 | *** | | |
| Merchants | .95 | .55 | .5 | .45 | .45 | .5 | *** | *** |
| Aristocrats | .95 | – | .55 | .45 | .45 | .45 | .35 | .1 |
(*** = one unit only needed to upgrade.) Note our settlers→citizens need is "spices OR tobacco products" (DD-040), keep.
Note: Anno pioneers consume no cloth/alcohol; currently our pioneers only need food — fine. Our settlers consume alcohol (Anno yes .35).

Production per minute (output, input ratio; "inhabitants supplied by whole chain" in brackets):
fisher 0.75 food (63; needs ≥9 fish tiles) · hunter 2 food (168; 1 deer = 1 food) · cattle farm 2.3 cattle · butcher 2 cattle→1 food, 2.4 food/min (202) ·
grain farm 3 grain · windmill 2 grain→1 flour, 3/min · bakery 2 flour→1 food, 3/min (252) ·
sheep farm 1.95 wool (4 pasture tiles grazed = 1 wool, ~38 grass) · weaver 2 wool→1 cloth, 1.95 cloth/min (283) ·
cotton plantation 3.1 wool (1 field = 1 wool, 16–18 fields) · sugarcane 2.3 (2 fields = 1, ~23 fields) · distillery 2 cane→1 alcohol, 2.5/min (363) ·
vineyard 1.15 alcohol (4 fields = 1, ~24 fields) (167) · tobacco 1.9 (2 fields = 1, ~20 fields) · tobacco workshop 2→1, 2.0/min (355) ·
spices 1.4 (4 fields = 1, ~24 fields) (248) · cocoa 1.4 (4 fields = 1, ~24 fields) (248) · tailor 1 cloth→1 clothes (457) — rate not reliable, use ~1.15–2 /min consistent with 457 inhabitants (aristocrat clothes .35/80) ·
forester 2.8 wood (~40 trees) · stonemason 2.9 bricks · iron mine 1.4 ore (deep mine value; small unknown, use ~1.0) · smelter wood+ore→iron 1.9/min · toolsmith 1 iron→2 tools, 1.65 tools/min ·
gold mine 0.75 gold · goldsmith 1 gold→2 jewelry, 1.25/min (1000) · swordsmith iron→sword 1.15 · gunsmith 0.5 wood + iron→musket 1.15 · cannon foundry wood+iron→cannon 1.15.
Upkeep (Anno, gold/min, already mostly in buildings.json): fisher/hunter/farms/butcher/bakery/forester/stonemason 5, weaver 10, distillery 15, tobacco workshop 20, plantations 25–35, smelter/toolsmith 25, mines 60, goldsmith 45, weapons 30/45/60.
Sources are community measurements; column alignment partly unclear (see agent notes in conversation 2026-12-19). Units used: 1 good = 1 t.

## Constraints

- CLAUDE.md: data in Content/Data; content hash changes; no save version change unless serialized shape changes.
- Keep DD-025, DD-033, DD-040, DD-044..047 rules. Don't change house sizes (DD-045) or upgrade costs.
- Integer goods: storage and transfers are integers; consumption uses fractional remainders already (ConsumptionRemainder).

## Context pointers

- `src/IslandEconomyRTS.Simulation/Content/Data/{tiers,buildings,crops,natural_resources}.json`; `Content/ContentValidator.cs` (good needs must consume).
- `Systems/EconomyPopulation.cs` (consumption per interval), production system (grep `cycleSeconds`), harvest/field growth (Vegetation/Harvest systems; crops.json growthSeconds), tree regrowth.
- AI: `Ai/MediumAi.cs` (ClothSupplyFor, food/house planning constants — grep for per-minute numbers), `Ai/SettlementPlanner.cs`.
- Tests: T/Economy/*, T/Ai/SkirmishAiTests.cs, GeneratedMapAiTests, T/Scenarios/*.

## Work packages

### WP-1 Content rates, taxes, sanity test [x]
Agent: task-worker
Files: Content/Data/{tiers,buildings,crops,natural_resources}.json, ContentValidator (only for upgrade-only needs), tests (economy/content).
Do: Acceptance items 1–4. Write a probe that measures real output/min per producer in the sim with Anno field counts, iterate until within ±15 %. Then taxes.
Check: dotnet test (economy/content tests green; list AI/scenario failures for WP-2 rather than fixing them if they are planning/seeding issues).
Result:
- Measured with a temp sim probe (deleted), measured/Anno per min: fisher .77/.75, hunter 2.0/2, cattle 2.30/2.3, butcher 2.4/2.4, grain(10 fields) 2.98/3, mill 3/3, bakery 3/3, sheep 1.93/1.95, weaver 1.95/1.95, cotton(17) 3.10/3.1, sugarcane(23) 2.30/2.3, distillery 2.5/2.5, vineyard(24) 1.15/1.15, tobacco(20) 1.90/1.9, tobacco ws 2.0/2.0, spices(24) & cocoa(24) 1.40/1.4, forester(40 trees) 2.88/2.8, tailor 2.0, smelter 1.9/1.9, toolsmith 1.70/1.65, goldsmith 1.20/1.25. Half the fields gave about half the rate (sugarcane 12 → 1.23, cotton 9 → 1.73, forester 20 → 1.45). Mines, stonemason and weapons use the nominal cycle: iron mine 60 s (1.0), gold 80 s (.75), stonemason 21 s (2.86), weapons 52 s (1.15).
- How: buildings.json cycleSeconds (harvesters cycle = 60/rate). crops.json growthSeconds ≈ Anno fields × cycle (sugarcane 590, tobacco 620, spices/cocoa 1025, cotton 325, grapes 1240, grain unchanged 200). balance.json treeGrowthSeconds 240 → 820 (40 trees). This file was outside the WP list but needed for tree regrowth. natural_resources.json unchanged.
- tiers.json: consumption = Anno /80 (food .011875 for every tier, etc.). Upgrade-only (***) needs consume 0: settlers spices|tobacco, citizens cocoa, merchants clothes and jewelry. ContentValidator allows 0 only for needs that are not required for growth but are required for upgrade.
- Taxes per resident/min: 3.0 / 3.5 / 4.0 / 4.5 / 5.0 (was 4/5/5/6/7). Production upkeep per resident is now about pioneers .08, settlers .30, citizens .66, merchants .94, aristocrats 1.04 (Anno upkeep), and public buildings add about .5–.8 per resident. That makes a fully supplied town make roughly 2× its costs. Pioneers stay at 3.0 so a 9-house pioneer town with fisher, forester and marketplace still breaks even (T4). Financial sandbox (scenario 5) and the SkirmishAi 140-settler test pass.
- Tests: new Economy/AnnoRatesTests.cs covers the consumption table, nominal rates ±15 %, inhabitants per building ±20 %, input ratios, measured fisher and spice rates (24 and 12 fields), and the validator. Also updated: Citizens (either-or order now uses a content variant with consumption), MerchantsAristocrats, PopulationFinance, Harvest, ProductionLogistics, MineAccess, Mining, Networking/HarvestReplay (500 → 1000 s).
- Verify: dotnet test 915/927; client build OK. Economy, content and networking tests all pass.
- For WP-2 (12 failures, all planning or seeding): ScenarioTests scenario 3 "no site for theatre in Westerholm" (×4: builds_and_runs(3), six_minutes, Population_sandbox, Developed_scenarios). These pass again with treeGrowth 240, so the cause is SettlementPlanner's plant count ceil(growth/cycle)+margin, now 40 trees per forester, eating the land. Scenario 9 "no site for cotton_plantation in Timberfall (NotUnlocked)" (Chains ×2, CoastLayout, builds_and_runs(9), Developed_scenarios(chains), AiTests.Medium_ai_plants_fields…): same, from more planned fields/trees. AiTests.Medium_ai_reaches_second_ship_colony_and_trade_route. SkirmishAiTests.Cloth_per_weaver hardcodes 1.2 (now 1.94).

### WP-2 AI + scenarios recalibration [x]
Depends on: WP-1
Agent: task-worker
Files: Ai/MediumAi.cs, Ai/SettlementPlanner.cs, Scenarios/ScenarioCatalog.cs, tests.
Do: make AI planning use the new rates (fewer producers per house), skirmish still won ≤ 35 min, scenarios' asserts hold (seeded stock may now last much longer — update descriptions "about ten minutes").
Check: full dotnet test green.
Result:
- SettlementPlanner: new `MaxPlantedTrees = 12`; WantedPlants caps foresters at that (crops unchanged), so AI/scenarios plant about as many trees as before DD-048 and rely on natural forest for the rest (~0.9 wood/min from planted trees alone). Caps 16/20 broke chains layouts (butcher out of cattle reach, enclosed forester); using the uncapped count only for site scoring made it worse (11 failures), so dropped.
- MediumAi: only a doc comment (cloth planning already reads content; now 1.74 cloth/min per weaver). Food/fisher planning reads content too.
- ScenarioCatalog: goldsmith starts with 2 gold (mine 80 s + smith 96 s exceeded the 3-min end-good check); spice colony places cocoa (≈24 fields) before cotton; SugarGoods route order jewelry first (home alcohol stays near capacity at Anno consumption, so ships full of alcohol never brought jewelry); descriptions/comments now say stock lasts "well over an hour" / "about an hour".
- Tests: SkirmishAiTests cloth expectation 60/31×0.9; AiTests AI-alone forester check accepts MissingResource (820 s regrowth trough at minute 15) but requires ≥ WantedPlants trees in range.
- docs/GettingStarted.md: tree regrowth ~14 min + 40 trees for full forester rate, hunter 2 food/min, scenario 9 row (stock lasts well over an hour).
- Verify: dotnet test 927/927 green; client build OK.
- Leftover: chains home stock (300 alcohol etc.) now lasts ~1–2 h; consider lowering seeds if the downgrade showcase should appear sooner. Feature matrix/research docs stay for WP-3.

### WP-3 Docs + Godot [x]
Agent: inline
Do: research doc tables, feature matrix, GettingStarted; Godot build, smoke, chains scenario test.
Result: research tables + matrix row "Produktionsmengen" added; dotnet test 927/927, Godot build OK, smoke PASSED, chains scenario test PASSED (2026-12-19).

## Decisions

- 2026-12-19: DD-048 consumption = Anno table /80, production = Anno measured rates per minute — user.

## Open questions
- Taxes 3.0/3.5/4.0/4.5/5.0 per resident are our values (Anno unknown).
- Chains seeded stock now lasts 1–2 h; lower it if the downgrade moment should be visible sooner.
- AI caps planted trees at 12 per forester (relies on natural forest).
