# Design: island shapes, size classes, round lakes (DD-018) – WP-0

Source: Plan agent, 2026-12-18. Handoff: 2026-12-18-island-shapes.md. User answers to open questions: see handoff Decisions.

## 0. Facts from the code
- `TileMap.FromDefinition` flood-fills each island from `Anchor` (must be land). `Instance.Centre` is used as anchor → lagoon/horseshoe centres in water break it: anchor ≠ geometric centre.
- `IslandSketch.Harbour` = centre + 0.75·R·H lands in water on bay shapes → explicit settable point.
- Matches start with ships only (GameSimulation); no automatic settlement. Regions on shared islands are generator promises only.
- Several `TraderPlacementDefinition`s already work (own TraderState each). `MediumAi.TraderId()` takes the first key; client/tests call `First()` only on static maps.
- MediumAi on shared island: `RankIslands` −1500 per foreign settlement (AI would leave home); `BestFoundingSite(nearShip:false)` scores whole island (may pick rival's region); `GeneratedMapAiTests` asserts distinct home islands. SettlementPlanner fine.
- ContentValidator: no rule against shared HomeIslandId; validates static maps too. Lakes must feed a river (DD-017) → lakes only from `RiverCarver.LakeRiver`.
- Timing so far: median 9–28 ms, max 76 ms.

## 1. Size classes (land pre-beach, incl. rivers/lakes)
| Class | Letter | Land | Nominal r | Max BoundRadius | Opening r_o | Neck min | Min max-sea-dist |
|---|---|---|---|---|---|---|---|
| Small | s | 150–499 | 7–12.5 | 16 | 2 | – | 3 |
| Medium | m | 500–1099 | 12.5–18.5 | 24 | 2 | 9 | 5 |
| Large | l | 1100–2399 | 19–27 | 34 | 3 | 11 | 7 |
| Huge | h | 4400–7000 | 37–47 | 52 | 3 | 13 | 9 |

- Public `IslandSizeClass { Small, Medium, Large, Huge }` + `ClassOf(land)`.
- Rivers: keep `MaxRiversFor` thresholds (archipelago_01 unchanged), add Huge tier `land >= 3000 → 5`.
- Class per base drawn from new stage `StageClass` (fair copies identical), renormalised over [min, min(max, l)]:
  Islet always Small (dropped if min > s); Agri s .25/m .55/l .20; Res s .10/m .50/l .40; Start Large target 1100–1800 (as today); Huge only for the continent (§6).
- Lobby: min ∈ {s,m,l}, max ∈ {m,l,h}, min ≤ max → 8 combos sm sl sh mm ml mh ll lh.
- Start island when max = m: Medium-top, promises land 800–1099, inland forest ≥ 110, harbour land ≥ 500, iron faces ≥ 3, quarry ≥ 1. `IslesGuarantees` gets `StartPromise` records Large(1100,1800,150,700), Medium(800,1099,110,500), Region(1100,∞,150,700); `Check(s, promise, region?)`.

## 2. Shape archetypes (new `World/IslandShapes.cs`)
Signed field, land where F(p) > 0. Disc(c,r) = r − |p−c|; Capsule(a,b,r) = r − dist(p, segment ab); union = max; subtract = min(F, −G). One Math.Sqrt per distance (as Shape today).
Perturbation: F += R·(A_h·Σ amps_k·sin(kθ+φ_k) + 0.30·(bays−.5) + 0.12·(ripple−.5)) with today's Chebyshev recurrence around the shape centre; A_h .22 Round, .08–.15 others; noise cell 7/3 (Huge 9/3).
No runtime trig: u = RandomUnit(rng), v = (−u.y, u.x); rotation by literal (cos,sin) constant table for 30/45/60/90/105/120/135/180°.
Size: target T uniform in class range (Start 1100–1800); R = √(T/(κπ)); build, clean, measure, rescale once R *= √(T/land), rebuild; accept if land in range.

| Archetype | Construction (c = centre) | κ |
|---|---|---|
| Round | Disc(c,R), A_h .22 | 1.0 |
| Bay/horseshoe | Disc(c,R) − Disc(c+βRu, ρR); β∈[.45,.70], ρ∈[.40,.58], β+ρ ≥ 1.1 (mouth open) | .78 |
| Peninsulas | Disc(c,.72R) ∪ 2–3 Capsule(c+.3R·dᵢ, c+λᵢR·dᵢ, wᵢ) ∪ Disc(tip,1.2wᵢ); dᵢ = u, Rot(±105/120/135°)u; λ∈[1.25,1.5]; w∈[.24,.32]R, ≥ neckMin/2 | .85 |
| Dumbbell | Disc(c−δRu,aR) ∪ Disc(c+δRu,bR) ∪ Capsule(neck, max(.26R, neckMin/2+1)); δ∈[.55,.70], a,b∈[.55,.68] | .85 |
| Crescent | Disc(c,R) − Disc(c+.45Ru,.75R) | .55 |
| Lagoon (L/H only) | Disc(c,R) − Disc(c+.15Ru,.42R) − Capsule(lagoon→c+1.3Ru, max(3.5,.13R)) (mouth ≥ 7 water) | .75 |
| Trefoil | Disc(c,.45R) ∪ 3 Discs(.5R) at .55R·{u,Rot120u,Rot240u}; Huge also 4 lobes at 90° | .90 |
| Fjord (M:1, L/H:1–3) | Round (A_h .15) − kinked Capsules from c+1.2R·dᵢ to c+(.2–.35)R·dᵢ via mid point offset .15R·perp, radius 2.5–3.5 | .90 |

Weights (Round/Bay/Pen/Dumb/Cresc/Lagoon/Tref/Fjord): Small 50/15/10/0/25/0/0/0; Medium 25/20/15/10/15/0/5/10; Large 15/20/15/12/10/10/8/10; Start 25/35/15/0/10/0/0/15 (u = H: bay/crescent opens to the harbour); Huge single 0/20/20/20/0/10/15/15.

IslandSketch: Cx/Cy = geometric centre (placement, Rot, Bound); new AnchorX/Y = land tile with max sea distance nearest the centre (row-major tie-break), re-picked after rivers (never river/lake); settable HarbourPoint = walk from anchor along H to last land tile, step back 4; FindSpawn starts at HarbourPoint; new fields SizeClass, Archetype, Regions.

## 3. Playability (`IslandShapes.Clean` + `Playability.Check` → reason or null)
Cleanup: threshold → land closing r=2 (Fjord/Lagoon r=1) → land opening r_o (disc offsets dx²+dy² ≤ r²+r) → keep 4-component with the anchor seed (continent: centre core), reject if > 10 % land dropped → FillLakes → Measure. Row-major, symmetric discs → rotation-equivariant.
Checks: land in class range and BoundRadius ≤ class max; neck test (erode ⌊neckMin/2⌋, largest component ≥ 90 % of eroded tiles); compactness land ≥ 0.30·π·Bound²; max sea distance ≥ class min; coast edges/√land ≤ 8.
Failure: up to 3 parameter re-rolls on the same rng, then Round with the same T. IslandAttempts/MapAttempts loops stay.

## 4. Lakes
RiverCarver option `RoundLakes` (default false → MapGen/Four Isles byte-identical), `LakeCoastMin` (default 4).
Round lake: T = Next(LakeMin, LakeMax+1), r_L = √(T/π); centre candidate with Dist ≥ max(InteriorMinDist, ⌈r_L⌉+LakeCoastMin); outline r(θ) = r_L·(1 + a₂ sin(2θ+φ₂) + a₃ sin(3θ+φ₃)), a₂ ≤ .15, a₃ ≤ .10 (recurrence, unit-vector phases); key = d/r(θ) over window |p−c| ≤ r_L+3, sort (key, index), take tiles passing LakeTileOk until T. Accept only if 4-connected, every lake tile ≥ 2 lake neighbours, bbox aspect ≤ 1.7, perimeter ≤ 1.3·(2·⌈2√T⌉). Then head + river as today.
Per class (in `IslandPainter.CarveRivers`): Small LakeWeight 0; Medium .30, 12–20; Large .35, 18–30; Huge region .40, 25–45. LakeTileMinDist 3 stays.
Validator: `minLake = IsIslesMapId(m.Id) ? 12 : 1`; ValidateLake counts component size (Four Isles: see Decisions).

## 5. Map id, size, placement
Id `proc_isles_g3_<fair|rand>_<players>_<seed>_<min><max>`, e.g. `proc_isles_g3_fair_2_1234_sl`. Strict parse: exactly 2 lowercase letters from smlh, min ∈ {s,m,l}, max ∈ {m,l,h}, min ≤ max, nothing after. g2/old → false → FindMap null.
API: `IslesMapId(mode, players, seed, IslandSizeClass min = Small, max = Large)`, `TryParseIslesMapId(id, out mode, out players, out seed, out min, out max)`, `IslesMapName` suffix ", small–huge islands". Default `sl`. Prefix g3. Saves/protocol carry only the id → no bump.
Map size (square, even): max m 160 (2p) / 192 (3–4p); max l 176 / 208; max h 256 / 288; min = l adds 16.
Order: continent (max = h, §6) at map centre (fair exact; random ±6) → trader islet(s) reserved → start islands → rest via FindSpot (Gap 7). `Free()` uses a reserved list (continent disc + trader discs) instead of the fixed trader disc.
Start nominal with continent: sector diagonal at r = contBound + startBound + Gap + 4 (2p NW/SE).
Trader: no continent → centre diamond as today. With continent → fold copies on the bay axes at r = contBound + Gap + TraderRadius + 2 (fair Rot(k); random first free of 8 directions → one islet). Ids `trader_islet`, `trader_islet_2..`. FindSpawnStraight outward.

## 6. Huge continents and shared start
max = h → always one continent at the centre. StageLayout roll: shared start p = 0.5 (fair: all players share; 3p fair uses fold 4 with 4 regions, the 4th becomes a free shore like free_holm; random: k = 2 for 2p, Next(2, players+1) otherwise, the rest get Large start islands), else neutral Huge (Role Resource, fertilities grain + sugarcane p .3, name "Great Holm"). Shared continent: Role Start, id `mainland_1`, sharing StartPositions point HomeIslandId at it.
Shapes: fold 2 → Dumbbell 40, Twin bay 35 (ellipse R − |(p·u)/1.35, (p·v)/0.8| minus 2 bays at ±u), S-curve 25 (two lobes offset ±.3R·v). Fold 4 / k 3–4 → Clover 50 (4 lobes on diagonals, bays on axes), Pinwheel 30 (lobes offset tangentially), Fjord cross 20. Random k = 3 → Trefoil.
Fair symmetry: even sketch size S, sketch centre (S−1)/2 ↔ map centre (W−1)/2, rotation (x,y)→(S−1−y,x); primitives symmetric; noise symmetrised: sample at all fold images, SORT the samples, then sum (bit exact); equivariant cleanup; keep component holding the centre core disc .3R.
Regions: fair = fundamental domains (fold 4 quadrant x<S/2,y<S/2; fold 2 half x<S/2); random = Voronoi of harbour points (strictly nearest). `RegionFrame { Domain bool[], Centre, Radius, H (outward lobe dir), HarbourPoint }`.
Features per region; fair paints region 0, copies by rotation (iron markers too). `AddRidge(s, dist, iron, rng, frame)`: ridge centre uniform among tiles seaDist ≥ 5, (p−frame.Centre)·H ≤ 0, ≥ 12 from HarbourPoint, ≥ 3 from domain edge (single islands: frame = whole island). PaintForest restricted to domain (fair: noise at region-0 preimage). RiverCarver `Domain` option: sea distance on full mask; outside domain or within 2 of its edge Forbidden; Usable/share stats count domain land; shared regions ThroughWeight 0, MaxRivers 1 (4 regions) or 2 (2 regions).
Region guarantees `IslesGuarantees.Check(s, Region, frame)`: land ≥ 1100, inland forest ≥ 150, harbour core ≥ 700, iron faces ≥ 3, quarry ≥ 1. Fair checks region 0; random all.
Spacing: harbour points pairwise ≥ 48; ship spawns ≥ 30. Spawns FindSpawn(frame.HarbourPoint, H); fair rotates base spawn.
AI (MediumAi): (a) BestFoundingSite colony:false skips origins nearer to another start's ShipSpawn on the same home island; (b) RankIslands no foreign-settlement penalty on own home island; (c) TraderId() = nearest trader dock to home settlement/ship, tie-break id. Humans not restricted.
ContentValidator: shared home ids allowed; min lake 12 for g3. Spawn spacing checked in tests.

## 7. Performance, tests
Budget Release: any map typical < 40 ms, worst < 150 ms; huge < 60 ms typical. Stages: StageClass = 6, StageContinent = 7; region slots 56–63.
Tests: IslandShapesTests (archetype × class × 20 seeds: land range, one component, Opening(mask) == mask, neck, compactness, determinism; fold 2/4 continents exactly symmetric; ASCII dump helper). RiverCarverTests RoundLakes (size, connectivity, ≥ 2 neighbours, aspect, perimeter; defaults unchanged). Id round trip of 8 combos; rejects _ss _hh _hs _lm _SL, missing suffix, _slx, g2. Golden hashes: fair_2_1_sl, fair_4_42_lh, rand_3_999999_mh + one shared seed. Sweep 8 combos × 2 modes × 3 player counts × 7 seeds = 336 maps (validator, class ranges, start promises per region, spacing, lakes on ≥ 20 % of Medium+ maps, debug max < 2 s). Shared start seeds (fair 2p/4p, random 3p): guarantees, symmetry incl. rivers/spawns, spacing. AI gate: GeneratedMapAiTests + fair_2 and rand_4 `_sh` shared + a `_mm` seed; distinct-home assertion → "distinct island or settlements ≥ 40 apart". Benchmark `--mapgen --classes`.

## Risks
- Elongated shapes waste map space (bounding disc) – compactness + class caps; mask-based Free later.
- Medium start promises economically untested → AI gate `_mm`.
- Several trader islets → separate stocks; check client trade UIs (WP-3).
- Fair+h not generatable between WP-1b and WP-2 → gate the id or land together.
- Symmetrised noise must sort before summing.
