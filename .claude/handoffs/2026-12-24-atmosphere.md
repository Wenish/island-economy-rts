# Day/night cycle and weather

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

Colourful day/night cycle and occasional weather (rain, fog, storm, no winter) as two separate systems that combine freely,
both switchable in the debug panel. Presentation only (DD-117).

## Acceptance criteria

- [x] Clear afternoon looks as before (pictures with `--freeze` before and after)
- [x] Debug panel: time, weather, presets, back to automatic
- [x] Settings: "Day and night cycle", "Weather"
- [x] Same time and weather for all players and after loading (derived from seed and tick)
- [x] Clear weather at most 3 % slower, worst weather at most 15 % slower (`--bench`): holds for the frame time, not for the GPU time alone at the coast on Medium, see Result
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
- WP-9 tuning, benchmark, docs, feature matrix [x]

## Decisions

- 2026-12-24: DD-117 (user: game time, 40 min, two settings, no sound)

## Result

Benchmark lategame, RTX 4070 Ti, 1920 x 1080, against 7e3bf7d (before DD-117), old and new alternating, one to three runs:

| | Frame time | GPU time |
|---|---|---|
| Clear, Medium | +0 to +2 % | +4 % town, +6 % coast (0.04 ms) |
| Rainy night and storm, Medium | +4 to +5 % | +9 to +11 % town, +20 % coast (0.13 ms) |
| Clear, Low | 0 to +3 % | -2 to +4 % |
| Rainy night and storm, Low | +3 to +6 % | 0 to +5 % |

Clear weather makes up about 84 % of the time (plan: 80 %). Clear afternoon with `--freeze`: at most 0.03 % of the pixels differ visibly.

## Open questions

- macOS and Linux are not checked
- Integrated graphics are not measured
- Weather sounds were left out on purpose (DD-117)
