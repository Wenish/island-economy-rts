# DD-016 design for WP-2 (RiverCarver) and WP-3 (generated maps)

Companion to 2026-12-17-rivers.md. Produced by a Plan agent; technical defaults, not user decisions.

## Facts
- archipelago_01 land tiles (flood from anchor): west/east 1524, timber 1031, sugar 618, trader 33.
- Fertilities: grain, sugarcane. Resources: forest, fish, rock, pasture.
- tools/MapGen/MapGen.csproj needs a ProjectReference to the Simulation project.
- MapGen order: Paint → Ridges → point mirror (owner 1→2) → 4-connect prune → beach pass (non-ocean 8-adjacent to ocean) → reefs → shallow.
- Mine entrance = buildable tile 4-adjacent to iron rock (MiningRules.cs:22) → river must not touch iron rock.
- ProceduralMaps.TryCreate(id) has no ContentDatabase; FindMap (ContentDatabase.cs:46) caches, no validation.
- Runtime generator must not use Math.Sin/Cos/Atan2 (not guaranteed bit-identical); + - * / Sqrt are fine. MapGen may (JSON committed).

## A) WP-2 World/RiverCarver.cs (public static, pure)
- `Carve(char[] grid, int w, int h, Func<int,bool> inIsland, RiverCarveOptions o, SimRandom rng) -> IReadOnlyList<int[]>`; writes 'w'.
- Options: MinRivers, MaxRivers, IronMarkers, KeepClear (centre+radius), MinLength 6, MaxLength 48, MinRegion 60, HarbourShareMin 0.55, SourceTries 16.
- `MaxRiversFor(landTiles, settleable)`: non-settleable or <150 → 0; 150–499 small 0–1; 500–1199 medium 0–2; ≥1200 large 0–3. Target = rng.Next(Min, Max+1); carved may be lower if candidates fail. MapGen passes Min=1 for west_isle (MapTests:80 needs a river).
- Algorithm (integer BFS + rng, row-major iteration):
  1. 4-connected BFS distance to sea (outside mask), before beach pass. forbidden = rock, tiles 8-adjacent to iron rock (flood from markers over 'r'), KeepClear zones, map border.
  2. Sources: grass/forest, not forbidden, dist ≥ max(4, maxDist/2); weight 3 if 4-adjacent to non-iron rock, else 1.
  3. Walk downhill (fixed TilePos.Orthogonal order): neighbour dist ≤ current (≤2 equal steps in a row), not forbidden/visited, not 4-adjacent to own earlier tiles except previous (1 wide), no other river within Chebyshev 2. Weights: downhill 1.0, +0.8 same heading, +rng*0.6; equal 0.3. Stop at first tile 4-adjacent to sea = mouth (stays 'w'). Dead end or length outside [Min,Max] → reject.
  4. Usability on scratch copy: 4-components of buildable land (g/f/. in mask, excl. w, r): reject if a new component < MinRegion, harbour component (first KeepClear centre) < HarbourShareMin of island buildable land, or < 3 iron faces in harbour component. Else commit.
- MapGen: carve islands 1, 3, 4 after Ridge calls, before mirror; `SimRandom(0xA1C4, stream: n)`; KeepClear = harbour point (Cx+cos·0.75R, Cy+sin·0.75R) r 8; iron markers west (42,35), timber (32,113),(44,121). Beach pass skips 'w'. Legend "w": "river". Assert mirror invariant for owners 1/2. Regenerate JSON.
- ContentValidator.ValidateMap: no 2×2 river block; no river 4-adjacent to iron tile; each river component has a tile 4-adjacent to water; no river on map border.

## B) WP-3 runtime generator (World/ProceduralIsles.cs, partial of ProceduralMaps)
- Id: `proc_isles_g1_<fair|rand>_<players 2..4>_<seed 1..999999>`, strict canonical parse (NumberStyles.None, no leading zeros). g1 = generator version (bump on algorithm change → old saves get "unknown map").
- `TryCreate(string id, ContentDatabase? db = null)`; FindMap passes this for validation.
- Seeds: master s = seed*0x9E3779B97F4A7C15 ^ players<<8 ^ modeBit; per stage `new SimRandom(s, stream: attempt*256 + stage*16 + islandSlot)` (stages: layout, shape, ridge, forest, river, reef).
- Size: 2p 176×176; 3–4p 208×208 (square). Rotation 180° (W-1-x,H-1-y) or 90° (W-1-y,x).
- Fair: generate one sector (half/quadrant) incl. rivers, copy by exact integer rotation. Per sector: start island R 21–23 (~1300–1650 tiles, harbour toward centre ±30°), agricultural R 12–15 (grain+sugarcane; rock, fish), resource R 14–17 (forest 0.65, grain, iron, forest 1.5, fish 1.5), optional islet R 6–9 (50%). Rejection sampling 40 tries vs placed islands and their rotated images, gap ≥ 8, 6-tile margin to seam/edge. Centre trader islet: symmetric diamond r 3, dock south. 3 players: 4-fold map, 4th start island = free Resource island without start position.
- Spawn = FirstWaterFrom(centre, harbourDir)+5, ≥2 from land; rotation degrees = base + k·(360/fold) (derive sign from archipelago: A 180°, B 0°).
- Random: start anchors = rotated nominal ± 10 jitter, islands independent; others by Poisson rejection ((players×2)+2 + 1–2 islets). Per-start guarantees: land 1100–1800; iron ridge with ≥3 faces in harbour component; a non-iron ridge; forest ≥150; grain; harbour component ≥700 buildable. Map: ≥ players sugarcane islands. Island retry ≤6 (attempt+1), map retry ≤8, then throw.
- IslandPainter (trig-free port of MapGen): d = sqrt, c = dx/d, s = dy/d, cos/sin kθ via Chebyshev recurrence, phases as random unit vectors, amps 0.16/(k-1)·rng k=2..6. ValueNoise on SimRandom. Ridges 5–7 rows, width 3–7, random-walk edges, 0.35–0.6 R from centre, ≥90° from harbour, ≥3 from mask edge, 1-tile grass ring between ridges; iron marker on longest straight face (≥3 rock in a row). Forest noise < share (start 0.40, agri 0.15, resource 0.65), not within 9 of harbour.
- Order: shapes, ridges, rivers (KeepClear harbour + iron), rotate (fair), prune, beach (skip w), reefs (2/sector, ≥4 from islands, ≥6 from spawns/dock), shallow.
- Self-checks: navigable flood from spawn 0 reaches all spawns + dock; iron on rock; guarantees; then ContentValidator.
- Perf target < 20 ms typical, < 200 ms worst; benchmark entry timing TryCreate over 50 ids.

## Tests
- ProceduralIslesTests: determinism (identical rows; golden SHA-256 for 3 ids), FindMap caches, parse rejects (players 1/5, seed 0, "007", unknown mode, g2, junk), symmetry (fair 2p 180°, 3p/4p 90°), sweep seeds 1..100 × modes × {2,3,4}: validator clean, guarantees, river rules, count within size class, time bound.
- RiverCarverTests: synthetic disk + mountain: mouths at sea, deterministic, KeepClear respected, no slivers, iron keeps ≥3 faces, Max=0 → none.
- archipelago_01: east = point mirror of west incl. rivers; contains River; validator clean.
- AI smoke: 3 seeds per mode, 2 MediumAi, ~20 sim-min: no exceptions, settlements founded, roads/bridges, production; two runs same checksum.

## Risks
- AI on odd islands → bridges in planner BFS (like Kai), harbour KeepClear + HarbourShareMin, AI smoke gates WP-3.
- Mountains blocking roads → ridges ≥3 from coast, grass ring, away from harbour, harbour component ≥700.
- Float nondeterminism → no trig, integer rotation, golden hashes, g1 version.
- 4p single trader dock asymmetry accepted for now.
