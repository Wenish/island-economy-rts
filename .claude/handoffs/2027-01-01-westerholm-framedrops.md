# Frame drops in the save "Westerholm 2027-01-01 20-04"

Status: done
Created: 2027-01-01 · Updated: 2027-01-01
Next step: none

## Goal

The user gets repeated strong frame drops while this small save is running. Find what costs the time and fix it.

## Acceptance criteria

- [x] Cause of the drops shown with numbers, before and after on the same save
- [x] Same picture and same game rules (simulation state hash unchanged)
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test passes

## Constraints

- Measure in an optimized build (`-p:Optimize=true --no-incremental`), one measurement at a time
- Simulation must not reference Godot and stays deterministic

## Context pointers

- `docs/technical/Platforms.md` "Performance test (DD-094)" – how to measure, earlier numbers
- `client/scripts/Core/FrameProfile.cs`, `client/scripts/Game/Benchmark.cs` – profilers
- Save: `%APPDATA%/Godot/app_userdata/Island Economy RTS/saves/Westerholm_2027-01-01_20-04_20270101_200455.iesave`

## Work packages

### WP-1 Measure and find the cause [x]
Agent: inline
Result: rendering is fine (about 500 FPS optimized). `LandNavigation.Recompute` ran over the whole 880×880 map after every layout change: 128 of 149 slow ticks in 6,000, 10 ms each, about 48 ms in the debug build of `tools/dev.ps1`.

### WP-2 Fix and compare [ ]
Depends on: WP-1
Result: `GridIndex.TakeChangedTiles` lists changed tiles, `LandNavigation` updates only those plus gates and breaches, components per changed island. State hashes unchanged (save 6,000 ticks, lategame 1,200 ticks). Numbers in `docs/technical/Platforms.md`. 2,004 tests and the smoke test pass, rendered lategame sections show no regression.

### WP-3 Guide at "Get bricks" [x]
Agent: inline
Result: the user saw the drops only with the guide open, WP-1 had measured without it. `GuideSites.HasSite("stonemason")` took about 200 to 290 ms after every layout change on the map. Fixed in `SettlementPlanner` (`HasFreeQuarry`, distance check before the walk) and `GuideSites.CheckSurroundings`. 2,011 tests and the smoke test pass, state hashes of save and lategame unchanged, guide answers equal to the old code in all 23 steps. New: `--guide=<step>`, profiler section "Guide".

## Decisions

## Open questions

- Left over, rare: long ship routes (up to 17 ms) and big AI decisions (about 20 ms), each for a single tick. Minimap bake 5 ms in the debug build, at most twice per second.
- One of three debug zoom runs after the fix had 4 hitches up to 207 ms outside all measured scripts, two repeats had none. Cause unknown.
