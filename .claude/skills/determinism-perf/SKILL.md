---
name: determinism-perf
description: Audit or improve simulation determinism and performance, such as desync risks, RNG use, iteration order, float math, per-tick allocations, ship/road pathfinding cost, or scaling to 8,000 buildings, 50,000+ aggregated residents and 200 ships at 20 Hz. Use for "performance", "profiling", "desync", "checksum", "benchmark", "scaling", or before choosing lockstep (GDD §28.6–28.7, §28.9, §28.12).
---

# Determinism and performance

## Determinism checklist (sim code only)

Grep with `grep -rnE "<pattern>" src/IslandEconomyRTS.Simulation` and judge each hit:

| Risk | Pattern | Fix |
|---|---|---|
| Unseeded or shared RNG | `new Random\(\)`, `Random.Shared` | only the seeded RNG owned by `GameSimulation` (also for world generation, events, AI) |
| Wall-clock time | `DateTime`, `Stopwatch`, `Environment.TickCount` | use `Tick` (game speed scales ticks, not wall time) |
| Unordered iteration that affects results | `foreach .* in _entities`, `HashSet`, `.Values` | iterate in sorted id order where the order matters (job assignment, trade route order, market purchases) |
| Float drift across platforms | `double`, `float`, `Math.Sqrt` in gameplay rules | fine for host-authoritative. Note it for lockstep (fixed-point later) |
| Parallelism | `Parallel.`, `Task.Run` | not inside the tick |
| Engine dependency | `Godot` | forbidden in sim |

`Dictionary<int,T>` enumeration order holds in practice when the inserts and removes are the same,
but it isn't guaranteed. Flag it and don't rewrite everything. Add a state checksum test first
(two sims, same seed and commands, N ticks, compare the checksum). Do the same for save → load →
continue vs. continue without save.

## Performance workflow

1. **Measure first.** Write a benchmark test or a small console harness in `tests/` that sets up a
   realistic world (e.g. 4 players, 16–32 islands, 500 / 2,000 / 8,000 buildings, 50 ships per player)
   and times M ticks. Report ms/tick (budget: 50 ms at 20 Hz, aim for < 10 ms).
   Use Release builds: `dotnet test -c Release --filter <Name>`.
2. Find the hot spots: per-tick LINQ, `ToList()` or allocations in loops, O(n²) searches for the
   nearest warehouse/market, full road-network or territory recalculation on every building change,
   per-cart or per-ship A* every tick, per-resident simulation instead of per-residence aggregates.
3. Typical fixes: a spatial grid per island, cached road paths and service coverage with
   invalidation on road/building changes, a coarse maritime nav grid, update intervals per
   subsystem (taxes, growth, needs, economy AI don't need 20 Hz, §28.6), pooled lists,
   struct-of-arrays for hot data.
4. Measure again and put before/after numbers in the handoff.

Don't optimize without a number that shows the problem.
