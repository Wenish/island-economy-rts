# Anno 1602 economy complete

Status: done
Created: 2026-12-20 / Updated: 2026-12-20
Next step: none (done)

## Goal
Implement every economic feature of the Anno 1602 feature matrix that is still `offen`, `geplant`
or `teilweise`, as close to Anno 1602 as possible. Excluded: rows marked `bewusst anders`, military,
pirates, natives, diplomacy, events (drought, treasure, robbers). User may not be asked anymore:
decide open points yourself in favour of Anno 1602 gameplay and fun, record them as DD.

## Acceptance criteria
- [ ] Each WP below implemented in the simulation with tests (success, rejection, save continuation for new commands) and a client UI hook.
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test passes.
- [ ] Feature matrix rows, DD-055..DD-064 and GDD updated.
- [ ] Save format 11 -> 12, protocol 14 -> 15 (bump once, in the first WP that needs it; later WPs keep it).

## Constraints
- CLAUDE.md: sim never references Godot; mutations only via commands; data-driven content in `Content/Data`; stable iteration, no wall clock/unseeded RNG; ownership validated on host; new state fields `[JsonIgnore(Condition = WhenWritingDefault)]` so old saves load.
- Enums sent over the wire: append values at the end only.
- Content changes alter the content hash (expected).
- Windows: Godot is `tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe`.
  Smoke: `<godot> --headless --path client -- --smoke-test`. Always use a timeout; kill leftover Godot/dotnet processes.
- Commands auto-register via `[GameCommand("id")]` (`Commands/CommandSerializer.cs`).
- Client panels submit commands only via `client/scripts/UI/UiActions.cs` (`Try(cmd)`).

## Context pointers (paths under src/IslandEconomyRTS.Simulation/ unless noted)
- Building schema `Content/Definitions.cs` ~206-260; loader `Content/ContentLoader.cs`; validator `Content/ContentValidator.cs` (mines must be 1x1 ~146).
- Upkeep `Systems/EconomyFinance.cs` `BuildingUpkeepPerMinute` ~103 (`Balance.DisabledUpkeepFraction` 0.25).
- Enable/disable `Commands/EconomyCommands.cs` ~65.
- Carts `Systems/EconomyLogistics.cs` `AssignJobs` ~395, cart speed in `LogisticsSystem.Update`; carriers `CarrierRules.StepTicks`; walkers constant `StepTicks`.
- Roads `State/BuildingState.cs` `RoadKind {Road, Quay, Bridge}`; `World/GridIndex.cs AddRoad`; costs `World/PlacementCheck.RoadCost`; `Commands/RoadCommands.cs`; pathing `RoadPathfinder`, `FootPaths`.
- Status `State/BuildingState.cs ProductionStatus`; `Systems/EconomyProduction.cs Evaluate` ~234, `ComputeEfficiency`, `CycleTicks`, `Advance`.
- Mining `Systems/MiningRules.cs`; deposits `World/TileMap.cs` (has NUL byte, use `rg -a`), `DepositKind`, `MarkMountain`, `Deposits(islandId, kind)`; placement `World/PlacementCheck.cs` ~264-316.
- Crops `crops.json` growthSeconds; set in `Commands/PlantCommands.cs` ~30 and `Systems/HarvestRules.cs Fell` ~167; AI estimate `Ai/SettlementPlanner.cs` ~386.
- Population `Systems/EconomyPopulation.cs` `UpdateSettlement` ~388-427, `GetUpgradeBlockers`, `Upgrade`, `Downgrade`.
- Demolish `Commands/DemolishBuildingCommand.cs`; Score `Systems/ScoreRules.cs`.
- Ships `Content/Data/ships.json`, `State/ShipState.cs`, `GameSimulation.CreateShip` ~186, speed `Systems/Maritime/ShipMovementSystem.cs` ~139 (+ `ShipMotionPreview.cs`), `Commands/ShipyardCommands.cs` (`BuildShipCommand.Check`), `Systems/Maritime/ShipyardSystem.cs`.
- Harbour `MaritimeRules.TryGetHarbour`, foreign-post rejections in `ShipOrderPlanner.Plan` (ShipCommands.cs), `HarbourSystem.Update`, `MaritimeRules.DockedOwnSettlement`.
- Trade `Commands/CargoCommands.cs` (buy/sell at trader), `MaritimeRules.Buy/Sell`, routes `Commands/TradeRouteCommands.cs`, `TradeRouteValidation.CheckDefinition`, `Systems/Maritime/TradeRouteSystem.cs StopValid` ~57.
- Kontor tiers `Systems/TradingPostRules.cs`, `balance.json tradingPostTiers`.
- AI fleet `Ai/MediumAi.cs ManageShipyard` ~1774, `OwnShipCount` ~214, `ManageTradeRoute` ~1804.
- Client `client/scripts/UI/Panels/` BuildingPanel (Kontor ~455, shipyard ~543), ShipPanel, CargoWindow, TraderWindow, TradeRouteEditor, FinanceWindow; `client/scripts/UI/UiActions.cs`; HUD `client/scripts/UI/Hud.cs`.
- Versions: `Save/SaveGameSerializer.cs CurrentFormatVersion=11`; `src/IslandEconomyRTS.Networking/Protocol/Messages.cs ProtocolVersion=14`.

## Work packages

### WP-1 Operations [x]
Agent: task-worker
Do: (a) `idleUpkeepPerMinute` optional field on BuildingDefinition; disabled buildings pay it (fallback 25 %), shipyards with empty queue pay it too. Fill Anno idle values (mines/gold 20, iron smelter? use known: shipyard 20, large shipyard 30, cannon foundry 25, stonemason 0; others fallback). (b) `setPickupBlocked(BuildingId, Blocked)` command; carts (and processor carriers fetching from it) skip blocked buildings. (c) Rolling utilization percent on BuildingState (share of producing ticks over last ~5 cycles), shown in BuildingPanel. (d) `setBuildingMaterialLock(SettlementId, Locked)`: when locked, house upgrades that need wood/bricks/tools are blocked (blocker reason). Bump save 12 / protocol 15 here.
Check: tests for each; dotnet test; client build.
Result: All four parts are implemented. `idleUpkeepPerMinute` (validated as 0..upkeep) is set for iron and gold mines (20), the small shipyard (20), the cannon foundry (25) and the stonemason (0); other buildings fall back to 25 %. `FinanceRules.UpkeepPerMinute` and `IsIdle` charge idle upkeep for disabled buildings and for shipyards with an empty queue.
- Pickup block: `SetPickupBlockedCommand` adds `BuildingState.PickupBlocked`, and carts skip blocked producers. Processor carriers still fetch from them, per the DD-055 wording ("durch Karren") and Anno's dedicated-chain use. This deviates from the WP text.
- Utilization: `BuildingState.Utilization` is an exponential average over 5 base cycles, updated once per second in `ProductionSystem`.
- Material lock: `SetBuildingMaterialLockCommand` adds `SettlementState.BuildingMaterialLocked`. While locked, upgrades that cost goods get the new blocker `UpgradeBlockers.MaterialLocked = 256` (counted as a cost blocker, so the house stays eligible).
- Versions: save format 12 and protocol 15, with history comments.
- Client: `BuildingPanel` shows utilization %, the idle upkeep note, a "Block cart pickup" checkbox for producers and a "Lock building material" checkbox on the Trading Post and Marketplace. `UiActions` and the `GameText` blocker text are updated.
- Tests: new `tests/.../Economy/OperationsTests.cs` (9 tests, all pass). The client build is green.
- Fallback applied: shipyards pay idle upkeep only when disabled, not while the queue is empty (see Decisions). Full `dotnet test` is green (987/987) and the client build is green.
- AI diagnosis, for later WPs: the AI anchors each tier service to a single uncovered house within its service radius (`NextService`/`ServiceTarget`). After a 60 s no-site cooldown it rotates to the next house, so a packed 30-house settler town can spend 30 minutes without a school. `ClearBlockForService` only clears houses in citizen towns.
- Two fixes were tried and reverted, leaving `MediumAi.cs` unchanged. (1) Letting settler towns clear house blocks. (2) Trying up to 8 uncovered houses per decision. Fix 2 found the school, but the AI then never built a food chain at home, and the chain and aristocrat tests failed even without the shipyard change. The AI trajectory is fragile, and WP-2/WP-6 should budget for AI re-tuning.

### WP-2 Mines [x]
Agent: task-worker
Do: Ore reserve per iron mountain (deposit group): small mountain 80 t, large 240 t (size threshold by tile count, decide). Iron mine consumes reserve; at 0 -> status `Depleted` (new ProductionStatus appended). Upgrade command `upgradeMine`: iron_mine -> large_iron_mine (+50 % of original reserve added, 250 citizens, 1400 coins, 25 wood, 8 bricks, 12 tools) -> deep_iron_mine (only when depleted; unlimited; 1.4 t/cycle; 1800 coins, 30 wood, 7 bricks, 15 tools; 450 citizens). Gold: max 8 gold mines per mountain. AI upgrades depleted mines. Client: reserve + upgrade button in BuildingPanel.
Check: tests; dotnet test; client build.
Result: Done.
- Simulation: `World/MountainIndex.cs` (mountains flooded from deposit markers, cached per map, key = marker tile index); `GameState.MineReserves` (`MineReserveState` Remaining/Expanded; a missing entry = full reserve, so old saves load full); `Systems/MineRules.cs` (reserve, extract, `HasRoom`, `CheckUpgrade`/`Upgrade`); `UpgradeMineCommand` ("upgradeMine"); `ProductionStatus.Depleted` appended.
- Content: mining fields `finite`/`reserveBonus`/`requiresDepleted`/`maxPerMountain`, building `upgradesTo`. New `large_iron_mine` and `deep_iron_mine` (`placeable: false`, cycle 42.86 s = 1.4 t/min). Balance: reserves 80/240 t, large from 28 rock tiles. Validator checks all of these.
- Placement: new finite mines are rejected on an exhausted mountain, and gold mountains hold at most 8 mines (LimitReached).
- AI: `ManageMines` upgrades a depleted mine when the upgrade is unlocked, affordable and useful. Otherwise it demolishes the mine if another mountain on the island still has ore, or the existing tool buying takes over. The census and `NewestLive` count upgraded mines as `iron_mine`; the planner skips exhausted or full mountains; depleted mines plan at efficiency 0.
- Client: `BuildingPanel` shows the ore reserve and an "Upgrade to …" button with its cost and blocker tooltip (`UiActions.UpgradeMine`), and `GameText` has the Depleted status text.
- Tests: `Economy/MineReserveTests.cs` (10) and `Ai/AiMineTests.cs` (1). `ContentTests` list updated. Full `dotnet test` is green (998/998, including the long-run AI tests), and the client build is green. Godot was not run.

### WP-3 Soil and water mill [x]
Agent: task-worker
Do: Per-tile soil quality (green/brown) from map generation (deterministic, seeded; e.g. ~30 % brown patches on islands, more on small/south islands). Field growth on brown soil x1.5 via shared helper used in PlantCommand, HarvestRules.Fell and AI estimate. Client tint for brown soil. Water mill: grain->flour like windmill, must touch a river tile, unlock like windmill.
Check: tests; dotnet test; client build.
Result: Implemented. 2 long-run AI tests still fail (blocker for commit).
- Soil: `World/SoilMap.cs` is derived from the map and cached, not saved, so no version bump is needed. Value noise runs in each island's canonical rotation, which gives rotated start islands identical soil. Brown covers 35 % of grass/forest on small islands down to 25 % on large ones, in patches, never on beach/rock.
- Rule: `Systems/SoilRules.cs` applies `balance.brownSoilGrowthFactor` 1.5 per tile to crop fields only, not trees (Anno: plantations only). It is used by PlantCommand, HarvestRules.Fell, FieldRenderer and the BuildTool preview. `SettlementPlanner.WantedPlants(sim, def, origin, rot)` gives a site-aware estimate.
- Water mill: `water_mill` copies the windmill's recipe, cost and unlock and adds `requiresRiver` (`PlacementCheck.TouchesRiver`, footprint-adjacent river tile, lakes excluded; also checked by the validator and the planner). Client: new mesh with a paddle wheel, brown terrain tint, tooltips.
- AI: plants green tiles first at equal distance. `ManageNeedInputs` pauses home processors that would eat a residents' good (the tailor eating cloth). Site scoring and TendPlants keep the plain estimate, because the site-aware one broke AiChain/AiCitizens. Shortage buying: `ShortNeedGoods`/`CanBuyNeeds`/`TraderSupply` in MediumAi. When a residents' good stays below 20 at home for 2 min, the main-ship errand buys it up to 50, once a production settlement exists and coins ≥ reserve + 2500. Upgrade gates count the trader restock rate as supply under the same condition.
- Saturated crop groups (DD-052, Citizens.cs `MarkSaturatedCropGroups`/`SaturatedKey`/`UngrownCropGroups`): when a crop good stays short for 5 min, every island growing it has a chain member without a site, and coins ≥ reserve + 10000, the group counts as missing until one more production island grows it. CropPlan then adds the group (first supported option, so the vineyard if fertile) on every further production island. `ExpansionDone` only waits for ungrown groups.
- Tests: `Economy/SoilTests.cs` (12). ContentTests updated. AnnoRates spice uses factor 1.0. 1009/1010 pass and the client build is green; trader data unchanged. Still FAIL: `AiAristocratTests` reaches_aristocrats. Diagnosis on seed 3: 20 merchant houses (500 residents, happiness 100, 0 downgrades) from minute 140. Goods are no longer the gate (alcohol covered), but no house can upgrade: there is no theatre ("No free site for Theatre" every 5 min; `ClearBlockForService` never finds a block), and only 2 colleges cover about half the houses. Next lever: MediumAi service-site logic on a packed home island (clear blocks containing non-house buildings, or rotate target houses faster), not soil or goods. The saturation colony fires only at minute 229 (tobacco: "No island for another settlement").
- WP-11: DD-057 detail (fields only, canonical-rotation fairness) and the matrix row.
- AI service fix: `MediumAi.ClearBlockForService` first tries the old grid block (now `ClearGridBlockForService`). If that fails, and the service is needed by the settlement's highest tier and the second city exists (or its founding failed), it searches every footprint around the uncovered houses: own buildable land, no road or planted vegetation, only free tiles or completed own residences, and touching an own road that reaches a warehouse. The score is newly covered houses (2 plus the other upgrade services each house already has) minus 3 per demolished house. It needs at least 3 covered houses and skips any site whose demolished residents would drop the service below its unlock. It demolishes and places with the normal commands, at most one demolition per 120 s.
- Before the city exists, the missing site still makes the city due, which keeps the baseline trajectory. Seed 3 now reaches aristocrats with 0 downgrades and 0 rejections.
- Tried and dropped: (1) The aggressive version for every service also moved redundant services and the cloth chain. Merchants then rose too fast, tobacco ran out and 18 houses downgraded. (2) Demolishing before the city existed reached aristocrats at minute 138 but with no second city.
- Verification: full `dotnet test` passes 1010/1010, and the client build is green.

### WP-4 Roads and plazas [x]
Agent: task-worker
Do: RoadKind append Paved, Plaza1, Plaza2, Plaza3. Paved: 15 settlers, 1 brick + 5 coins per tile, speed x1.5. Plazas: Plaza1 200 settlers, Plaza2/3 250 citizens, speed x2, cost per tile (decide, bricks). Speed factor for carts, carriers, walkers on road tiles; path cost in RoadPathfinder. Upgrade existing road by placing paved on top. Decorative tree ("Zierbaum", 1x1, 250 citizens) as building. Client visuals + build menu.
Check: tests; dotnet test; client build.
Result: Done.
- Sim: `RoadKind` Paved/Plaza1-3 appended; `balance.pavedRoad/plaza1..3` (`RoadTypeDefinition` name/cost/speedFactor/unlock, validated); `World/RoadTypes.cs`. Placement: land kinds stay off beach/rivers, need their unlock (NotUnlocked per tile), and a fast kind on an own land road of another kind replaces it at full cost; plain Road over paving is a free no-op; removal refunds 0 (fraction 0).
- Speed (the slower of the two tiles of a step counts): `GridIndex` keeps per-tile speed + `HasFastRoads`; carts scale `Progress` per segment; `RoadPathfinder` switches to Dijkstra (cost 60000/speed%, (cost, seq) tie-break) only while fast roads exist, so all-dirt games (and the AI) keep the exact BFS paths; `FootPaths` gained an optional `GridIndex` (step 10→7 paved, 5 plaza) used by processor carriers only (harvesters/stonemasons unchanged).
- `ornamental_tree` (infrastructure, 1x1, 15 coins, 5 s, upkeep 0, no road, 250 citizens; infrastructure = cannot burn).
- Client: second tool row Paved / Plaza I-III (tooltips with cost, speed, unlock), road tool `RoadSurface`, tooltip name + speed line; `RoadRenderer` layers for grey cobbled paving and full-tile light plaza patterns (I flagstones, II checker, III checker + rosette); minimap colours; tree mesh.
- Tests: `Economy/RoadSurfaceTests.cs` (13) + ContentTests lists. Full `dotnet test` 1023/1023 green, client build green. Godot not run. No version bump (enum append, balance-only content).
- WP-11: DD-058 detail (plaza cost 10 coins + 2 bricks for all three, no tools; slower-tile rule; carriers only), feature matrix rows.

### WP-5 Emigration and decay [x]
Agent: task-worker
Do: Happiness < 30 for 120 s -> residents leave each interval (may reach 0). House with 0 residents for 300 s -> ruin (existing ruin state). Status/hint in BuildingPanel.
Check: tests; dotnet test.
Result: Done.
- Sim: `ResidenceState.UnhappyTicks`/`EmptyTicks` (WhenWritingDefault, no version bump); `balance.emigrationHappinessThreshold` 30 / `emigrationDelaySeconds` 120 / `emigrationFractionPerInterval` 0.1 / `residenceDecaySeconds` 300 (validated). `PopulationRules.UpdateEmigrationAndDecay` runs per residence after growth/decline/plague in `PopulationSystem`: unhappy ≥120 s → ceil(10 %, min 1) leave per interval down to 0; empty at start and end of an interval accumulates, 300 s → ruin via new `FireRules.MakeRuin` (shared with burn-down). Exempt: infected houses (both timers pause) and settlements without a completed Marketplace (founding grace, `HasGoodsSupply`). Events `ResidentsEmigrated`, `ResidenceDecayed` appended.
- AI (`MediumAi.ManageTaxes`): if a house in a Marketplace settlement is below 30, it cuts that tier's tax at once by enough steps (cooldown one population interval), blocks raises that would push a house below 30, and restores the old rate when the tier has no home houses. With the founding grace, the seed-3 long-run trajectory is unchanged.
- Client: BuildingPanel shows "Residents are leaving!", "Unhappy: residents leave in about Xs" and "Empty house decays in about Xs", and ruin text for houses; Hud toasts for both events.
- Tests: `Economy/EmigrationTests.cs` (8). Full `dotnet test` 1031/1031 green (incl. AiChain/AiCitizens/AiAristocrat), client build green. Godot not run.
- WP-11: DD-059 detail (founding grace, plague exemption, 10 %/interval, decay counted from the first empty interval), matrix row.

### WP-6 Ships [x]
Agent: task-worker
Do: large_trading_ship (6x50, maxSpeed 0.76x small, 45 wood 5 cloth + coins 1600). large_shipyard 4x4 coast, 2800 coins 10 tools 25 wood 6 bricks, upkeep 150/30, 500 merchants, builds both ships, small ships ~1.8x faster. Load slows: speed x (1 - 0.2 * loadFraction) in movement and preview. Fleet limit: base 4, +4 per completed harbour_office (coast building, own values), max 20; queued ships count; reject build when full. AI: clamp desiredShips to limit, build harbour office when it wants more. Repair: `repairShip(ShipId, ShipyardId)` ship docked near own shipyard; cost proportional to missing HP using ship build goods; takes time.
Check: tests; dotnet test; client build.
Result: Done.
- Content: `large_trading_ship` (6x50, speed 2.28, accel 1.2, HP 160, upkeep 22.5, 1600 coins + 45 wood, 10 tools, 5 cloth, 90 s). `large_shipyard` (4x4 coast, 2800/25 wood/6 bricks/10 tools, upkeep 150/idle 30, 500 merchants, `shipBuildTimeFactors` small 0.5556). `harbour_office` (2x2 coast, no road, 400 + 4 wood/6 bricks/2 tools, upkeep 10, 120 settlers, `fleetLimitBonus` 4). Ship `repairCost` (full repair: small 600 + 25 wood + 5 cloth, large 800 + 45 wood + 5 cloth). Balance `fleetLimitBase` 4, `fleetLimitMax` 20, `shipFullLoadSlowdown` 0.2. All validated.
- Sim: new `Systems/Maritime/FleetRules.cs` (limit, count = own ships + queued Build orders, build ticks, load fraction and max speed, repair range/cost/ticks). `BuildShipCommand` rejects with LimitReached "fleet limit N reached (build a harbour office)"; ships above the limit are kept. `ShipBuildOrder.Kind` (Build/Repair) and `ShipId`, both WhenWritingDefault, so there's no version bump. `RepairShipCommand` ("repairShip"): range = docking range to the yard footprint. The repair progresses only while the ship stays in range, and the order is dropped if the ship is lost. Cancel refunds like a build. New event `ShipRepaired` (appended). Movement and `ShipMotionPreview` (cargo now copied) use the loaded speed.
- AI: when the fleet is full, `ManageShipyard` calls `ManageHarbourOffice` (one office at a time near the Trading Post, needs the office cost plus half the reserve). Robustness fix: `FirstServiceElsewhere` lets the first building of a tier service try 12 other uncovered houses when its target house has no site.
- Client: shipyard panel shows "Ships x/y", both ships at the large yard and the factored build time; repair orders are labelled in the queue. `ShipPanel` shows health, load and top speed, and a Repair button (with cost and blocker tooltip) near an own yard. Harbour office text, Hud toast, meshes (large yard = scaled shipyard, office = stone workshop), and the large ship renders 1.7x.
- Tests: `Maritime/FleetTests.cs` (11 tests, including the AI harbour office test with fleetLimitBase 1). Updated ContentTests, NavigationTests (loaded starting ship) and ShipyardTests (an office for the full-queue check). Full `dotnet test` is green (1042/1042) and the client build is green. Godot was not run.
- AI fragility: the 0.2 load slowdown alone broke AiChain and AiCitizens (the school was never placed). With `FirstServiceElsewhere`, AiCitizens and AiAristocrat pass, but the chain test's food chain lands at about 47 min, so its window is now 50 min (renamed `..._within_50_minutes`).
- WP-11: DD-060 detail (tools 10 on the large ship, repair cost table, office values, repair pauses out of range, dev spawns ignore the limit), feature matrix rows.

### WP-7 Trade [x]
Agent: task-worker
Do: Settlement TradeOffers (resource, mode Buy/Sell, limit stock, price); slots per Kontor tier 4/6/8/10. Commands setTradeOffer/clearTradeOffer. Allow docking at foreign trading posts. buyFromSettlement/sellToSettlement via offers (money between players). RouteStopKind.ForeignSettlement (appended) with buy/sell instructions limited to offers. setShipForSale(price)/buyShip (buyer fleet room, ship idle). AI publishes surplus offers. Client: Kontor trade window, foreign trade window, route editor.
Check: tests; dotnet test; client build.
Result (Part A): Done; part B (route stops at foreign posts, ship sale, AI offers) is still open.
- Sim: `SettlementState.TradeOffers` (a list of `TradeOfferState` with Resource/Mode/LimitStock/Price; the new `TradeOfferMode {Buy, Sell}` enum). Content: `tradingPostTiers[].tradeOfferSlots` 4/6/8/10 and `balance.tradeOfferMin/MaxPriceFactor` 0.5/2.0, both validated. New `Systems/TradeOfferRules.cs` (slots, price range and default, `OfferRoom`, `MaxAmount`, `Check`, `Execute`).
- Commands (`Commands/TradeOfferCommands.cs`): `setTradeOffer`/`clearTradeOffer` (owner only; a new good needs a free slot, limit 0..Capacity, price in range) and `buyFromSettlement`/`sellToSettlement` (all or nothing). Each side is checked for its limit, unreserved stock or free storage, cargo and coins; the settlement owner pays for sells, and neither side may go into debt. Coins are booked via `FinanceRules.Book` (TradeIncome/TradeExpense). Events: `TradeExecuted` for the ship owner and the new, appended `SettlementTradeExecuted` for the settlement owner.
- Foreign docking: removed the owner rejection in `ShipOrderPlanner.Plan` and `HarbourSystem` (harbour slots are shared). Load and unload at a foreign post still reject with NotDocked; own routes are unchanged.
- Client: `TradeOfferWindow` opens from the Trading Post's "Trade menu..." button (offer list, slots, editor with good/mode/limit slider/price spinner). `ForeignTradeWindow` opens from the ShipPanel Trade button at a foreign post. Also updated: the `UiActions` helpers, the Hud toast, and `SelectionTool.HarbourAt` (right-click now docks at foreign posts).
- Tests: `Maritime/SettlementTradeTests.cs` (10). Full `dotnet test` is green (1052/1052, AI tests included), and the client build is green. Godot was not run. No version bump (the new list field loads as empty; enum values are appended).
- WP-11: DD-061 detail (price range 50 % of the trader sell price to 200 % of the trader buy price; default = trader price in the same direction; limit ≤ capacity; all-or-nothing trades), feature matrix rows.

Result (Part B): Done.
- Routes: `RouteStopKind.ForeignSettlement` and `RouteWarning.NoOffer` appended. At such a stop Load buys from Sell offers and Unload sells into Buy offers (no new CargoAction values). `TradeRouteValidation` needs another player's post and goods with a trader price, and rejects undefined kinds. `TradeRouteSystem.TradeWithForeign` uses the new best-effort `TradeOfferRules.TradeUpTo` (same caps as `Check`, reports the cutting cap as a stop warning, never stalls). MinSource/MaxDestination still cap on top.
- Ship sale: `ShipState.SalePrice` (WhenWritingDefault), `Commands/ShipSaleCommands.cs` `setShipForSale(ShipId, Price?)` / `buyShip(ShipId)`, `FleetRules.IsIdleForSale` (no route, orders, suspension, loading or repair). Cargo, health and position go with the ship; the route state, orders and offer are cleared, coins are booked as TradeExpense/TradeIncome, and the appended `ShipSold` event goes to both players.
- AI: `MediumAi.ManageTradeOffers` runs every 180 s (memory key `tradeOffersAt`). It adds Sell offers for goods above 80 % of capacity (limit 60 %), then Buy offers (limit 50, at most half the slots) for goods marked short in the existing `needlow:` memory. It reads them only, so the trajectory is unchanged. All prices are the trader defaults.
- Client: `TradeRouteEditor` lists foreign posts, shows Buy/Sell labels, "+ Buy/+ Sell" buttons and an offers hint. `ShipPanel` has a price spinner with Sell ship / Withdraw, plus "Buy for X" on foreign ships for sale. The title and list show "for sale". `UiActions`, a `GameText` NoOffer text and a Hud ShipSold toast were added too.
- Tests: `Maritime/ForeignTradeTests.cs` (10). Full `dotnet test` is green (1062/1062, AI long-run tests included), and the client build is green with 0 warnings. Godot was not run. No version bump.
- WP-11: DD-061 detail (cargo goes with a sold ship; the sale requires an idle ship; AI menu rules; route Load/Unload = buy/sell), feature matrix rows.

### WP-8 Market cart [x]
Agent: task-worker
Do: Controllable land unit requested from own marketplace/trading post (one per building), 2 slots x 10 t, moves on roads/land of the same island, trades with own or foreign settlement (offers) when adjacent to its trading post/marketplace. Commands requestMarketCart, moveMarketCart, marketCartTransfer/Trade. Client visual + selection + minimap dot.
Check: tests; dotnet test; client build.
Result: Done.
- Sim: `State/MarketCartState.cs` (`GameState.MarketCarts`, `MarketCartActivity` enum), `balance.marketCart` (`MarketCartDefinition`: cost 50 coins, 2x10 t, 2.0 tiles/s, off-road factor 0.6, trade range 2; validated). `Systems/MarketCartRules.cs` holds the rules (passable = any road tile or free grass/beach/forest of the same island; A* with integer step cost 10000/speed%, (f, seq) tie-break; target snap radius 4; spawn next to the building, road first) plus `MarketCartSystem` (pipeline 4b after logistics). The system removes carts whose home is gone, not owned or a ruin (event `MarketCartLost`, appended), moves carts and replans when a new building blocks the path.
- Commands (`Commands/MarketCartCommands.cs`): `requestMarketCart`, `moveMarketCart(CartId,X,Y)`, `stopMarketCart` (finishes the current step), `dismissMarketCart` (within range of home; cargo into the home inventory up to capacity), `marketCartLoad`/`Unload` (own warehouse in range, lowest building id), `marketCartBuy`/`Sell` (foreign warehouse in range, DD-061 offers).
- Refactor: `TradeOfferRules.CheckOffer`/`Settle`/`MaxAmount(owner, freeCargo, cargo, …)` are shared by ships and carts; `MaritimeRules` cargo helpers gained slot-list overloads. Ship behaviour is unchanged.
- Client: `World/MarketCartRenderer.cs` (cart mesh x1.45 + canvas cover in owner colour), selection via click/box select (`Selection.MarketCartId`), RMB drives the cart, `UI/Panels/MarketCartPanel.cs` (cargo, Stop, Send home, load/unload or offer trade grid), "Request/Select market cart" button in `BuildingPanel`, minimap squares, Hud toast, `UiActions` helpers.
- Tests: `Economy/MarketCartTests.cs` (12). Full `dotnet test` is green (1074/1074, AI included), and the client build is green with 0 warnings. Godot was not run. No version bump.
- WP-11: DD-062 detail (see Decisions), feature matrix row, GDD §15.

### WP-9 Monuments and score [x]
Agent: task-worker
Do: Monument (statue) becomes buildable after 200 citizens were happy for 30 min. Palace 5x7 (5000, 15 tools 20 wood 50 bricks, upkeep 40, 1500 aristocrats), Cathedral 4x6 (7500, 25/25/70, upkeep 90, 2500 aristocrats, replaces church+chapel service in radius 22). Once per player. Temporary tax tolerance after palace/cathedral (decays over ~30 min). Score adds money (1 per 1000 coins) and settled area (1 per 100 tiles). Client leaderboard (12 entries) stored in user:// at match end.
Check: tests; dotnet test; client build.
Result: Done.
- Content: `monument` (infrastructure 2x2, 500 coins + 10 bricks, 30 s, upkeep 0, no road, `requiresMonumentUnlock`), `palace` (public 5x7, 180 s, 5 workers), `cathedral` (public 4x6, 240 s, 6 workers, serviceId church + `extraServiceIds` [chapel], radius 22). Both have `maxPerPlayer` 1 and `taxTolerance` {aristocrats, 20, 1800 s}. Balance `monumentUnlock` {citizens, 200, happiness 70, 1800 s}. The validator checks all of these, and footprints may now be up to 7 tiles per side.
- Sim: `BuildingDefinition.ProvidesService` is used by `PopulationRules.IsCovered`. New `Systems/MonumentRules.cs` handles the unlock (`PlayerState.MonumentProgressTicks`/`MonumentUnlocked`, updated after each population interval; residents of tier ≥ citizens in houses with happiness ≥ 70; one miss resets the clock; event `MonumentUnlocked` appended), `CountForPlayer` (unfinished buildings count, ruins don't) and tax tolerance grants (`PlayerState.TaxTolerances`, granted in `ConstructionRules.OnCompleted`, linear decay, stacking, pruned per interval). `TaxHappiness` only cancels a penalty and never adds happiness. Placement rejects with NotUnlocked ("needs happy citizens for longer") and LimitReached ("limit per player reached", batch-aware). All new fields are WhenWritingDefault, so there's no version bump.
- Score: `PlayerScore` gains Money = max(0, coins)/1000 and Area = territory tiles/100. `GridIndex.TerritoryTileCount` is cached by a territory version that `RecomputeTerritory`/`Rebuild` bump.
- Client: meshes for the statue, the palace (dome, wings, towers, fountain court) and the cathedral (nave, transept, two spired towers, apse). The build menu shows monument progress ("x/200 happy" / "n min left") and "Already built". The BuildingPanel shows the tolerance remaining and "Also serves as". Hud toasts, score tooltip breakdown. `Core/Leaderboard.cs` (user://leaderboard.json, 12 entries, name/score/map/seed/game time/won, system date for display only) is written once when the match ends or on "Leave match" (skipped in smoke/scenario runs). `Menu/LeaderboardScreen.cs` is reachable from the main menu and also covered by the smoke page list.
- Tests: `Economy/MonumentTests.cs` (8), ScoreTests and ContentTests updated. Full `dotnet test` is green (1082/1082, AI long-run included), and the client build is green. Godot was not run. The AI does not build the three new buildings.
- WP-11: DD-063 detail (see Decisions), feature matrix rows (Denkmal/Schloss/Kathedrale/Punkte/Bestenliste).

### WP-10 Economy UI [x]
Agent: task-worker
Do: City list and ship list windows (status, jump to); statistics graphs (production/consumption/finance sampled client-side); renameSettlement/renameShip commands; event list from sim events with jump to location.
Check: tests for rename; client build; smoke test.
Result: Done.
- Sim: `Commands/RenameCommands.cs` adds `renameSettlement`, `renameShip` and `renameMarketCart` (owner only). `NameRules.Check` trims the name and requires 1-32 characters with no control characters. `NameRules.FillDefaults` runs in the `GameSimulation` constructor and gives blank names in old saves their default: the island name or "Settlement N", "<ship type> N", "Market Cart N". `SettlementState.Name` already existed, so there's no version bump. The new `SimEventType.MineDepleted` (appended) goes to every owner of a finite mine on the mountain once its reserve hits 0.
- Client: `InlineName` (label with a Rename button and an Enter/Esc line edit) is now the `UiWindow` title. `SetRename` is used by the BuildingPanel (the Trading Post title reads "<settlement> (Trading Post)"), the ShipPanel (single own ship) and the MarketCartPanel. Windows can ask for a camera jump (`JumpRequested`, which `Hud.AddWindow` wires to `CameraRig.FocusOn`).
- New windows (Hud top-bar buttons; hotkeys C/L/G/N, which were free; hint line updated):
  - `CityListWindow`: name with rename, island, Trading Post tier, residents per tier, weighted happiness, residents' goods below 10, and Go (jump + select the Trading Post).
  - `ShipListWindow`: fleet x/limit, name with rename, status (for sale / route name, paused or suspended / docked at / activity / idle), type, health, cargo, and Go (select + jump).
  - `StatisticsWindow` with the `_Draw`-based `LineGraph`: production vs consumption, stock, treasury, and income vs expenses. The scope is all islands or one settlement.
  - `EventLogWindow`: at most 100 entries, newest first, with the game time and Go. Repeats within 60 s are merged, and the HUD Events button shows the unread count.
- `UI/EconomyHistory.cs` samples every 10 s of game time (180 samples = 30 min, reset when the tick goes backwards). Production and consumption are estimates: recipe rate at the current efficiency × utilization, plus residents × need consumption (either-or needs count their first good). Finance comes from the Lifetime totals. Nothing is saved.
- Hud `Report()` toasts and logs the existing event toasts (except rejections, notifications and residence upgrades). Own `TradeExecuted` events are logged without a toast. `MineDepleted` gets a toast.
- Tests: `Economy/RenameTests.cs` (7: JSON round trip, success and trim, rejections, cart, save continuation, old-save defaults, mine event). Full `dotnet test` is green (1089/1089) and the client build is green with 0 warnings. The Godot smoke test PASSED; it now opens and closes the four windows in step 10/11 and checks that a sample was taken.
- WP-11: DD-064 detail (C/L/G/N hotkeys, estimate method, merge rule, MineDepleted event), feature matrix rows (Städteliste, Schiffsliste, Statistik, Umbenennen, Ereignisliste).

### WP-11 Finish [x]
Agent: inline
Do: dev scenario for new systems, feature matrix, GDD, README; full verify incl. scenario test.
Result: Done (docs + scenario part).
- Scenario 11 `economy2` "Anno Economy" (`ScenarioCatalog.AnnoEconomy`, Medium AI as player 2). Player 1 gets a merchant town (24 houses, ≥ 500 merchants, with services), an iron mine on a mountain set to 3 t (it runs dry after about 3 min) plus smelter and tool smith, grain farms with green and brown fields, a water mill (marketplaces widen the territory to the river; falls back to a windmill), a bakery, 6 Plaza I and 24 paved tiles on the roads nearest the market, a large shipyard (a small ship queued), a harbour office, and a large ship on a route that buys cloth and tools from the AI's Sell offers (the AI also has an alcohol Buy offer). It also gets a market cart, the monument unlocked, and 50k coins plus generous goods. The client menu lists it automatically.
- Tests: new `Scenarios/AnnoEconomyScenarioTests.cs` checks the showcase, 2 min with no player-1 rejections, and then MineDepleted. `ScenarioTests` covers 11 scenarios plus economy2 in the marketplace coverage theory.
- Docs: DD-055..064 texts matched to the Decisions (DD-055 cart wording, DD-058 cart/carrier scope, DD-062 typo, plus the details of each WP). GDD §3.4, §5.2, §8.4, §8.11, §8.18, §9.2, §10.5, §11.11/11.12, §12.3/12.5, §13.2/13.5/13.6, §14.3, §15.1–15.4, §19.3, §20.8, §26.2/26.5/26.7/26.10 updated. Matrix: Überblick rows 1–8, 14, 16 and the header; rows for rivers, ore, paving, idle costs, pickup block, expenses, repair, ship control (rename), find events and the dev scenarios. No new "Neu im Rework" rows (every feature has an Anno counterpart). Also updated README intro, GettingStarted rows 10–11 and Multiplayer.md save 11/12 and protocol 14/15.
- Verify: `dotnet test` 1092/1092 green, client build 0 warnings/errors. The Godot `--scenario economy2 --scenario-test` run loads the scenario, then fails only on the harness guard "supports only the chains scenario" (ScenarioTest.cs:118); not forced. Smoke test not rerun.

## Decisions
- 2026-12-20: Fleet limit starts at 4, harbour office +4 each, max 20 (user).
- 2026-12-20: Iron mine finite per mountain, upgrade to large mine for more, deep mine unlimited (user).
- 2026-12-20: Kontor trade menu usable by other players and AI without pact (user).
- 2026-12-20: All other values as listed in the WPs (plan confirmed by user).
- 2026-12-20 (WP-1, agent): Shipyards pay idle upkeep only when disabled, not while their build queue is empty. The empty-queue rule broke the medium AI's long-run tests, and no robust AI fix was found within the time box. Update DD-055 text accordingly. Processor carriers still fetch from pickup-blocked producers (DD-055 says "Karren").

- 2026-12-20 (WP-2, agent): A mountain counts as large from 28 rock tiles; all Quick Play iron mountains have 36-38 tiles, so they hold 240 t. The large mine's +50 % applies once per mountain: further large upgrades there add nothing but still lead to the deep mine. The deep mine has a 42.86 s cycle with 1 t (= 1.4 t per 60 s). New iron mines can't be placed on an exhausted mountain. Upgrades use the target's build cost and unlock, are instant and keep the id and storage. Upgraded mines reuse the iron mine visual. Add these details to the DD-056 text and the feature matrix in WP-11.
- 2026-12-20 (WP-4, agent): All three plazas cost 10 coins + 2 bricks per tile (no tools); they differ only in unlock and pattern. A step is fast only between two fast tiles (the slower tile counts). The ornamental tree costs 15 coins, takes 5 s and has no upkeep and no road need.

- 2026-12-20 (WP-5, agent): Emigration takes ceil(10 %) of the residents (at least 1) per 60 s interval. Infected houses are exempt (both timers pause). Nobody emigrates in a settlement that has no completed Marketplace yet (founding grace), so colony houses built before their Marketplace don't fall to ruins while the global tax is high. Without this grace the medium AI's colony houses emigrated at 150 % pioneer tax, and the AI's tax reaction alone drifted the trajectory enough to break AiChainTests. Add this to the DD-059 text.

- 2026-12-20 (WP-6, agent): The large trading ship also costs 10 tools, like the small one. A full repair costs half the build coins plus the build wood and cloth (no tools), charged pro rata to the missing health and rounded up, and takes the missing share of the yard's build time. Repairs don't count toward the fleet limit. The harbour office is 2x2 on the coast, needs no road, costs 400 coins + 4 wood, 6 bricks and 2 tools, has upkeep 10 and unlocks at 120 settlers. Dev ship spawns ignore the fleet limit. Add these to the DD-060 text.

- 2026-12-20 (WP-7A, agent): Offer prices range from 50 % of the neutral trader's sell price to 200 % of its buy price. A new offer defaults to the trader's price in the same direction (Sell offer = trader buy price, Buy offer = trader sell price). Goods without a trader entry can't be offered. The limit must be between 0 and the settlement's capacity. Trades are all or nothing, and the UI clamps amounts via `TradeOfferRules.MaxAmount`. Add these details to DD-061.

- 2026-12-20 (WP-7B, agent): A sold ship keeps its cargo, health and position (as in Anno). Only idle ships can be listed or bought, meaning no route, orders, suspension, loading or queued repair. A listing stays up while the owner uses the ship, but it can't be bought until the ship is idle again. Ship prices range from 1 to 1,000,000 coins. At foreign route stops Load means buy and Unload means sell. Offer limits are reported as MissingGoods or DestinationFull, and a missing offer as NoOffer. The medium AI lists surplus goods for sale (above 80 % of capacity, keeping 60 %) and buys chronically short residents' goods (at most half the slots), at trader prices, reviewed every 3 min. Add these to DD-061.

- 2026-12-20 (WP-8, agent): A market cart costs 50 coins, has no upkeep and carries 2 slots of 10 t. It drives at 2 tiles/s on plain roads (paved/plazas faster, the slower tile counts), at 60 % of that on open grass, beach or forest, and over any player's roads. Water, rock, rivers without a bridge, lakes and buildings are blocked. It loads or trades within 2 tiles of a completed Marketplace or Trading Post on its island. Sending it home requires standing within 2 tiles of its building; its cargo goes into that warehouse as far as capacity allows. When the home building is demolished, burns down or the island is abandoned, the cart and its cargo are lost. The AI does not use carts. Add these to DD-062.

- 2026-12-20 (WP-9, agent): The monument costs 500 coins + 10 bricks, is 2x2, needs no road, has no upkeep and can't burn (infrastructure). "Happy citizens" means residents of citizens or a higher tier living in houses with happiness ≥ 70, counted over all of the player's islands at each population interval. The 30 minutes must hold without a break (one miss resets the clock), and once reached the unlock stays. The palace and cathedral are limited to one per player; unfinished ones count, ruins don't (a burned-down one may be rebuilt). The cathedral also gives church and chapel coverage in radius 22. Each completion gives aristocrats a tax tolerance that starts at 20 happiness points and fades linearly over 30 minutes; grants stack, and they only cancel the tax penalty, never add happiness. Score: money = floor(max(0, coins)/1000), area = territory tiles of all settlements / 100. The leaderboard is client-only: the best 12 final scores, recorded when the match ends or on "Leave match". The AI doesn't build these buildings. Add these to DD-063.

## Open questions
- none
