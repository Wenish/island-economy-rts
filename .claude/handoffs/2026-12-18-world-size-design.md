# Design: Anno classes, 1–10 players, world size from island count (DD-019) – WP-0

Source: Plan agent 2026-12-18. Handoff: 2026-12-18-world-size.md. Handoff Decisions win over this file.

## 0. Facts from the code
- `IslesMaxPlayers = 4` (ProceduralIsles.cs:21); parser reads one player digit (:104); `Diagonals[dk]`/`Rot4(dk)` (:392, :403) throw for > 4; `StartNames` 4 entries (:231).
- ContentValidator.cs:292 requires ≥ 2 start positions → solo maps fail. Lobby clamps to ≥ 2 (MatchSetupScreen.cs:242). MatchFactory.Validate and GameSimulation.CreateNew accept 1 player.
- `IslandSizeClass` has 4 values; `IslandShapes.Specs`/`ClassWeights` indexed by (int)c; `IslandPainter.LakesFor`, `RiverCarver.MaxRiversFor` keyed on land (MapGen/Four Isles must stay unchanged).
- `Free()` O(placed × fold) per probe; FindSpot lattice fallback (side/2)² probes → scaling problem.
- BeachPass (8 nb) and ShallowPass (21 nb) scan every tile; Navigable uses Stack<int>; `TileMap.FromDefinition` does row[x].ToString() per tile (1M allocations); FindMap builds TileMap for validation then GetTileMap again; `_proceduralMaps`/`_tileMaps` cache forever.
- Whole sim state is gzip JSON in every snapshot (HostSession.cs:16, :342, every 5 ticks) and in the SHA256 checksum (every 40 ticks, :225). `TerritorySettlement` int per tile (GameState.cs:36) ≈ 2 MB JSON at 1M tiles.
- No per-tile fog (ExploredIslands per player, survey radius 8). Ship max 3 tiles/s; `MediumAi.ShipTaskTimeoutSeconds = 480` (1000-tile diagonal ≈ 470 s).

## 1. Classes, promises, kinds, lobby
`IslandSizeClass { Tiny, Small, Medium, Large, Huge }` (Tiny at index 0). Land pre-beach incl. rivers/lakes; gaps between ranges → lower class.

| Class | Letter | Land | MaxBound | Opening | NeckMin | MinSeaDist | Lakes (weight, tiles) | Rivers | Round/Bay/Pen/Dumb/Cresc/Lagoon/Tref/Fjord |
|---|---|---|---|---|---|---|---|---|---|
| Tiny | t | 350–550 | 18 | 2 | 0 | 4 | none | 0–1 | 50/15/10/0/25/0/0/0 |
| Small | s | 700–1000 | 23 | 2 | 9 | 5 | .25, 12–18 | 1–2 | 25/20/15/10/15/0/5/10 |
| Medium | m | 1200–1700 | 30 | 3 | 11 | 7 | .30, 15–25 | 1–3 | 18/20/15/12/12/8/7/8 |
| Large | l | 2100–2900 | 40 | 3 | 13 | 8 | .35, 20–32 | 2–3 | 15/20/15/12/10/10/8/10 |
| Huge | h | 4600–6200 | 60 | 3 | 15 | 10 | .40, 28–45 | 3–5 | 0/20/20/20/0/10/15/15 |

- Add `IslandPainter.RiversFor(class)` → MinRivers/MaxRivers in CarveRivers; `MaxRiversFor` stays for MapGen (archipelago_01 byte-identical). Validator min lake 12 stays.
- Start promise Large: land 2100–2900, inland forest ≥ 260, harbour region ≥ 1250, iron faces ≥ 3, quarry ≥ 1; always iron + plain ridge. Replaces StartPromise.Large; Medium removed.
- Shared regions (k players per Huge continent): see handoff Decisions (user answer on region size).
- Kinds draw classes, renormalised over [min,max] (T/S/M/L/H): Agri .15/.30/.35/.15/0; Res .10/.20/.30/.30/0; Filler (was Islet) .60/.30/.10/0/0 (min > m → filler = min). Huge planned explicitly (§3). Later attempts fall back to min class lower third. Tiny/Small Res may lack iron.
- Lobby: min ∈ {t,s,m,l}, max ∈ {s,m,l,h}, min ≤ max (13 combos); j only with max = h. Start islands always Large (min/max only neutral islands). Default per Decisions.

## 2. Id g4
`proc_isles_g4_<fair|rand>_<players>_<seed>_<islands>_<min><max>[j]`, e.g. `proc_isles_g4_fair_4_1234_a_tl`, `proc_isles_g4_rand_10_42_60_shj`.
Strict parse: players 1–9 or 10; seed 1–999999; islands `a` or 6–80 (no leading zeros); classes per §1; optional j; nothing after.
Validity `IsValidIsles(spec, out reason)`: fair needs players ≥ 2; fair 2–4 islands multiple of fold (2 for 2p, 4 for 3–4p); islands ≥ MinIslands = max(6, 3p) (j: max(6, ⌈p/4⌉ + 2p)); j needs max = h; fair+j needs p ≤ 4 or even p; EstimatedSide ≤ 1000. g3 → null.
API:
```csharp
public const int IslesMinPlayers = 1, IslesMaxPlayers = 10, IslesAutoIslands = 0, IslesMinIslands = 6, IslesMaxIslands = 80, IslesMaxSide = 1000;
public readonly record struct IslesMapSpec(IslesMode Mode, int Players, int Seed, int Islands /*0 = auto*/,
    IslandSizeClass Min = Tiny, IslandSizeClass Max = Large, bool Shared = false);
public static string IslesMapId(in IslesMapSpec spec);   // throws on !IsValidIsles
public static bool TryParseIslesMapId(string id, out IslesMapSpec spec);
public static bool IsValidIsles(in IslesMapSpec spec, out string? reason);
public static int AutoIslands(int players);
public static int ResolvedIslands(in IslesMapSpec spec);
public static int EstimatedSide(in IslesMapSpec spec);
public static string IslesMapName(in IslesMapSpec spec);
```
Callers: GameText.cs, MatchSetupScreen.cs, MapGenTiming.cs, ProceduralIslesTests, GeneratedMapAiTests. `_master` hashes all fields.

## 3. Island count → world
- Auto: `AutoIslands(p) = p == 1 ? <solo, see Decisions> : max(12, 5p)` (2p 12, 4p 20, 6p 30, 8p 40, 10p 50). Fair rounds up to the fold.
- Plan first from `Rng(0, StagePlan, 0)` (attempt-independent → stable size): per player (random) / per sector (fair) 1 start + 1 Agri + 1 Res; rest 35 % Res, 35 % Agri, 30 % filler; Huge count with max = h: H = max(1, round(0.07·N_neutral)); shared continents count as islands; then classes.
- Side: A = Σ π(B_c + Gap/2)², nominal B: T 15, S 19, M 24, L 31, H 46, shared continent 50; side = roundUp16(√(A/φ) + 2·Margin), φ = 0.36; side = max(side, 160, fairRingMin); > 1000 → raise φ up to 0.45, else invalid. EstimatedSide = same with expected weights. Expected: 2p auto ≈ 304, 4p tl auto ≈ 384, 10p auto ≈ 592, 80 islands l–h ≈ 1000.
- Aspect: see Decisions (square default).

## 4. Placement at scale
Order: plan + side → traders reserved → starts / shared continents → Huge, L, M, S, T (largest first) → per island shape → spot → decorate → paint, beach, spawns, docks, reefs, shallows, navigation, definition.
- `PlacementGrid` (new World/IslesPlacement.cs): coarse 4-tile cells (≤ 250²), `int clear[cell]` = conservative distance from cell centre to nearest disc edge (radius + Gap) minus half cell diagonal; inserting a disc (+ fold images, reserved discs) updates cells within R + Gap + 60 + 4. `Candidates(b)` = cells with clear ≥ b; pick uniformly (SimRandom), uniform tile in cell; exact check against discs in 64-tile hash buckets (Free maths incl. self-images). Replaces 100 tries + lattice fallback. ~5 ms for 80 islands; deterministic (row-major cell lists).
- Spreading: random starts, shared continents, Huge islands, traders use best-candidate sampling (K = 16, maximise min distance to same-type sites, integer squared distances, ties lowest index). Random starts pairwise ≥ 0.75·side/√p, else retry. Nothing forced to the centre; neutral centre continent only for fair maps with Huge and 0 Huge per sector.
- Shared start: groups g = ⌈p/4⌉, players split evenly (10 → 4,3,3; 5 → 3,2); one Huge continent per group from `IslandShapes.Continent(k, fold: 1)`, placed like a start site; region promises by k.
- Traders: random T = clamp(round(side²/120000), 1, 6), best-candidate ≥ side/3 apart, before starts. Fair 2–4 as today. Fair 5–10: one at centre + (side ≥ 560) p islets at mid-angles at 0.6·R_ring.
- O(land) passes: Beach/Shallow only over union of island windows (bbox + 3); Navigable int[] ring queue; reefs 2 per 40k sea tiles; TileMap legend char → TerrainType table (no per-tile strings); FindMap hands its validated TileMap to GetTileMap; generated-map cache LRU (4 most recent + maps pinned by running sims).
- Budget (Release): ≤ 300², ≤ 20 islands < 150 ms worst; ~600², 50 islands < 500 ms; 1000², 80 islands ≤ 1.5 s. Whole-map retries ≤ 3 at 1M tiles (skip optional islands, never the map).
- Fair 5–10 ring: one base Large start sketch (decorated once) + one Agri and one Res kit sketch; starts on a ring (centre c, R_ring, angles 2πk/p from a literal cos/sin table p = 5..10); copy i uses the 90° rotation whose rotated harbour direction best matches inward (≤ 45° off); tile-identical via IslandShapes.RotIndex. Kit at fixed local offsets behind-left/right (radially outward), rotated with the table, sketches rotated by k_i. Personal zone R_z = startBound + Gap + 2·kitBound + Gap: no other island intersects → identical nearby land. R_ring = (2·(startBound + Gap) + Gap)/(2·sin(π/p)) (literal sin table); fairRingMin = 2·(R_ring + R_z + Margin) (10p ≈ 560). Spawns via FindSpawn per copy. Rest random outside every R_z. Reject unless neighbour spawn distances ±3, spawn → nearest trader dock ±3, BFS water distance spawn → centre trader ±8 %.
- Shared fair 5–10 (even p only): p/2 two-region continents (fold-2 `Continent(2, 2)`) on the ring slots, identical.

## 5. Fair 2–4 and solo
- Sectors as today (fold 2/4, Rot); sector plan N/fold islands: 1 start + 1 Res + 1 Agri + rest from class plan; Huge per sector round(0.07·N_sector). 0 Huge per sector with max = h → neutral centre continent (existing). j → shared centre continent (existing). Free/PlacementGrid insert all images. Start nominals scaled to side: diagonals at r = side·0.27, or contBound + bound + Gap + 4 with continent.
- Fair 1 player invalid; lobby switches to random with 1 active slot (note "solo maps are random"). Solo = random, 1 start.

## 6. Players 1–10: limits (path:line → change)
- ProceduralIsles.cs: :20–21 min 1/max 10; :42–43 IsValidIsles; :84–128 new parser; :231 ten start names (Westerholm, Osterholm, Nordholm, Suderholm, Eastmere, Saltholm, Gullhaven, Brightwater, Stormholm, Kingsreach); :270 fold for p ≥ 5 = ring; :385–406 start placement by mode, remove Diagonals for p > 4; :988 reef count from area; :278–293 MapSize → plan side.
- IslandShapes.cs:6–12, :54–81 Tiny + specs/weights; IslandPainter.cs:487–493 LakesFor + RiversFor.
- ContentValidator.cs:292 ≥ 1 start position.
- MatchConfig.cs:51 `PlayerColors` 10: Blue #3070C0, Red #C04030, Green #40A050, Yellow #D0A030, Purple #8050B0, Teal #30A0A0, Orange #D07020, White #D8D8D8, Pink #D060A0, Brown #8A5A30; DefaultColors derived; modulo uses (:58, :63, :83) fine.
- GameSimulation.cs:153 decision tick offsets fine. MatchFactory no change.
- MediumAi.cs:59 ShipTaskTimeoutSeconds → max(480, 1.5·diag/speed); colony-island distance penalty on big maps; :221–259 RankIslands fine.
- MatchSetupScreen.cs: :25–29 use sim PlayerColors; :242 clamp 1..10; :295 10 slots for generated; :330 team 1..10; :244 id from spec; :249–281 preview via byte[] + Image.CreateFromData, generation on a background Task with "Generating…" (FindMap lock-safe). Scroll container exists (MenuScreen.cs:31).
- GameText.MapName from spec; LaunchOptions g4 examples.
- Networking: int32 player ids, no count limit, MaxMessageBytes 32 MB; SteamLobbyScreen.cs:72, SteamLobbyService.cs:92 fine. No protocol bump for players.
- MapGenTiming.cs:47, ProceduralIslesTests.cs:202/:327: player loops 1..10 (sampled).

## 7. Performance on 1000×1000 (estimates → measure in WP-4)
| Item | Cost at 1M tiles | Guard / fix |
|---|---|---|
| TerritorySettlement int[] | 4 MB; ~2 MB JSON per snapshot (5 ticks) and checksum (40 ticks), ~10–20 ms each | Run-length JsonConverter for int[] (reads old arrays); save/snapshot format change → protocol bump |
| GridIndex 6 arrays | ~25 MB | measure |
| WaterNavigation | ~23 MB; A* 20–200k expansions per long path, RequestsPerTick 8 → 100+ ms ticks | deterministic per-tick node budget (60k, carry over) and/or coarse region graph; benchmark first |
| EconomyRoadPaths, SettlementPlanner | 12 + 20 MB | check `_dist` reset via `_touched` |
| TileMap + rows + caches | 4 + 2 MB per map | LRU |
| Client TerrainHeights | 4 MB | ok |
| TerrainRenderer (ChunkSize 32 → 1024 chunks) | ~400 meshes, 1–2 s build | loading note, keep 32 |
| NatureRenderer.RebuildTrees (:106–140) | full scan + ~150k trees per GridVersion change, 30–60 ms per build action | per-chunk (64²) tree MultiMeshes, dirty chunks only |
| TerritoryRenderer (:63–88, :118–135) | 1M scan per change; unowned grid lines for all land | dirty bbox; grid lines in camera rect only |
| Minimap (:53–56, Bake :106–138) | 1M SetPixel at init (~0.5 s); Bake 4 MB + 1M loop every 0.5 s | byte[] + SetData; texture ≤ 512 px; dirty rows only |
| Camera | SetBounds(map) | check MaxZoom |
Guards: max side 1000; EstimatedSide validity; lobby shows side and "large map: slower start" when > 600; generation budget §4.

## 8. Tests, benchmark, risks
- IslandShapesTests: 5 classes × archetypes × 20 seeds; Tiny never lakes.
- Id round trip: 13 combos × islands {a, 6, 80} × players {1, 2, 4, 5, 10}. Rejects: fair_1, _0, _08, _5, _81, fair_4 non-multiple, rand_11, _lt, _TL, _tlj, fair_5 j, g3, trailing chars. MinIslands/EstimatedSide tables.
- Sweep ~400 maps: 13 combos × {1,2,3,4,6,10} × modes × seeds × islands {a, min, 40}: validator, class ranges, promises per start/region, spawn spacing, lakes, Huge ≥ 1 when max = h.
- Fair 2–4 exact symmetry; golden hashes: fair_2_1_a_tl, fair_4_42_a_th, rand_3_999999_a_mh, fair_2_5_a_shj, rand_4_7_a_lhj, rand_10_3_a_tl, rand_1_9_a_tl, fair_6_11_a_tl.
- Fair 5–10 (p = 5..10 × 5 seeds): identical start sketches under rotation; zone land/forest/iron/Agri equal; neighbour ±3, trader ±3, water path ±8 %.
- Solo: MatchFactory.Create(Singleplayer(aiCount: 0), rand_1) + ticks. 10p: AiOnly(10) creates and runs. AI gate: rand_1 AI solo, fair_6, rand_10 (slow trait), shared rand_10_…_thj.
- Benchmark: `--mapgen --sizes` (side buckets median/p95/max/failure rate); new `--bigmap <id> [--ais N] [--ticks N]` (tick avg/p95/max, per-system profile, GC alloc/tick, working set, save size, snapshot serialize+gzip ms, checksum ms, nav expansions/tick). Client: PerformanceOverlay on `--map proc_isles_g4_rand_10_1_80_lh`.
- Risks: A* spikes; snapshot/checksum cost; tree rebuild hitches; AI ship timeouts; generation time with Huge at 80 islands; fair 5–10 rounding ±1 tile; Tiny/Small Res without iron; g3 saves stop loading.
