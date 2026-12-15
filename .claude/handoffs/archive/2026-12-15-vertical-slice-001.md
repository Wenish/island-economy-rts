# Vertical slice 0.0.1

Status: done
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Manual platform and two-account Steam verification per docs/technical/Platforms.md.

## Goal

Build the first playable vertical slice of Island Economy RTS as scoped in
`docs/VerticalSlice-0.0.1.md`: found settlements, grow Pioneers→Settlers, connect islands by ship
and trade routes, vs. a Medium AI, with saves, host-authoritative multiplayer and Steam.
**The user's top priority: grid-based building placement like classic island builders (DD-001).**

## Acceptance criteria

- [x] `dotnet test IslandEconomyRTS.slnx --nologo` green (unit + integration tests from scope doc)
- [x] Godot client builds headless and launches (main menu → Quick Play → match)
- [x] Grid placement: snapping footprint preview, per-tile valid/invalid, rotation, road drag, residence rectangle drag, grid overlay
- [x] Full loop playable: ship → Trading Post → roads → production → population → Settlers → second island → trade route
- [x] Medium AI founds + develops a settlement through commands
- [x] Save/load restores everything without resource duplication
- [x] Host + client synchronized over TCP dev transport; Steam integration implemented (verification pending)
- [x] CI matrix + export presets + docs + verification matrix

## Constraints

- CLAUDE.md rules (architecture, git, design decisions). Scope: `docs/VerticalSlice-0.0.1.md`.
- GDD sections: grep `^#` in `docs/GameDesignDocument.md`, read with offset/limit only.
- Toolchain: .NET SDK 10.0.400, Godot 4.8-stable mono at `tools/godot/Godot_mono.app` (gitignored,
  macOS arm64). Godot 4.8 C# requires **net10.0** (`Godot.NET.Sdk/4.8.0`).
- No system-wide installs. No copyrighted assets: all meshes are generated in code or made in-project.

## Architecture (binding for all WPs)

Layout:
- `IslandEconomyRTS.slnx` (root) → all projects below.
- `src/IslandEconomyRTS.Simulation/` (net10.0, no Godot): namespace `IslandEconomyRTS.Simulation.*`
  - `Core/` EntityId (int, allocated by `GameState.NextEntityId`), `SimRandom` (xorshift/PCG with
    serializable state), `TilePos` (int X, Y), `SimConstants` (TicksPerSecond = 20).
  - `Content/` definition records + `ContentDatabase` + `ContentLoader` (+ validation, content hash).
    **Content JSON lives in `src/IslandEconomyRTS.Simulation/Content/Data/*.json` and `.../Maps/*.json`
    as EmbeddedResource** → single source, automatically in exports, tests need no file paths.
  - `World/` `TileMap` (terrain per tile, island id per tile, fertility via island defs),
    `MapDefinition` loading.
  - `State/` plain serializable data classes: `GameState` (tick, rng, speed, players, settlements,
    buildings, roads, ships, routes, transport jobs/carts, trader, ai states, victory, match config).
    Entities in `Dictionary<int, T>`/sorted lists; iterate in ascending id order (determinism).
  - `Commands/` `IGameCommand` (`Validate(GameSimulation, PlayerId)` → `CommandResult`, `Execute`),
    one class per command; `CommandProcessor` sets the issuing player from the session.
    Commands serialize via System.Text.Json polymorphism (`[JsonDerivedType]` with string
    discriminator) for network + replay of tests.
  - `Systems/` one class per system, run by `GameSimulation.Tick()` in a fixed order:
    commands → territory/roads (dirty-flag recompute) → construction → production → logistics (carts)
    → population (interval) → finance (interval) → ships/navigation → docking/trade routes →
    shipyard → trader restock → AI (interval) → victory.
  - `Save/` `SaveGameSerializer` (System.Text.Json, gzip, header: format version, game version,
    content hash, map id, tick, created utc, player list; atomic write = temp file + rename, Stream API).
  - `Scenarios/` `ScenarioBuilder` creating dev scenarios through normal commands where possible.
  - `Ai/` Medium economic AI issuing normal commands.
  - `GameSimulation` = facade: `State`, `Content`, `Map`, `Submit(playerId, cmd)`, `Tick()`, events
    list per tick (e.g. command rejected, building completed) for UI feedback.
- `src/IslandEconomyRTS.Networking/` (net10.0, no Godot, no Steam): protocol messages + explicit
  binary codec (BinaryWriter, protocol version, message type byte), `ITransport`,
  `InProcessTransport`, `TcpTransport` (dev direct connect), `HostSession`, `ClientSession`,
  snapshots = full state bytes (reuse save serializer, gzip) + tick + sequence.
- `src/IslandEconomyRTS.Steam/` (net10.0, Steamworks.NET) – Steam service, lobby, `SteamTransport`.
  Isolated; nothing else depends on it except the client.
- `client/` Godot project (`client/project.godot`, `client/IslandEconomyRTS.Client.csproj` with
  `Godot.NET.Sdk/4.8.0`, net10.0, ProjectReferences to the src projects). Scenes in `client/scenes`,
  scripts in `client/scripts`. Renderer: Forward+ (Vulkan on Win/Linux, Metal on macOS) — document.
  Client runs the sim (offline/host) or applies snapshots (client), renders, submits commands only.
- `tests/IslandEconomyRTS.Tests/` xUnit (net10.0).

Grid conventions (DD-001):
- 1 tile = 1×1 world units; world X = tile X + 0.5, world Z = tile Y + 0.5 at tile centre.
- Footprint W×H tiles anchored at its min corner tile; rotation 0–3 (90°), odd rotation swaps W/H.
- Placement validated per tile; `PlacementCheck` returns per-tile reasons so the UI can colour each
  tile (Valid, OutOfBounds, Water, Blocked, NotOwned, Rock/WrongTerrain, NotCoastal, …).
- Roads occupy one tile each. Road drag = L-shaped tile path (horizontal then vertical).
- Territory: per-tile owner array; radius influence (Euclidean on tile centres) clipped to the
  same island; an already-owned tile keeps its owner (first come).
- Road connectivity: a building is connected when any tile orthogonally adjacent to its footprint is
  a road (or a warehouse footprint) in a network that contains a warehouse (Trading Post / Marketplace).
  Networks recomputed by flood fill only when roads/buildings change.

## Context pointers

- `docs/VerticalSlice-0.0.1.md` – full scope (read the sections your WP touches).
- `docs/DesignDecisions.md` – DD-001 grid placement.
- GDD §10 Construction (≈ line 939), §9 Logistics (≈ 851), §5–6 Population, §12 Finance, §13–15
  ships/routes/trade, §28 technical architecture (grep `^## 28`).

## Work packages

### WP-1 Solution + simulation core + content + map + save [x]
Agent: task-worker
Files: `IslandEconomyRTS.slnx`, `Directory.Build.props`, `global.json`, `src/IslandEconomyRTS.Simulation/**`,
`tests/IslandEconomyRTS.Tests/**`, `tools/MapGen/**` (optional small generator for the map JSON)
Do: Create solution + projects (Simulation, Tests). Core types, SimRandom, GameState skeleton with
all collections the slice needs (players incl. treasury + optional SteamId, settlements per
player per island with inventory + capacity, buildings, road tile set, ships, routes, carts, jobs,
trader, AI states, victory state, match config), `GameSimulation` facade with fixed tick + speed
(SetGameSpeedCommand), command framework + `CommandResult` with reason codes, content definitions +
JSON (all 8 resources, 2 tiers with needs, all 13 buildings with full fields incl. recipes and
visual id, Small Trading Ship, neutral trader goods/prices, AI difficulties, starting conditions,
balancing for finance/population intervals), content validation + hash, the map (≈160×160 tiles,
≥4 islands per scope, fertilities, forests, rocks, start positions, trader position) and TileMap,
save serializer with header/version/atomic write. Tests: content loads+validates, map islands,
entity ids, tick, speed command, invalid command rejected, save roundtrip incl. rng.
Check: `dotnet test IslandEconomyRTS.slnx` green.
Result: Done. Solution (`IslandEconomyRTS.slnx`: Simulation, Tests, tools/MapGen), `global.json` (10.0.400, latestFeature), `Directory.Build.props` (nullable, version 0.0.1); xUnit 2.9.3 / runner 3.1.4 / Test.Sdk 17.14.1.
Sim (`src/IslandEconomyRTS.Simulation`): `Core/` SimConstants+SimTime(SecondsToTicks, IsDue), TilePos, SimRandom (PCG32, State/Increment serialized), `SortedStringMap<T>` (ordinal; use it for all string-keyed state maps). `Content/Definitions.cs` (all def records), `ContentLoader.Default` (embedded `Content/Data/*.json` + `Content/Maps/*.json`, unknown JSON fields rejected), `ContentValidator`, `ContentDatabase` (Find*/Get*, `Goods`, `SettlementCoreBuilding`, `GetTileMap`). `World/` TerrainType+TerrainInfo (buildable = grass/beach only; forest/rock block), TileMap (island per tile by anchor flood fill, IsCoastal, CountTerrainInRadius), Footprint (rotation, tiles, adjacent), MapDefinition.
`State/` GameState (+`AllocateEntityId`, `TerritorySettlement` int[] per tile, all entity collections as SortedDictionary), Player/Settlement/Building(+Residence, Shipyard)/Road/Ship/TradeRoute/Logistics/Trader/Ai/Victory, MatchConfig + `MatchConfigs.QuickPlay`. Player ids are 1..N (slot order), separate from entity ids.
`GameSimulation` (CreateNew/FromState, Submit→queued, ExecuteNow, Validate dry-run, Tick: commands first, then systems only if unpaused; `Emit`/`DrainEvents`, `SimEvent`). `Commands/` IGameCommand(Validate/Execute, player from session), `IMetaCommand`, `[GameCommand("id")]` attribute = auto JSON polymorphism via `CommandSerializer` (no central list to edit), `CommandProcessor`, `CommandResult`+`CommandRejectReason`, `SetGameSpeedCommand` (host-only in MP, AI never). `Systems/` ISimulationSystem (Initialize rebuilds caches after load) + `SystemPipeline.CreateDefault()` = place to register systems in the binding order (empty now).
`Save/SaveGameSerializer`: magic+header JSON+gzip state, ReadHeader alone, format/content-hash/map checks (`SaveGameException.Kind`), atomic WriteFile, `SerializeState/DeserializeState` for snapshots.
Map `archipelago_01` 160x160 generated by `dotnet run --project tools/MapGen -- <out.json>` (deterministic, verified identical rerun): west/east start isles (point-mirrored, grain+sheep, forest), sugar_isle (only sugarcane), timber_isle (resource, more forest), trader_islet + dock (80,86), rock reefs, 2 start spawns.
Verify: `dotnet test IslandEconomyRTS.slnx` -> Passed 68/68, build 0 warnings. Leftovers: pending command queue is not saved (save between ticks); balance values are provisional (not DD-confirmed).

### WP-2 Grid construction: settlement, territory, placement, roads, demolish [x]
Depends on: WP-1
Agent: task-worker
Files: `src/IslandEconomyRTS.Simulation/{Commands,Systems,World}/**` for construction, tests.
Do: FoundSettlementCommand (ship nearby, coastal tiles, costs from ship cargo, settlement +
inventory, cargo moved in), territory system, PlaceBuildingCommand (grid rules above, rotation,
costs from island inventory + coins, fertility/resource checks, coastal checks, unlocks, optional
build time), PlacementCheck API with per-tile reasons (used by the client preview, also for
rectangle multi-placement), PlaceRoadCommand (single tile + list of tiles, cost per tile),
RemoveRoadCommand, DemolishBuildingCommand (partial refund documented), road networks +
connectivity queries, StorageExtension capacity. Tests for each rule.
Check: tests green.
Result: Done. `World/GridIndex.cs` (`sim.Grid`, built in GameSimulation ctor: occupancy, roads, standing forest, road networks by dirty flood fill, `IsConnected`, `NetworkAt`, `CountNaturalResource`, `RecomputeTerritory` in building-id order = first come, `Version` for client caching; all grid mutations go through it). `World/PlacementCheck.cs`: client API `PlacementCheck.CheckBuilding/CheckBuildings/CheckRoads/CheckRemoveRoads/CheckFoundSettlement(sim, player, …, PlacementPreview)` with a reusable `PlacementPreview` (Tiles: pos+`PlacementTileStatus`+item index; Items: per-item `CommandRejectReason`; PrimaryReason; Total/Requested coins+goods; NewTileCount; WouldBeConnected; NaturalResourceTiles); batches accumulate costs and mark `OverlapsPlanned`. `World/GridShapes.cs`: `LPath` (road drag), `RectangleFill` (residence drag), caller buffers.
Commands (`Commands/`): `FoundSettlementCommand(ShipId, Origin, Rotation)`, `PlaceBuildingCommand`, `PlaceBuildingsCommand(BuildingId, Origins, Rotation)` + `PlaceRoadCommand(Tiles)` (partial success: failed items emit CommandRejected with Value = index), `RemoveRoadCommand(Tiles)`, `DemolishBuildingCommand(BuildingId)`. Systems: `GridSystem` (step 1, writes IsRoadConnected), `ConstructionSystem` (step 2, build timers → `ConstructionRules.OnCompleted`: residents move in, territory, capacity, event). `Systems/ConstructionRules.cs` = shared cost/inventory/capacity/unlock helpers for WP-3/4.
Rules: placement on own territory only, one settlement per player per island, coast = any footprint tile next to water, unlock = residents of tier ≥ required in the settlement, costs paid on placement (treasury must cover, no debt), natural resource needs ≥1 tile in radius of the footprint, warehouse territory/network only once completed. Demolish refund: under construction 100 %, completed floor(0.5 × cost), stored goods → inventory, overflow beyond capacity lost; Trading Post cannot be demolished. Road removal refund 0.
Provisional technical defaults (not DDs): forest tiles are buildable, building/road clears the trees permanently (`GameState.ClearedForestTiles`, saved); rock/water unbuildable. Founding moves remaining cargo up to capacity, rest stays on the ship.
Verify: `dotnet test IslandEconomyRTS.slnx` → 117/117 passed (49 new in `tests/.../Construction/`), 0 warnings. Leftovers: WP-3 must cancel transport jobs whose building disappeared and respect `ClearedForestTiles` via `Grid.CountNaturalResource`; settler upgrade keeps footprint (just swap DefId + `Grid.BuildingStateChanged()`).

### WP-3 Economy: production, carts, population, services, finance [x]
Depends on: WP-2
Agent: task-worker
Files: `Systems/Economy*`, related commands, tests.
Do: production states + recipes + efficiency, carts + transport jobs with reservations and safe
cancellation (along road paths), population growth/decline/needs/happiness, Marketplace/Chapel
service coverage (road-connected + radius), Upgrade/AutoUpgrade, taxes per tier + SetTaxRate,
upkeep, SetBuildingEnabled, finance ledger (per-minute rates for UI), recoverable debt.
Integration tests 1–4 of scope.
Result: Done. Systems (`Systems/Economy*.cs`, registered as pipeline steps 3–6): `ProductionSystem` + `ProductionRules` (`Progress(sim,b)` 0..1, `CycleTicks`; writes `BuildingState.Status`/`Efficiency`; efficiency = min(1, forest/fish tiles ÷ minTiles)), `LogisticsSystem` + `RoadPathfinder` (BFS over own roads + warehouse tiles, cache dropped on `Grid.Version` change), `PopulationSystem` + `PopulationRules` (`IsCovered`, `GetUpgradeBlockers` → `[Flags] UpgradeBlockers` for the "missing requirements" UI, `Upgrade`), `FinanceSystem` + `FinanceRules` (`GetRates(sim,player)` → per-minute `FinanceRates` incl. Net; `Book(sim, player, FinanceCategory, coins)` = the hook for trade code; `FinanceTotals.OperatingNet`).
Carts: `CartState` gained `HomeTile`, `Progress`, `CurrentTile`/`NextTile` ([JsonIgnore]); X/Y = interpolated position (tile + 0.5). Jobs: `TransportJobKind` Pickup (producer → home warehouse) / Delivery (home → processor), always round trips from the home warehouse. Reservations at creation; cancelled on demolish/disconnect; cart cargo is never lost (back to the inventory, even above capacity; a stranded cart deposits and snaps home).
Commands (`Commands/EconomyCommands.cs`): `UpgradeResidenceCommand(BuildingId)`, `SetAutoUpgradeCommand(BuildingId, Enabled)`, `SetTaxRateCommand(TierId, Percent)` (min..max on step), `SetBuildingEnabledCommand(BuildingId, Enabled)` (not residences or warehouses).
Model (provisional, documented in the class summaries): goods supply comes from the island inventory through any warehouse. The marketplace need = coverage by a connected Marketplace on the same road network within its radius. Happiness = base + Σ weight×satisfaction + (100 − tax%)×0.4. Decline floors at 1 resident. The treasury is clamped at debtLimit. New balance fields: `cartAssignIntervalTicks`, `disabledUpkeepFraction` 0.25, `needMetThreshold` 0.99. Balance unchanged otherwise. 9 pioneer houses + fisher + forester + marketplace give ≈ +35 coins/min.
Verify: 29 new tests in `tests/.../Economy/` (incl. integration T1–T4, conservation, cancel cases, save/load mid-transport, determinism). `dotnet test IslandEconomyRTS.slnx` → 217/217 passed (after the restart, with WP-4's maritime tests included). I didn't re-check the client build after the restart; the last run failed on WP-5's in-progress `TileMap` ambiguity, which isn't related to WP-3.
Leftovers: WP-4's `ShipUpkeepSystem` (which charges ship upkeep; WP-3 only projects it) and trader purchases should book through `FinanceRules.Book` so the debt limit applies, and must require treasury ≥ price. `LogisticsSystem.Initialize` doesn't force validation (keeps load identical); scenario setup must change the grid via `sim.Grid`/commands.

### WP-4 Maritime: ships, navigation, cargo, shipyard, trade routes, trader [x]
Depends on: WP-2 (can run parallel to WP-3; touches only maritime files + its registration lines)
Agent: task-worker
Do: ship movement (speed, turning, accel), water A* with cache + smoothing, Move/Stop/Queue,
docking + queue, Load/Unload, BuildShip + cancel refund + spawn, trade routes (all commands,
execution loop, warnings, manual override pauses route), neutral trader Buy/Sell + restock, ship
upkeep. Integration tests 5–6.
Result: Done. `World/WaterNavigation.cs` (`WaterNavigation.For(sim)`: water components/`IsReachable`, A* 8-nbr no corner cut + near-land penalty, string-pull smoothing, cache keyed (region anchor, goal) but result cache-independent → save/load deterministic; `Stats` = nav counters for debug panel; 8 requests/tick budget). `Systems/Maritime/`: `MaritimeRules` (`TryGetHarbour` → `HarbourInfo` dock tile/slots, cargo helpers, ledger booking, Buy/Sell), `ShipUpkeepSystem`+`ShipMovementSystem` (step 7; accel/turn/brake, coast sliding), `HarbourSystem` (docking, FIFO queue, slots) + `TradeRouteSystem` (step 8), `ShipyardSystem` (9), `TraderRestockSystem` (10).
Commands: `MoveShipCommand/QueueShipCommand(ShipIds, X, Y, DockAtId=0, Formation=true)`, `StopShipCommand(ShipIds)`, `Load/UnloadCargoCommand(ShipId, Resource, Amount)` (docked at own TP, all-or-nothing), `Buy/SellGoodsCommand(ShipId, Resource, Amount)` (docked at trader), `BuildShipCommand(ShipyardId, ShipDefId)`, `CancelShipBuildCommand(ShipyardId, OrderId)`, `Create/UpdateTradeRouteCommand(…, Name, Stops: RouteStopSpec(Kind, TargetId, CargoInstructionSpec[]))`, `Delete/Pause/ResumeTradeRouteCommand(RouteId)`, `AssignShipToRouteCommand(RouteId, ShipId, StartStopIndex=0)`, `UnassignShipFromRouteCommand(ShipId)`.
Client state: `ShipState.Activity/Orders/Path/PathIndex/DockedAtId/TradeRouteId/RouteSuspendedByManualOrder/WaitTicks`, `TradeRouteState.Warnings` + `TradeRouteStop.Warnings`, events ShipArrived/ShipBuilt/TradeExecuted/RouteWarning/Notification(Unreachable).
Rules (provisional, not DDs): cost paid on queueing; cancel refund = balance fraction (1.0), goods capped by capacity; only queue head progresses, needs completed+enabled+road; spawn = nearest water tile with no ship within 1 tile, else retry. Load instr = fill up to Amount on board (0 = all space) keeping MinSourceStock; Unload up to Amount (0 = all) not exceeding MaxDestinationStock (0 = capacity); loading time = units / loadUnitsPerSecond. Manual Move/Stop/Queue suspends the route ship until ResumeTradeRoute. Content: balance `harbourDockSlots`, `shipyardMaxQueue`, `shipUpkeepIntervalSeconds`; trader `dockSlots`.
Coins: ship upkeep, trader buy/sell, ship construction booked via `FinanceRules.Book` (debt limit); purchases need treasury ≥ price; cancel refund via `MaritimeRules.RefundShipConstruction`.
Verify: `dotnet test IslandEconomyRTS.slnx` → 218/218 passed (34 in `tests/.../Maritime/`, incl. integration 5+6, save/load mid-route, determinism), 0 warnings. Leftovers: demolishing a shipyard drops its queue without refund (DemolishBuildingCommand is WP-2); movement uses Math.Sin/Cos/Atan2 (same-platform deterministic only; fine for host-authoritative); no ship-ship separation.

### WP-5 Godot client foundation + grid building UX [x]
Depends on: WP-2 (sim API); parallel to WP-3/4
Agent: task-worker
Files: `client/**`
Do: project + csproj, main menu, local match host (sim driver at 20 Hz × speed), world rendering
(terrain mesh per island, water, trees via MultiMesh, procedural low-poly buildings/roads/ships),
orthographic camera (all controls), **grid building mode** (construction menu, snapping preview,
per-tile colours, R rotate, road drag, residence rectangle drag, grid overlay, territory border,
cost display, rejection messages), ship selection + right-click move, top bar.
Check: client builds; Godot headless build + launch.
Result: Done. `client/` (project.godot: Forward+, hiDPI, canvas_items stretch, physical-key input map; csproj Godot.NET.Sdk/4.8.0 net10.0 → Simulation only; `.gdignore` written into bin/obj by an MSBuild target). Scenes `MainMenu.tscn` (Quick Play + Exit live, other entries disabled with tooltips, version + "Steam: not initialized"), `Game.tscn` → `scripts/Game/GameRoot.cs` wires everything in code.
Scripts: `Sim/SimDriver` (20 Hz accumulator × speed, 20 Hz while paused for queued commands, max 12 catch-up ticks, InterpolationAlpha, events → HUD), `World/*` (chunked flat-shaded terrain + coast slopes, water shader, MultiMesh trees refreshed on ClearedForestTiles + rocks, roads with connectors, `BuildingMeshFactory` = 13 procedural visual ids + player-colour accent surface, scaffold look while building, interpolated ships, territory border strips, grid overlay), `Input/CameraRig` (ortho 52°, WASD/arrows, edge scroll toggle, middle-drag, wheel zoom to cursor, Q/E 90°, bounds; Home/Tab/F in GameRoot), `Build/BuildTool` + `PreviewRenderer`, `UI/Hud` (top bar, category build menu, ship panel, toasts, cursor tooltip).
Build UX: snapped centred footprint ghost, per-tile green/red (amber = tiles ok but item fails: funds/coast/resource), range rings (territory/service/resource), tooltip with cost/upkeep/resource count/reason/hints, R or Shift/Ctrl/Cmd+wheel rotates, LMB places and the tool stays active, RMB/Esc cancels drag then tool; road LMB-drag = LPath (axis by dominant drag), residence drag = RectangleFill → PlaceBuildings (only valid origins submitted); Demolish (building click or road drag); Trading Post = found mode from the ship (unclaimed-land grid). LMB selects own ship, RMB = MoveShipCommand (Shift = QueueShip) + marker.
Verify: `dotnet build client/...` 0 warnings/errors; Godot `--headless --path client --build-solutions --quit` clean; `--quit-after 120` no errors; `-- --smoke-test` (found → road drag → 2-residence drag → 4x → demolish) PASSED, exit 0. Windowed `-- --smoke-test --screenshot=<png>` was checked by eye (terrain/buildings/grid/HUD look right).
Leftovers (WP-7): docking/trade targets on right-click, building/residence panels, minimap, save/load menu entries, unlock state shown in the build menu, tooltip sometimes repeats the reason detail; camera speed/zoom settings UI.

### WP-6 Networking + Steam [x]
Depends on: WP-1. Parallel.
Do: protocol, codec, transports (in-proc, TCP), host/client sessions, snapshots, command
authorization, Steam project (Steamworks.NET: init, lobbies, invites, ready, SteamTransport) with
native libs for all platforms + licence notices. Test 9 (host+client via dev transport).
Result: Done (Steam runtime unverified). `src/IslandEconomyRTS.Networking` (ns `IslandEconomyRTS.Networking`): `MessageCodec` (header magic "IERN"+`ProtocolConstants.ProtocolVersion`=1+type byte; bounded, never throws; Reject layout frozen), messages Hello/Welcome/Reject/Command(CommandSerializer JSON)/CommandAck/Snapshot(tick, seq, speed, gzip state via SaveGameSerializer)/Events/Ping/Pong/Disconnect. `ITransport` (Poll/TryReceive/Send/Disconnect, `TransportEvent.RemoteSteamId` = transport-verified id), `InProcessTransport` (`new()` + `ConnectClient(host)`), `TcpTransport.Listen(port)`/`.Connect(host, port)` (non-blocking sockets, i32 length frames, no threads).
Client API: `HostSession(sim, transport, HostSessionOptions{LocalPlayerId, SnapshotIntervalTicks=5,...})` → `Update()`/`Update(dt)` per frame (paces ticks by host speed, 20 Hz while paused), `SubmitLocal`, `DrainLocalEvents`, `Peers`, `Stats` (NetStats bytes/msgs/RTT/snapshot size), `PeerJoined/PeerLeft`, `Kick`, `Shutdown`. `ClientSession(transport, ClientSessionOptions{ContentHash, PlayerName})` → `Poll()`, `State`, `PlayerId`, `Latest`/`Previous` `SnapshotFrame` + `GetInterpolationAlpha()`, `SubmitCommand`, `DrainCommandAcks`, `DrainEvents`, `RejectReason/DisconnectReason/StatusDetail`, `Stats`.
Rules: slot = host-assigned free human (verified SteamId reclaims own slot; else lowest free); identity from connection; game/content/protocol mismatch → Reject; malformed → kick that peer only; ping/timeout 15 s; `RemoteCommandPolicy.IsDevCommand` (id prefix "dev." or interface named `IDevCommand`) → DevOnly ack. Speed authority = sim rule (`Match.IsMultiplayer`+`HostPlayerId`); lobby setup must set both.
`src/IslandEconomyRTS.Steam` (refs Networking + vendored Steamworks.NET 2025.165.0, `native/README.md` + MIT licence + Valve redistributable note; managed DLL chosen per RID/OS via `SteamworksFlavor`, natives copied to output): `SteamService(appId=480)` Initialize/RunCallbacks/Shutdown/PersonaName/LocalSteamId/Status+StatusMessage (graceful offline), `SteamLobbyService` (Create/RequestLobbyList filtered game+protocol+content+state/Join/Leave/Members/Owner/OpenInviteOverlay/InviteAccepted auto-join/SetReady/SetSlotConfig/StartMatch→`MatchStarted(hostSteamId)`), `SteamTransport.CreateHost(acceptPeer)`/`.ConnectToHost(steamId)` (SteamNetworkingMessages, reliable ch0, 256 KB fragmenting).
Verify: `dotnet test IslandEconomyRTS.slnx` → 155/155 (38 Networking incl. host+client over InProcess and TCP: command executes + snapshot, unauthorized rejected, protocol mismatch, malformed, full/leave, timeout, codec fuzz/truncation); solution build 0 warnings; Steam compiles with both managed flavors on macOS. NOT verified: any Steam runtime behaviour (needs logged-in Steam client), Windows/Linux native loading, Godot export of natives (WP-9).
Leftovers: no dev command exists in Sim yet → suggest `IDevCommand` marker interface in `Simulation.Commands` (policy already honours it); success test uses SetGameSpeed with `IsMultiplayer=false` until WP-2 commands land; full snapshots only (deltas later = new message type + version bump).

### WP-7a Client in-game panels [x]
Depends on: WP-3, WP-4, WP-5
Do: building panel (state, input/output, progress, efficiency, missing reqs, upkeep, enable/disable),
residence panel (tier, residents, happiness, needs, tax, upgrade blockers, upgrade/auto), ship panel
(cargo, command, route, docking) + multi/box/shift selection + control groups + right-click dock/trader,
cargo transfer window (island left, ship right, amounts), shipyard panel (queue, progress, cancel),
trader window (buy/sell), trade route editor (stops, per-good instructions, reorder, ships, pause/resume,
warnings), finance overview + tax sliders, minimap (islands, territory, buildings, ships, camera, click),
carts rendered, unlock state in build menu, movement markers, selection indicators, simple audio feedback.
Result: Done (client/** only). All UI actions go through `UI/UiActions` (validate → toast + reject sound, or submit; amount helpers for cargo/trade); smoke test uses the same helpers.
Panels (`UI/Panels/`, base `UiWindow`: draggable floating window or docked): `BuildingPanel` (status/efficiency/progress/IO/upkeep/enable, residence needs/tax/blockers/upgrade/auto, shipyard build+queue+cancel, warehouse stock), `ShipPanel` (multi-select summary, Stop/Cargo/Trade/Found, route assign/unassign/resume), `CargoWindow` (island ⇄ ship 1/10/all, enabled only when docked), `TraderWindow`, `TradeRouteEditor` (client `RouteDraft`: create/rename/delete, stops from own TPs + trader, per-good load/unload amount/min/max, Up/Down/Remove, assign selected/unassign, pause/resume, warnings), `FinanceWindow` (rates + net, tax slider per tier → SetTaxRateCommand on release); `UI/Minimap` (terrain image once, territory/roads/buildings rebaked on Grid.Version, ships/trader/camera per frame, LMB move camera, RMB send ships).
Selection: `Sim/Selection` (ships set/building/trader + groups), `Game/SelectionTool` via new `BuildTool.ClickHandler` hook (only used when Mode == None; build tool otherwise unchanged): click/box/Shift, Ctrl/Cmd+1–9 assign, 1–9 recall, double tap focus; RMB on own TP / trader pier = dock, else move (Shift queue). Speed hotkeys moved to F1/F2/F3 (project.godot), hint line updated. Camera ignores WASD while a text field has focus.
World: `SelectionRenderer` (rings per selected ship, building outline, trader ring, move/dock marker; ring removed from ShipRenderer), `CartRenderer` (MultiMesh pony carts + good-tinted crates, interpolated), `TraderRenderer` (pier + trading house + flag; trader was not rendered before). `Core/SoundFx`: procedurally generated 16-bit WAVs (click/select/place/reject/coin/order). Build menu shows unlock state (dimmed, have/need residents, tooltip). WP-5 tooltip fix: `GameText.Rejection` drops details that restate the reason.
Verify: client build 0 warnings/0 errors; Godot `--headless --build-solutions` clean; `-- --smoke-test` PASSED exit 0 (new steps: building panel + finance/tax, control group + dock, cargo transfer, route create/assign/pause/reorder/resume, trader window, box select); windowed `--screenshot` (+ `_panels.png`) checked by eye: coherent. `dotnet test`: 253/254, the 1 failure is WP-8's in-progress `ScenarioTests.Performance_sandbox_…` (not client).
Leftovers: carts not seen on screen yet (smoke run has no production chain; VisibleCarts=0); top-bar goods list clips with ellipsis (full list in tooltip); windows don't close on Esc; no per-route map line overlay.

### WP-7b Client menus, saves, multiplayer, debug [x]
Resume: partial uncommitted Menu/Core/Steam/SimDriver, project and renderer changes. Finish Menu, Core, Steam and SimDriver including settings screen and TCP/Steam restoration. WP-7c owns in-game UI. Check client build and multiplayer.
Depends on: WP-7a, WP-8
Do: match config screen (MatchConfig), singleplayer, scenarios menu + `--scenario`, save/load/continue +
autosave rotation in user://saves, settings (camera speeds, edge scroll, fullscreen, ui scale), match
controls menu, victory/defeat result screen, debug panel + overlays + dev actions (dev mode only),
multiplayer: direct connect (TCP host/join) using HostSession/ClientSession, Steam lobby screens
(create/browse/invite/ready/slots/start, saved-match lobby), Steam status in main menu.
Result: Menu/Core/Steam/SimDriver integrated. Settings, all scenarios, match setup, save rotation, TCP and Steam host/join, lobby invites/ready and slot mapping. Steam saves require original Steam host and identities, direct saves assign by connection order. Host waits for human slots. In-game controls in WP-7c.
SteamService + SteamLobbyService isolate overlay/binding, filter version and handle invite events. Debug fallback App ID 480, release requires a project ID in settings or SteamAppId.
Verified client build clean, headless smoke including menu construction and gameplay passed, tools/build/network-smoke.sh 27973 passed players 1 and 2 + host save roundtrip. Live Steam lobby/transport and external participants still pending.

### WP-7c In-game controls and debug [x]
Finish WP-7b in-game features only, including settings application, autosave, victory, debug overlays/actions, disconnect, return to menu. Own Game, UI, Input, Build, World scripts. Check client build and smoke.
Result: GameRoot starts local, host and client drivers and uses snapshot-aware renderers. Game/MatchControls handles Esc menu, saved settings, F5 manual saves, rotating real-time autosaves on authority, remote join notices, disconnect and results. UI/Hud uses empire-wide unlock totals.
UI/DebugPanel F8 shows statistics, AI logs, projected grid/ownership/access/ship/cart/route overlays and command-based development actions (authority + DevMode). Entire map always visible. Rates are estimates based on active recipes and last satisfaction. Route overlay links docks, ship overlay shows actual navigation.
Verified client build 0 warnings/errors, Godot headless build and --smoke-test passed including temporary save/load comparison of tick, route and cargo, F8 open/close. Windowed layout and multiplayer verification tracked separately.

### WP-7 (split into 7a/7b/7c/7d) [x]
Depends on: WP-3, WP-4, WP-5
Do: building/residence/ship panels, cargo transfer, shipyard, trade route editor, trader UI, finance
overview, minimap, match controls, save/load/continue/autosave UI, settings, dev scenarios menu,
debug panel + overlays, multiplayer menus (direct connect, Steam lobby), match config screen, carts.
Result: See the individual WP-7 results.

### WP-8 AI + game modes + scenarios [x]
Depends on: WP-3, WP-4
Do: Medium AI, Continuous + Economic Skirmish victory, all 8 scenarios via ScenarioBuilder + `--scenario`,
match config model, integration tests 7–8, performance benchmark harness.
Result: Done. Match: `MatchFactory.Validate(content, config)` → error list / `.Create` (throws) / `.AiDifficulties` (`AiDifficultyChoice` Id, Name, Implemented, Note "plays as Medium") / `.EffectiveAiDifficulty`; presets `MatchConfigs.QuickPlay/Singleplayer/EconomicSkirmish(target)/AiOnly`; `MatchConfig.DevMode` gates dev commands.
Scenarios: `ScenarioCatalog.All` (`ScenarioInfo` Number 1–8, Id, Name, Description), `.Find("3"|"population")`, `.Build(content, id, ScenarioOptions{PerfBuildings/PerfResidences/PerfShips/PerfRoutes, VictoryTarget, WarmupSeconds})`; built via `Scenarios/ScenarioBuilder` + `Ai/SettlementPlanner` (block grid, PlacementCheck, BFS roads) and commands; perf uses generated maps `proc_perf_N` (`World/ProceduralMaps`, resolved by `ContentDatabase.FindMap`, so saves load).
AI: `Ai/AiSystem` (step 11) + `Ai/MediumAi`, decides every difficulty interval via `ExecuteNow` (same validation, nothing pending at save). Debug panel: `State.AiStates[id]` → `Phase`, `ShipTask`, `CommandsIssued/Rejected`, `Log` (`AiLogEntry` Tick+Text, max 64), `Paused` (+ `dev.setAiPaused`). Not-implemented difficulties run Medium (`EffectiveDifficultyId`, logged).
Victory: `Systems/VictorySystem` (step 12, 1 s) → `State.Victory` Progress per player, IsEnded, WinnerPlayerId, EndedTick, DurationSeconds, EndReason; losers `IsDefeated`; `MatchEnded` event; meta commands (speed) still allowed. Dev: `IDevCommand` + `dev.addGoods/addCoins/spawnShip/setAiPaused` (DevOnly unless DevMode; networking policy uses the interface). RevealMap: no fog of war in 0.0.1, so no command.
Fixes: shipyard demolish refunds queued orders; `GameState.LogisticsResyncPending` (saved) makes saves taken before the next tick (paused/scenario setup) continue identically; `TestUtil.NewQuickPlay` pauses the AI (rule tests), `NewQuickPlayWithAi` for AI tests.
Perf (`dotnet run -c Release --project tools/Benchmark`, M-series arm64, 40 ships/20 routes): 516 bldg 0.26 ms avg tick, 36.6 KB save; 2060 bldg 0.20 ms, 125 KB; 8234 bldg 1.51 ms avg (p95 1.46, max 114 ms spike), 485 KB, setup 2.2 s.
Verify: `dotnet test IslandEconomyRTS.slnx` → 254/254 passed (36 new: Ai, GameModes, Scenarios, Integration T7/T8, shipyard demolish); solution + client build 0 warnings.
Leftovers: Medium AI is strong under provisional balance (120 Settlers in ≈4 min, so the skirmish default target is 200); sugarcane plantation needs settlers *in the colony* (per-settlement unlock), so the AI colony rarely produces sugarcane; single-tick spikes at 8k buildings not investigated; client must parse `--scenario` (WP-7).

### WP-9a CI + export presets [x]
Resume: templates installed. Godot needs client .sln, Windows package selected wrong managed Steam assembly on macOS. Recheck all archives.
Do: GitHub Actions CI matrix (ubuntu/windows/macos: dotnet build+test, Godot headless build + smoke),
manual build workflow (exports for Windows x86_64 zip, macOS universal .app zip, Linux x86_64 tar.gz,
versioned artifact names, Steam natives included), export presets committed (un-ignore), local build script.
Result: Implemented; exports not run (no templates locally, no remote for CI). Files: `tools/versions.env` (Godot 4.8-stable pin, release URL, templates .tpz; .NET stays in global.json), `.github/workflows/ci.yml` (ubuntu/windows/macos-latest=arm64; macOS x86_64 not covered; restore/build slnx + client csproj, `dotnet test` = incl. content validation, cached Godot editor, `--import`, `--build-solutions`, `-- --smoke-test` on all three), `.github/workflows/build.yml` (dispatch + `v*` tags; one ubuntu job, tests, cached templates, runs export.sh, 3 artifacts `IslandEconomyRTS-<ver>-<os>-<arch>`; no releases or Steam uploads), `client/export_presets.cfg` (presets "Windows x86_64", "macOS universal" (built-in ad-hoc codesign, bundle id `io.github.islandeconomyrts.game`, JIT/lib-validation entitlements for .NET), "Linux x86_64"; output to `/build/export/`), `tools/build/export.sh` + `export.ps1` (+ `--check`, `--install-templates`, `--require-steam`), `tools/build/THIRD_PARTY_NOTICES.md` (copied into `licenses/` along with the Steamworks.NET licence), `.gitignore` (presets un-ignored; `/build/`, `*.keystore` ignored).
Steam natives: no csproj change. Godot's export runs `dotnet publish -r <rid>`, and the Steam csproj copies the RID-matching native into the data dir once the client references it (WP-7b). export.sh/ps1 check each export and warn if a native is missing (`--require-steam` fails instead).
Verified locally (macOS arm64): both YAMLs parse (PyYAML; actionlint download was blocked); headless `--export-release` of all 3 presets loads them and fails only on the missing templates (unknown preset → "Invalid export preset name"); `export.sh --check` OK; without templates `export.sh macos` fails with a clear message; the CI Godot commands passed locally (import, build-solutions, smoke PASSED); tar packaging keeps the exec bit.
NOT verified: any actual export/archive (templates ~1.2 GB not downloaded), whether the macOS universal C# export works from a Linux host, Windows/Linux CI runners, export.ps1 (no pwsh), whether the Steam native loads from an exported data dir. Running the import created `client/scripts/Core/SoundFx.cs.uid` (WP-7a's file; Godot generates it, so commit it with 7a).

Result after resume: client .sln enables Godot publish. Pass SteamTargetRid explicitly through project reference. Checked managed bindings and native libraries for all three exports. Apple Silicon standalone windowed + headless smoke, codesign --verify, two-process TCP passed. CI now includes network smoke. Windows, Intel Mac, Linux native runs and Steam pending.

### WP-8b Mixed multiplayer [x]
Add optional third start at Timberfall to allow two humans plus Medium AI. Verify map generation, AI founding and capacity tests.
Result: Third spawn in MapGen + JSON, updated capacity tests and verified AI settlement with two humans. Isolated solution tests 255 passed. Existing two starts unchanged.


### WP-10 Balance pacing + perf spikes [x]
Resume: partial uncommitted Simulation and Benchmark changes. Own these and tests. Check full tests, pacing and benchmark.
Depends on: WP-8
Do: slow pacing to a relaxed classic feel (provisional targets: first Settler upgrade after ~10–15 game
min for a human-paced player; default skirmish target reachable in ~45–60 min; AI not faster than a
competent human), building unlocks count the player's total population (not per colony), AI sugarcane
colony works, investigate 8k-building tick spikes (≤ 114 ms seen). Balance values stay provisional.
Result: Simulation Content/Data, Ai/MediumAi, Systems, World/PlacementCheck, tests and tools/Benchmark. Player-wide unlocks, 60 s population interval, revised construction, taxes and costs, 350 Settlers default, 10 s Medium decisions. Preserved Food + Marketplace as the only Pioneer needs. AI stocks Cloth before enabling upgrades and ships colony Alcohol home.
Release Benchmark --pacing (seed 1, continuous): scripted player first Settler 13 min, 350 in 52 min vs Medium 14/55 min. Medium colony delivered Alcohol at 59 min. Human playtest still needed.
Release Benchmark --profile (arm64, 1200 ticks, 40 ships/20 routes): 8234 buildings avg 0.312 ms, p95 0.590 ms, max 4.63 ms vs previous 1.51/1.46/114 ms. Bucket producers, services and residences per settlement to avoid repeated full scans. Different balance affects workload.
dotnet test IslandEconomyRTS.slnx --nologo passed 255/255. Updated timing and cost expectations and added delivery assertions.

### WP-7d Multiplayer smoke [x]
Drive direct TCP host and guest with two headless game processes. Verify both players see the same commands and host state round-trips.
Result: tools/build/network-smoke.sh passed. Host + guest observed remote tax updates. In-memory multiplayer save/load matched.

### WP-9 docs + verification matrix [x]
Final review: restrict TCP to development sessions, document command-line and test matrix.
Windows CI passed tests on 3fda86f, then editor download exited 127. Switched the Windows download and extraction step to pwsh. Windows and Linux jobs passed all tests, Godot and TCP on 16f379e. Earlier macOS job green on ba7fd33, final local Mac verification passed.
Windows: reproduced ContentHash test failure with CRLF JSON checkout. Build explicit LF and CRLF fixtures. LF Debug and CRLF Release suites both passed 256 tests. Force shell script LF for Git Bash.
CI annotation step: use UTF-8 output to handle xUnit Unicode comparisons on Windows. Verified with a synthetic failed TRX.


Release QA: fixed leaked development-only port control and clean smoke shutdown. All three exports regenerated. Verified signed ad hoc macOS arm64 app, windowed play + TCP without errors.

Measurements: Benchmark --profile adds allocation and snapshot cost. Scenario 6 --profile-client measures renderer at 5s. 516 buildings, 924 nodes, 123 draws, 60 fps on Apple M4. Full build, tests and offline and TCP smoke green.

Result: Gate direct connect behind editor/debug or --dev. Added TCP rehost with restored AI, remote commands and byte-identical initial state. Tests 256 passed, client clean and smoke passed. Measurements and platform verification are recorded in docs/technical/Platforms.md.

Depends on: WP-5, WP-6
Do: GitHub Actions (win/mac/linux build+test+godot check), manual build workflow + artifacts,
export presets (un-ignore `export_presets.cfg`), README, CLAUDE.md update, docs/technical/*,
ADRs, getting started, platform verification matrix, performance measurements.
Result: README, CLAUDE.md, docs/GettingStarted.md and docs/technical cover startup, scenarios, decisions, protocol, saves, builds, measured performance and open checks. Links verified.

## Decisions

- 2026-12-15: Godot 4.8-stable mono + net10.0 — latest stable; GodotSharp 4.8 targets net10.0.
- 2026-12-15: Godot project lives in `client/` (not repo root) — keeps src/tests/docs out of Godot's import scan.
- 2026-12-15: Content JSON embedded in the Simulation assembly — single source, export-safe, no paths.
- 2026-12-15: Steam = Steamworks.NET 2025.165.0 standalone release (MIT; GitHub release zip
  `Steamworks.NET-Standalone_2025.165.0.zip`). NuGet only has 2024.8.0 without native libs and without
  osx-arm64 → vendor the standalone managed DLL (OSX-Linux-x64 build works for mac+linux; Windows-x64
  build for Windows) plus native `steam_api64.dll`, `libsteam_api.so` (x64), `libsteam_api.dylib`
  (verified universal x86_64+arm64) under `src/IslandEconomyRTS.Steam/native/` and pick per platform.
- 2026-12-15: On resume origin was configured. Pushed checkpoints to main. Added optional Timberfall start for two humans plus AI. Balance is provisional.

## Open questions

- None blocking. Steam runtime test needs a logged-in Steam client (manual).
