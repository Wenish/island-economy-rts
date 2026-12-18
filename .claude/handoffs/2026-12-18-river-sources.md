# River sources: mountain, lake or coast-to-coast (DD-017)

Status: active
Created: 2026-12-18 · Updated: 2026-12-18
Next step: WP-1 simulation (Lake terrain, carver source kinds, validator rule, regenerate maps).

## Goal

User: rivers currently start "in nothing" in the island interior. Every river must have a visible origin:
(a) it springs at the foot of a mountain and flows to the sea, (b) it flows out of a small lake on the island
into the sea, or (c) it cuts through the whole island from coast to coast. A river must never begin or end in
the middle of the island. Technical defaults (DD-017): Lake = own terrain, not buildable, not walkable, no
bridge, no economic use; river counts per size class from DD-016 still apply. User wants screenshots at the end.

## Acceptance criteria

- [ ] `TerrainType.Lake` (append, legend char `l`, JSON "lake"): land for island flood fill, not water/navigable, not buildable, not walkable, bridges rejected (BridgeNeedsRiver or Unbuildable), not coastal water, no fish
- [ ] RiverCarver produces only three source kinds: Mountain (head 4-adjacent to non-iron rock), Lake (small lake 3–9 tiles, compact, head 4-adjacent to the lake), Through (both ends at the sea). Each kind chosen by seeded rng among feasible kinds (default weights: mountain 0.5, lake 0.3, through 0.2; fall back when not feasible)
- [ ] ContentValidator invariant: every river endpoint (river tile with ≤1 orthogonal river neighbour) is 4-adjacent to sea, non-iron rock or lake; every lake component touches a river; existing rules (1 wide outside lakes, not next to iron, touches sea, not on border) still hold
- [ ] Through rivers keep usability rules sensible (harbour component share relaxed only as needed, iron faces still reachable from the harbour side or via bridge – document the rule)
- [ ] archipelago_01 regenerated via MapGen (deterministic, start islands still exact point mirrors); content hash changes
- [ ] Generated maps: generator version bumped g1 → g2 (ids `proc_isles_g2_...`), golden hashes updated, sweep validator + AI gate green; lobby uses the API so no client id strings break (check client for hardcoded "g1")
- [ ] Client: lakes render as small sunken ponds (reuse river channel approach), minimap colour, river heads at mountains look like springs not dead ends (at least the channel opens towards the rock); screenshots of a mountain river, a lake river and a through river
- [ ] Tests: carver per source kind, validator rejections (river ending in nothing, lone lake), AI still builds; `dotnet test` green, client build, Godot smoke + chains scenario test

## Constraints

- Determinism: SimRandom only, no trig in runtime code, row-major iteration.
- Simulation Godot-free; content hash change expected; review save/protocol: terrain is not serialized (MapId only) so no bump expected unless something else changes.
- Previous work: .claude/handoffs/2026-12-17-rivers.md (DD-016) and its design file 2026-12-17-rivers-design.md.

## Context pointers

- src/IslandEconomyRTS.Simulation/World/RiverCarver.cs – current carver (sources: rock-adjacent weight 3, interior weight 1)
- src/IslandEconomyRTS.Simulation/World/TerrainType.cs, TileMap.cs, GridIndex.IsWalkableGround, PlacementCheck.RoadTileStatus
- src/IslandEconomyRTS.Simulation/Content/ContentValidator.cs – river map checks (WP-2b of DD-016)
- src/IslandEconomyRTS.Simulation/World/ProceduralIsles.cs, ProceduralMaps.cs – g1 ids, golden hashes in tests/World/ProceduralIslesTests.cs
- tools/MapGen/Program.cs – carving before the mirror; legend
- tests/World/RiverCarverTests.cs, MapTests.cs, RiverFixture.cs (patched map rivers must satisfy the new endpoint rule)
- client/scripts/World/TerrainHeights.cs, TerrainBuilder.cs (river 3x3 channel), UI/Minimap.cs, Menu/MatchSetupScreen.cs

## Work packages

### WP-1 Simulation: Lake terrain, source kinds, validator, maps [ ]
Agent: task-worker
Files: World/TerrainType.cs, World/RiverCarver.cs, Content/ContentValidator.cs, World/ProceduralIsles.cs/ProceduralMaps.cs, tools/MapGen/Program.cs, Content/Maps/archipelago_01.json, tests
Check: dotnet test; benchmark --mapgen validates all; ASCII dumps reviewed
Result:

### WP-2 Client: lakes, spring look, screenshots [ ]
Depends on: WP-1
Agent: task-worker
Files: client/scripts/World/*, UI/Minimap.cs, Core/Palette.cs, GameText if needed
Check: client build, Godot headless build, --smoke-test, chains --scenario-test, windowed screenshots
Result:

## Decisions

- 2026-12-18: DD-017 recorded (user: mountain, lake or coast-to-coast; never from nothing). Lake rules are technical defaults.

## Open questions

- None yet.
