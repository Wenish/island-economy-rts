# Diagnose one local 4x resync
Status: done
Created: 2026-12-16 · Updated: 2026-12-16
Next step: Check the next guest report for the retained time and reason.
## Goal
Distinguish divergent simulation from lag after a local macOS guest reported one resync around minute 12 at 4x.
## Acceptance criteria
- [x] Investigate logs, run long replay and distinguish known triggers.
- [x] Keep last cause and tick inspectable on guest after recovery.
## Constraints
Do not affect running games, alter rules or mask actual divergence.
## Context pointers
- ClientSession.RequestResync and PerformanceOverlay
## Work packages
### WP-1 Reproduction [x]
Agent: task-worker
Files: tests/IslandEconomyRTS.Tests/Networking/ReplayDurationTests.cs only
Do: Exercise real sessions over InProcessTransport at 4x through at least 17,000 ticks with construction/economy activity (AI or equivalent), periodic commands and compare guest vs host. Diagnose failures. Keep normal test suite fast.
Check: Filtered Release test.
Result: Added ReplayDurationTests.cs. Both filtered Release runs passed. Default 1,200 ticks (181 ms). ISLAND_LONG_REPLAY=1 dotnet test -c Release tests/IslandEconomyRTS.Tests --filter FullyQualifiedName~ReplayDurationTests completed 62,400 ticks (3 s), equivalent to 13 wall minutes at 4×. Host and guest agreed byte-for-byte with AI construction, 780 guest tax commands, a single initial snapshot and zero resyncs. Virtual clock, in-process transport and regular 50 ms polls exclude actual scheduling stalls or network delays. No local saves used.

### WP-2 Diagnostics [x]
Agent: inline
Files: session, client, tests and docs
Do: Inspect logs, correct supported defects, retain cause and tick, verify.
Check: solution, Godot and TCP smoke.
Result: Exact 60-step catch-up reproduced a redundant request despite identical states. Check for an actual extra queued step before requesting a snapshot. Remember guest reason and host tick in F7 and log sequence and reason. No protocol change.
- 274 tests including Release long replay, Godot headless build, Quick Play and two-process TCP passed. Read-only in-process continuation of two local multiplayer autosaves at 4x for 18,000 further ticks each had zero resyncs with identical final states.
## Decisions
- No inferred cause from counter alone.
## Open questions
- Existing logs cannot distinguish the original cause. Controlled replay does not reproduce specific inputs, rendering stalls or process scheduling.
