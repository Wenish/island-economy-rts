# Hybrid command replication
Status: done
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Live Steam and mixed-platform validation with separate accounts when available.
## Goal
Benchmark host-ordered replay with independent guest progress, immediate local prediction, checksums and recovery. Switch both transports if the prototype wins.
## Acceptance criteria
- [x] Repeated states agree including AI, pause and speed. Lagging peers never block host. Detect and repair divergence.
- [x] Compare real sessions and traffic under load, verify tests, client, Godot and TCP.
## Constraints
Session identity, validated host order, bounded decoding. No save changes. Local prediction stays separate from confirmed state.
## Context pointers
- HostSession.TickOnce, ClientSession.Poll, SimDriver.ProcessClient, tools/Benchmark/NetworkLoad.cs
## Work packages
### WP-1 Protocol [x]
Agent: task-worker
Files: src/IslandEconomyRTS.Networking/Protocol/*.cs and tests/IslandEconomyRTS.Tests/Networking/MessageCodecTests.cs
Do: Bump version. Add ReplayCommand(int PlayerId, byte[] CommandJson), ReplayMessage(long Tick, uint Sequence, byte Speed, ReplayCommand[] Commands, byte[] Checksum) and ResyncRequestMessage() records. Checksum length 0 or 32. Bound to ProtocolConstants.MaxReplayCommands = 256, per-command MaxCommandBytes. Use existing codec style, protect malformed counts, lengths and truncation. No Welcome changes.
Check: codec tests including wrong version, roundtrip, malformed messages.
Result: Protocol v2 adds Replay (11) and ResyncRequest (12), bounded commands and optional 32-byte checksum. Welcome and Reject unchanged. All 23 MessageCodecTests passed including truncation, version, round trip, malformed lengths and count limits.

### WP-2 Session prototype [x]
Agent: inline
Files: sessions, simulation command queue hook, session tests.
Do: Opt-in replay with checksum and per-guest recovery.
Check: In-process and TCP tests.
Result: Host emits accepted commands per step. Each guest replays on the same simulation pipeline, verifies SHA256 every 40 advanced ticks and repairs only itself. Two requests within ten seconds trigger individual snapshot fallback. 269 tests, solution, client, headless build, Quick Play and baseline TCP passed.

### WP-3 Comparative benchmark [x]
Agent: task-worker
Files: tools/Benchmark/Hybrid.cs only
Do: Implement internal static class Hybrid with public static int Run() comparing actual HostSession and ClientSession using InProcessTransport, real commands, scenarios 500/2000/8000, tick p95 and total CPU host and guest, actual sent bytes/s, verify state equality, test stalled guest catching up. Use HostSessionOptions { UseReplay = true/false }, ClientSessionOptions { Content = content, ContentHash = content.ContentHash }, ClientSession.Replica (GameSimulation? for replay only), Latest for snapshot-only baseline, rebuild baseline as in SimDriver. Reliable ordered replay, Poll up to 12 steps. No other files.
Check: Release run after prototype ready.
Result: Hybrid.cs prepared. Identical serialized sandbox start with 200 ships, 20 routes and one guest-controlled ship. In-memory virtual 1×, 40 warmup and 200 timed ticks, 2 guest orders/s aligned with normal snapshot cadence. Separate per-side execution totals, p95, max and sent B/s. Checks acknowledgements, state equality after timing and after 20 stalled guest ticks, no unexpected replay fallback, final SHA256 across modes. Excludes socket, UI and rendering work. Release comparison passed twice. Final run 516/2060/8234 buildings host B/s 140138/435617/1621149 vs 780/784/785. Large world guest p95 39.12 → 1.02 ms, host p95 15.58 → 0.92 ms, catch-up 114.12 → 8.17 ms. All state checks passed.

### WP-4 Integration [x]
Agent: inline
Files: client, tests, docs
Do: Decide from measurements. If successful enable shared transport path and update docs.
Check: Full verification, two-process TCP.
Result: Enabled for Direct Connect and Steam in MatchLauncher. SimDriver renders persistent replica with per-tick pose capture, F8 reports resyncs. Protocol v2 required on both ends, save format unchanged.
- 269 tests, solution, client build, Godot headless build, Quick Play and TCP passed. Final local run 21 ms to movement. Delayed TCP proxy runs 16/16/11 ms. First 42 steps used one snapshot with zero resyncs and no stationary samples after first motion. Proxy observed connection loss during teardown, both endpoints passed.
- Only own ship motion is speculative, economic state follows accepted commands. Recovery uses host snapshots.
## Decisions
- DD-004, measure before default switch.
- Adopt hybrid for both transports based on lower bandwidth, frame costs and catch-up times at all sizes.
## Open questions
- Cross-platform and Steam relay behaviour remain unverified.
