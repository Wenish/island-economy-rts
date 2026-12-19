# Fire and fire station, plague and doctor (DD-049), then AI economy catch-up

Status: done
Created: 2026-12-19 · Updated: 2026-12-19
Next step: none — continue with 2026-12-19-ai-economy.md (WP-6 moved there).

## Goal

Implement Anno-1602-style fire (random ignition, spread, burn down to ruin, fire station sends
a cart over roads) and plague (outbreak in a house, spread, resident loss, doctor protects and heals),
with a lobby switch "Katastrophen" (default on). Afterwards: AI economy catch-up (medium AI uses
bread, meat, iron chains and higher tiers, plus fire station and doctor).

## Acceptance criteria

- [ ] Content: `fire_station` (2×2, 150/5/0/3 money/wood/bricks/tools, range 15, unlock 15 settlers) and
      `doctor` (2×2, 450/4/9/4, range 16, unlock 50 citizens) in buildings.json; balance values for fire/plague in data
- [ ] Fire: seeded ignition of eligible buildings (not trading post, roads, bridges, quay, fields),
      spread to neighbours after ~30 s, burn down after ~60 s → ruin (residents and goods lost)
- [ ] Fire station with building in range and road connection dispatches a cart; arrival extinguishes
- [ ] Ruins block tiles; demolishing a ruin is free
- [ ] Plague: seeded outbreak in a residence, spreads to nearby residences, infected houses lose residents
      and satisfaction; doctor range prevents infection and heals; without doctor it ends after a longer time
- [ ] Lobby/match setting `DisastersEnabled` (default true), in save, protocol and lobby UI; dev scenarios off unless testing
- [ ] Snapshot carries burning/ruin/infected state; client shows fire, ruin, plague marker and fire cart
- [ ] Tests: ignition determinism, spread, burn-down → ruin, extinguish via cart, no-road → burns,
      plague spread/heal/protection, disabled switch, save continuation, command rejection (demolish ruin of other player)
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test green
- [ ] Feature matrix rows Feuer, Pest, Öffentliche Gebäude, Ereignis-Schalter updated to `umgesetzt`
- [ ] Phase 2: medium AI builds bread/meat/iron chains, advances tiers, places fire station and doctor

## Constraints

- Simulation pure C#, no Godot; fixed 20 Hz tick, slow systems may run on intervals; seeded RNG only, stable iteration
- Content data-driven (Content/Data), content hash changes; review save and protocol versions
- GDD §19.1, §19.2, §19.5 (DD-049), §11.8
- Human and AI use the same commands

## Context pointers

All sim paths below are under `src/IslandEconomyRTS.Simulation/`.

- Tick order `Systems/SystemPipeline.cs:10-41` (insert new systems explicitly; Disaster after PopulationSystem, before Finance)
- Events `SimEvent.cs:6-25` (append-only), emitted via `GameSimulation.cs:228`
- Content: chapel template `Content/Data/buildings.json:152-162`, unlock e.g. `:191`; `Content/Definitions.cs:204-258` BuildingDefinition, `:367-417` BalanceDefinition + `Content/Data/balance.json`; validator `Content/ContentValidator.cs:107-190, 240-276`
- Unlock checks `Systems/ConstructionRules.cs:92-100`
- Coverage `Systems/EconomyPopulation.cs:90-117` `PopulationRules.IsCovered(sim, residence, serviceId)` (range + road network); `Systems/EconomyRoadPaths.cs:47-75` ShareNetwork
- Road pathfinder `Systems/EconomyRoadPaths.cs:82-213` (`ToBuilding` :108, start must be road/warehouse node); shared instance `LogisticsSystem.Paths` `Systems/EconomyLogistics.cs:40`
- Per-building walker template: `Systems/CarrierRules.cs:136-215`, state on `State/BuildingState.cs:71-86`, client `client/scripts/World/BuildingRenderer.cs:143` PoseCarrier
- BuildingState `State/BuildingState.cs:25-93` (`[JsonIgnore(WhenWritingDefault)]` for optional fields), ProductionStatus `:12-23` (append-only), ResidenceState `:96-114`
- Production status eval `Systems/EconomyProduction.cs:101-112,217`; upkeep `Systems/EconomyFinance.cs:83-94`
- Demolish `Commands/DemolishBuildingCommand.cs:20-84` (refund + storage return); `World/GridIndex.cs:492` BuildingStateChanged bumps Grid.Version
- Population loop `Systems/EconomyPopulation.cs:248-289, 378-447` (happiness :384-420, growth :422-433)
- RNG `Core/SimRandom.cs`, `State/GameState.cs:17` `Rng`, `GameSimulation.cs:32,77`
- MatchConfig `State/MatchConfig.cs:28-47` (+ factories :59-104), `MatchFactory.cs:14-43`; config travels in GameState.Match (no codec change)
- Lobby UI `client/scripts/Menu/MatchSetupScreen.cs:208-236` (rules rows; CheckBox pattern :163-168), `BuildConfig()` :628-661
- Save `Save/SaveGameSerializer.cs:52-60` (CurrentFormatVersion 10 → 11); protocol `src/IslandEconomyRTS.Networking/Protocol/Messages.cs:14` (13 → 14); snapshot = full GameState JSON
- Client: `client/scripts/World/BuildingRenderer.cs:221-271` Sync/Apply; `BuildingMeshFactory.cs:51-62` visualId; `CartRenderer.cs:60-90`; `Core/GameText.cs:160-168` status labels; `UI/Panels/BuildingPanel.cs:298-378`; `UI/Hud.cs:670-700` event toasts; `Build/BuildTool.cs:593` service radius ring
- Scenarios `Scenarios/ScenarioCatalog.cs:81-88` DevConfig (set DisastersEnabled=false), chains :304-310, skirmish :274
- Tests: `tests/IslandEconomyRTS.Tests/Economy/EconomyFixture.cs`, `DowngradeTests.cs`, `Construction/RoadTerritoryDemolishTests.cs`, `Scenarios/*`
- AI `Ai/MediumAi.cs:12-38` ids, `:617-700` NextHomeBuilding (chapel rule :674), `:757` FixRoads, `:1217` Census

## Technical design (decided by orchestrator, see Decisions)

- Separate RNG stream `GameState.DisasterRng` seeded from `Seed ^ 0x5D15A57E` (or similar), so existing systems' draws don't shift; no draws at all when `DisastersEnabled` is false.
- `MatchConfig.DisastersEnabled` default true. Test fixtures and `ScenarioCatalog.DevConfig` set it false (existing tests must stay deterministic); QuickPlay keeps default true.
- Fire state on BuildingState: `FireTicks` (int, 0 = not burning, counts ticks since ignition), `IsRuin` (bool). Fire cart = per-station walker on the fire station's BuildingState (`FireCartPath`, `FireCartTargetId`, `FireCartTicks`, `FireCartReturning`), modelled on CarrierRules.
- Eligible to burn: completed, not ruin, not burning, category not road/bridge/quay/field, not warehouse/trading post (check categories in Definitions). Balance (balance.json): `fireCheckIntervalSeconds` 10, `fireIgnitionChancePerBuildingPerMinute` 0.001, `fireSpreadSeconds` 30, `fireBurnDownSeconds` 60, `plague*` below.
- Spread: at fireSpreadSeconds a burning building ignites every eligible building whose footprint is within 1 tile (8-neighbourhood). Burn down at fireBurnDownSeconds → `IsRuin = true`, residents 0, input/output storage cleared, Enabled irrelevant; Status `Ruin`. Burning buildings produce nothing (Status `Burning`).
- Fire station coverage: completed, not ruin, same owner, distance by IsCovered-style centre math ≤ serviceRadius 15 and ShareNetwork. One cart per station; dispatched to nearest burning covered building (ascending id tie-break); cart walks via RoadPathfinder at carrier speed; on arrival FireTicks=0 (extinguished), cart returns.
- Ruin: no production, no upkeep, no service, no residents, does not count for unlocks/population. Keeps its territory contribution (no territory recompute until demolished). Demolish: refund 0, no goods returned.
- Plague state on ResidenceState: `PlagueTicks` (0 = healthy). Doctor coverage = `PopulationRules.IsCovered(sim, residence, "doctor")`. Every `plagueCheckIntervalSeconds` 10: outbreak chance per uncovered residence `plagueOutbreakChancePerResidencePerMinute` 0.0003; infected spread to uncovered residences within `plagueSpreadRadius` 6 with `plagueSpreadChance` 0.25 per check; covered infected heal after `plagueHealSecondsWithDoctor` 20; uncovered end after `plagueDurationSeconds` 240. Effect in PopulationSystem: happiness −`plagueHappinessPenalty` 20, no growth, lose `plagueResidentLossFraction` 0.1 of residents per population interval (min 1 remains).
- Events: `BuildingCaughtFire`, `FireExtinguished`, `BuildingBurnedDown`, `PlagueOutbreak`, `PlagueEnded` (append).
- ProductionStatus append `Burning`, `Ruin`. Save version 11, protocol 14.

## Work packages

### WP-0 Explore [x]
Agent: Explore
Result: Context pointers above.

### WP-1 Content + settings + state [x]
Agent: task-worker
Files: buildings.json, balance.json, Definitions.cs, ContentValidator.cs, MatchConfig.cs, GameState.cs, GameSimulation.cs, BuildingState.cs, SimEvent.cs, SaveGameSerializer.cs, Messages.cs, ScenarioCatalog.cs, test fixtures, client MatchSetupScreen.cs
Do: fire_station + doctor buildings (category public, serviceId "fire_station"/"doctor", serviceRadius 15/16, unlock settlers 15 / citizens 50, costs per DD-049, upkeep and workers like similar buildings in docs/research/Anno1602.md, visualId building_fire_station/building_doctor); balance fields + validation; MatchConfig.DisastersEnabled; GameState.DisasterRng; state fields + enum values + events (no behaviour yet); save 11, protocol 14; DevConfig + test fixtures disable disasters; lobby CheckBox "Katastrophen" in Rules section. Services "fire_station"/"doctor" with no tier need must not break validation.
Check: dotnet test green; client build green.
Result:
- Content: fire_station (upkeep 10, 2 workers, build 30 s) and doctor (upkeep 30, 2 workers, 45 s) after chapel in buildings.json (Anno upkeep not in research doc → own values). balance.json + BalanceDefinition: fire*/plague* fields per design plus `fireStationServiceId`/`doctorServiceId` (defaults in record); validator checks ranges, burnDown > spread, duration > heal, both service ids provided.
- State: `MatchConfig.DisastersEnabled` (default true); `GameState.DisasterRng` = `GameSimulation.CreateDisasterRng(seed)` (seed ^ 0x5D15A57E, stream 1602), re-seeded on load when State==0 (pre-11 saves). BuildingState FireTicks/IsRuin/FireCartTargetId/FireCartPath/FireCartTicks/FireCartReturning, ResidenceState.PlagueTicks (all WhenWritingDefault/Null). ProductionStatus + Burning, Ruin; SimEventType + 5 events. Save 11, protocol 14.
- Off in: ScenarioCatalog.DevConfig and Skirmish scenario; tests via new `TestUtil.Calm()` extension on all MatchConfigs.* fixtures (except MatchFactoryTests) and TwoHumans.
- Client: MatchSetupScreen Rules row "Disasters" with CheckBox "Fire and plague" (default on) → BuildConfig. English like the neighbouring rows (they are English, not German).
- Tests: new tests/.../Disasters/DisasterSetupTests.cs (content values, balance, 2 validation rejections, defaults/dev off, RNG stream separation, save round trip with off + continuation, pre-11 load defaults, fields omitted when default); ContentTests building list + unlock table extended.
- Verify: dotnet test 937/937 passed; client build 0 errors. No Godot smoke run (no visual change beyond the lobby row). GameText.Status has no label for Burning/Ruin yet (WP-4).

### WP-2 Fire system [x]
Depends on: WP-1
Agent: task-worker
Files: new Systems/FireSystem.cs, SystemPipeline.cs, EconomyProduction.cs, EconomyFinance.cs, EconomyPopulation.cs (ruins excluded), DemolishBuildingCommand.cs, tests/.../Disasters/FireTests.cs
Do: per Technical design. Tests: determinism (same seed same fires), disabled → never, spread after 30 s, burn-down → ruin (residents/goods lost, no upkeep, no production), extinguish by cart with road, no road/out of range → burns down, demolish ruin free + other player's ruin rejected, save mid-fire and continue identical.
Result:
- New `Systems/FireSystem.cs`: `FireRules` (CanBurn, internal Ignite/Extinguish/BurnDown, Covers, SpreadTicks/BurnDownTicks, `GetFireCart` → `FireCartWalker` for WP-4) + `FireSystem` (pipeline after Population, before Finance). Order per tick: carts move/dispatch (1×/s, nearest covered fire not targeted by another cart, own RoadPathfinder from a road tile next to the station, carrier speed) → fires age/spread (8-neighbourhood, any owner)/burn down → seeded ignition every 10 s only if DisastersEnabled. Cart: target no longer burning → turns around; road cut → back home instantly. Ignite/extinguish/burn-down call `Grid.BuildingStateChanged()` + emit events.
- Ruin = IsRuin + Enabled=false (reuses existing Enabled filters: carriers, quarries, shipyard, coverage). Burn-down: carrier released (OnProcessorRemoved), harvest/quarry worker released, residents 0, input/output/IncomingReserved cleared (OutgoingReserved kept, drained by arriving carts), capacity recomputed for storage buildings.
- Exclusions: Production (Ruin/Burning status; burning keeps carrier walking + harvest/quarry reservations), upkeep, workers, population buckets + services, IsCovered, RecomputeCapacity, GetUpgradeBlockers (ruin → MaxTier), logistics (no deliveries to burning; cart arriving at a ruin brings cargo back). SetBuildingEnabled rejects ruins (InvalidState); MediumAi ManageCoins skips ruins (would retry forever). Demolish ruin: refund 0, storage not returned, shipyard queue not refunded.
- Files: Systems/FireSystem.cs (new), SystemPipeline.cs, EconomyProduction.cs, EconomyFinance.cs, EconomyPopulation.cs, ConstructionRules.cs, EconomyLogistics.cs, Commands/DemolishBuildingCommand.cs, Commands/EconomyCommands.cs, Ai/MediumAi.cs; tests/.../Disasters/FireTests.cs (11 tests).
- Verify: dotnet test 948/948 passed; client build 0 errors. Burning services still provide coverage (only ruins don't). No save/protocol change needed (fields from WP-1).

### WP-3 Plague system [x]
Depends on: WP-2 (shared files)
Agent: task-worker
Files: new Systems/PlagueSystem.cs, SystemPipeline.cs, EconomyPopulation.cs, tests/.../Disasters/PlagueTests.cs
Do: per Technical design. Tests: outbreak determinism, spread to uncovered neighbours, doctor protects + heals, ends without doctor after duration, resident loss + happiness penalty + no growth, disabled → never, save continuation.
Result:
- New `Systems/PlagueSystem.cs`: `PlagueRules` (IsInfected, CanBeInfected, IntervalTicks, ResidentLoss, internal Infect/End) + `PlagueSystem` (pipeline after FireSystem). Every 10 s: completed non-ruin residences ascending id; doctor coverage via IsCovered against pre-filtered doctor list. Course: PlagueTicks=1 on infection, += interval per check; covered → heal at age ≥ healSeconds (PlagueEnded Value=1), else ends at age ≥ duration (Value=0). Course runs even with disasters off (no RNG); spread (any owner, centre distance ≤ radius, uncovered only) then outbreak draw from DisasterRng only when DisastersEnabled; new infections applied after all draws. Infect/End bump Grid version + emit PlagueOutbreak/PlagueEnded.
- Note: a doctor built later heals an infection older than 20 s at the next check (no separate heal timer, avoids a state field).
- PopulationSystem: infected → happiness −penalty, no growth, loses ceil(residents×0.1) per interval (min 1 remains).
- Tests: tests/.../Disasters/PlagueTests.cs (8 tests: determinism, disabled no draws, spread radius, doctor protect+heal, duration end, effects, ruin not infectable, save continuation).
- Verify: dotnet test 956/956 passed; client build 0 errors. No save/protocol change.

### WP-4 Client presentation [x]
Depends on: WP-2, WP-3
Agent: task-worker (godot-client)
Do: meshes for fire station, doctor, ruin; burning effect (e.g. orange flicker/flame mesh) and plague marker over houses; fire cart rendered like carrier; status labels; building panel shows burning/ruin/plague and ruin demolish; event toasts; build-tool radius ring. Headless build + smoke test.
Result:
- BuildingMeshFactory: FireStation (red roof, watch tower with bell, barrels, ladder), Doctor (white house, blue roof, green cross, herb garden), `RuinVisualId` "ruin" mesh per footprint (charred stubs, beams, ash).
- BuildingRenderer: entry recreated when IsRuin flips (ruin mesh, no walkers); flames (unshaded cone mesh per footprint, frame-clock flicker) while FireTicks>0; plague banner with skull bobbing above infected houses; `FireCart` (red water cart + red-coated pusher via Miner.PoseCarrier) from FireRules.GetFireCart on fire stations.
- GameText Burning/Ruin labels; BuildingPanel: burning line (burn-down countdown, cart coming / station in range / no station), fire station cart status, plague line (doctor healing vs. ends in ~s), ruin view with "Clear ruin" button (no refund); UiActions.Demolish. BuildTool demolish tooltip "Refund: none (ruin)". Hud toasts (English like the others) for the 5 events. Radius ring already generic via ServiceRadius (no change).
- SmokeTest: ruin mesh footprint bounds checked for every footprint size.
- Files: client/scripts/World/{BuildingMeshFactory,BuildingRenderer}.cs, Core/GameText.cs, UI/{UiActions,Hud}.cs, UI/Panels/BuildingPanel.cs, Build/BuildTool.cs, Game/SmokeTest.cs.
- Verify: dotnet test 956/956; client build 0 errors; Godot 4.8 Windows headless build ok (only the known editor HotReload timer noise), smoke test PASSED.
- Not checked visually (headless): flame/plague/cart look in-game. Check via QuickPlay (disasters on) or a dev scenario in WP-5.

### WP-5 Docs, matrix, scenarios [x]
Agent: inline
Do: feature matrix rows (Feuer, Pest, Öffentliche Gebäude, Ereignis-Schalter, Überblick 4 + 13), README/docs mentions, optional dev scenario "disasters".
Result (scenario part, task-worker): dev scenario 10 "disasters" in ScenarioCatalog.cs (settler town, fire station + doctor placed at the town edge via PlacePartial so they cover part of it; ignites one covered house + one uncovered building, infects one doctor-covered + one uncovered house; DisastersEnabled on). Client lists it automatically (ScenariosScreen enumerates ScenarioCatalog.All). Tests: new Scenarios/DisastersScenarioTests.cs (90 s: covered fire extinguished by the station, uncovered → ruin, covered plague healed); ScenarioTests updated to 10 scenarios + marketplace coverage. dotnet test 959/959 green, client build green. Docs/matrix still open (orchestrator).

### WP-6 AI economy catch-up [moved]
Separate phase after fire/plague: medium AI builds bread/meat/iron chains, advances tiers, places fire station and doctor, clears ruins. Moved to .claude/handoffs/2026-12-19-ai-economy.md.

## Decisions

- 2026-12-19: DD-049 recorded (Anno-near fire with cart, ruin, plague outbreak+heal, lobby switch default on).
- 2026-12-19: Ruin = flag on BuildingState (keeps footprint and territory) — avoids territory recompute side effects.
- 2026-12-19: Separate DisasterRng stream — keeps existing deterministic tests and AI behaviour unchanged.
- 2026-12-19: Fire cart = per-station walker like DD-009 carrier — logistics carts are warehouse-bound.
- 2026-12-19: Doctor coverage reuses IsCovered (needs road network), slight simplification vs Anno ("road not always required").

## Open questions

- none
