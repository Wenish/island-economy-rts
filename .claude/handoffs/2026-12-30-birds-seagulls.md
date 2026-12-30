# Quieter birds loop and shore seagulls

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: —

## Goal

The birds ambience loop has a loud single bird that repeats too often. Turn those peaks down and make the call rarer. Add CC0 seagull ambience when the camera is near the shore over the circling gulls.

## Acceptance criteria

- [x] Birds loop stays (DD-137); loud single-bird peaks are quieter; the remaining loud call is not on every ~24 s pass
- [x] Seagulls play near the shore / circling gulls by day, fade inland, at night, in storm, and when zoomed out
- [x] CC0 licenses recorded; F9 lists `ambience/gulls`
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke stays silent

## Constraints

- Client never changes game state; audio is presentation only
- All audio CC0; loops seamless with `loop=true`
- Do not invent Godot `uid://` values
- GDD §27.1, §27.5; DD-135, DD-137

## Context pointers

- `client/assets/audio/ambience/birds.ogg` – now 69.1 s
- `client/assets/audio/ambience/gulls.ogg` – 69.6 s cliff flock loop
- `client/scripts/Audio/WorldMix.cs` – AmbienceMix
- `client/scripts/Audio/AmbienceMixer.cs` – beach sample
- DD-140

## Work packages

### WP-1 Birds loop [x]
Agent: inline
Files: `client/assets/audio/ambience/birds.ogg`, `LICENSES.md`
Result: Loud peaks ducked ~6–8 dB; 23.5 s loop rebuilt to 69.1 s so the standout call is not on every pass.

### WP-2 Seagulls layer [x]
Agent: inline
Files: `gulls.ogg`, SoundCatalog, WorldMix, AmbienceMixer, AudioTests, SettingsScreen, licenses
Result: CC0 cliff flock loop; mix from beach in view; F9 layer `ambience/gulls`.

### WP-3 Docs and verify [x]
Agent: inline
Files: DesignDecisions, GDD, feature matrix, handoff/INDEX
Result: DD-140, GDD 0.91. tests 1807 passed · client builds · Godot headless build · smoke passed. Not auditioned in a window.

## Decisions

- 2026-12-30: Keep the birds loop; quiet the loud call and make it rarer; seagulls at the shore — user request, DD-140

## Open questions

- None
