# Natural pirate territories (DD-070)

Status: active
Created: 2026-12-21 · Updated: 2026-12-21
Next step: WP-1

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

### WP-1 Diagnose + sea zones [ ]
Agent: task-worker
Do: (a) Test reproducing large generated map with 3-4 crews forced to arrive (dev spawn); record which rule makes later crews fail (write finding to Result). (b) New `World/SeaZones.cs` (or `Systems/Pirates/SeaZones.cs`): one-time multi-source BFS over navigable water from all island coasts; per-tile zone (ushort island index+1, 0 = open sea beyond `zoneMaxDistance`), distance, island neighbour lists, per-zone water tile counts and per-zone water tile index lists (for patrol sampling); island tiles map to their own zone. Cached per map like WaterNavigation, not saved. Tests: correctness, determinism, perf bound.
Check: new tests green, full suite green.
Result:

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

## Open questions

- none
