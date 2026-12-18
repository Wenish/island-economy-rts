# Island shapes, size classes and real lakes (DD-018)

Status: active
Created: 2026-12-18 · Updated: 2026-12-18
Next step: WP-0 design (Plan agent) → write design into 2026-12-18-island-shapes-design.md.

## Goal

User (DD-018): the map generator should build more interesting, Anno-1602-inspired island shapes (bay/horseshoe,
peninsulas/headlands, double island/dumbbell, crescent/elongated, plus other cool playable types), still playable
(no wild fringes, headlands and land bridges wide enough to build on). Island size classes Small, Medium, Large,
Huge; the lobby chooses the smallest and the largest allowed class (part of the map id). A Huge island fits up
to 4 players building side by side without trouble. If Huge is allowed, several players may start on the same huge
island (harbours far apart, fair distances), and there are also neutral huge islands. Lakes get a minimum size
and a round organic shape, size grows with the island: Medium 12–20, Large 18–30, Huge 25–45 tiles; Small islands
have no lakes. User wants screenshots at the end.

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
- [ ] Tests: per archetype shape + playability, size class ranges, lake sizes, id parse/roundtrip, sweep (≥ 300 maps over class combos validate), shared start guarantees, AI gate; golden hashes updated; dotnet test green, client build, Godot smoke + chains scenario test; screenshots of shapes, a huge shared island and a lake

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

### WP-0 Design [ ]
Agent: Plan
Files: .claude/handoffs/2026-12-18-island-shapes-design.md (written by orchestrator from the plan)
Check: design covers classes, archetype algorithms, playability check, lakes, symmetric shared-start continent, map sizing, id format, start guarantees per player region, AI impact, test plan

### WP-1 Simulation: size classes, shape archetypes, lakes [ ]
Depends on: WP-0
Agent: task-worker
Files: World/IslandPainter.cs (+ new World/IslandShapes.cs if useful), World/RiverCarver.cs (lake growth/rounding), World/ProceduralIsles.cs (classes, map size, id g3), Content/ContentValidator.cs, tests
Check: dotnet test; benchmark --mapgen sweep; ASCII dumps of each archetype in scratchpad

### WP-2 Simulation: huge islands and shared start [ ]
Depends on: WP-1
Agent: task-worker
Files: World/ProceduralIsles.cs, IslesGuarantees, Ai (only if the AI fails on shared islands), MatchFactory if needed, tests
Check: dotnet test incl. AI gate on shared-start maps; sweep

### WP-3 Client: lobby settings, screenshots [ ]
Depends on: WP-1 (id API), WP-2
Agent: task-worker
Files: client/scripts/Menu/MatchSetupScreen.cs, Core/LaunchOptions.cs, GameText if needed
Check: client build, Godot headless build, --smoke-test, chains --scenario-test, windowed screenshots

## Decisions

- 2026-12-18: DD-018 recorded (user: size classes in lobby; huge islands shared start + neutral; lakes by island size 12–20/18–30/25–45; all shape types + more).

## Open questions

- None yet.
