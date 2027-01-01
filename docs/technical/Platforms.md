# Desktop builds and verification · 0.0.1

## Produce the three packages

Use the [source setup](../../README.md) and matching 4.8 stable Mono export templates. The scripts read [pinned versions](../../tools/versions.env). Use Bash on macOS or Linux with curl, unzip, zip and tar. From the repository root run the following after tests.

```sh
tools/build/export.sh --check
tools/build/export.sh --install-templates --require-steam --version 0.0.1-dev windows macos linux
```

The second command downloads missing templates into the current user's Godot directory. Omit platform names for all three. On Windows use PowerShell 7 with the GODOT variable set to the editor console executable.

```powershell
./tools/build/export.ps1 -Platforms windows -InstallTemplates -RequireSteam -Version 0.0.1-dev
```

For Unix executable permissions build Linux and macOS packages on macOS or Linux. The Build workflow can be dispatched or triggered by a v-prefixed tag. It uses Ubuntu, publishes separate Actions artifacts and does not create a release or publish to Steam. The CI workflow builds and tests on Windows, macOS arm64 and Linux, then runs Godot Quick Play and two-process TCP tests headlessly. Logs and TRX output distinguish those checks from native standalone gameplay.

## Development packages

The client uses Forward+ with Metal on macOS and Vulkan on Windows and Linux. Use a supported graphics driver and desktop audio stack. Exports contain the .NET runtime. Each archive in `build/dist` starts with IslandEconomyRTS and the requested version. Keep the full archive contents together.

| Package suffix | Entry point | Steam library |
|---|---|---|
| windows-x86_64.zip | IslandEconomyRTS.exe | steam_api64.dll |
| macos-universal.zip | Island Economy RTS.app/Contents/MacOS/Island Economy RTS | libsteam_api.dylib (arm64 + x86_64) |
| linux-x86_64.tar.gz | IslandEconomyRTS.x86_64 | libsteam_api.so |

On Linux extract with `tar -xzf` and check `chmod +x IslandEconomyRTS.x86_64` if permissions were lost. Verify system graphics, audio and libc compatibility on the target distribution. The Windows development executable is unsigned. For public distribution sign and timestamp the executable and installer. The macOS bundle is ad hoc signed. For public distribution sign nested binaries and the bundle with Developer ID, preserve required .NET runtime entitlements, notarize and staple. Verify on a clean machine.

Use one OS-filtered Steam depot per archive with the matching launch path above, both Mac architectures in the same depot, the same project App ID and matching game content. Keep data directories and licences intact. Do not ship steam_appid.txt or credentials. Check packaging against the linked [notices](../../tools/build/THIRD_PARTY_NOTICES.md). Production signing, Steam deployment and remote export jobs remain pending.

## Verification on 2026-12-15

CI means a native runner with the .NET editor in headless mode. Export means the package was produced on Apple Silicon and checked for managed and native libraries. An exported package still needs a native launch. Local checks used an Apple M4. The Mac app passed ad hoc signature verification and windowed smoke with grid building, road and residence drags, demolition, finance, cargo, route changes and save restoration. All eight scenario launches were checked headlessly in the editor.

| Check | Windows x64 | Mac arm64 | Mac Intel | Linux x64 |
|---|---|---|---|---|
| Compilation | CI | Local + CI | Cross-export | CI |
| Automated tests | CI | 256 local + CI | Pending | CI |
| Standalone export | Passed | Passed | Universal slice included | Passed |
| Standalone launch | Pending | Passed | Pending | Pending |
| Offline gameplay | CI smoke | Windowed smoke | Pending | CI smoke |
| Save/load | CI smoke | Smoke + tests | Pending | CI smoke |
| Steam initialization | Pending | Pending | Pending | Pending |
| Steam lobby | Pending | Pending | Pending | Pending |
| Host | TCP CI | TCP app + editor | Pending | TCP CI |
| Join | TCP CI | TCP app + editor | Pending | TCP CI |

The [Windows x64](https://github.com/Wenish/island-economy-rts/actions/runs/49593780439/job/152718077852) and [Linux x64](https://github.com/Wenish/island-economy-rts/actions/runs/49593780439/job/152718077783) jobs passed compilation, tests, editor import, Quick Play and two-process TCP on 16f379e. The [macOS arm64 job](https://github.com/Wenish/island-economy-rts/actions/runs/49591486844/job/152710021334) passed those checks on ba7fd33. Local Apple Silicon checks also cover the final exported client.

The following table records host and guest combinations separately. Automated TCP checks use two processes on one machine. Steam combinations remain pending. Follow the [manual checklist](Multiplayer.md) using the same commit and content hash.

| Host ↓ / guest → | Windows x64 | Mac arm64 | Mac Intel | Linux x64 |
|---|---|---|---|---|
| Windows x64 | TCP CI passed | Pending | Pending | Pending |
| Mac arm64 | Manual playtest¹ | TCP passed | Pending | Pending |
| Mac Intel | Pending | Pending | Pending | Pending |
| Linux x64 | Pending | Pending | Pending | TCP CI passed |

¹ On 2026-12-16 the player reported a match with a Mac host and a Windows guest without noticeable problems. No resync counters were reported. The reverse direction remains untested.

## Performance test (DD-094)

The scenario `lategame` is the reference: 10 players, every settleable island built on, about 3,000 buildings, a war, fires and building sites. It is built from the current game data, so it never becomes outdated like a save.

- **Any PC:** start `performance-test.cmd` (Windows) or `performance-test.sh` (Linux, macOS) next to the exported game. It takes about 2.5 minutes, runs all four presets and shows a verdict, the bottleneck and a suggested preset. The result file in `user://benchmarks` contains hardware and numbers, no personal data. Nothing is sent.
- **While developing:** `"$GODOT" --path client -- --scenario lategame --bench --quality=high --bench-out=new.json --bench-compare=old.json` reports every section that got more than 10 % slower. Build with `-p:Optimize=true --no-incremental` first, the editor otherwise loads a debug build and the numbers are useless. Close other programs. Two full tours differ by less than 10 %; only compare tours with the same sections. `--bench-sections=town,zoom` runs parts, `--freeze` measures only drawing, `--bench-buildings=8000` the maximum size, `--load-save=<path>` any save.
- **When:** after changes to shaders, lights, renderers or simulation systems.
- Compare GPU milliseconds only at the same GPU clock: a card with little to do clocks down and looks slower.

Results on 2026-12-23 (RTX 4070 Ti, Ryzen 9 3900X, 1080p, no frame limit, same picture before and after, mean of two alternating runs):

| Section | FPS before / after | p99 frame ms | GPU ms at equal clock | CPU ms |
|---|---:|---:|---:|---:|
| battle | 96 / 319 | 42.7 / 13.7 | – | 5.6 / 2.4 |
| town | 115 / 404 | 16.9 / 4.8 | 1.68 / 1.05 | 4.0 / 1.8 |
| town_wide | 89 / 288 | 45.3 / 14.4 | 2.30 / 1.14 | 6.3 / 2.7 |
| forest | 108 / 382 | 26.8 / 7.0 | 2.40 / 1.35 | 4.6 / 2.0 |
| mountain | 108 / 379 | 35.9 / 6.7 | 2.23 / 1.30 | 4.7 / 2.0 |
| coast | 116 / 421 | 19.3 / 5.2 | 1.39 / 0.76 | 4.0 / 1.8 |
| harbour | 117 / 412 | 17.6 / 4.5 | 1.57 / 0.87 | 4.0 / 1.8 |
| zoom 7 to 140 and back | 100 / 303 | 33.6 / 12.6 | – | 5.3 / 2.5 |
| far (85) | 101 / 273 | 29.0 / 7.6 | 2.14 / 1.29 | 5.1 / 2.8 |
| widest (140) | 82 / 178 | 37.6 / 15.5 | 2.91 / 1.59 | 7.0 / 4.3 |

| Preset | GPU ms, highest section up to zoom 85 | widest (140) | Target |
|---|---:|---:|---:|
| Low (first start on integrated graphics) | 0.65 | 0.93 | 1.0 |
| Medium (first start on a graphics card) | 1.14 | 1.20 | 1.3 |
| High | 1.35 | 1.59 | 40 % below before: reached, except town with 38 % |
| Ultra | 2.36 | 2.97 | – |

Other matches, before and after: maximum size with 8,000 buildings ordered (4,925 fit on the map) 92 / 323 FPS in battle and 80 / 200 at zoom 140. A match that ten AIs played for four game hours (1,475 buildings) 242 / 428 FPS in town_wide.

Simulation of the scenario (2,400 ticks, same final state hash): mean 8.13 / 2.44 ms per tick, p99 26.2 / 15.9 ms, garbage 2.1 / 0.2 MB per tick. Single frames of 20 to 60 ms remain a few times a minute, when an AI makes a big decision, the population is counted or a settlement changes hands.

Multiplayer: the host checks a tenth of the state every second (5 ms) instead of all of it every ten seconds (35 to 42 ms). Autosaves are packed and written in the background.

Exports are compiled ahead of time (ReadyToRun), so the first town or fight does not stutter while .NET compiles it.

Frame drops while AIs build (2027-01-01, save with 10 players and 490 buildings on an 880×880 map): the first land unit that asked for its surroundings after a new building or road rebuilt `LandNavigation` for all 774,400 tiles. It now updates only the changed tiles. Same final state hash in the save and in `lategame`.

| Measurement | Before | After |
|---|---:|---:|
| Save, debug build, 3,000 ticks: ticks over 50 ms after the first two | 31 | 0 |
| Save, debug build: p99 per tick | 50.5 ms | 5.0 ms |
| Save, release build, 6,000 ticks: p99 per tick | 11.3 ms | 5.0 ms |
| `lategame`, release build, 1,200 ticks: p95 per tick | 13.6 ms | 8.5 ms |

Same save with the beginner guide open at "Get bricks": after every change anywhere on the map the guide searched again for a place for a Stonemason and looked for a walk to a quarry from every tile, although the island has no quarry. It now skips places without a free quarry in reach and searches again only after changes in or around the own settlement (at the latest after 30 s). Same answers in all 23 steps. Debug build, `town`: longest guide update 220 / 0.5 ms, hitches 4 / 0, FPS 244 / 312. Measure the guide with `--load-save=<path> --bench --guide=Bricks`, the benchmark leaves it closed otherwise.

**Open:** a run on a laptop with integrated graphics, on macOS and on Linux. The targets for Low are estimated from the speed difference between the cards.

## Performance

Run `dotnet run -c Release --project tools/Benchmark -- --profile`. These M4 results use .NET 10.0.11 arm64, 200 warm-up ticks, 1,200 measured ticks, 40 ships and 20 routes. The simulation budget is 50 ms at 1×. Tick samples exclude serialization. Snapshot and save body times average ten gzip encodes without disk I/O. Allocations count managed bytes on the benchmark thread.

| Buildings | Tick mean / p95 / max (ms) | B/tick | Body KiB | Encode ms | B/encode | Est. KiB/s per peer |
|---:|---:|---:|---:|---:|---:|---:|
| 516 | 0.286 / 0.356 / 5.26 | 32,884 | 34.7 | 2.59 | 303,488 | 139 |
| 2,060 | 0.231 / 0.554 / 7.18 | 79,972 | 118.0 | 9.94 | 964,463 | 472 |
| 8,234 | 0.305 / 0.572 / 4.61 | 276,476 | 454.2 | 32.03 | 3,808,312 | 1,817 |

The estimate assumes four bodies per second at 1×. Extra command snapshots and framing add traffic. The short two-player TCP smoke measured 10,894 bytes sent and 183 received at the host, with a 2,177-byte snapshot. The guest exits once the response arrives. This short functional test does not measure sustained load.

At 8,234 buildings production averaged 0.154 ms, logistics 0.048 ms and ships 0.006 ms per tick. Population peaked at 2.98 ms. The static grid had no meaningful rebuild cost during sampling. Large construction bursts, sustained ship rerouting and high-speed network sessions need separate profiling.

Run `"$GODOT" --path client -- --scenario 6 --profile-client --no-steam`. One windowed Metal sample after five seconds showed 516 buildings, 924 nodes, 123 draw calls and 60 FPS at 1600×900. There were zero visible carts at sampling. This does not establish a sustained frame rate across hardware.

### Large generated maps (DD-019)

Run `dotnet run -c Release --project tools/Benchmark -- --bigmap <mapId> --ais 10 --ticks 60000`. It plays N Medium AIs on the map and prints tick avg/p95/max with the ticks over 50 ms, a per-system profile, GC bytes per tick, the host snapshot cost (state JSON plus gzip, sent every five ticks in snapshot mode), the replay checksum (SHA256 of the state JSON, every 40 ticks), the client rebuild (decode plus `GameSimulation.FromState`), save size, memory and uncached spawn-to-spawn water paths. Results from 2026-12-18 (Windows x64, .NET 10, Release) for `proc_isles_g5_rand_ns_10_1_80_lh` (measured as the pre-DD-039 id `g4_rand_10_1_80_lh`; 1000×1000, 80 islands, 10 AIs, 50 game minutes, ~480 buildings), with the 4-player Auto map `proc_isles_g5_rand_ns_4_7_a_tl` (416×416, 20 min) for comparison:

| Measure | 1000² before | 1000² after | 416² after |
|---|---:|---:|---:|
| Tick avg / p99 / max (ms) | 0.19 / 3.45 / 124 | 0.12 / 1.5 / 40 (tick 0, JIT) | 0.09 / 1.6 / 34 |
| Ticks over 50 ms | 13 (AI start 88 ms each, upgrade wave 54 ms) | 0 | 0 |
| State JSON / gzip (KiB) | 2,407 / 84 (territory 1,961) | 453 / 65 (territory 4) | 99 / 16 |
| Snapshot encode / checksum / client rebuild (ms) | 29 / 25 / 101 | 6.5 / 5.9 / 28 | 1.5 / 1.2 / 4.6 |
| Longest uncached water path (expansions / ms) | 81,667 / 58, up to 8 per tick | 26,041 / 6, budget admits 1 per tick | 6,056 / 6 |
| Managed / working set (MiB) | 101 / 300 | 93 / 214 | 19 / 92 |

Fixes: the territory array is run-length encoded (save format 8, protocol 11; format 7 still loads). `TileMap.IslandTileIndices` replaces a full-map scan per island in the AI island ranking, and the founding-site search scans only the island bounding box. Road networks rebuild from road and warehouse tiles instead of scanning every tile. Water paths longer than 256 tiles use a heuristic weight of 1.2, and each tick serves path requests up to a total Chebyshev distance of 1,500 (the first one always). Both are pure functions of state, so replays and reloads stay identical.

Client (`--smoke-test --map proc_isles_g5_rand_ns_10_1_80_lh --profile-load`, headless, Godot debug build): loading takes ~1 s (heights 160 ms, terrain and water 410 ms, trees 150 ms, minimap 235 ms). A build action used to rebuild all trees (122 ms), territory borders (39 ms) and the minimap bake (25 ms, at most twice per second). Trees now live in 64×64-tile chunks and only changed chunks rebuild (0.9 ms). Borders rebuild only when territory or owners change (0.4 ms check, 8 ms rebuild). The minimap bakes from a byte buffer (4 ms). Limits: generated maps are at most 1000×1000 tiles. 1,024 terrain chunks and the 1000² minimap texture (4 MiB) load at start. Frame rate and GPU cost on large maps still need a windowed run on each platform. Update 2026-12-23, same run with `proc_isles_g7_rand_ns_10_1_80_lh` (DD-090): heights 275 ms, terrain and water 2.0 s. The mountains add about 0.2 s compared with g5.

Long-game profile (Windows, windowed, 4x speed; a multiplayer save with 2 players and 8 AIs after many hours: 1,624 buildings, ~3,450 trees/fields, 222 carts, 42 ships). Measure with `--load-save <path> --profile-frames` (frame and section timings every 2 s in `user://profile-frames.ndjson`); the benchmark replays a save headless with `--bigmap save --save <path>` and prints a final state hash. Before: ~100 FPS. Every felled tree and harvested field bumped the grid version (12–24 times per 2 s), so fields (10–12 ms per rebuild), roads, territory, buildings, the minimap bake and several simulation caches rebuilt each time. `GridIndex.LayoutVersion` now changes only when the layout changes, not on regrowth. Fields render in 64×64 chunks, rebuild per changed chunk and are frustum-culled (rendered primitives 11.5M → 0.75M). Minimap markers redraw only when yaw, exploration or traders change. Walkers of buildings more than 16 tiles off-screen are not posed. In the simulation, foot paths reuse thread-static buffers and carriers skip searches with no reachable source (6,000 ticks: average tick 1.79 → 1.39 ms, once-per-second tick 7.2 → 4.9 ms, allocation 245 → 129 KB per tick; same final state hash). The replay checksum hashes while serializing instead of building the 1.7 MB JSON. After: 141–145 FPS (vsync cap 144), simulation 1.4–1.6 ms per frame.

Run `dotnet run -c Release --project tools/Benchmark -- --pacing --seed 1 --minutes 60`. In continuous play the scripted player reached the first upgrade at minute 13 and 350 Settlers at minute 52. Medium reached these at 14 and 55 and delivered alcohol from its colony at 59. Values are provisional. A human playtest remains open.

## Next milestone

Verify full save and resume with two Steam accounts on different operating systems. Measure full-snapshot cost during a sustained skirmish before considering deltas. Check controls at different DPI settings, long route recovery, cart visibility and pacing with human players. Placeholder art, a single competitive AI level and overlapping ships remain limitations. Live reconnect (DD-078) is verified over direct TCP on Windows (`RECONNECT=1 tools/build/network-smoke.sh`); Steam lobby chat and Steam reconnect still need a check with two Steam accounts.
