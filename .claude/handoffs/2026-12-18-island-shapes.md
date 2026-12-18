# Island shapes, size classes and real lakes (DD-018)

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none – done. Follow-ups: lobby layout not visually reviewed; 4p shared continent bays only moderately deep; small peninsula islands look blob-like.

## Goal

User (DD-018): the map generator should build more interesting, Anno-1602-inspired island shapes (bay/horseshoe,
peninsulas/headlands, double island/dumbbell, crescent/elongated, plus other cool playable types), still playable
(no wild fringes, headlands and land bridges wide enough to build on). Island size classes Small, Medium, Large,
Huge; the lobby chooses the smallest and the largest allowed class (part of the map id). A Huge island fits up
to 4 players building side by side without trouble. If Huge is allowed, several players may start on the same huge
island (harbours far apart, fair distances), and there are also neutral huge islands. Lakes get a minimum size
and a round organic shape, size grows with the island: Medium 12–20, Large 18–30, Huge 25–45 tiles; Small islands
have no lakes.

Anno 1602 reference (research, search results thin; from knowledge of the game files): islands are hand-made
templates in 5 size classes (lit/mit/med/big/lar), north/south climate variants; coastlines with deep bays,
headlands and cliffs, big islands with central mountains, harbour coast only in some bays.

## Acceptance criteria

- [ ] Size classes Small/Medium/Large/Huge with land ranges (design WP-0); Huge ≥ 4 × start-island building land
- [ ] Shape archetypes: round (today), bay/horseshoe, peninsulas, dumbbell, crescent, + ≥ 1 more (e.g. atoll-like lagoon bay, star/three-lobed); all deterministic (SimRandom, no trig at runtime except existing Sqrt pattern), all pass a playability check (min building-land width, no 1–2 tile necks/fringes, compactness bound)
- [ ] Lakes: Medium 12–20, Large 18–30, Huge 25–45 tiles, round organic (no bars/tails), never on Small islands; validator rejects lakes < 12 tiles on generated maps (check Four Isles: lake there is 9 → regenerate or exempt, decide in WP-0)
- [ ] Map id g3 encodes min/max class: `proc_isles_g3_<fair|rand>_<players>_<seed>_<min><max>` (letters s/m/l/h), strict parse, g2 ids resolve to null; default min Small max Large
- [ ] Map size scales with allowed classes (huge islands need room), placement and navigation still valid
- [ ] Shared start: when Huge allowed, a seeded chance that 2–4 players start on one huge island; fair mode keeps exact rotation symmetry (shape symmetric under the fold); each player's harbour region keeps today's guarantees (forest, iron ≥ 3 faces, quarry face, harbour land ≥ 700) and the regions are far apart; AI builds on a shared island
- [ ] Neutral huge islands possible when Huge allowed
- [ ] Lobby: two option buttons "Smallest island" / "Largest island" (min ≤ max enforced), preview updates; multiplayer config carries the id unchanged
- [ ] Tests: per archetype shape + playability, size class ranges, lake sizes, id parse/roundtrip, sweep (≥ 300 maps over class combos validate), shared start guarantees, AI gate; golden hashes updated; dotnet test green, client build, Godot smoke + chains scenario test

## Constraints

- Determinism: SimRandom streams only, integer grids, row-major scans; no Math.Sin/Cos at runtime (use recurrence like IslandPainter.Shape). Simulation Godot-free.
- Generator version bump g2 → g3; map is regenerated from the id (terrain not serialized) — check save/protocol: id string only, no bump expected.
- Generation time: keep < ~150 ms per map for the lobby preview (huge maps), check with `dotnet run -c Release --project tools/Benchmark -- --mapgen`.
- Keep RiverCarver defaults for MapGen (Four Isles) unless WP-0 decides to regenerate archipelago_01.

## Context pointers

- src/IslandEconomyRTS.Simulation/World/IslandPainter.cs – `Shape` (harmonics + value noise, KeepCentreComponent, FillLakes), SeaDistance, AddRidge, PaintForest, CarveRivers
- src/IslandEconomyRTS.Simulation/World/ProceduralIsles.cs – ids (g2), IslesGenerator: map size 176/208, Params(kind) radii, PlaceIsland/FindSpot/Free, fold rotation, BuildInstances (start islands one per player), trader islet in centre, IslesGuarantees (start island promises)
- src/IslandEconomyRTS.Simulation/World/RiverCarver.cs – LakeRiver (LakeMinSize/MaxSize 3–9, growth by corner weight), options
- src/IslandEconomyRTS.Simulation/Content/ContentValidator.cs – river/lake map checks
- tools/MapGen/Program.cs – Four Isles (archipelago_01) generation, LakeMinSize 6
- tools/Benchmark – `--mapgen` sweep
- tests/IslandEconomyRTS.Tests/World/ProceduralIslesTests.cs (golden hashes, sweeps), RiverCarverTests.cs, MapTests.cs
- Shared islands: territory is per tile (PlacementCheck ForeignTerritory), GDD §4.4; MediumAi.cs:203 homeIsland from StartPositions; MatchFactory start settlement
- client/scripts/Menu/MatchSetupScreen.cs (Generated modes, MapId, preview), Core/LaunchOptions.cs (id comment), GameText.MapName
- Previous handoffs: 2026-12-17-rivers.md (+ -design.md), 2026-12-18-river-sources.md

## Work packages

Design: .claude/handoffs/2026-12-18-island-shapes-design.md (read the sections named per WP). Where the user's answers
(Decisions below) differ from the design, the Decisions win.

### WP-0 Design [x]
Agent: Plan
Result: design file written (§0–§7). User answered the open questions (see Decisions).

### WP-1a Shapes: IslandShapes.cs, size classes, playability [x]
Agent: task-worker
Design: §1 (classes, IslandSizeClass, StartPromise records), §2, §3; IslandSketch anchor/HarbourPoint/SizeClass/Archetype; AddRidge with a region frame (single region = whole island)
Files: World/IslandShapes.cs (new), World/IslandPainter.cs, World/ProceduralIsles.cs only for IslesGuarantees promise records (no wiring yet), tests/World/IslandShapesTests.cs (new)
Check: dotnet test (existing map outputs and golden hashes unchanged – shapes not wired yet); ASCII dumps of every archetype × class in scratchpad
Not in scope: map id, map sizes, lakes, continents.
Result: New `IslandShapes` (IslandSizeClass public enum, IslandArchetype, SizeClassSpec, RegionFrame, `Generate(arch, class, rng, opening?, landRange?)` with 3 re-rolls → Round fallback, `Pick`/`Allowed` weights, `Clean`/`Opening`, `PickAnchor`, `SetHarbour`, `Ascii`) + `Playability.Check`. IslandSketch: AnchorX/Y, HarbourPoint (Harbour falls back to legacy formula), SizeClass, Archetype, Regions; `Measure` internal; `AddRidge(..., RegionFrame)` overload (legacy overload untouched). IslesGuarantees: `StartPromise` Large/Medium/Region + `Check(s, promise, region?)`; `Check(s)` = Large.
Deviations from design (tuned on dumps): Huge MaxBound 52 → 62 (even Round at 7000 land exceeds 52); R capped by MaxBound/(extent+.12) and the rescale also shrinks on bound overshoot; Peninsulas core .62 (Huge .72), λ .92–1.02, w .17–.21, knob 1.3w, headlands/fjords start 60° off the opening (harbour looks into a bay, never down a fjord); Crescent cut Disc(.5u,.72) (thicker horns); Huge Trefoil 4 separate lobes (.40 at .62); Huge Lagoon .36R, fjord radius Huge 3.5–5, multi-fjord inner end .3–.45R; cuts get their own small noise; feature probes (bay/lagoon/fjord water, lobe/tip land) reject degenerated archetypes.
Verify: `dotnet test IslandEconomyRTS.slnx` → 535 passed (golden hashes unchanged). IslandShapesTests: 30 combos × 20 seeds playable, ≥ 18/20 own archetype (actual 19–20), Opening idempotent, 1 component, deterministic. Release: ≤ 5 ms Large, ≤ 14 ms Huge per island.
Dumps: scratchpad/shapes/*.txt (+ sheet_*.png); regenerate with ISLAND_SHAPES_DUMP=<dir> on test `Dump_every_archetype_and_class`.
Leftovers: Small Peninsulas look blobby (opening r 2 vs small R); Huge Peninsulas/Trefoil near land min are compact-ish (bound cap); fjord channels 5–7 wide – check ship navigation in WP-1b.

### WP-1b Wire into the generator: g3 id, classes, round lakes [x]
Depends on: WP-1a
Agent: task-worker
Design: §4 (RoundLakes, per-class lakes, validator min lake 12 for proc_isles), §5 (id incl. shared flag, map sizes, placement, reserved list), MaxRiversFor Huge tier
Files: World/ProceduralIsles.cs, World/ProceduralMaps.cs docs, World/RiverCarver.cs, World/IslandPainter.cs, Content/ContentValidator.cs, tools/Benchmark (mapgen classes), tests (ProceduralIslesTests, RiverCarverTests, MapTests)
Check: dotnet test; benchmark --mapgen sweep over combos; dumps
Max = h: neutral centre continent from a single-region Huge shape; fair+h and shared ids may stay unsupported (TryCreate → null) until WP-2.
Result: g3 id `..._<min><max>[j]` (IslesMapId/IslesMapName with min/max/shared defaults sl, IsValidIslesClasses, 7-out TryParse + 3-out overload); fair+h and `j` parse but TryCreate → null. Generator: islands from IslandShapes (class per base via StageClass, start Large/Medium promise, islets 150–260 dropped if min > s, opening = H), SetHarbour/AddRidge(frame)/PickAnchor after rivers, anchors + spawns from the sketch anchor/HarbourPoint, random+h neutral `great_holm` continent at centre ±6 (trader islet beside it on a random axis, starts on diagonals), `_reserved` list in Free, FindSpot lattice-scan fallback + AnySpot pre-check (shapes are the cost). RiverCarver `RoundLakes`/`LakeCoastMin` (default off, grown ponds byte-identical), MaxRiversFor ≥ 3000 → 5; per-class lakes in CarveRivers (LakesFor); validator min lake 12 for proc_isles ids.
Deviation: map sizes beyond design (without Small islands gaps can't be filled): sm 160/192, sl 176/208, sh 256/288, mm 176/208, ml 192/224, mh 272/304, ll 208/272, lh 288/320 (2p / 3–4p); late island attempts use the lower third of the class range.
Files: World/ProceduralIsles.cs, ProceduralMaps.cs (docs), RiverCarver.cs, IslandPainter.cs, Content/ContentValidator.cs, tools/Benchmark/MapGenTiming.cs (`--classes`, failure reason via reflection), client Core/GameText.cs (7-out parse for the name), tests ProceduralIslesTests/RiverCarverTests/MapTests.
Verify: dotnet test 571 passed (golden hashes new: fair_2_1_sl, fair_4_42_ll, rand_3_999999_mh; class sweep 273 maps; GeneratedMapAiTests green on new maps); client build 0 errors; `--mapgen --classes --count 10` 390 maps all validate, median 46 ms, p95 114 ms, max 209 ms (ll rand 4p median 151 ms, lh rand 4p 137 ms over the 150 ms budget).
Leftovers: ll/lh random 4p slow (IslandShapes.Generate ~3 ms/Large island × retries; optimise there in WP-2); LaunchOptions.cs comment still shows g2 id (WP-4); dumps scratchpad/maps3/*.txt.

### WP-2 Continents and shared start [x]
Depends on: WP-1b
Agent: task-worker
Design: §6, §7 tests; per-sector trader islets; MediumAi fixes (a–c)
Files: World/ProceduralIsles.cs, World/IslandShapes.cs, World/IslandPainter.cs, World/RiverCarver.cs (Domain option), Ai/MediumAi.cs, tests (shared seeds, symmetry, GeneratedMapAiTests)
Also: bring generation back under budget (WP-1b: lL/lh random 4p median ~150 ms, max 209 ms; target typical < 40–60 ms, worst < 150 ms) – optimise IslandShapes.Generate (retries, field eval, morph ops) without changing outputs if possible (else update golden hashes); remove the reflection hack in tools/Benchmark/MapGenTiming.cs (use InternalsVisibleTo or a public diagnostics hook).
Check: dotnet test incl. AI gate on shared maps (`_shj` fair 2p, rand 4p) and `_mm`; benchmark
Result: fair+h and `j` ids generate (TryCreate guard gone). `IslandShapes.Continent(lobes, fold)`: lobed continents (Clover/Pinwheel 4, Trefoil 3, Dumbbell/TwinBay/SCurve 2) on an even grid, fair = sorted orbit-sum symmetrisation + symmetric cleanup (exactly symmetric), regions = quadrants/halves (fair) or angular lobe sectors (random), `RegionFrame` per region, `RotIndex`. Generator: fair continents (neutral `great_holm` or shared) decorate region 0 and copy by rotation; random+j decorates each region (slots 56+); shared = `mainland_1` "Mainland" Role Start, all players start on it (fair 3p: 4th region free shore); Region promise per region, harbours ≥ 48, spawns ≥ 30 (all maps); fair+h one trader islet per sector (`trader_islet`, `trader_islet_2..`); random non-j continent path unchanged. Region rivers 1–2, Through 0 (`RiverCarver.Domain`: region only, 2 off its border, region-only harbour/cut-off stats); ridges 2 tiles inside the domain; `PaintForest/CarveRivers(frame)` overloads. Land: shared 3–4 regions 5200–7000, 2 regions 4400–6400.
MediumAi: (a) shared home island: site ≤ 3/4 of the distance to any rival start spawn, distance weight 1.0; (b) no foreign penalty on own home island; (c) TraderId = nearest dock to home post/ship/spawn.
Perf (outputs unchanged): field bbox + perturbation early-out, prefix-sum erode/dilate, cleanup on a land window. Output change: optional free-placed islands give up after a lattice FindSpot miss (jump to small-class attempts once). Benchmark: reflection hack replaced by public `ProceduralMaps.IslesFailure(id)`; `--classes` covers j.
Files: World/IslandShapes.cs, IslandPainter.cs, RiverCarver.cs, ProceduralIsles.cs, Ai/MediumAi.cs, tools/Benchmark/MapGenTiming.cs, tests ProceduralIslesTests (sweep 462 maps incl. fair+h/j, symmetry, random shared, region tests, golden +3: fair_4_42_lh, fair_2_5_shj, rand_4_7_lhj; old 3 unchanged), GeneratedMapAiTests (fair_2_11_shj 2 AIs, rand_4_222_lhj 4 AIs, fair_2_3333_mm; homes distinct island or ≥ 40 apart).
Verify: dotnet test 590 passed; client build 0 errors; `--mapgen --classes --count 10` 660 maps all validate, median 33 ms, p95 70 ms, max 109 ms (ll rand 4p 150 → 55 ms median).
Leftovers: test checks shared per-player land/forest/region on a spawn-Voronoi split with 15 % slack (exact promises enforced in the generator); clover bays are moderate; several traders → client trade UIs (WP-4); dumps scratchpad/maps4/*.txt.

### WP-3 Four Isles with a real lake [x]
Depends on: WP-1b (RoundLakes)
Agent: task-worker
Files: tools/MapGen/Program.cs (RoundLakes, lake 18–30 on the west start island and its mirror), Content/Maps/archipelago_01.json, ContentValidator (min lake 12 then for all maps), tests and scenario coordinates that break (Scenarios/ScenarioCatalog, tests with fixed coordinates), client Quick Play/scenario coordinates if any
Check: dotnet test; Godot --smoke-test and chains --scenario-test (WP-4 runs them too)
Result: MapGen: west isle only `RoundLakes`, LakeMin/Max 18/30 (other islands keep grown-pond defaults 6/9). Same stream/attempt 0, so the mountain river (18) and all other islands are unchanged; only the lake river changed: lake 9 → 21 tiles at x 26–31, y 45–49 (river 13 → 11 tiles), mirrored on east isle. Diff: 56 tiles (28 per start island), spawns/trader/anchors/iron identical. Re-run byte-identical.
ContentValidator: `MinGeneratedLake` → `MinLake = 12`, applied to every map (proc_isles exemption removed).
Tests: MapTests `FourIsles_StartIslandsHaveOneRoundLakeOfLargeClassSize` (18–30, one component, ≥ 2 lake neighbours) and `Validator_RejectsLakesBelowTwelveTilesOnEveryMap` (Four Isles lake shrunk to 9 → rejected) replace the generated-ids-only test; LakeTerrainTests lake size 3–9 → 18–30. No scenario/client coordinates needed changing.
Verify: dotnet test 591 passed; client build 0 errors; Godot (tools/godot/Godot_v4.8-stable_mono_win64 console exe) headless build ok, --smoke-test PASSED, chains --scenario-test PASSED.
Leftovers: old Four Isles saves regenerate the new terrain (accepted by user).

### WP-4 Client: lobby [x]
Depends on: WP-2, WP-3
Agent: task-worker
Files: client/scripts/Menu/MatchSetupScreen.cs (Smallest island s/m/l, Largest island m/l/h, min ≤ max, "Shared start" toggle visible only when max = Huge; preview), Core/LaunchOptions.cs, GameText.MapName, trade UIs with several traders if needed
Check: client build, Godot headless build, --smoke-test, chains --scenario-test (no screenshots for this task)
Result: Lobby row "Island sizes" (generated maps only): Smallest Small/Medium/Large, Largest Medium/Large/Huge (default Small–Large), changing one moves the other to keep min ≤ max; "Shared start" checkbox visible/enabled only for Huge (unchecked when leaving Huge). All feed `IslesMapId(mode, players, seed, min, max, shared)`; preview/validation refresh via Validate. Map info: size range, shared start, trader count (> 1).
Traders: client already iterates all traders (renderer, minimap, selection, route editor); only names were ambiguous → `GameText.TraderName` appends the trader island name ("Free Harbour 2") when > 1 trader, used by HarbourName (route editor, ship/cargo panels) and TraderWindow title. Multiplayer/protocol: id passed as string, nothing parses it (only GameText.MapName, already g3).
LaunchOptions comment: g3 examples (`_sl`, `_shj`); `--map` validates via Content.FindMap (no change needed).
Files: client/scripts/Menu/MatchSetupScreen.cs, Core/GameText.cs, Core/LaunchOptions.cs, UI/Panels/TraderWindow.cs.
Verify: client build 0 errors; dotnet test 591 passed; Godot headless build ok (icon.svg.import/MainMenu.cs reverted); --smoke-test PASSED; chains --scenario-test PASSED; --smoke-test --map proc_isles_g3_fair_2_1234_shj PASSED and --map proc_isles_g3_fair_4_42_lh PASSED.
Leftovers: lobby UI not checked visually (no screenshots by request).

## Decisions

- 2026-12-18: DD-018 recorded (user: size classes in lobby; huge islands shared start + neutral; lakes by island size 12–20/18–30/25–45; all shape types + more).
- 2026-12-18 (user): lobby min s/m/l, max m/l/h, default sl; max = m → Medium start islands with scaled promises (design §1).
- 2026-12-18 (user): max = h → always a centre continent; shared start is a LOBBY TOGGLE in the id, not a seed roll. Id: `proc_isles_g3_<fair|rand>_<players>_<seed>_<min><max>[j]`, `j` (joint start) only valid with max = h. Random + j: all players share (k = players); fair + j: all players share (3p fair: fold 4, 4th region free shore).
- 2026-12-18 (user): fair shared continent gets one trader islet per sector; huge-island rivers 1–2 per region, no Through rivers in player regions.
- 2026-12-18 (technical, WP-1b): map sizes 2p/3–4p: sm 160/192, sl 176/208, sh 256/288, mm 176/208, ml 192/224, mh 272/304, ll 208/272, lh 288/320 (design sizes too small without Small islands).
- 2026-12-18 (user): no screenshots needed for this task (earlier request was a mistake; not a general rule).
- 2026-12-18 (user): Four Isles is REGENERATED with a real lake (not exempted); min lake 12 applies to all maps after WP-3.

## Open questions

- None yet.
