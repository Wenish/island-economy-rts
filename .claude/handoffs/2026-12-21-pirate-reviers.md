# Natural pirate territories (DD-070)

Status: done
Created: 2026-12-21 · Updated: 2026-12-21
Next step: orchestrator verifies and commits WP-5 (tuning, balance test, docs), reverts client/icon.svg.import; optional windowed visual check

## Goal

Replace the rigid pirate Revier circle with territories built from per-island sea zones (water belongs to the
nearest island; Revier = nest island's water + neighbouring islands' water up to a stage-dependent budget/reach),
let Reviere overlap freely (contested waters), grow the Revier with each Kontor stage, make nest site selection
robust so every crew finds a nest (relaxation ladder, spawn fallback, diagnostic event), let crews raid home
islands when they need resources (with a longer per-player cooldown), and rebalance for fun and fairness.

**Spec (source of truth): `docs/design/PirateRevier.md`.** Base system: `docs/design/PirateSystem.md`,
previous handoff `.claude/handoffs/2026-12-21-pirates.md` (Decisions section explains current pirate code).

## Acceptance criteria

- [x] Sea zones computed once per map, cached, deterministic, < 100 ms on 1000x1000 (test)
- [x] Reviere follow coasts, grow with stage, overlap allowed and marked contested
- [x] On large generated maps all 3-4 crews found a nest (test); diagnostic event when impossible
- [x] Home-island raids only on resource need, separate cooldown
- [x] Client draws coast-following zones on minimap, large map (toggle), world overlay
- [x] Balancing over several seeds: crews raid islands noticeably, no AI bankrupt
- [x] Full suite green, client builds, Godot smoke + `pirates` scenario pass; DD-070 + docs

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

### WP-2 Revier rules + nest site [x]
Depends on: WP-1
Agent: task-worker
Do: `PirateRevier` rules (build RevierIslands from nest island by BFS over neighbour graph ordered by distance, budget/reach per stage, IsInRevier O(1) via per-crew bitset, RandomPatrolTile, IsContested, bounding box for rumor), `PirateCrewState.RevierIslands` (optional, recompute on load if missing), recompute on founding/stage upgrade/return with event `PirateRevierExpanded` (append). pirates.json `revier` block + `raid.homeRaidCooldownSeconds`, validation. Nest site: zone-based ranking, overlap allowed (never same island as another nest), relaxation ladder, spawn fallback without map edge, `PirateNoNestSite` event with reason code + crew status field for F8. Test: all crews found nests on large maps.
Check: tests green.
Result:
- New `Systems/Pirates/PirateRevier.cs`: `Build`, `Recompute` (event `PirateRevierExpanded` only when it grew), `EnsureComputed` (load, from `GameSimulation` ctor), `NestIsland`, `IsInRevier` (tile / x,y; circle fallback without list), `ContainsIsland`, `RevierWaterTiles`, `RandomPatrolTile`, `CrewsAt`/`IsContested`, `Bounds`. Mask cached per list instance (ConditionalWeakTable). Recompute at SpawnWave, StepFounding re-site, Found, Upgrade; DefeatWave clears it.
- State (optional, save 14/protocol 18): `PirateCrewState.RevierIslands` (List<int>?), `NoSiteReason` (new enum `PirateNoSiteReason`). Events appended: `PirateRevierExpanded`, `PirateNoNestSite` (Message = reason name).
- Content: `revier` block, `raid.homeRaidCooldownSeconds` 720 (unused until WP-3), `nestSite.relaxedHomeDistances` [45,30]; `minNestDistanceFactor` removed; crewCounts 0/400/520 → 1/2/3; validator rules added.
- `PirateNestRules.RankSites(…, out freeIslands)`: ladder tiers (home ≥60 outside foreign reviers → overlap → 45 → 30 → any), zone-based `Threat(SeaZones, mask, …)` (old circle `Threat` kept), other crews' site islands excluded; `ChooseSite(…, out reason)`; `SpawnPoint` = `EdgeSpawn` ?? `OpenSeaSpawn`. `TryArrive` sets `NoSiteReason` + emits `PirateNoNestSite` per attempt. Dev spawn adds unused crew definitions (`PirateRules.AddCrew`).
- Tests: new `Pirates/PirateRevierTests.cs` (9: build rules, stage growth, IsInRevier vs zones + fallback, contested, patrol, site exclusion/overlap, open-sea spawn, save continuation incl. old save without list, defeat). Updated Diagnosis (no-site event + reason, distinct nest islands), Wave, Faction (crew counts, dev spawn beyond cap, save fields), Nest (upgrade rebuilds revier), Balance (zone threat). SeaZones perf test: best of 8 runs (failed once under parallel full-suite load).
- Verify: full suite 1252/1252 green; client build 0 errors.
- Leftovers: ship/raid/intel/AI still on the circle (WP-3); PirateSystem.md still mentions minNestDistanceFactor (WP-5).

### WP-3 Behaviour switch [x]
Depends on: WP-2
Agent: task-worker
Do: PirateShipSystem patrol/leash, PirateRaidRules (secondary first; home island when crew needs resources and no unprotected secondary island; per-player home cooldown), threat scoring, PirateIntelRules/System, MediumAi.Pirates + SettlementPlanner all use IsInRevier. Tests updated/added.
Check: tests green.
Result:
- `PirateShipSystem`: patrol targets from `PirateRevier.RandomPatrolTile` (4 tries, snapped to the ship's water body, must stay in revier; old circle as fallback); `InRevier(sim, crew, x, y, margin)` (public API kept) = tile in revier or any revier tile within `margin` (disc scan, only when outside); circle without island list. Raid start via `PirateRaidRules.NoteRaidStarted`.
- `PirateRaidRules`: candidates by revier island (`ContainsIsland`; circle on Kontor centre without list); secondary first; home island (no contract) only if no secondary candidate, `NeedsResources` and per-owner cooldown over. New `IsHomeRaid`, `HomeRaidCoolingDown`, `NoteRaidStarted`, `NeedsResources` (RumShortage, any nest hut need below NeedMetThreshold, or nest stock missing goods of `NextPlannedCost`).
- State: `PirateCrewState.NextHomeRaidTicks` (SortedDictionary<int,long>?, optional, omitted when null; save 14/protocol 18 unchanged).
- Intel: `PirateIntelRules.RevierCircle` (circle around `PirateRevier.Bounds`), `RumorCircle` (signature kept for client) built on it with offset clamped to the current size; `PirateIntelSystem` survey prefilter uses that circle. `MediumAi.Pirates`: Known zones use the real revier (`IsInRevier` for colony penalty, route legs sampled every 4 tiles); rumor stays a circle. SettlementPlanner has no revier checks; nest threat was already zone-based (WP-2).
- Tests: new `Pirates/PirateRevierBehaviourTests.cs` (8: patrol in revier, leash, outside-revier islands, secondary first + home only on need/defended/tribute, need from build plan, home cooldown + contract bypass, save continuation + no field in old saves, rumor contains bounds). `PirateShipTests`: `FoundedSim()` exposed; save test calls `EnsureComputed` first (hand-made crew got its list only in the loaded copy).
- Verify: full suite 1260/1260 green; client build 0 errors. No client files touched.

### WP-4 Client [x]
Depends on: WP-2 (can run parallel to WP-3 if WP-3 doesn't touch client)
Agent: task-worker
Do: PirateView per-crew mask from SeaZones+RevierIslands (rebuilt only on change), minimap + large map coast-following fill + border + contested hatch, world overlay from border, route warning via IsInRevier, F8 no-site reason, expansion notification text.
Check: client build, Godot headless build, smoke test, pirates scenario test.
Result:
- `Core/PirateView.cs`: new `PirateRevierMask` (tile bitset = revier water + revier island tiles, `Water` indices, merged `Border` segments, `WaterRuns`); `RevierMask(sim, crew)` cached per sim/crew, rebuilt only when `RevierIslands` content (or circle centre for old saves) changes, `MaskBuilds` counter; `PirateZone.Mask` for Known crews; `Signature` hashes the island list; `KnownZonesAt` / `KnownZonesOnSegment(sim, …)` sample via `PirateRevier.IsInRevier`. No sim file changed.
- `UI/Minimap.cs` (minimap + large map M): known reviere baked into a separate 1 px/tile overlay texture only when the pirate signature changes (fill α 0.28, contested tiles diagonal stripes of both crew colours, period max(3, side/140)); border drawn as vector `DrawMultiline` of the mask segments (cached per scale); "Contested waters" label at the centroid of each overlapping pair's shared tiles; rumor circle unchanged.
- `World/PirateZoneRenderer.cs`: mesh = one quad per water row run (tint) + a 0.6-wide band per merged border segment; no stripes at sea.
- `Panels/TradeRouteEditor.cs`: stop/leg warnings via `IsInRevier` (legs sampled per tile). `DebugPanel.cs` (F8): crew line adds revier island count and `no site: <reason>`.
- `Hud.cs`: `PirateRevierExpanded` → toast+log "{crew} have extended their waters" (only when crew Known, located at revier centre); `PirateNoNestSite` → log only, once per crew+reason (it repeats every retry). Strings English like all existing pirate texts (the UI is English, not German).
- `Game/PirateScenarioTest.cs`: new check that the crew mask has water/border/runs and is not rebuilt on a second call.
- Verify: client build 0 errors; Godot headless build OK; smoke PASSED; pirates scenario PASSED (mask 5 islands, 20844 water tiles, 36 border segments, 331 runs).
- Leftovers: visual check in a windowed run (M map with 2 known overlapping crews, world tint/border, route warning); WP-5 Feature Matrix row "Sichtbares Revier".

### WP-5 Balancing, docs, verify [x]
Depends on: WP-3, WP-4
Agent: task-worker
Do: Measure over 3-5 seeds on large maps (raids on secondary/home islands, plunders, stages, AI treasury); tune revier/raid values fairly; update tests; DD-070, PirateSystem.md/PirateRevier.md, GDD §19.4, Feature Matrix; full verify.
Check: everything green.
Result:
- `PirateBalanceTests`: harness logs home raids/warnings, min/attempt, revier islands + water share per stage, contested water, min AI treasury, per-crew raid candidates (home/explored/defended). New gated `Pirate_balance_over_large_maps` (`ISLAND_PIRATE_BALANCE=1`, optional `_SEEDS`, `_MODE=Off` baseline; Release ~2 min, 5 maps `proc_isles_g5_rand_ns_4_<7|11|23|42|99>_a_lh`, 75 min after first wave). Fast test gained revier share 5–30 %, growth, contested < 25 %, home ≤ half of raids.
- Tuning (`pirates.json` revier): waterBudget 25000→36000, stageBudgetFactors [1,1.35,1.75]→[1,1.4,1.85], stageMaxReach [95,120,150]→[110,140,175]. Raid cooldowns unchanged.
- Before→after (15 crews, 60 min after first wave): island raids 43→64 (attempts 47→77); crews with no attempt 7→2; stage I revier 6.0–10.4 %→8.4–14.9 % of map water (2–3→2–5 islands); stage II 10–14 %→13–19 %; contested 0–10 % both. Final 75-min window: 94 raids/108 attempts, 3 home raids, median 8.3 min/attempt per crew (3.8–26.7), all 15 crews founded within 2 min of arrival, none defeated/bankrupt; AI min treasury 0–51 vs 0–53 with pirates Off (AI spends down itself).
- Docs: DD-070 (+ DD-069 status note), PirateRevier.md "umgesetzt" + final values + Balancing table, PirateSystem.md (Revier, Nestplatz ladder, home-raid rule, crew counts, contested, no 1.6×radius/circle), GDD §19.4 + §33 + version 0.30/§35, Feature Matrix (header, §10 summary, Vorbesiedelte Inseln, Piratenschiffe, 3 Neu-im-Rework rows).
- Verify: full suite 1261/1261 green; client build 0 errors; Godot smoke PASSED; pirates scenario PASSED.
- Leftovers: windowed visual check (WP-4); a crew whose revier holds only defended colonies raids no islands (fair, it plunders ships instead).

## Decisions

- 2026-12-21: Reviere may overlap freely; only the same nest island is excluded (user).
- 2026-12-21: Revier grows with each Kontor stage (user).
- 2026-12-21: Home islands may be raided when the crew needs resources, with a longer per-player cooldown (user).
- 2026-12-21: User delegated tuning: adjust values sensibly for fun and fairness if raids stay rare.
- 2026-12-21 (orchestrator, after WP-1 diagnosis): crewCounts become 0→1, 400→2, 520→3 (large preset gets 3 crews; plague +1 = 4). `dev.spawnPirateCrew` may activate an unused crew definition beyond the map cap (debug only), so the user can test 3-4 crews on any map.
- 2026-12-21 (orchestrator): when no free island exists the crew stays waiting but emits `PirateNoNestSite` (reason code) once per wave attempt cycle and exposes the reason for F8; no cheating (no nest on settled islands).
- 2026-12-21 (WP-1): SeaZones live in `World/`, keyed by (TileMap, maxDistance) and built from map terrain only (nest/Kontor piers ignored: zones must not change when buildings change). WP-2 passes `revier.zoneMaxDistance` via `SeaZones.For(sim.Map, p.Revier.ZoneMaxDistance)`.
- 2026-12-21 (WP-1): Zone distance = 8-neighbour steps over navigable water (Chebyshev, like ship movement); island tiles are distance 0 in their own zone; land outside islands has no zone; `WaterTiles` excludes island tiles. Neighbours = zones touching orthogonally (sorted by island index; WP-2 orders by centre distance itself).
- 2026-12-21 (WP-1): Perf test budget is 100 ms in Release and 250 ms in Debug (unoptimized JIT ~2.5x).
- 2026-12-21 (WP-2): Revier growth is closest-first over the zone frontier (island centre distance to the nest centre, ties island index), not strict BFS layers; an island over budget is skipped (smaller ones may follow); growth stops at the first frontier island beyond maxReach. The nest island always counts, even over budget. Reach is measured to island centres.
- 2026-12-21 (WP-2): Before founding the revier is built around the site island at stage I (wave en route, `RevierX/Y` = site centre, now also updated when the founder re-picks a site). `RevierIslands[0]` is always the nest/site island; other crews' site islands are excluded from nest ranking (two waves en route never pick the same island).
- 2026-12-21 (WP-2): `PirateRevierExpanded` only on stage upgrade and only when the island count grew (founding has `PirateNestFounded`). Load recomputes missing lists silently.
- 2026-12-21 (WP-2): No-site reasons: `NoFreeIsland`, `NoValidSite`, `NoReachableWater`. "All in foreign reviers" no longer blocks (overlap allowed), so it is not a code. Ladder order: tier 1 (overlap, home ≥ 60) ranks above relaxed home distances; relaxed tiers prefer islands outside foreign reviers, then farthest from homes.
- 2026-12-21 (WP-2): Open-sea spawn = nearest zone-less tile in the site's water body (8-neighbour BFS); in a lagoon without open sea the tile farthest from any island. `minNestDistanceFactor` removed from content (strict loader).
- 2026-12-21 (WP-4): Client mask = revier water + revier island tiles (border only where that region ends, so coasts inside the revier get no line); fill/tint covers water only. Mask cache compares island lists by content (snapshot clients get new list instances). Minimap fill/stripes are a baked overlay texture; the border is vector lines (a 1-tile texture border vanishes on the downscaled minimap). World overlay drops the stripes (tint + border band only). `PirateNoNestSite` is log-only and deduplicated per crew+reason; expansion toast only for players who know the crew.
- 2026-12-21 (WP-3): "Needs resources" = RumShortage, any nest hut need below NeedMetThreshold, or the nest stock lacks goods of the planned build-list items (`NextPlannedCost`: next building, ship, stage upgrade); coins alone don't count. Crews without nest never need (no home raids before founding).
- 2026-12-21 (WP-3): "No unprotected secondary island" = no secondary settlement passes all raid filters (explored, in revier, reachable, hostile, undefended). A home island under an active contract counts as a normal target (no home cooldown). The home cooldown starts at raid start (like the general cooldown), so an aborted home raid still uses it.
- 2026-12-21 (WP-3): Leash = within leashMargin tiles (Euclidean disc) of any revier tile; patrol targets must lie in the revier after snapping. Known AI zones use the real revier; rumor circle = intel factor × half-diagonal of the revier bounding box, stored offset clamped when the revier is smaller.

- 2026-12-21 (WP-5, delegated tuning): revier waterBudget 36000, stageBudgetFactors [1.0, 1.4, 1.85], stageMaxReach [110, 140, 175]; zoneMaxDistance 30 and raid cooldowns (240 s / home 720 s) unchanged. Reason: the draft gave 6–10 % of the map water and 7 of 15 crews never attempted a raid; defended colonies stay off-limits (no cheating).
- 2026-12-21 (WP-5): the multi-seed measurement is opt-in by env var (`ISLAND_PIRATE_BALANCE=1`, like `ISLAND_LONG_REPLAY`) instead of an xUnit trait (the repo uses no traits); the normal suite keeps the single-seed fast version with the new revier/home-raid assertions. Its gate: every crew founds, raids or plunders, home raids ≤ half, no AI defeated/bankrupt; "no island raid attempt" is only logged (a revier with only defended colonies is legitimate).
- 2026-12-21 (WP-5): DD-069 stays "Gültig" with a note that revier, nest distance, home-raid rule and crew counts are replaced by DD-070 (it covers much more than those points).

## Open questions

- none
