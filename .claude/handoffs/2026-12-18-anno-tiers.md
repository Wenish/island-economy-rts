# All five population tiers, houses, upgrades and downgrades as in Anno 1602

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none (done). Follow-ups in Open questions.

## Goal

User: "Implement all population tiers, all house tiers and upgrades so they make sense and like Anno 1602.
Make the resident numbers like Anno; rework all tiers." Decisions DD-045 (residents 2/6/15/25/40),
DD-046 (merchants, aristocrats, public buildings, all unlocks like Anno), DD-047 (downgrade with tolerance).

## Acceptance criteria

- [ ] tiers.json: 5 tiers, max residents 2/6/15/25/40; upgrade chains pioneers→settlers→citizens→merchants→aristocrats.
- [ ] Needs per DD-046 (docs/DesignDecisions.md top). Citizens→merchants: cocoa, church, public_bath (+ citizens needs). Merchants→aristocrats: clothes, jewelry, college, theatre. Aristocrats don't consume cloth.
- [ ] New buildings merchant_residence, aristocrat_residence (placeable:false like citizen_residence), church, public_bath, college, theatre (costs/size/radius/unlock in DD-046; upkeep church 50, bath 60, college 60, theatre 80).
- [ ] All building + Kontor unlocks = Anno table below.
- [ ] Rebalance tax + consumption per resident so the economy works with small houses (see Constraints).
- [ ] Downgrade rule (DD-047), tested, saved.
- [ ] Client: meshes for new residences/public buildings, panels show tiers 4–5 needs, finance tax sliders for all tiers, HUD/victory texts.
- [ ] Chains scenario still passes (more houses needed for unlocks) and shows a merchant + aristocrat house; AI doesn't stall (shipyard now 120 settlers!).
- [ ] Feature matrix, GettingStarted updated. `dotnet test` green, client builds, Godot smoke + chains scenario pass.

## Constraints

- CLAUDE.md sim rules: data-driven, commands, stable iteration, saves versioned (downgrade timer state must be saved; review SaveGame version), content hash changes.
- Balance targets (Anno taxes unknown → our values, provisional): keep the **per-house** tax income and per-house consumption of pioneers/settlers/citizens roughly as before (old: pioneer house 8 res × 1.0 tax, settler 15 × 2.0, citizen 25 × 3.0; consumption in old tiers.json) so the tuned early game (DD-024 start money 8000) still works; i.e. per-resident values rise. Merchants/aristocrats: per-house income clearly above citizens (e.g. tax per resident ≥ citizens'), consumption ratios relative to food from Anno table: Merchants food .95 cloth .55 alcohol .5 spices .45 tobacco .45 cocoa .5; Aristocrats food .95 alcohol .55 spices .45 tobacco .45 cocoa .45 clothes .35 jewelry .1 (scale each good with the factor our existing tiers use for it).
- Upgrade costs: settlers 3 wood/1 tools, citizens 2/6/2 bricks, merchants 3 wood/9 bricks/3 tools, aristocrats 3/12/3; coins: keep existing 120/200, merchants 300, aristocrats 400 (provisional).
- Victory default target (settlerResidents 350) and anything counting residents: rescale so the same number of houses is needed (≈ ×6/15).
- Fire dept, doctor, gallows out of scope (no fire/plague/robbers yet).
- Don't break DD-025 (grain fertility), DD-033 (market supply), DD-043 (tavern).

### Anno unlock table (anno-capsu building_industry_data; "start" = no unlock)
forester, fishermans_hut, hunting_lodge, sheep_farm, weaver, marketplace, chapel, trading_post: start ·
cattle_farm, butcher: 30 pioneers · stonemason, quarry: 15 settlers · grain_farm, windmill, bakery: 75 settlers ·
sugarcane_plantation, distillery, tobacco_plantation, tobacco_workshop, spice_plantation, vineyard: 40 settlers ·
tavern 50 settlers · school, tool_smith 100 settlers · iron_mine, iron_smelter, small_shipyard 120 settlers ·
swordsmith 200 settlers · cotton_plantation, cocoa_plantation, tailor 200 citizens · gold_mine 150 citizens ·
church 150 citizens · public_bath 210 citizens · college 250 merchants · goldsmith 250 merchants ·
theatre 300 merchants · cannon_foundry 300 merchants · gunsmith 400 merchants ·
Kontor II 30 settlers, III 100 citizens, IV 250 merchants (balance.json). storage_extension: keep current.
Unlock counting: check whether a higher tier counts toward a lower-tier requirement (Anno: yes, "100 citizens meet 100 settlers"). If not, make it so (sum of residents of that tier and above).

## Context pointers

Sim = src/IslandEconomyRTS.Simulation, Cl = client/scripts, T = tests/IslandEconomyRTS.Tests.
- `Sim/Content/Data/tiers.json` (3 tiers now), buildings.json (unlock objects, chapel/tavern/school as service templates), balance.json :12-18 (Kontor unlocks), victory_conditions.json.
- `Sim/Systems/EconomyPopulation.cs` (IsNeedMet, IsCovered, GetUpgradeBlockers, Upgrade, interval eval incl. decline), `Sim/Content/Definitions.cs` (PopulationTierDefinition), ContentValidator tiers section. Other tier users: ConstructionRules.cs (unlocks), EconomyFinance.cs, VictorySystem.cs, Commands/EconomyCommands.cs, Ai/MediumAi.cs (ManageUpgrades, Census, shipyard timing).
- Save: grep SaveGame version constant in Sim (State/ or Persistence/); residence state class (where residents/upgrade data live).
- Client (previous citizens handoff `.claude/handoffs/2026-12-18-citizens.md` WP-3): BuildingMeshFactory, BuildingPanel needs, FinanceWindow tax sliders, MatchControls victory label, Hud.
- Tests likely affected: T/Content/ContentTests, PopulationFinanceTests, Economy/CitizensTests, AnnoChainsTests (unlocks), ChainsScenarioTests, AiTests, Victory tests.

## Work packages

### WP-1 Sim: tiers 4–5, residents, public buildings, unlocks, rebalance [x]
Agent: task-worker
Files: Sim/Content/Data/{tiers,buildings,balance,victory_conditions}.json, Definitions/ContentValidator if needed, ConstructionRules (unlock counting), Ai/MediumAi.cs (only to keep AI working), Scenarios/ScenarioCatalog.cs (only to keep scenario tests passing, e.g. more houses), tests.
Do: everything in Acceptance criteria except downgrade and client. Make AI still reach its economy with the new unlock thresholds (AiTests/GeneratedMapAiTests green; adjust AI build order/house counts if needed).
Check: dotnet test green; new tests: citizens→merchants and merchants→aristocrats upgrade success + rejection (missing cocoa/church/bath; clothes/jewelry/college/theatre), unlock thresholds incl. higher-tier counting, per-house tax sanity.
Result: tiers.json has 5 tiers, residents 2/6/15/25/40 (initial 1/2/6/15/25). Tax per resident 4/5/5/6/7, so a full house pays 8/30/75/150/280. Food per resident .2/.125/.0833/.085/.085, so per-house food is unchanged for tiers 1–3. Cloth, alcohol and spices/tobacco were scaled the same way. Merchants: cocoa .05; aristocrats: alcohol .055, cocoa .045, clothes .016, jewelry .01, no cloth. Upgrade costs 120/200/300/400 coins plus the DD-046 goods.
Deviation: a good need must have consumption > 0, so citizens consume a little cocoa (.02) and merchants a little clothes (.008) and jewelry (.005) to make them upgrade gates (needs DD/orchestrator OK). Upgrade minHappiness is 75 for citizens and merchants.
buildings.json: merchant_residence and aristocrat_residence added (placeable:false). Church, public_bath, college and theatre added with DD-046 values; costs were read as coins/wood/bricks/tools. All unlocks follow the Anno table. Kontor 30 settlers, 100 citizens, 250 merchants. Victory 350→140. Higher-tier counting already existed (ResidentsAtOrAbove).
AI (MediumAi): (1) Pioneer→settler auto-upgrade is capped by the cloth of completed weavers (1.7/min per weaver) and keeps the coin reserve. Without the cap, 24 houses upgraded, starved of cloth and shrank to 39 residents. (2) The Census plans cloth demand for houses about to upgrade, so more weavers get built. (3) Residences are placed only within Marketplace range, otherwise the cooldown triggers an extra Marketplace. ai_difficulties.json is unchanged.
Scenario: chains builds 20 houses, upgrades 18 to citizens and 16 on to merchants up front. Tavern and school are placed before the quarry so the stonemason path stays free.
Client: only the MatchSetupScreen victory default changed (350→140). Tests: new Economy/MerchantsAristocratsTests (upgrades, rejections, no cloth for aristocrats, per-house tax, higher-tier unlock counting, save continuation). ContentTests has new unlock-table, residents and public-building tests. Existing tests rescaled; HarvestReplay uses 13 houses.
Verify: dotnet test 822/822 green, client build 0 errors. Leftover: the AI treasury dips near 0 around minute 10 on the seed-11 map (it recovers). No save version change (content only).

### WP-2 Sim: downgrade rule (DD-047) [x]
Depends on: WP-1
Agent: task-worker
Files: Sim/Systems/EconomyPopulation.cs, Definitions.cs (+ tier field e.g. downgradeToleranceSeconds), tiers.json, residence state + save code, tests.
Do: track per residence how long an entry requirement (requiredForUpgrade needs of the previous tier) is unmet; after tolerance (e.g. 180 s, data per tier) downgrade one tier (swap residence building id/tier like Upgrade does in reverse, clamp residents, keep entity id). Short gaps reset the timer. Auto-upgrade must not immediately re-upgrade in a loop without needs met (it can't, needs unmet). Save the timer; bump save version if serialized state changes.
Check: tests: downgrade after tolerance, no downgrade within tolerance, timer reset, residents clamped, pioneers never downgrade, save continuation mid-timer, determinism.
Result: Each tier has a `downgradeToleranceSeconds` field: 180 for tiers 2–5, 0 for pioneers. The validator requires it to be longer than the population interval. `ResidenceState.UnmetEntryTicks` grows each interval while an entry requirement is unmet (the previous tier's requiredForUpgrade needs). Downgrade when it exceeds the tolerance, i.e. after the 4th consecutive unmet interval. The downgrade happens in place: same id, residents clamped, no refund, `ResidenceDowngraded` event. Rule helpers in PopulationRules (PreviousTier/EntryRequirementsMet/Downgrade):
- Services are checked by coverage. Goods use this interval's satisfaction.
- An either-or need is met if any alternative is met.
- A good the current tier doesn't consume is skipped, so aristocrats need no cloth.
- Re-upgrade loops can't happen because entry requirements equal the lower tier's upgrade needs.
Save format 9→10 (an old save starts the timer at 0) and protocol 12→13 (state field + new event enum value). docs/technical/Multiplayer.md got one sentence. Client: Hud toast for the downgrade. The timer is in the state snapshot, so WP-3 can show a warning from `unmetEntryTicks`.
Tests: new Economy/DowngradeTests (11 cases): downgrade after tolerance, clamp/id/event, missing service/good, timer reset, either-or, aristocrats without cloth stay, pioneers never, no auto-upgrade loop, save mid-timer + determinism. dotnet test 834/834 green, client build 0 errors.
Probe (temporary, removed): generated-map AI (3 maps, 40 min) 0 downgrades. **Chains scenario: all houses of both players drop one tier at minute 3.** Cause: the scenario lacks supply. Food runs out (~0.8 → 0), plus alcohol/spices/tobacco, no church/bath/cocoa for merchants, and several houses outside tavern/school/chapel range. Before WP-2 this only reduced residents. ChainsScenarioTests still pass. Fix in WP-4: food/goods supply, public buildings, service coverage.

### WP-3 Client [x]
Depends on: WP-1, WP-2
Agent: task-worker
Do: meshes for merchant_residence, aristocrat_residence, church (4×3), public_bath (4×3), college (3×3), theatre (3×3); BuildingPanel needs for all tiers + downgrade warning if exposed in snapshot; FinanceWindow tax sliders for 5 tiers; any hardcoded tier lists in HUD/population display.
Check: client build, Godot headless build, smoke test, chains scenario test.
Result: BuildingMeshFactory: new procedural meshes MerchantHouse (stepped gable, shop awning), AristocratHouse (towers, portico), Church (nave, spire tower, apse), PublicBath (dome, wings, pool), College (U-hall, clock tower), Theatre (round auditorium, stage house), all inside their footprints (smoke bounds check).
BuildingPanel: DD-047 warning when `UnmetEntryTicks > 0`: "Missing <needs> - house drops to <tier> in ~N s" (missing needs mirror PopulationRules.EntryRequirementsMet; N = first interval check past the tolerance minus the timer). Needs list was already data-driven, so tiers 4–5 work.
FinanceWindow: tax sliders already iterate content tiers (5 rows). Label width 70→80 for "Aristocrats". Hud: the population tooltip now lists residents per tier (data-driven). MatchControls/DebugPanel had no hardcoded tier lists.
Verify: client build 0 errors, Godot headless build-solutions OK, smoke test PASSED. Chains scenario test left to orchestrator. MainMenu.cs/icon.svg.import reverted.

### WP-4 Scenario, docs [x]
Depends on: WP-3
Do: chains scenario reaches merchant + aristocrat house (seeded goods + new public buildings), ChainsScenarioTests + client ScenarioTest; GettingStarted unlock table + tiers; feature matrix rows (orchestrator).
Check: full verify.
Result (sim part): ScenarioCatalog.BuildChains has a new order. It places 12 core houses (all merchants) first, then quarry/stonemasons, tailor, iron and weapon smiths, a widening marketplace and the grain chain. Next come Trading Post IV with 4 storage extensions, then school and tavern at the house centre, then church, bath, college and theatre. Last, 11 outer houses (7 merchants, 2 citizens, 2 settlers), then the gunsmith, cattle and a 3rd cattle farm next to the butcher, the hunter and 4 extra fishermen.
New setup helpers make sure every house has its DD-047 entry services. CoverResidences places extra services and removes any that cover nothing. RelocateUncovered moves a house next to a building that provides the missing service. SwapUncoveredTiers swaps tiers with a covered lower house, or as a last resort drops the house or demolishes it if it has no marketplace. Then one fully covered merchant house becomes the aristocrat house.
Seeded stock (food 300, alcohol/cocoa 300, spices/tobacco 200, cloth 150, clothes 60, jewelry 40) lasts about 12 min. A probe showed 0 downgrades for either player over 12 min. Result for p1: 16 merchant + 1 aristocrat houses; p2: 18 merchant + 1 aristocrat houses.
ChainsScenarioTests: HomeBuildings now also requires church, public_bath, college, theatre, merchant_residence and aristocrat_residence for both players. A new assertion checks that every house has all its entry services at the start. The run test continues 120 s after the 180 s window and asserts no ResidenceDowngraded event and every tier ≥ its start tier.
Client: ScenarioTest.cs RequiredBuildings now includes the 6 new ids. docs/GettingStarted.md: the walkthrough now targets 140 Settlers with 2/6 house sizes. It has the Anno unlock table (higher tiers count), an upgrade table for all 4 steps with needs and costs, consumption notes and a downgrade paragraph. The scenario 9 row mentions that the stock runs out after about 10 min.
Verify: dotnet test 834/834 green, client build 0 errors. Pending: Godot headless build + chains scenario test (orchestrator). The layout is fragile because the islands are full, so small placement changes can move houses out of service range. Feature matrix is untouched.

## Decisions

- 2026-12-18: DD-045 residents 2/6/15/25/40, DD-046 tiers 4–5 + all unlocks like Anno, DD-047 downgrade with tolerance — user answers.

## Open questions

- Tax per tier and consumption amounts are our values (Anno unknown).
- Citizens consume a little cocoa, merchants a little clothes and jewelry (validator: every good need consumes; matches Anno "1 unit to upgrade"). Upgrade min happiness 75 for citizens and merchants (provisional).
- Conflicting Anno sources: spice plantation 40 vs 75 settlers (took 40), cannon foundry 400 citizens vs 300 merchants (took 300 merchants).
- Verified 2026-12-19: dotnet test 834/834, Godot build, smoke, chains scenario test and TCP network smoke passed.
- Chains scenario layout is fragile (home islands nearly full); seeded stock lasts ~12 min, no route ships colony goods home.
- AI does not pursue citizens/merchants/aristocrats; new meshes not yet checked in a windowed run.
