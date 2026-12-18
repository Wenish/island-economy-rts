# Anno 1602 island sizes, 1–10 players, world size by island count (DD-019)

Status: active
Created: 2026-12-18 · Updated: 2026-12-18
Next step: WP-0 design (Plan agent) → 2026-12-18-world-size-design.md.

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

### WP-0 Design [ ]
Agent: Plan
Check: covers classes/promises, id g4, island-count → map size, distribution of huge islands and shared start, fair 5–10, placement algorithm at scale, perf of sim/client on big maps (measure or estimate with file refs), player-count limits across sim/net/client, test plan, WP split

## Open questions

- None yet.
