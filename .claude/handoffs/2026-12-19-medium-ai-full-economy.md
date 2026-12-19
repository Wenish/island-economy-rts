# Medium AI uses the full economy and top resident tier

Status: active
Created: 2026-12-19 · Updated: 2026-12-19
Next step: Run WP-0 to map the current AI economy gates, colony assumptions, route model and test harness; update this Result block.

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

### WP-0 Explore current Medium AI expansion model [ ]
Agent: Explore
Files: AI sources and focused AI tests above, plus `Content/Data/tiers.json`, `buildings.json`
Do: Trace the complete decision path from founding through tier 5; identify every hard-coded Tier 3 cap, home/colony-only assumption, unsupported chain, route update limitation and fixture/setup option. Produce a precise file/line-oriented implementation plan.
Check: Result names all affected locations and recommended focused tests.
Result:

### WP-1 Generalize multi-island production planning [ ]
Depends on: WP-0
Agent: task-worker
Files: AI state and Medium AI sources; focused tests
Do: Replace the single-colony assumption with deterministic support for multiple economically selected settlements, matching each missing fertility/deposit chain to an island and maintaining routes.
Check: Focused AI tests prove 3+ own production islands and deterministic/save-continuation behavior.
Result:

### WP-2 Complete all-tier economy and population progression [ ]
Depends on: WP-0, WP-1
Agent: task-worker
Files: `MediumAi*.cs`, economy tests and AI fixtures
Do: Extend content-driven planning and placement to all current production chains and public buildings, raising the cap to the highest tier while preserving supply-based upgrade throttling.
Check: Deterministic AI scenario reaches tier 5 without command rejection loops or missing required chains.
Result:

### WP-3 Documentation, feature matrix and full verification [ ]
Depends on: WP-2
Agent: inline
Files: Handoff, feature matrix and related AI docs only if code changes expose a mismatch
Do: Mark the implementation result accurately, run the full verify workflow and prepare the final handoff.
Check: `verify` green; INDEX and handoff marked done/archive-ready.
Result:

## Decisions

- 2026-12-19: DD-052 fixes Medium AI's target as all modeled economy, highest resident tier, and no artificial two-island limit; reason: use newly implemented chains and islands as required.

## Open questions

- WP-0: Which smallest deterministic fixture can provide all required fertilities, iron and gold deposits without making tests excessively long?
