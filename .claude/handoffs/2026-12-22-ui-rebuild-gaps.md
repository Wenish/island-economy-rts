# WP-0 gap list: frame notes vs. simulation and client

Companion to `2026-12-22-ui-rebuild.md`. S = `src/IslandEconomyRTS.Simulation/`, N = `src/IslandEconomyRTS.Networking/`, C = `client/scripts/`.

## Decisions on the real gaps (orchestrator, 2026-12-22)

1. Keep playing after victory: add host-only `ContinueMatchCommand : IMetaCommand` (sim-feature rules,
   tests, save continuation). Today `CommandProcessor.cs:35` rejects non-meta commands once
   `Victory.IsEnded`, and `GameSimulation.cs:254` stops ticking. Done in WP-9.
2. Return to lobby after an MP match: not available in networking. Guests get "Return to main menu".
3. Population in save headers: add additive `Population` (+ `Settlements`) to `SaveHeader`
   (header JSON additive, older saves show "unknown"). Done in WP-2.
4. Imports / exports per island: client-derived in EconomyHistory (docked ship cargo deltas). WP-6.
5. Sell ship: only a market listing exists (`SetShipForSaleCommand`). Keep "List for sale" with a
   disabled reason when no human buyer exists (singleplayer). No scrap command.
6. Finance scope: finance is per player, the Finance tab shows all islands only (scope selector hidden there).

## WP-2 Menu
- Continue = latest compatible save – EXISTS C/Core/SaveManager.cs:63 (`Latest`, SP saves), used in C/Menu/MainScreen.cs:33
- Rejoin last match – EXISTS C/Core/MatchLauncher.cs:200 (`LastRejoin`)
- Steam status – EXISTS MainScreen.cs:49
- Dev scenarios only in debug builds – GAP client: `OS.IsDebugBuild()` around MainScreen.cs:43
- Lobby browser data (map, victory, players, ping, config JSON, incompatible reason) – EXISTS src/IslandEconomyRTS.Steam/SteamLobbyService.cs:11-33
- Max connections 2..16 – EXISTS N/Protocol/Messages.cs:45-46, N/Session/LobbyState.cs:226
- Continue saved match, old slots – EXISTS LobbyState.cs:76 `ForSave`, :315; SavedMatchScreen in MultiplayerScreen.cs:42
- Recent direct hosts (last 5) – GAP client: `RecentHosts` list in AppSettings (today only `LastDirectHost`)
- Local IPs with Copy – GAP client: `IP.GetLocalAddresses()`, `DisplayServer.ClipboardSet`
- Connecting 3 steps – EXISTS N/Session/ClientSession.cs:33 states, C/Menu/ConnectScreen.cs:76-123
- Failed + version mismatch – EXISTS RejectReason + ConnectionText
- Load game details map, players, time – EXISTS S/Save/SaveGameSerializer.cs:21-31; population GAP (decision 3)
- Unloadable saves with reason – EXISTS SaveManager.cs:10 `SaveEntry.Error`
- Records – EXISTS C/Core/Leaderboard.cs:10, LeaderboardScreen.cs
- Display settings – EXISTS C/Core/AppSettings.cs:18-29; 21:9 layout toggle GAP client (new AppSettings field)
- Dirty dots, Apply/Discard prompt – GAP client

## WP-3 Lobby
- Ready – EXISTS LobbyState.cs:174 `SetReady`, :185, :188 `NotReadyMembers`; wire Messages.cs:79
- Guest colour, taken colours – EXISTS LobbyState.cs:192 `ColorTaken`, :197 `SetColor`
- Ping per row – EXISTS LobbyState.cs:41 `RttMs`
- Kick / Move to spectators – EXISTS N/Session/HostSession.cs:207, :198
- Take slot / watch as spectator – EXISTS `LobbyActionKind` TakeSlot, LeaveSlot (Messages.cs:74)
- Start summary – EXISTS LobbyState.cs:240, :242 `EmptyPlayerSlots`
- Lobby chat – EXISTS MatchSetupScreen.Lobby.cs:131; "3 new messages" button GAP client
- AI levels "Later" – EXISTS `implemented` flag in S/Content/Data/ai_difficulties.json
- Natives – EXISTS S/State/MatchConfig.cs:82
- Add AI opponent – client presentation over `MatchConfig.Slots`

## WP-4a HUD
- Treasury + net / min – EXISTS S/Systems/EconomyFinance.cs:179 `GetRates`; debt limit `Balance.DebtLimit` (balance.json:40)
- Population per tier + happiness – GAP client: sum `Residence.Residents`, `Happiness` per `TierId`
- Island under camera – client from `State.TerritorySettlement[tile]`
- Chip stock/capacity – EXISTS SettlementState `Inventory`, `Capacity`
- Chip production/use per minute, trend – EXISTS C/UI/EconomyHistory.cs (10 s samples, 30 min, no construction use)
- Thresholds – GAP client from EconomyHistory rates
- Pinned goods + defaults – GAP client (AppSettings)
- Events badge – EXISTS `EventLog.Unread`, design counts unresolved (WP-9)
- Speed – EXISTS speed_pause, speed_1/2/4, `SetGameSpeedCommand`; F1..F3 binding in project.godot
- Settlement switcher Tab – EXISTS `cam_cycle_islands`
- Notifications priority – GAP client mapping `SimEventType` to urgent/warning/info
- Goal card – EXISTS S/State/WorldStates.cs:75 `Victory.Target`, `Progress`
- Score list – EXISTS S/Systems/ScoreRules.cs:37 `ComputeAll`
- Minimap layers: territory EXISTS (Minimap.cs:146), toggle GAP; fertility GAP client (`island.Fertilities` filtered by exploration as GameText.cs:28); routes GAP client (`State.TradeRoutes`); pirates EXISTS (Minimap.cs:219, :639, `AppSettings.ShowPirateZones`)

## WP-4b Build
- 7 categories – buildings.json; locked category = all fail `ConstructionRules.IsUnlocked` (S/Systems/ConstructionRules.cs:99)
- Cost, missing material, unlock condition – EXISTS (`BuildCost`, `def.Unlock`, ConstructionRules.cs:92)
- Tooltip fields – EXISTS on definitions; balancing hint GAP client (ratio from recipe cycle times)
- Footprint status – EXISTS S/World/PlacementCheck.cs:12 `PlacementTileStatus`; amber = BeachReserved, RiverNeedsBridge, NeedsStraightRiver, item Reason (client mapping)
- Carrier reach – EXISTS `def.FetchRadius`, S/Systems/CarrierRules.cs:28 `InReach`, CoverageOverlay.cs:85
- Suppliers in reach – EXISTS C/Build/BuildTool.cs:720 via `CarrierRules.FindSource` (:53); badges for producers too far GAP client
- Road state – EXISTS `PlacementPreview.WouldBeConnected`
- Expected output / min – GAP client: output × 60 / CycleSeconds × efficiency (PlacementCheck.cs:96-102 tiles, or `ProductionRules.ComputeEfficiency` S/Systems/EconomyProduction.cs:41)
- Pin, search, sideways scroll – GAP client

## WP-5 Selection
- Pause – EXISTS `SetBuildingEnabledCommand` S/Commands/EconomyCommands.cs:66
- Status – EXISTS S/State/BuildingState.cs:12 `ProductionStatus` (NoWorkers only pirates/natives)
- Efficiency, utilization – EXISTS BuildingState.cs:53, :61; cycle progress EconomyProduction.cs:32
- Suppliers – EXISTS `FindSource` (used in BuildingPanel.cs:239-245); carrier CarrierRules.cs:362 `GetCarrier`
- Upkeep – EXISTS EconomyFinance.cs:165 `UpkeepPerMinute`
- Blocker actions – EXISTS road tool, `DemolishBuildingCommand` (refund `balance.demolishRefundFraction`, :45), `RepairBuildingCommand`
- Supplier hover highlight – GAP client (SelectionRenderer)
- Happiness – EXISTS `ResidenceState.Happiness`; factors client-derived (EconomyPopulation.cs:315, :471-510); trend GAP client cache
- Upgrade blockers – EXISTS EconomyPopulation.cs:127 `GetUpgradeBlockers`, :93 `IsNeedMet`, :97 `IsCovered`
- Taxes per residence – client: residents × `TaxPerResidentPerMinute` × rate / 100 (EconomyFinance.cs:95)
- Upgrade / auto upgrade – EXISTS `UpgradeResidenceCommand`, `SetAutoUpgradeCommand` (EconomyCommands.cs:10, :32); Ctrl+click multi GAP client (Selection.cs:24 single building)
- Rename settlement – EXISTS S/Commands/RenameCommands.cs:45 (max 32)
- Keep building material – EXISTS `SetBuildingMaterialLockCommand` EconomyCommands.cs:130
- TP tabs data – EXISTS; demolish guard DemolishBuildingCommand.cs:27
- Ship status – EXISTS `ShipActivity` S/State/ShipState.cs:6 + `PathUnreachable` + `SalePrice` + `WaitTicks`
- Ship orders – EXISTS Stop/MountCannons (ShipCommands.cs:140, :158), `RepairShipCommand(ShipId, ShipyardId)` (ShipyardCommands.cs:70, client picks nearest shipyard), FoundSettlementCommand.cs:15, sale see decision 5
- Unload all goods – GAP client loop `UnloadCargoCommand` with `UiActions.All`; today's ShipPanel "Unload all" (ShipPanel.cs:56) unloads land units, rename it
- Unit orders – EXISTS StopUnits, HoldUnits, SetFormation, HealUnits, DismissUnits, AttackMoveUnits; stance S/State/UnitState.cs:28
- Control group tag – EXISTS Selection.cs:141, :144; rows per type with Shift+click GAP client

## WP-6 Economy
- Produced / used per island – EXISTS EconomyHistory.cs:84-100; import/export decision 4
- Sellers with price – EXISTS traders.json, foreign `TradeOffers`
- Tier cards, unlock progress – EXISTS `tier.Upgrade`, ConstructionRules.cs:76, :92
- Needs percent – client weighted `NeedSatisfaction`; show houses missing GAP client highlight
- Finance lines – EXISTS `GetRates` + `FinanceLedger.LastWindow` (S/State/PlayerState.cs:83-108); per-line history GAP client (extend EconomyHistory `Sample` with `Finance.Lifetime` deltas)
- Tax – EXISTS `SetTaxRateCommand(TierId, Percent)` 50..150 step 10 (balance.json:41); preview client (EconomyFinance.cs:84-97, EconomyPopulation.cs:315, `MonumentRules.TaxToleranceBonus`)

## WP-7 Fleet
- Fleet limit – EXISTS S/Systems/Maritime/FleetRules.cs:12, :25 (base 4, max 20, `fleetLimitBonus`)
- Row data, rename – EXISTS (`TradeRouteId`, Definitions.cs:349-350, `RenameShipCommand`)
- Route draft/save/revert/warnings/pause/assign – EXISTS C/UI/RouteDraft.cs, TradeRouteEditor.cs:68-176, UiActions.cs:324, :338, :341
- Route markers + legs on the 3D map – GAP client (new RouteRenderer)
- Add stop by clicking a post – GAP client (SelectionTool hook to `TradeRouteEditor.AddStop` :133)
- Cargo, buy, sell – EXISTS Load/Unload/Buy/Sell commands; Load all GAP client; dock at nearest EXISTS CargoWindow.cs:113-152

## WP-8 Diplomacy
- Opinion breakdown – EXISTS S/Systems/DiplomacyRules.cs:125
- Treaties, offers with expiry – EXISTS (S/State/DiplomacyState.cs:39)
- Tribute amount – EXISTS `SendTributeCommand(TargetPlayerId, GoldAmount)` 250..10000, 60 s cooldown
- Declare war, peaceful mode – EXISTS
- Natives / pirates party – EXISTS NativeRelationState (S/State/NativeTribeState.cs:26), pirate state
- English only – GAP: DiplomacyWindow.cs still German with arrow glyphs

## WP-9 Overlays
- Event log – EXISTS C/UI/Panels/EventLogWindow.cs:8 (no kind/entity); resolved/priority/tabs/mute GAP client: add `SimEventType` + `EntityId` to Entry, resolved from state (fire Status != Burning, plague PlagueTicks == 0, emigration UnhappyTicks == 0, offer PendingOffer == null, route warnings empty, goods shortage client threshold)
- Match menu – EXISTS C/Game/MatchControls.cs:199; last save time GAP client
- Victory data – EXISTS VictoryState, ScoreRules, `IsDefeated`; keep playing decision 1; return to lobby decision 2
- Reconnect – EXISTS C/Game/ReconnectOverlay.cs:17, :104, :139, :70; policy `Match.DisconnectPolicy`
- Player lost – EXISTS HostSession.cs:254 `ExtendWait`, :264 `ContinueWithout`, MatchControls.cs:83-86, SimDriver.cs:147 `HoldSecondsRemaining`
- Chat – EXISTS C/UI/ChatPanel.cs, 200 chars Messages.cs:40; tabs, channel tag, counter GAP client
