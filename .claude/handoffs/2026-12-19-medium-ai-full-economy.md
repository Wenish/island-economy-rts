# Medium AI uses the full economy and top resident tier

Status: done
Created: 2026-12-19 · Updated: 2026-12-20
Next step: Let the AI place residences and services on production islands; the home island runs out of sites near 30 settler houses, which blocks the 150-citizen church and 200-citizen cocoa unlocks.

## Goal

Extend the Medium AI so it plans and builds every currently modeled population-supply and production chain, advances settlements to the highest resident tier, and expands to as many production islands as economically needed rather than stopping at one colony.

## Acceptance criteria

- [ ] A Medium AI can use production chains required by all five resident tiers, including merchant/aristocrat services and resource chains such as cocoa, clothing, jewellery and mining.
- [ ] The AI does not rely on a single hard-coded home/colony pair: it can found, develop and ship between 3 or more own islands when fertility or deposits require it.
- [ ] Trade routes and supply planning remain deterministic, use normal commands, and preserve save/load continuation.
- [ ] Focused AI tests demonstrate top-tier progression and multi-island production on a suitable deterministic fixture.
- [ ] Feature matrix and design docs reflect the implemented behavior and DD-052.
- [ ] Full `verify` skill is green.

## Constraints

- Simulation remains Godot-free; every mutation goes through commands.
- Stable entity order, deterministic AI choices, no wall-clock time or unseeded RNG.
- Content-driven buildings, unlocks and tier needs remain authoritative.
- Goods stay per-island; moving them between islands requires ships and trade routes.
- GDD §5.5–5.8, §7–8, §14, §21; DD-046, DD-048, DD-052.
- Do not implement diplomacy or military expansion as part of this task.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs` – founding, development phases, route and colony orchestration.
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.Citizens.cs` – tier cap, crop groups, supply estimates and colony crop planning.
- `src/IslandEconomyRTS.Simulation/Ai/AiEconomyModel.cs` – content-derived chain graph and island support checks.
- `src/IslandEconomyRTS.Simulation/Ai/AiSystem.cs` – deterministic decision cadence and Medium AI dispatch.
- `src/IslandEconomyRTS.Simulation/State/AiState.cs` – persisted AI state and its home/colony assumptions.
- `tests/IslandEconomyRTS.Tests/Ai/` – AI chain, citizens, generated map and skirmish coverage.

## Work packages

### WP-0 Explore current Medium AI expansion model [x]
Agent: Explore
Files: AI sources and focused AI tests above, plus `Content/Data/tiers.json`, `buildings.json`
Do: Trace the complete decision path from founding through tier 5; identify every hard-coded Tier 3 cap, home/colony-only assumption, unsupported chain, route update limitation and fixture/setup option. Produce a precise file/line-oriented implementation plan.
Check: Result names all affected locations and recommended focused tests.
Result:
- Tier cap is `MaxPlannedTierOrder = 2`; it excludes merchant/aristocrat crop groups and residence capacity expansion. Upgrade/service planning is otherwise tier-content driven, but BuildHome gates services by census tiers present.
- Tier 4–5 missing-path audit: cocoa, clothing, jewellery and the merchant/aristocrat public services, all represented in tier needs/building content; `AiEconomyModel` already derives recipe chains, fertility and mine support.
- Expansion is singular at all layers: `AiState` has `HomeSettlementId`, `ColonySettlementId`, one `TradeRouteId`; development calls `BuildHome` plus one `BuildColony`; crop plan, route cargo and route merge all assume home↔one colony.
- Founding/ship task state is also singular, while save serialization already persists it. WP-1 must either persist an ordered multi-settlement/route plan or derive it reproducibly from settled state.
- Recommended tests: deterministic fixture with distinct fertility/ore islands proving 3+ owned settlements and routes; save/load continuation equality; after WP-2, content-driven tier-needs test and an Aristocrats end-to-end run.
- Key locations: `MediumAi.cs` lines 248–298, 500–525, 1033–1063, 1098–1130, 1417–1482, 1570–1623; `MediumAi.Citizens.cs` 16–53, 139–296, 329–391; `WorldStates.cs` 24–48; `AiEconomyModel.cs` 46–92.

### WP-1 Generalize multi-island production planning [x]
Depends on: WP-0
Agent: task-worker
Files: AI state and Medium AI sources; focused tests
Do: Replace the single-colony assumption with deterministic support for multiple economically selected settlements. Add save-compatible persisted AI ownership of production settlements/routes if needed, match each missing fertility/deposit chain to an island, maintain all routes and avoid changing the tier cap in this package.
Check: Focused AI tests prove 3+ own production islands and deterministic/save-continuation behavior.
Result:
- Added persisted, save-compatible production-settlement and route lists while retaining legacy scalar fields for old saves.
- Medium AI now repeatedly selects uncovered crop/deposit islands, develops all selected production settlements, and builds/updates one deterministic home route per island with normal commands.
- Generalized crop/tool assignment and route cargo; `MaxPlannedTierOrder` remains 2.
- Changed `State/WorldStates.cs`, `Ai/MediumAi.cs`, `Ai/MediumAi.Citizens.cs`, and `tests/Ai/AiCitizensTests.cs`.
- Added a deterministic split-fertility fixture proving 3 owned islands, 2 routes, and exact save/load continuation.
- Fixed crop-plan cache invalidation when a production settlement is added, and replaced the expensive generated-map seed search with a fixed custom-content fixture.
- Verification: full AI namespace passed, 50/50 tests; new 3-island save/load test passed; existing citizen and chain regression tests passed.

### WP-2 Complete all-tier economy and population progression [x]
Depends on: WP-0, WP-1
Agent: task-worker
Files: `MediumAi*.cs`, economy tests and AI fixtures
Do: Extend content-driven planning and placement to all current production chains and public buildings, raising the cap to the highest tier while preserving supply-based upgrade throttling.
Check: Deterministic AI scenario reaches tier 5 without command rejection loops or missing required chains.
Result:
- Earlier uncommitted experiments (fixed cap 4, tuned caps, route rewrites) caused 6 AI regressions and were discarded; patch kept outside the repo.
- Planning cap is now progressive (`MediumAi.PlanCap`): 2 until residents exist, then one above the highest own resident tier up to 4, ratcheted in AI memory (`planCap`) so a downgrade doesn't drop chains. Early play is unchanged.
- Crop groups dedupe by alternatives (citizens' separate spices need is planned) and count deposit chains; the AI now settles a third island (Timberfall, spices) with its own route (test `Medium_ai_settles_a_third_island_...`).
- The ship tops up wood for further colonies once Trading Post II stands (`ColonyWoodShort`).
- Verification: full `dotnet test IslandEconomyRTS.slnx` 974/974.
- Remaining: merchants/aristocrats are not reached. The home island has no free sites near 30 settler houses, so churches/baths/cocoa unlocks (150/210/200 citizens) stall and citizens downgrade. Needs residences and services on production islands. Split into WP-2a..2c (DD-054, 2026-12-20).

### WP-2a Relocate production to colonies [x]
Do: After the expansion, extra food chains and cash crops go to a colony whose island supports them; food joins the colony route cargo.
Result:
- Land expansion via `SiteFocus.Expand` marketplaces (SettlementPlanner), colony marketplaces when a crop chain finds no site.
- Final-good producers whose output nothing local consumes get a road (cart pickup).
- A colony processor without a site moves home (`headHome:<good>`), the colony ships its inputs (goldsmith's gold).
- `ProcessedGoods` plans cart-supplied processors (tailor from cloth).

### WP-2b Second city on a colony [x]
Do: Once the home island is full, the production settlement with most open land (Memory `city2`) gets residences, services, safety and upgrades; the upgrade gate shares one load over all cities; the route brings the city goods from home.
Result:
- `MediumAi.City.cs`: the city is founded on the free island with most open land (Osterholm on seed 3, about minute 143), not on an existing colony.
- City builds marketplace, fishers, foresters, its own cloth chain, home processors without a home site (`CityProcessor`, saves materials while one is due), services and up to 24 residences.
- City route: supplies + city house goods + processor inputs outward; city-made house goods (`CityExports`, at most half the slots) back home.
- Upgrade gate and first-step upgrades iterate home and city houses together.
- Home block clearing for tier services (citizens onward): houses, redundant services (`RedundantServices`), and once the city stands sheep farms and weavers.

### WP-2c Plan up to aristocrats [x]
Do: `MaxPlannedTierOrder` 5 (progressive via `PlanCap`); test: first aristocrats within 240 minutes on seed 3, save/load continuation.
Result:
- Tier orders are 0-based, so `MaxPlannedTierOrder = 4` already plans the aristocrats' needs; no raise needed.
- `AiAristocratTests`: aristocrats at about minute 170, 0 rejected commands, downgrades ≤ 6; second city and route survive save/load.

### WP-3 Documentation, feature matrix and full verification [x]
Depends on: WP-2
Agent: inline
Files: Handoff, feature matrix and related AI docs only if code changes expose a mismatch
Do: Mark the implementation result accurately, run the full verify workflow and prepare the final handoff.
Check: `verify` green; INDEX and handoff marked done/archive-ready.
Result:
- DD-054, GDD §21.4 and the feature-matrix row "KI-Wirtschaft" updated.
- `ChainsScenarioTests` skips start houses the AI cleared for a service.
- `dotnet test IslandEconomyRTS.slnx` 978/978, client build green.

## Decisions

- 2026-12-19: DD-052 fixes Medium AI's target as all modeled economy, highest resident tier, and no artificial two-island limit; reason: use newly implemented chains and islands as required.

## Open questions

- WP-0: Which smallest deterministic fixture can provide all required fertilities, iron and gold deposits without making tests excessively long?
