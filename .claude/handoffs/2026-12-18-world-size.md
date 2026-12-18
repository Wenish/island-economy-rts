# Anno 1602 island sizes, 1–10 players, world size by island count (DD-019)

Status: active
Created: 2026-12-18 · Updated: 2026-12-18
Next step: WP-1 (task-worker): sim generator core.

## Goal

User (DD-019): building land per island class like Anno 1602; generated maps for 1–10 players (solo: extremely
large world with very many islands); several huge islands spread over the map (not only the centre); world size set
by the total island count ("Auto" from player count, or a fixed number); generation-time budget may grow for very
large maps.

Research (sources: Tim Howgego's Anno 1602 wiki, MisterDeeds/anno1602-extensions FINDINGS.md, zur-borg.de editor manual):
size classes by bounding box lit 30×30, mit 40×40, med 50×52, big 70×60, lar 100×90; world 500×350; endless maps
17–20 islands, game max 50; editor islands 30×30 … 250×250. Land share of the box is not documented → estimate ~60 %.

## Decisions (user, 2026-12-18)

- 5 classes like Anno: Tiny (lit) ~350–550, Small (mit) ~700–1000, Medium (med) ~1200–1700, Large (big) ~2100–2900, Huge (lar) ~4600–6200 land tiles (pre-beach). Lobby picks min and max among the 5.
- Start island = class Large (~2100–2900) except shared start on a huge island. Start promises scale up accordingly (forest, harbour land, iron faces, quarry).
- Players 1–10. Fair 5–10 players: tile-identical start islands (rotated by 90° steps), equal neighbour distances, equal resource/agricultural land nearby; the rest of the world not mirrored. Fair 2–4 keep exact rotation symmetry.
- World size: lobby field "Islands": Auto (from player count, 4 players ≈ 20 islands like Anno) or fixed 6–80; map area follows, up to ~1000×1000 tiles. Large maps may generate up to ~1.5 s.
- Several huge islands may be spread over the map; shared start (j) can use one or more huge islands (≤ 4 players each).
- (user, after design) Shared start: the shared mainland grows with its player count, ~2300 land per player (k=2 ~4600, k=3 ~6900, k=4 ~9200; beyond Huge), each region gets the Large start promise. ≤ 4 players per mainland, groups ⌈p/4⌉.
- (user) If max < Large, the start island SHRINKS to the max class; start promises scale with the class (technical default: forest ≈ 12 % of land, harbour region ≈ 45 % of land, iron faces ≥ 3, quarry ≥ 1; Tiny start islands must still hold iron + quarry – tune or raise Tiny start land to the top of its range).
- (user) All generated maps are square.
- (user) Solo Auto = 60 islands; lobby defaults: islands Auto, classes Tiny–Large.
- (technical defaults, design §): fair 5–10 harbours face the centre within ±45°; fair+shared with odd 5–9 players invalid; lobby clamps island counts to the valid minimum; Tiny (350+) is the smallest island (old 150–260 islets go away); territory run-length encoding with save/protocol bump is OK if WP-4 measures it necessary.

## Acceptance criteria

- [ ] Class ranges as above; shapes (DD-018 archetypes) and lakes (scaled per class) still pass playability
- [ ] Id g4 encodes mode, players 1–10, seed, min/max class (5 letters), island count (auto or number), shared flag; strict parse; g3 → null
- [ ] Map size from island count and classes; islands distributed (no forced centre continent); placement fast on 1000×1000 (spatial grid instead of O(n²) disc checks where needed)
- [ ] 1 player (solo, also with no AI) works through MatchFactory/lobby; 5–10 players: start positions, colours (≥ 10 distinct), names, AI, lobby slots, multiplayer config/protocol limits checked
- [ ] Fair 5–10: identical start islands, equal neighbour distances (tolerance), equal nearby land (tolerance) – tests
- [ ] Simulation + client handle 1000×1000 maps: memory, tick time (benchmark), terrain chunks, minimap, fog, pathfinding – measured, documented limits
- [ ] Generation time: small maps unchanged budget (< 150 ms worst), huge maps ≤ ~1.5 s Release
- [ ] Lobby: Islands (Auto/6–80), 5-class min/max, players up to 10 for generated maps
- [ ] Tests, sweep, AI gate (incl. 10p and solo), Godot smoke + chains scenario + a large generated map launch

## Constraints

- Same as 2026-12-18-island-shapes.md (determinism, SimRandom, no runtime trig, Godot-free sim, id-only saves).
- Four Isles (archipelago_01) keeps its current terrain (static map; no class rules apply to it).

## Context pointers

- Previous: .claude/handoffs/2026-12-18-island-shapes.md (+ -design.md), all WP Results
- World/ProceduralIsles.cs (ids, IslesGenerator, map sizes, continents, regions, trader islets, IslesGuarantees), World/IslandShapes.cs (classes, archetypes), World/IslandPainter.cs, World/RiverCarver.cs
- State/MatchConfig.cs (DefaultColors 4), MatchFactory.cs, Ai/MediumAi.cs
- client/scripts/Menu/MatchSetupScreen.cs (slots = IslesMaxPlayers, colour list 8), World/TerrainBuilder.cs (ChunkSize 32), UI/Minimap.cs
- tools/Benchmark (--mapgen --classes, --profile), tests/World/ProceduralIslesTests.cs, IslandShapesTests.cs, Ai/GeneratedMapAiTests.cs

## Work packages

Design: .claude/handoffs/2026-12-18-world-size-design.md (Decisions above win).

### WP-0 Design [x]
Agent: Plan
Result: design file written (§0–§8); open questions answered (Decisions).

### WP-1 Sim generator core [ ]
Agent: task-worker
Design: §1 (classes, start promise per class), §2 (g4 id/spec API), §3, §4 (PlacementGrid, spreading, random placement 1–10 players, shared mainland groups sized per Decisions, traders, O(land) passes, TileMap legend table, FindMap reuse, map cache LRU, budget), §5 (fair 2–4 sectors, solo), §6 sim lines in ProceduralIsles/IslandShapes/IslandPainter/ContentValidator
Files: World/IslandShapes.cs, World/IslandPainter.cs, World/ProceduralIsles.cs, World/IslesPlacement.cs (new), World/TileMap.cs, Content/ContentDatabase.cs, Content/ContentValidator.cs, tools/Benchmark/MapGenTiming.cs, tests (World/*), minimal client call-site fix (GameText, MatchSetupScreen compile only)
Check: dotnet test; client build; benchmark --mapgen --sizes within budget; Four Isles byte-identical
Not in scope: fair 5–10 ring (WP-2; ids may return null until then), colours/AI (WP-3), runtime perf (WP-4), lobby UI (WP-5).

### WP-2 Fair 5–10 ring and multi-mainland shared start [ ]
Depends on: WP-1
Agent: task-worker
Design: §4 fair ring, shared fair 5–10; MediumAi shared-home rule with k ≤ 4
Files: World/ProceduralIsles.cs, World/IslesPlacement.cs, World/IslandShapes.cs, Ai/MediumAi.cs, tests
Check: dotnet test (fair 5–10 equality tests), benchmark

### WP-3 Players 1–10 plumbing [ ]
Depends on: WP-1 (can run after WP-2 to avoid file clashes)
Agent: task-worker
Design: §6 (MatchConfig PlayerColors 10, MediumAi timeout/colony distance, solo/10p MatchFactory tests, AI gate)
Files: State/MatchConfig.cs, Ai/MediumAi.cs, tests (Ai/GeneratedMapAiTests, match tests)
Check: dotnet test incl. solo and 10p runs

### WP-4 Big-map performance [ ]
Depends on: WP-1
Agent: task-worker
Design: §7 (benchmark --bigmap first, then fixes by measured cost: territory RLE (+ protocol/save bump), navigation node budget, NatureRenderer chunks, Minimap buffer, TerritoryRenderer dirty/window); document limits in docs/technical
Check: benchmark numbers before/after, dotnet test, client build, Godot smoke

### WP-5 Client lobby [ ]
Depends on: WP-1, WP-3
Agent: task-worker
Design: §6 client lines (Islands Auto/6–80, 5-class selectors, 10 slots, solo → random, async preview, map info)
Files: client/scripts/Menu/MatchSetupScreen.cs, Core/GameText.cs, Core/LaunchOptions.cs
Check: client build, Godot headless build, --smoke-test, chains --scenario-test, launch of a large generated map (no screenshots)

## Open questions

- None yet.
