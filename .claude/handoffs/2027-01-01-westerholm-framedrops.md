# Frame drops in the save "Westerholm 2027-01-01 20-04"

Status: active
Created: 2027-01-01 · Updated: 2027-01-01
Next step: measure the save with `--load-save --profile-frames` and find the sections with the spikes

## Goal

The user gets repeated strong frame drops while this small save is running. Find what costs the time and fix it.

## Acceptance criteria

- [ ] Cause of the drops shown with numbers, before and after on the same save
- [ ] Same picture and same game rules (simulation state hash unchanged)
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test passes

## Constraints

- Measure in an optimized build (`-p:Optimize=true --no-incremental`), one measurement at a time
- Simulation must not reference Godot and stays deterministic

## Context pointers

- `docs/technical/Platforms.md` "Performance test (DD-094)" – how to measure, earlier numbers
- `client/scripts/Core/FrameProfile.cs`, `client/scripts/Game/Benchmark.cs` – profilers
- Save: `%APPDATA%/Godot/app_userdata/Island Economy RTS/saves/Westerholm_2027-01-01_20-04_20270101_200455.iesave`

## Work packages

### WP-1 Measure and find the cause [ ]
Agent: inline

### WP-2 Fix and compare [ ]
Depends on: WP-1

## Decisions

## Open questions
