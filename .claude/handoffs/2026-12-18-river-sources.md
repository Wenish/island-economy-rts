# River sources: mountain, lake or coast-to-coast (DD-017)

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none – done. Visual follow-ups: small spring waterfall, blocky lake outline.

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

### WP-1 Simulation: Lake terrain, source kinds, validator, maps [x]
Agent: task-worker
Files: World/TerrainType.cs, World/RiverCarver.cs, Content/ContentValidator.cs, World/ProceduralIsles.cs/ProceduralMaps.cs, tools/MapGen/Program.cs, Content/Maps/archipelago_01.json, tests
Check: dotnet test; benchmark --mapgen validates all; ASCII dumps reviewed
Result:
- Sim: `TerrainType.Lake=7` (legend `l`/"lake", `TerrainInfo.IsLake`): land, not water/buildable, so not walkable or coastal; road/bridge/quay give UnbuildableTerrain. RiverCarver: `RiverKind {Mountain, Lake, Through}`, `Carve` returns `CarvedRiver(Kind, Path, Lake)`. Kind pick by weight 0.5/0.3/0.2; a kind that fails SourceTries times is dropped (fallback). `Options.Kinds` forces kinds (MapGen). Mountain: head 4-adjacent to plain rock. Lake: 3–9 tiles grown with corner weight n², no straight bar, outline ≤ minimal+2 (no tails), sea dist ≥ 3; only the head touches it and the river leaves it straight. Through: two walks from an interior tile on 45° cone coast-distance fields (+u/−u, 16 integer directions). All walks end only at a target coast tile (no river along a shore) and get a straight-run malus after 4 steps (fewer ruler-straight rivers).
- Through rule (documented on RiverCarveOptions): harbour side keeps ≥ 50 % of the building land and ≥ 3 iron faces, the far side ≥ max(60, 15 %). Other kinds unchanged (55 %).
- ContentValidator: every river end (≤ 1 river neighbour) touches water, non-iron rock or a lake; every lake component touches a river; lakes not on the border or next to iron. Generator g1 → g2 (prefix, docs, client LaunchOptions comment; g1 ids now resolve to null). Beach pass skips lakes. Golden hashes updated.
- MapGen: forced kinds west [Mountain, Lake] (east is the mirror), timber [Through], sugar free (rolled Through). Showcase LakeMinSize 6, stream retry loop for forced kinds, west harbour disc r 12 (Quick Play Trading Post area stays river-free). archipelago_01 regenerated, re-run byte-identical: west mountain river 18, lake river 13 + lake 9 at (27–30,45–47), sugar through 26, timber through 41.
- Tests: RiverCarverTests (source rule per kind, forced kinds ×3, through split sides, weights/fallback); MapTests (lake on west isle; validator: dead end, lone lake, lake at iron); ProceduralIslesTests (g2 ids, g1 → unknown, sweep ≥ 30/300 maps with a lake and with a through river); new Construction/LakeTerrainTests.cs. RiverFixture adds a spring rock at (47,30) at its west river head.
- Verify: dotnet test 469/469; client build 0 errors; benchmark --mapgen --count 50: all validate (median 9–28 ms). ASCII dumps in scratchpad/maps2/: archipelago_01.txt, proc_isles_g2_fair_2_1.txt, proc_isles_g2_rand_3_1.txt, dump/.
- Leftovers: the client renders Lake through default switch arms (deep seabed colour, black on the minimap) until WP-2. GDD §3.4/§3.6 text not updated (not in the WP files). fair_2_1 has no lake by chance (rand_3_1 has two: 3 and 7 tiles).

### WP-2 Client: lakes, spring look, screenshots [x]
Depends on: WP-1
Agent: task-worker
Files: client/scripts/World/*, UI/Minimap.cs, Core/Palette.cs, GameText if needed
Check: client build, Godot headless build, --smoke-test, chains --scenario-test, windowed screenshots
Result:
- Lakes: TerrainBuilder renders Lake tiles with the river 3x3 channel mesh. RiverOpen counts lake as open, and TerrainHeights sinks corners shared by 4 wet tiles (river/lake) to RiverBed, so lake + outflow form one water body. Corners with 3 wet tiles drop to 0.04 (rounded inner bends and lake notches). Banks are muddy sand. Minimap uses Palette.LakeMinimap. TraderRenderer skips lakes. BuildTool hint shows "Lake" instead of "Rocky ground" (GameText.TileStatus takes optional terrain). Nature/Territory renderers needed no change (they only use Rock/Forest).
- Springs: TerrainHeights.SpringSide picks the rock side of a river head (≤1 open side, rock opposite preferred). RiverTile opens that edge, TerrainBuilder.SpringFace closes the gap to the rock edge with a wet rock face, a foam waterfall strip and a foam pool. Palette SpringRock/SpringFoam.
- Dev arg `--camera=x,y[,zoom][;...]` with `--screenshot=<dir>` (LaunchOptions, MainMenu starts Quick Play, Game/CameraShots.cs saves cam_x_y.png per spot and quits).
- Files: client/scripts/World/{TerrainBuilder,TerrainHeights,TraderRenderer}.cs, UI/Minimap.cs, Core/{Palette,GameText,LaunchOptions}.cs, Build/BuildTool.cs, Game/{GameRoot,CameraShots}.cs, Menu/MainMenu.cs.
- Verify: client build 0 errors, Godot headless build ok, --smoke-test PASSED, chains --scenario-test PASSED, dotnet test 469/469. Editor-build rewrite of icon.svg.import/MainMenu.cs whitespace reverted.
- Screenshots (scratchpad/shots2/): cam_29_37.png (spring close-up), cam_26_36.png (west mountain river), cam_29_46.png (lake + outflow to the sea), cam_30_125.png + cam_36_122.png (timber coast-to-coast).
- Leftovers: the waterfall is small because rock edge corners are low (~0.25). The lake outline is blocky because it follows the tile grid.

## Decisions

- 2026-12-18: DD-017 recorded (user: mountain, lake or coast-to-coast; never from nothing). Lake rules are technical defaults.

## Open questions

- None yet.
