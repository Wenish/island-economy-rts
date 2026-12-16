# Vertical Slice 0.0.1 – Scope

Condensed scope of the first playable version. The GDD (`GameDesignDocument.md`) is the long-term
vision; this file defines what 0.0.1 must contain. Design decisions: `DesignDecisions.md`.

**Top priority (DD-001):** buildings and roads are placed on a fixed square tile grid, like classic
island city builders. Integer-tile footprints, 90° rotation, snapping preview with per-tile
valid/invalid highlight, road drag as tile lines, rectangle drag for multiple residences, visible grid
overlay in build mode.

## Tech
Godot 4.8 .NET (C#, net10.0), 3D world, orthographic isometric-style camera, fixed 20 Hz tick,
data-driven content, command-based interaction, host-authoritative multiplayer, Steamworks
(Steamworks.NET), versioned saves, xUnit tests, GitHub Actions on Windows/macOS/Linux.
Targets: Windows x86_64, macOS arm64 + x86_64 (universal if possible), Linux x86_64. Native builds.
Portable paths, `user://` for writable data, case-sensitive file names, high-DPI, fullscreen/windowed.

## Principles
Simulation is pure C# (no Godot), owns all authoritative state, testable headless. All gameplay
mutations go through validated commands (humans, remote players, AI, tests, dev tools). Player
identity comes from the session, never the payload. Invalid commands change nothing. Stable entity
ids, seeded RNG, per-system update intervals, defined execution order. No per-frame allocations in
hot paths, no node per simulation entity where avoidable, no ECS framework, no speculative layers.
A working game beats perfect architecture. No TODO stubs for required features.

## Commands (minimum)
FoundSettlement, PlaceBuilding, DemolishBuilding, PlaceRoad, RemoveRoad, UpgradeResidence,
SetAutoUpgrade, SetTaxRate, SetBuildingEnabled, MoveShip, StopShip, QueueShip (shift-queue),
LoadCargo, UnloadCargo, BuildShip (+cancel), CreateTradeRoute, UpdateTradeRoute, DeleteTradeRoute,
AssignShipToRoute, PauseTradeRoute, ResumeTradeRoute, BuyGoods, SellGoods, SetGameSpeed.
Validation: authorization, ownership, existence, resources, funds, placement, territory, roads,
cargo capacity, trade permissions, targets, match state.

## Networking
Host-authoritative. Transports: in-process, direct TCP, Steam Networking Sockets. Reliable
for commands/events; full snapshots OK for small matches (protocol must allow deltas later).
Protocol version, tick ids, snapshot sequence, connection states, initial sync, remote command
validation, entity create/remove via snapshot diff, client-side interpolation. No lockstep.

## Steam
Steamworks.NET (evaluate vs alternatives, document). Init/shutdown, identity, display name, status,
create/discover/join/leave lobby, membership updates, owner, friend invites + accept, ready system,
slots, match start, gameplay via Steam Networking. Configurable App ID, 480 for dev with lobby
metadata filter (game id, protocol version, content hash). Game must run offline without Steam,
with clear errors. Never claim Steam tested unless it was.

## Menus / match setup
Main menu: Continue, Quick Play, Singleplayer, Multiplayer (Create Steam Lobby, Browse, Join
Friends, Join Saved Match, Direct Connect), Load Game, Development Scenarios, Settings, Exit.
Show version, Steam status, Steam name. Match config: map, human/AI/open/closed slots, colors,
teams, AI difficulty (Easy/Medium/Hard/Unbeatable data-driven, only Medium real, others marked),
starting treasury/resources, speed, victory condition. 2 active players now, architecture for more.
Modes: Continuous Game (sandbox) and Economic Skirmish (first to N Settler residents wins).

## World
One handmade map, ≥4 islands: 2 starting islands, 1 agricultural (sugarcane fertility), 1 with extra
resources. Ocean, coast, beach, grass, forest, mountain ranges, harbour areas. Ships survey islands within eight tiles. Each player discovers crop suitability and iron-bearing mountains independently. Data-driven map:
id, name, size, terrain, island defs + fertility, resources, start positions. Stylized low-poly 3D,
readable miniature look, original placeholder assets only (no copyrighted assets, early 17th c.).

## Camera
Orthographic. WASD/arrows, edge scroll, middle-drag, wheel zoom, focus selection, minimap click,
home key, cycle owned islands, configurable speeds/zoom/edge scroll, bounded, works while paused.
Optional 90° rotation.

## Start
Each player: 1 Small Trading Ship with Wood + Tools in cargo, coins in treasury, no settlement.
Dev scenario with an existing settlement. No early deadlock (neutral trader sells Tools).

## Ships / navigation
Small Trading Ship: id, owner, position, rotation, health, speed, turning, cargo slots/capacity,
command queue, route, maintenance. Select single/multi/box/shift, control groups, right-click move,
stop, shift-queue, focus, docking, manual cargo. Responsive. Grid A* on water with caching and
smoothing, no per-tick global pathfinding, unreachable handling, no permanent blocking.

## Settlement / territory
Ship near coast → Trading Post placement on valid coastal tiles → costs from ship cargo → territory
→ island inventory created → rest of cargo moved in. Multiple settlements per player. Per-tile
ownership; Trading Post and Marketplace give influence radius; contested tiles keep first owner.

## Resources
Wood, Tools, Food, Wool, Cloth, Sugarcane, Alcohol, Stone, Bricks, Grain, Flour, Iron Ore, Iron and Cattle (+Coins global). Per player per island inventory
with capacity (Storage Extension raises it). Building input/output storage, cart/ship cargo,
neutral trader inventory. Reservations; no negative, no duplication, no loss.

## Buildings
Trading Post, Marketplace, Pioneer Residence, Settler Residence (upgrade of Pioneer), Forester,
Fisherman's Hut, Sheep Farm, Weaver, Sugarcane Plantation, Distillery, Chapel, Storage Extension,
Small Shipyard, Quarry, Stonemason, Grain Farm, Windmill, Bakery, Iron Mine, Iron Smelter, Tool Smith, Cattle Farm and Butcher. Definition: id, name, category, footprint, build costs, build time, upkeep,
input/output capacity, recipe, fertility, natural resource, road requirement, territory radius,
service radius, population requirement (unlock), visual id.

## Roads
Single tile + drag, preview, remove. Connectivity recomputed only on change. Buildings that need a
road stop working when disconnected and resume when reconnected. Multiple networks per island.

## Production / logistics
Foresters harvest standing trees and fishers work deep ocean from a single coastal tile.
Sheep, cattle, grain and sugarcane share free grassland. Quarries require an adjacent mountain face. Iron mines occupy one surveyed iron-bearing rock tile. The entrance faces a dedicated road tile for cart access. Mining continues until local storage fills when disconnected. The worker delivers the material after walking to the face, mining and returning.
Carts supply processors for cloth, alcohol, bricks, food and tools.
See [production planning](GettingStarted.md#planning-production) for ratios and unlocks. States: Producing, MissingInput, OutputFull,
NoRoad, MissingFertility, MissingResource, Disabled. Carts (from Trading Post/Marketplace) carry
goods along roads: transport jobs with id, resource, amount, source, destination, cart, priority,
state; reserve source + destination; safe cancellation on demolish/disconnect. Visible carts.

## Population
Aggregated per residence: tier, residents, max, happiness, needs, tax, upgrade eligibility.
Pioneers: Food + Marketplace. Settlers: Food, Cloth, Marketplace, Chapel. Growth with housing
and needs, slow decline after tolerance period. Upgrade needs residents, needs met, happiness,
materials, manual command or auto-upgrade. Missing requirements shown.

## Finance
Treasury per player. Income: taxes (rate per tier, affects happiness), sales. Expenses: build,
building/ship upkeep, ship build, purchases. Overview: treasury, taxes, building upkeep, ship
upkeep, trade income/expense, net. Recoverable debt (no instant bankruptcy).

## Fertility / harbours / shipyard / routes / trader
Island fertility (grain, sugarcane); sugarcane only on another island. Docking,
queue, load/unload with amount, both inventories side by side, no teleport. Shipyard queue, cancel
refund, progress, spawn on free water. Trade routes: ordered stops, per-stop multi-good
load/unload with min source / max dest stock, assign/unassign ships, pause/resume, reorder,
warnings (missing goods, full, unreachable, demolished, invalid ship), manual commands pause the
route. Neutral trader with buy/sell prices, restock, physical docking required.

## AI
Medium economic AI via the same commands: explore, pick island, found, roads, production,
housing, market, chapel, upgrades, taxes, finances, buy tools, ships, second settlement, trade
route. Rule-based, interval-driven, logs decisions, reacts to bottlenecks.

## Speed / save
Pause, 1x, 2x, 4x (host controls in MP). Manual save, load, continue, autosave interval with
rotation, metadata, versioning, incompatible-save handling, atomic writes, all authoritative
state incl. RNG, jobs, reservations, routes, AI, victory. MP saves: host restores, slots mapped by
Steam id, AI restored, clients get state.

## UI
Top bar (treasury, balance, island, goods, population), construction menu (categories, costs,
upkeep, unlocks, fertility), building panel, residence panel, ship panel, trade route editor,
finance overview, minimap (islands, territory, buildings, ships, camera), match controls (speed,
pause, duration, save, settings, menu). Rejections are shown to the player.

## Dev tools / scenarios
Debug panel (FPS, TPS, tick ms, counts, jobs, routes, inventories, rates, nav requests, net stats)
and dev actions (add goods/coins, spawn ship, reveal, overlays: grid, territory, roads, nav, jobs,
routes, AI log, save, restart) only in dev sessions, never from remote clients.
Scenarios: 1 Island Exploration, 2 Economy Sandbox, 3 Population Sandbox, 4 Maritime Logistics,
5 Financial Sandbox, 6 Performance Sandbox (configurable counts), 7 Full Skirmish, 8 Save & Resume.
Available from menu and `--scenario <id>` command-line argument.

## Tests
Unit tests for core, economy, construction/roads, population/finance, maritime, networking, save.
Integration: found + economy; wool→cloth; growth + upgrade; profitable settlement; two islands +
transport; trade route multi-cycle; save/restore active sim; skirmish completion; host + client
over dev transport. Headless Godot smoke test where practical.

## CI / builds / docs
GitHub Actions matrix (win/mac/linux): build, test, content validation, Godot project check.
Export presets (Windows x86_64, macOS universal/arm64, Linux x86_64), manual build workflow with
zip/tar.gz artifacts. Docs: README, CLAUDE.md, architecture, networking, save games, platform
support + verification matrix, getting started, ADRs. Report implemented vs verified separately.

## Out of scope
Tiers 3–5, remaining GDD chains, military, diplomacy, pirates, disasters,
monuments, procedural maps, dynamic prices, passive trade, campaigns, ranked, dedicated servers,
host migration, reconnect, replays, spectators, editor, modding, Workshop, Cloud, final art,
mobile/web/console, automatic Steam publishing.
