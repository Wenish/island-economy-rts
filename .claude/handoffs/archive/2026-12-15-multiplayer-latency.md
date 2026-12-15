# Guest ship responsiveness
Status: done
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Live Steam check with two accounts when available.

## Goal
Benchmark lockstep vs host with prediction and improve guest ship control for Direct Connect and Steam based on results.
## Acceptance criteria
- [x] Reproducible latency and load comparison with assumptions and limits.
- [x] Verified improvement across shared match path, authority and feedback preserved.
## Constraints
Measure first. No new trust in payloads, no gameplay changes, no Steam dependency for offline tests.
## Context pointers
- HostSession.cs:140 and ClientSession.cs:104 — command snapshots and interpolation
- ShipRenderer.cs:55 and SimDriver.cs:207 — guest presentation
## Work packages
### WP-1 Simulation load benchmark [x]
Agent: task-worker
Files: tools/Benchmark/NetworkLoad.cs, Program.cs, Benchmark.csproj only
Do: Add --network-load Release benchmark for simulation CPU, full snapshot bytes and encode/decode/rebuild vs actual command stream cost for lockstep, compare repeated simulation state checksums. Reuse existing realistic load fixtures, keep concise. Include slow peer implications and limitations in result.
Check: Run benchmark, report measured numbers.
Result: Added --network-load to tools/Benchmark (Program.cs, Benchmark.csproj, NetworkLoad.cs). Release built with -m:1, ran dotnet run --no-build -c Release --project tools/Benchmark -- --network-load.
- 516/2060/8234 buildings, 200 ships, 20 routes, 100 measured ticks. Mean snapshot encode 2.45/4.06/10.76 ms, guest decode+rebuild 6.30/17.30/28.33 ms. Tick p95 0.67/0.88/3.79 ms.
- Snapshots 138946/433956/1619644 B/s per peer vs 198/202/203 B/s command-only lower bound at two aligned moves/s. Excludes turn metadata, resync, events, socket and render costs.
- Replay from saved state with decoded commands matched SHA256 on this process only. Lockstep can stall all clients for a slow peer and requires separate cross-platform determinism evidence.

### WP-2 Input latency benchmark [x]
Agent: inline
Files: tools/Benchmark/Latency.cs and benchmark entry point
Do: Compare baseline, host prediction, lockstep timing under latency/jitter/slow participant.
Check: Release run, full tests.
Result: --latency models 60 Hz barrier vs prediction. TCP Godot headless 100 FPS, 3 runs each, first planar transform change and longest subsequent stationary time over 850ms.
- Local 46/49/45 ms, stationary 177/180/170 ms. Ordered TCP relay adding 40 ±15 ms per direction 167/158/177 ms, stationary 90/89/89 ms.
- 256 tests, client, Godot, Quick Play, both TCP processes green.

### WP-3 Improve and verify [x]
Agent: inline
Files: shared client and tests based on measurements
Do: Implement best justified change, verify using game and benchmark.
Check: build, tests, Quick Play, TCP, record Steam limits.
Result: Guest preview implemented and tested using shared movement, ordered ack and host snapshots. 262 tests, client build, Godot headless build, Quick Play and six final two-process TCP runs passed.
- Local guest first motion 18/15/17 ms. Delayed relay 14/14/14 ms. No stationary frame measured after motion in either set. Host movement confirmed.
- Tests cover ownership, stale acknowledgments, stop, pause, timeout, queued movement and immutable snapshot data. No protocol or save changes. Steam shares this path, live accounts and cross-platform replay unverified.

## Decisions
- Keep host authority and predict own ships. Lockstep command replay saves bytes but a strict barrier adds input delay and cross-platform replay has not been demonstrated.
## Open questions
- Large snapshot load remains. Explore efficient updates separately. No live Steam or on-screen latency measurement.
