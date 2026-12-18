# Island shapes, size classes and real lakes (DD-018)

Status: active
Created: 2026-12-18 · Updated: 2026-12-18
Next step: WP-1b (task-worker): wire shapes into the generator, g3 id, round lakes.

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

### WP-1b Wire into the generator: g3 id, classes, round lakes [ ]
Depends on: WP-1a
Agent: task-worker
Design: §4 (RoundLakes, per-class lakes, validator min lake 12 for proc_isles), §5 (id incl. shared flag, map sizes, placement, reserved list), MaxRiversFor Huge tier
Files: World/ProceduralIsles.cs, World/ProceduralMaps.cs docs, World/RiverCarver.cs, World/IslandPainter.cs, Content/ContentValidator.cs, tools/Benchmark (mapgen classes), tests (ProceduralIslesTests, RiverCarverTests, MapTests)
Check: dotnet test; benchmark --mapgen sweep over combos; dumps
Max = h: neutral centre continent from a single-region Huge shape; fair+h and shared ids may stay unsupported (TryCreate → null) until WP-2.

### WP-2 Continents and shared start [ ]
Depends on: WP-1b
Agent: task-worker
Design: §6, §7 tests; per-sector trader islets; MediumAi fixes (a–c)
Files: World/ProceduralIsles.cs, World/IslandShapes.cs, World/IslandPainter.cs, World/RiverCarver.cs (Domain option), Ai/MediumAi.cs, tests (shared seeds, symmetry, GeneratedMapAiTests)
Check: dotnet test incl. AI gate on shared maps (`_shj` fair 2p, rand 4p) and `_mm`; benchmark

### WP-3 Four Isles with a real lake [ ]
Depends on: WP-1b (RoundLakes)
Agent: task-worker
Files: tools/MapGen/Program.cs (RoundLakes, lake 18–30 on the west start island and its mirror), Content/Maps/archipelago_01.json, ContentValidator (min lake 12 then for all maps), tests and scenario coordinates that break (Scenarios/ScenarioCatalog, tests with fixed coordinates), client Quick Play/scenario coordinates if any
Check: dotnet test; Godot --smoke-test and chains --scenario-test (WP-4 runs them too)

### WP-4 Client: lobby [ ]
Depends on: WP-2, WP-3
Agent: task-worker
Files: client/scripts/Menu/MatchSetupScreen.cs (Smallest island s/m/l, Largest island m/l/h, min ≤ max, "Shared start" toggle visible only when max = Huge; preview), Core/LaunchOptions.cs, GameText.MapName, trade UIs with several traders if needed
Check: client build, Godot headless build, --smoke-test, chains --scenario-test (no screenshots for this task)

## Decisions

- 2026-12-18: DD-018 recorded (user: size classes in lobby; huge islands shared start + neutral; lakes by island size 12–20/18–30/25–45; all shape types + more).
- 2026-12-18 (user): lobby min s/m/l, max m/l/h, default sl; max = m → Medium start islands with scaled promises (design §1).
- 2026-12-18 (user): max = h → always a centre continent; shared start is a LOBBY TOGGLE in the id, not a seed roll. Id: `proc_isles_g3_<fair|rand>_<players>_<seed>_<min><max>[j]`, `j` (joint start) only valid with max = h. Random + j: all players share (k = players); fair + j: all players share (3p fair: fold 4, 4th region free shore).
- 2026-12-18 (user): fair shared continent gets one trader islet per sector; huge-island rivers 1–2 per region, no Through rivers in player regions.
- 2026-12-18 (user): no screenshots needed for this task (earlier request was a mistake; not a general rule).
- 2026-12-18 (user): Four Isles is REGENERATED with a real lake (not exempted); min lake 12 applies to all maps after WP-3.

## Open questions

- None yet.
