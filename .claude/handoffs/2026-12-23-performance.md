# Performance and graphics settings for late 10-player matches

Status: active
Created: 2026-12-23 · Updated: 2026-12-23
Next step: WP-1a, scenario `lategame`

## Goal

A late match with 10 players and every island built on runs smoothly, also zoomed far out. The first start is safe on every PC,
graphics settings give options, the look stays. Decision: DD-094. A realistic developer scenario measures it on any PC and
serves as a regression reference.

## Acceptance criteria

Measured on the reference PC (RTX 4070 Ti, Ryzen 3900X), 1080p, `lategame` standard size, whole camera tour:

- [ ] GPU time Low <= 1.0 ms, Medium <= 1.3 ms, High at least 40 % below the baseline (estimates for an Iris Xe class GPU)
- [ ] CPU time per frame at 1x <= 8 ms average, p99 < 16 ms; zoom 85 keeps the same limits
- [ ] No visible steps while zooming (picture series, both directions); High looks like the baseline
- [ ] First start: integrated GPU Low, dedicated Medium; 60 fps limit, menu 30, unfocused 15 (multiplayer host 30)
- [ ] Benchmark starts from an exported build, two runs differ by less than 10 %, `--bench-compare` works
- [ ] All tests, client build, headless smoke test, chains scenario test, network smoke

## Constraints

- High = today's picture. Read `docs/art-direction/asset-production-guide.md` before changing shaders or models, colours only from `ArtStyle`
- No simulation rule changes: `tools/Benchmark --bigmap save --save <path>` prints the same final hash
- Camera is orthographic: every object has the same scale, so a fixed zoom threshold switches everything at once
- Packages one after another. If a target is missed, report the number instead of lowering the look
- Not testable here: macOS, Linux, a real integrated GPU

## Context pointers

- `client/scripts/World/*Renderer.cs`, `client/scripts/World/Art/WorldLight.cs` – renderers and light
- Hard zoom steps today: `ArtStyle.FarTreeZoom` 44, `ArtStyle.MeadowDetailZoom` 52, `SmokeRenderer.MaxZoom` 60, `AmbientRenderer.MaxZoom` 60
- `client/assets/shaders/terrain.gdshader`, `water.gdshader`, `painted_body.gdshaderinc` – fragment cost
- `client/scripts/Core/FrameProfile.cs`, `client/scripts/Game/CameraShots.cs` – profiler and camera tour pattern
- `client/scripts/Core/AppSettings.cs`, `client/scripts/Menu/SettingsScreen.cs` – settings
- `src/IslandEconomyRTS.Simulation/Scenarios/ScenarioCatalog.cs` – scenarios, `BuildChains`, `Performance`
- Reference save: `Long_Game_20261220_192314.iesave` in the user's saves (10 players, 1,624 buildings, older than the new art)

## Work packages

### WP-1a Scenario `lategame` [ ]
Files: `Scenarios/ScenarioCatalog.LateGame.cs`, `ScenarioCatalog.cs`, tests
Do: 10 players, every settleable island built on, about 3,000 buildings, 400 carts, 120 ships, 300 units, war, fires, sites; size "maximum" 8,000
Check: scenario tests (deterministic, 10 players, all islands, minimum counts)

### WP-1b Benchmark in the client [ ]
Files: `Game/Benchmark*.cs`, `Core/FrameProfile.cs`, `Core/LaunchOptions.cs`, `UI/PerformanceOverlay.cs`, export scripts
Do: `--bench`, `--quality`, `--bench-compare`, result screen and JSON (no personal data), `performance-test.cmd/.sh`, GPU/CPU time in F7
Check: two runs within 10 %, baseline numbers and reference pictures recorded

### WP-2 Cheaper shaders, same picture [ ]
### WP-3 Smooth simplification while zooming out (`World/ViewDetail.cs`, LODs, crossfade, staggered, gradual thinning, simple shadow meshes) [ ]
### WP-4 Smaller chunks, split map-wide MultiMeshes, prepare building meshes in portions [ ]
### WP-5 Less CPU work per frame (shared view culling, batched workers, incremental scatter and maps) [ ]
### WP-6 Graphics settings, first start, frame limits, hint, tuning [ ]
### WP-7 Docs (Platforms, art guide, matrix, play guide, verify skill) [ ]

## Decisions

- 2026-12-23: DD-094 (user): presets by GPU type, 60/30/15 fps limits, smooth zoom simplification, benchmark scenario

## Open questions

- Real numbers from a laptop with integrated graphics (user or tester)
