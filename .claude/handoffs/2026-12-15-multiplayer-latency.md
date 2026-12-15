# Guest ship responsiveness
Status: active
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Benchmark real sessions and alternative input timing before runtime edits.

## Goal
Benchmark lockstep vs host with prediction and improve guest ship control for Direct Connect and Steam based on results.
## Acceptance criteria
- [ ] Reproducible latency and load comparison with assumptions and limits.
- [ ] Verified improvement across shared match path, authority and feedback preserved.
## Constraints
Measure first. No new trust in payloads, no gameplay changes, no Steam dependency for offline tests.
## Context pointers
- HostSession.cs:140 and ClientSession.cs:104 — command snapshots and interpolation
- ShipRenderer.cs:55 and SimDriver.cs:207 — guest presentation
## Work packages
### WP-1 Simulation load benchmark [ ]
Agent: task-worker
Files: tools/Benchmark/NetworkLoad.cs, Program.cs, Benchmark.csproj only
Do: Add --network-load Release benchmark for simulation CPU, full snapshot bytes and encode/decode/rebuild vs actual command stream cost for lockstep, compare repeated simulation state checksums. Reuse existing realistic load fixtures, keep concise. Include slow peer implications and limitations in result.
Check: Run benchmark, report measured numbers.
Result:

### WP-2 Input latency benchmark [ ]
Agent: inline
Files: tools/Benchmark/Latency.cs and benchmark entry point
Do: Compare baseline, host prediction, lockstep timing under latency/jitter/slow participant.
Check: Release run, full tests.
Result:

### WP-3 Improve and verify [ ]
Agent: inline
Files: shared client and tests based on measurements
Do: Implement best justified change, verify using game and benchmark.
Check: build, tests, Quick Play, TCP, record Steam limits.
Result:

## Decisions
- Compare before changing runtime.
## Open questions
- Which approach improves local feedback safely?
