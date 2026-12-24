# Day/night cycle and weather

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-9 benchmark, readability of markers, docs, feature matrix

## Goal

Colourful day/night cycle and occasional weather (rain, fog, storm, no winter) as two separate systems that combine freely,
both switchable in the debug panel. Presentation only (DD-117).

## Acceptance criteria

- [x] Clear afternoon looks as before (pictures with `--freeze` before and after)
- [x] Debug panel: time, weather, presets, back to automatic
- [x] Settings: "Day and night cycle", "Weather"
- [x] Same time and weather for all players and after loading (derived from seed and tick)
- [ ] Clear weather at most 3 % slower, worst weather at most 15 % slower (`--bench`)
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test green

## Constraints

- No change to simulation, saves, protocol, content hash
- Colours only in `ArtStyle`; no bloom; markers and build preview stay readable in every mood
- 40 min per day at 1x, driven by game time; no sound; automated runs stay on clear afternoon unless `--atmosphere` is given

## Context pointers

- `client/scripts/World/Art/WorldLight.cs` sun and environment
- `client/scripts/World/Art/TerrainMaps.cs` per-tile textures, pattern for the light map
- `client/assets/shaders/` all world shaders; custom `light()` functions, no specular
- `client/scripts/Game/CameraShots.cs`, `tools/build/art-shots.sh` pictures

## Work packages (one after another, inline because all need judging pictures)

- WP-1 decision and docs [x]
- WP-2 core: schedule, mixer, shader globals, start option, tests [x]
- WP-3 debug panel, settings [x]
- WP-4 times of day: light, sea, glitter, unlit effects [x]
- WP-5 night: windows, light map, ship lanterns [x]
- WP-6 fog, cloud shadows [x]
- WP-7 rain, wet surfaces [x]
- WP-8 storm: wind, sea, lightning [x]
- WP-9 tuning, benchmark, docs, feature matrix [ ]

## Decisions

- 2026-12-24: DD-117 (user: game time, 40 min, two settings, no sound)

## Open questions

- macOS and Linux cannot be checked here
