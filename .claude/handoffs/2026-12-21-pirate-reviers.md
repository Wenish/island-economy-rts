# Natural pirate territories (DD-070)

Status: active
Created: 2026-12-21 · Updated: 2026-12-21
Next step: WP-2 (WP-1 done: SeaZones + diagnosis; orchestrator to verify/commit WP-1 first)

## Goal

Replace the rigid pirate Revier circle with territories built from per-island sea zones (water belongs to the
nearest island; Revier = nest island's water + neighbouring islands' water up to a stage-dependent budget/reach),
let Reviere overlap freely (contested waters), grow the Revier with each Kontor stage, make nest site selection
robust so every crew finds a nest (relaxation ladder, spawn fallback, diagnostic event), let crews raid home
islands when they need resources (with a longer per-player cooldown), and rebalance for fun and fairness.

**Spec (source of truth): `docs/design/PirateRevier.md`.** Base system: `docs/design/PirateSystem.md`,
previous handoff `.claude/handoffs/2026-12-21-pirates.md` (Decisions section explains current pirate code).

## Acceptance criteria

- [ ] Sea zones computed once per map, cached, deterministic, < 100 ms on 1000x1000 (test)
- [ ] Reviere follow coasts, grow with stage, overlap allowed and marked contested
- [ ] On large generated maps all 3-4 crews found a nest (test); diagnostic event when impossible
- [ ] Home-island raids only on resource need, separate cooldown
- [ ] Client draws coast-following zones on minimap, large map (toggle), world overlay
- [ ] Balancing over several seeds: crews raid islands noticeably, no AI bankrupt
- [ ] Full suite green, client builds, Godot smoke + `pirates` scenario pass; DD-070 + docs

## Constraints

Same as `.claude/handoffs/2026-12-21-pirates.md` Constraints (determinism, no Godot in sim, commands,
content validation, append-only events, Windows Godot path
`tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe`). Save format stays 14 and
protocol 18 (new optional fields only). Subagents don't commit or run git.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/Pirates/PirateNestRules.cs:53-115` RankSites/Threat, `:218` DistanceToOtherReviers, `:300` EdgeSpawn
- `Systems/Pirates/PirateWaveSystem.cs:73-90, 232-255` site choice + NoSiteRetrySeconds
- `Systems/Pirates/PirateShipSystem.cs` patrol/leash (grep RevierRadius), `PirateRaidRules.cs`, `PirateIntelRules.cs`, `PirateIntelSystem.cs`, `PirateNestSystem.cs` (stage upgrade)
- `State/PirateCrewState.cs` (RevierX/RevierY/HasRevier), `Content/PirateDefinitions.cs`, `Content/Data/pirates.json` (revierRadius 60, raid block), `Content/ContentValidator.cs`
- Water navigation cache pattern: grep `WaterNavigation.For(`; `World/TileMap.cs` (IslandTileIndices, islands)
- `Ai/MediumAi.Pirates.cs`, `Ai/SettlementPlanner.cs` (revier checks)
- Client: `client/scripts/Core/PirateView.cs`, `UI/Minimap.cs`, `World/PirateZoneRenderer.cs`, `UI/Panels/TradeRouteEditor.cs`, `UI/DebugPanel.cs`
- Tests: `tests/IslandEconomyRTS.Tests/Pirates/*` (PirateBalanceTests, PirateLongRunTests, PirateWaveTests)

## Work packages

### WP-1 Diagnose + sea zones [x]
Agent: task-worker
Do: (a) Test reproducing large generated map with 3-4 crews forced to arrive (dev spawn); record which rule makes later crews fail (write finding to Result). (b) New `World/SeaZones.cs` (or `Systems/Pirates/SeaZones.cs`): one-time multi-source BFS over navigable water from all island coasts; per-tile zone (ushort island index+1, 0 = open sea beyond `zoneMaxDistance`), distance, island neighbour lists, per-zone water tile counts and per-zone water tile index lists (for patrol sampling); island tiles map to their own zone. Cached per map like WaterNavigation, not saved. Tests: correctness, determinism, perf bound.
Check: new tests green, full suite green.
Result:
- Diagnosis (`Pirates/PirateNestDiagnosisTests.cs`, Plague, 4 crews by dev spawn one after another, logs tier/home/nest distance/edge per site): on generated maps **no rule blocks founding**: 528² (also after 80 min AI expansion, 8 free islands left), 1000², 640², 416², 336², 320² all 4/4; simultaneous spawn too. Ranking never excludes (tier 1/2 fallback), EdgeSpawn succeeded for every candidate (one water body).
- Root causes: (1) `RankSites` empty when no unsettled settleable island has a valid Kontor site → `TryArrive` only sets a 60 s retry, no event/reason (archipelago_01: crews 3+4 stay Waiting; test asserts this). (2) Circle `minNest` doesn't block but pushes later crews into tier 2 sites only 67–84 tiles from another nest (528² late: tier 0 left 4 of 9, 3 of 8) → clustered, heavily overlapping circles. (3) Crew count is capped by map side (Normal: <400 → 1, <700 → 2), so a 3rd dev spawn on 528² is rejected "no crew waiting" — likely the "later crews never come" impression. No plain bug found; nothing fixed in nest code.
- New `World/SeaZones.cs`: `For(map, maxDistance=30)` cached per (TileMap, distance); `ZoneAt`, `DistanceAt` (tile or index; -1 = none), `Neighbours`, `WaterTiles` (int[] row-major), `WaterTileCount`, `IslandCentre`, `IslandCount`, `MaxDistance`. Layered 8-neighbour BFS, ties → lower island index.
- Tests `World/SeaZonesTests.cs` (5): brute-force per-island reference on hand map + 320² map, ties, open sea cut-off, neighbour/water list consistency, determinism, perf 1000²: 29 ms Release / ~75 ms Debug (budget 100 / 250 Debug).
- Verify: full suite 1243/1243 green.

### WP-2 Revier rules + nest site [ ]
Depends on: WP-1
Agent: task-worker
Do: `PirateRevier` rules (build RevierIslands from nest island by BFS over neighbour graph ordered by distance, budget/reach per stage, IsInRevier O(1) via per-crew bitset, RandomPatrolTile, IsContested, bounding box for rumor), `PirateCrewState.RevierIslands` (optional, recompute on load if missing), recompute on founding/stage upgrade/return with event `PirateRevierExpanded` (append). pirates.json `revier` block + `raid.homeRaidCooldownSeconds`, validation. Nest site: zone-based ranking, overlap allowed (never same island as another nest), relaxation ladder, spawn fallback without map edge, `PirateNoNestSite` event with reason code + crew status field for F8. Test: all crews found nests on large maps.
Check: tests green.
Result:

### WP-3 Behaviour switch [ ]
Depends on: WP-2
Agent: task-worker
Do: PirateShipSystem patrol/leash, PirateRaidRules (secondary first; home island when crew needs resources and no unprotected secondary island; per-player home cooldown), threat scoring, PirateIntelRules/System, MediumAi.Pirates + SettlementPlanner all use IsInRevier. Tests updated/added.
Check: tests green.
Result:

### WP-4 Client [ ]
Depends on: WP-2 (can run parallel to WP-3 if WP-3 doesn't touch client)
Agent: task-worker
Do: PirateView per-crew mask from SeaZones+RevierIslands (rebuilt only on change), minimap + large map coast-following fill + border + contested hatch, world overlay from border, route warning via IsInRevier, F8 no-site reason, expansion notification text.
Check: client build, Godot headless build, smoke test, pirates scenario test.
Result:

### WP-5 Balancing, docs, verify [ ]
Depends on: WP-3, WP-4
Agent: task-worker
Do: Measure over 3-5 seeds on large maps (raids on secondary/home islands, plunders, stages, AI treasury); tune revier/raid values fairly; update tests; DD-070, PirateSystem.md/PirateRevier.md, GDD §19.4, Feature Matrix; full verify.
Check: everything green.
Result:

## Decisions

- 2026-12-21: Reviere may overlap freely; only the same nest island is excluded (user).
- 2026-12-21: Revier grows with each Kontor stage (user).
- 2026-12-21: Home islands may be raided when the crew needs resources, with a longer per-player cooldown (user).
- 2026-12-21: User delegated tuning: adjust values sensibly for fun and fairness if raids stay rare.
- 2026-12-21 (WP-1): SeaZones live in `World/`, keyed by (TileMap, maxDistance) and built from map terrain only (nest/Kontor piers ignored: zones must not change when buildings change). WP-2 passes `revier.zoneMaxDistance` via `SeaZones.For(sim.Map, p.Revier.ZoneMaxDistance)`.
- 2026-12-21 (WP-1): Zone distance = 8-neighbour steps over navigable water (Chebyshev, like ship movement); island tiles are distance 0 in their own zone; land outside islands has no zone; `WaterTiles` excludes island tiles. Neighbours = zones touching orthogonally (sorted by island index; WP-2 orders by centre distance itself).
- 2026-12-21 (WP-1): Perf test budget is 100 ms in Release and 250 ms in Debug (unoptimized JIT ~2.5x).

## Open questions

- none
