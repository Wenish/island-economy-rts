# Anno 1602 island sizes, 1–10 players, world size by island count (DD-019)

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none – done. Follow-ups: lobby not clicked through by a human yet; minimap startup 235 ms on 1000² (texture not downsampled); unclaimed-grid overlay scans whole map; windowed FPS on 1000² not measured.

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

### WP-1 Sim generator core [x]
Agent: task-worker
Design: §1 (classes, start promise per class), §2 (g4 id/spec API), §3, §4 (PlacementGrid, spreading, random placement 1–10 players, shared mainland groups sized per Decisions, traders, O(land) passes, TileMap legend table, FindMap reuse, map cache LRU, budget), §5 (fair 2–4 sectors, solo), §6 sim lines in ProceduralIsles/IslandShapes/IslandPainter/ContentValidator
Files: World/IslandShapes.cs, World/IslandPainter.cs, World/ProceduralIsles.cs, World/IslesPlacement.cs (new), World/TileMap.cs, Content/ContentDatabase.cs, Content/ContentValidator.cs, tools/Benchmark/MapGenTiming.cs, tests (World/*), minimal client call-site fix (GameText, MatchSetupScreen compile only)
Check: dotnet test; client build; benchmark --mapgen --sizes within budget; Four Isles byte-identical
Not in scope: fair 5–10 ring (WP-2; ids may return null until then), colours/AI (WP-3), runtime perf (WP-4), lobby UI (WP-5).
Result: 5 classes (Tiny first) + RiversFor/LakesFor per class; StartPromise.For(class) (Large 2100–2900/260/1250, scaled ≈12 %/45 %, Region = Large unbounded); start class = min(max, Large). g4 id `IslesMapSpec`/IslesMapId/TryParse/IsValidIsles/AutoIslands (solo 60)/ResolvedIslands/MinIslands/EstimatedSide/IslesFold/MainlandGroups (+ legacy 6-arg/7-out overloads). Plan (attempt-independent) → side = expected disc area at φ .36 (≤ 1000, φ ≤ .45), used as the actual side. New `PlacementGrid` (4-tile cells, conservative clearance, Pick/Spread); random: traders round(side²/120k) spread, starts best-candidate (8 site sets, ≥ 0.75·side/√p), Huge 7 % spread, rest largest first; random j: ⌈p/4⌉ mainlands, ~2350–2750 land/player; fair 2–4 sectors from the plan (centre continent only with 0 Huge/sector). Fair 5–10 → TryCreate null (WP-2). Windowed beach/shallow, int-queue BFS, reefs per area, TileMap char legend, validator ≥ 1 start + hands its TileMap to FindMap, isles LRU (8M tiles, ≥ 4 maps).
Deviations: MaxBound T20/S28/M36/L48/H62 (elongated archetypes miss the narrow ranges with 18/23/30/40); MinIslands random+h = 3p+1 (guaranteed Huge); j with 1 player invalid; island count excludes traders, fair centre continent extra.
Verify: dotnet test 643 passed (golden: 7 new g4 hashes; class sweep ~470 maps, seed sweep incl. 6/10p, solo, shared 5/10p, spread, grid tests); client build 0 errors; `--mapgen --sizes --count 2` 1192 maps 0 failures: ≤300 median 28 / p95 68 / max 148 ms, ≤600 88/225/726 ms, ≤1000 281/617/750 ms. Four Isles untouched (MapGen/json unchanged).
Files also: World/ProceduralMaps.cs (doc), tests/Ai/GeneratedMapAiTests.cs (3 ids g3→g4), client GameText (spec name), MatchSetupScreen (fair clamp ≥ 2, Tiny/Small in class lists).
Leftovers: ll 10p minimum islands 726 ms (> 500 ms target, crowded retries); MatchSetupScreen shows 10 slots now (IslesMaxPlayers); LaunchOptions comment still g3 (WP-5); dumps scratchpad/maps5/ (≥ 300 side downsampled).

### WP-2 Fair 5–10 ring and multi-mainland shared start [x]
Depends on: WP-1
Agent: task-worker
Design: §4 fair ring, shared fair 5–10; MediumAi shared-home rule with k ≤ 4
Files: World/ProceduralIsles.cs, World/IslesPlacement.cs, World/IslandShapes.cs, Ai/MediumAi.cs, tests
Check: dotnet test (fair 5–10 equality tests), benchmark
Result: Fair 5–10 = rigid cluster on a ring (`RingCluster`/`RingLayout` in IslesPlacement.cs: literal slot vectors, quarter turn best matching outward, ±36–40° max; 8p offset 22.5°). Non-shared cluster = Large start (harbour N, bound budget T19/S25/M32/L40, spawn ≤ bound+22) + Agri/Res kits (class Medium clamped to [min, top]) behind-left/right, reference = spawn on a regular polygon. Shared even p = p/2 fold-2 two-region continents (`Continent(2,2)`), 2 kits per region, region 1 = exact 180° image (both players identical). Ring radius = largest that fits the map; personal zone RingNear 56 around every spawn (no foreign/neutral island, no reefs); centre trader + p/2 or p mid traders on sides ≥ 560. Side = area side raised until the budget cluster fits (slack 4). `Placed.Turn` + `MapPos` (turn, then fair rotation), rest of the world random (plan like random). The fold-4 path is unchanged (goldens kept).
MediumAi: on a shared home island the home bonus is 6000 (was 600), because a nearby neutral Huge island beat the own mainland region (fair_6_44_thj gate: 2 of 6 AIs settled on Highmoor).
Tests: new World/FairRingTests.cs (6 rings: tile-identical start/kits incl. iron + spawn, neighbour spawns ±3, centre trader ±3, identical land within 56 of each spawn, octile water detour ±8 %, harbours towards the centre; 3 shared rings: identical continents incl. spawns, equal pair distances/radii; all 5–10 lobby specs valid ≤ 1000 + 14 sampled maps), goldens fair_6_11_a_tl + fair_8_12_a_thj, AI gate fair_6_44_a_thj (6 AIs; the j assertion now checks each AI's own mainland). Benchmark: `--ring` flag, fair 5–10 no longer skipped.
Verify: dotnet test 654 passed (+2 goldens run separately, green), ~69 s; client build 0 errors. `--mapgen --sizes --count 2` 1464 maps, 0 failures: ≤300 max 139 ms, ≤600 p95 216 / max 697 ms, ≤1000 p95 585 / max 749 ms; `--sizes --ring --count 2` 720 maps, 0 failures, max 573 ms. Ring sides: tl 5p 608 … 10p 832, ll 10p 960 (all specs ≤ 1000).
Leftovers: rand ll 10p min islands (30) still ~560–700 ms per map (1–3 whole-map attempts, required Res "no free spot"; cause: side uses nominal L bound 31 vs real ~35–48; fixing it changes lhj sides + golden rand_4_7_a_lhj, left for WP-4/decision). Ring sides are larger than random (10p 832 vs 592) because the ring needs room. Start islands that are not shared still use the +600 bonus (a neutral Huge island can still beat a Large start island; not changed). Dumps: scratchpad/maps6/.

### WP-3 Players 1–10 plumbing [x]
Depends on: WP-1 (can run after WP-2 to avoid file clashes)
Agent: task-worker
Design: §6 (MatchConfig PlayerColors 10, MediumAi timeout/colony distance, solo/10p MatchFactory tests, AI gate)
Files: State/MatchConfig.cs, Ai/MediumAi.cs, tests (Ai/GeneratedMapAiTests, match tests), World/ProceduralIsles.cs (side estimate only)
Also (from WP-2): (1) MediumAi: unshared Large start islands only get +600 home bonus, a neutral Huge island can still win – make the AI stay on its own start island first. (2) Map side assumes Large radius 31 but real Large islands reach ~35–48 → random l–l 10p 30 islands is crowded (560–700 ms, retries). Fix nominal bounds from measured shapes; update goldens that change (e.g. rand_4_7_a_lhj).
Check: dotnet test incl. solo and 10p runs
Result: MatchConfigs.PlayerColors (10 distinct, DefaultColors = alias). MediumAi: HomeIslandBonus 6000 for every start island (shared or not); ShipTaskTimeoutFor(w, h, maxSpeed) = max(480, 1.5·diag/speed); IslandDistancePenalty: colonies beyond 200 tiles +12/tile. ProceduralIsles side: measured nominal bounds (rms over 300 shapes/class) T17 S23 M30 L39 H55, mainland k=2/3/4 58/70/76, Packing .36→.46, MaxPacking .45→.55 (4p tl 400→416, 10p tl 608→656, ll 10p 30 576→624, 80 lh stays 1000).
Tests: MatchFactoryTests (10 colours, solo rand_1 with 0 AI + 1 min, AiOnly(10) on rand_10 + 1 min); new class LargeGeneratedMapAiTests (20-min gates rand_1_9_a_tl 1 AI, rand_4_7_a_lh 4, rand_10_3_a_tl 10, rand_10_5_a_thj 10; own class → runs parallel, ~10–13 s each); RunGate asserts every AI's home is on its start island; timeout + colony penalty unit tests. Side range test 10p widened to 576–672.
Goldens changed (side change, no prefix bump – g4 unreleased): fair_2_1_a_tl, fair_4_42_a_th, rand_3_999999_a_mh, fair_2_5_a_shj, rand_4_7_a_lhj, rand_10_3_a_tl, rand_1_9_a_tl, fair_8_12_a_thj (fair_6_11_a_tl unchanged).
Verify: dotnet test 665 passed (~73 s); client build 0 errors. Release probe rand_10_*_30_ll: 6 seeds 230–330 ms attempt 0, 1 seed 700 ms (1 retry); 80 ll ~570 ms. `--mapgen --sizes --count 2` 1464 maps, 0 failures: ≤300 median 24 / p95 54 / max 127 ms, ≤600 69/179/264 ms (was max 697), ≤1000 206/530/697 ms (was 749); ll 10p 30 454 ms.
Leftovers: client lobby colours still its own 8-list (WP-5 should use MatchConfigs.PlayerColors); no slow-test trait exists, 10p gates run by default.

### WP-4 Big-map performance [x]
Depends on: WP-1
Agent: task-worker
Design: §7 (benchmark --bigmap first, then fixes by measured cost: territory RLE (+ protocol/save bump), navigation node budget, NatureRenderer chunks, Minimap buffer, TerritoryRenderer dirty/window); document limits in docs/technical
Check: benchmark numbers before/after, dotnet test, client build, Godot smoke
Result: `Benchmark --bigmap <id> [--ais N] [--ticks N] [--seed N]` (tools/Benchmark/BigMap.cs). rand_10_1_80_lh 1000², 10 AIs, 50 min, before → after: tick avg 0.19 → 0.12 ms, over-50-ms ticks 13 → 0 (AI start 88 ms ×10 from GetIslandTiles full-map scan per island; 54 ms upgrade wave from EnsureNetworks 1M scan per change); state JSON 2407 → 453 KiB (territory 1961 → 4), snapshot encode 29 → 6.5 ms, checksum 25 → 5.9 ms, client rebuild 101 → 28 ms; longest uncached water path 82k exp/58 ms (8/tick) → 26k/6 ms (1/tick); working set 300 → 214 MiB. 4p tl 416² for comparison: 0.09 ms avg, encode 1.5 ms, rebuild 4.6 ms.
Sim fixes: RunLengthIntArrayConverter on TerritorySettlement (save format 8, MinReadableFormatVersion 7 – v7 plain arrays load; protocol 11); TileMap.IslandTileIndices (one-pass cache) + MediumAi founding search in island bbox; GridIndex.EnsureNetworks seeds from road/warehouse tiles only (same ids); WaterNavigation: weight 1.2 heuristic for searches > 256 tiles, ShipMovementSystem request budget Σ Chebyshev ≤ 1500/tick (first always served), NavigationStats.ExpansionsTotal. All pure functions of state.
Client fixes (`--profile-load[=s]`, ClientProfile.cs; headless debug build): trees per 64² chunk MultiMesh with per-chunk signature (rebuild per build action 122 → 0.9 ms); territory borders skip when territory/owners unchanged (39 → 0.4 ms; real change 8 ms); minimap byte-buffer bake + tight loop (25 → 4 ms). Load ~1 s (terrain 410, minimap 235, heights 160, trees 150 ms).
Tests: TerritoryRunLengthTests (round trip, malformed, v7 save loads + continues identically, v6 rejected), LargeMapNavigationTests (bounded expansions, deterministic, budget spreads long requests); version asserts relaxed in RiverBridgeTests/BridgeReplayTests. Docs: Platforms.md "Large generated maps", Multiplayer.md format 8/protocol 11.
Verify: dotnet test 682 passed; client build 0 errors; Godot build, --smoke-test, chains --scenario-test PASSED, --smoke-test --map rand_10_1_80_lh PASSED, headless --map launch exit 0. AI behaviour on long paths changes slightly (weighted A*; 480 → 481 buildings in the bench run).
Leftovers: minimap init still 235 ms (TerrainColor per pixel) and texture not downsampled; TerritoryRenderer grid overlay (Unclaimed mode) still scans 1M per change in build mode; camera MaxZoom unchecked; windowed FPS/GPU on 1000² not measured.

### WP-5 Client lobby [x]
Depends on: WP-1, WP-3
Agent: task-worker
Design: §6 client lines (Islands Auto/6–80, 5-class selectors, 10 slots, solo → random, async preview, map info)
Files: client/scripts/Menu/MatchSetupScreen.cs, Core/GameText.cs, Core/LaunchOptions.cs
Check: client build, Godot headless build, --smoke-test, chains --scenario-test, launch of a large generated map (no screenshots)
Result: MatchSetupScreen: "Islands" row (Auto checkbox default on + spin 6–80; auto shows the resolved count; fixed count snaps to the fair fold 2/4 via Step + fold-aligned MinValue, clamped to MinIslands(spec) and lowered while EstimatedSide = 0, note when adjusted); classes Tiny–Large default; Shared start visible with Huge, disabled + note for 1 player or fair odd 5–9; 1 active slot with fair → random + note "Solo maps are random". `ResolveSpec()` builds IslesMapSpec → IsValidIsles/IslesMapId (error text from reason). Colours = MatchConfigs.PlayerColors (10 names), team 1–10.
Preview: one background Task at a time (FindMap + GetTileMap + RGBA bytes, downsampled to ≤ 320 px, ship marks), applied in Tick via Image.CreateFromData; "Generating map..." note, dimmed old preview, Start disabled and MatchFactory.Validate skipped while generating (FindMap would block on the lock); stale results skipped, latest id follows. Slot rebuild no longer validates per slot (no intermediate generations). Info: side, islands, starts, rivers, class range, shared mainland(s), traders, "Large map: slower start" when side > 600.
LaunchOptions: g4 id format + examples. GameText unchanged (already spec-based).
Verify: client build 0 errors; Godot headless editor build ok (icon.svg.import/MainMenu.cs rewrites reverted); --smoke-test, chains --scenario-test, --smoke-test --map proc_isles_g4_rand_10_1_80_lh PASSED; dotnet test 682 passed.
Leftovers: lobby UI itself not exercised headlessly (no lobby smoke path); minimap init 235 ms / full-res texture and camera MaxZoom (user setting AppSettings.ZoomMax) not changed – not cheap/needs measurement; switching fair↔random still rebuilds slots (existing behaviour).

## Decisions log

- 2026-12-18: WP-3 changed g4 map output (map sides) without bumping the prefix: g4 is unreleased (no export since WP-1), so no saves exist to protect.

## Open questions

- None yet.
