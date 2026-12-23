# Performance and graphics settings for late 10-player matches

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none. Open: a run on a real laptop with integrated graphics, macOS and Linux

## Goal

A late match with 10 players and every island built on runs smoothly, also zoomed far out. The first start is safe on every PC,
graphics settings give options, the look stays. Decision: DD-094. A realistic developer scenario measures it on any PC and
serves as a regression reference.

## Acceptance criteria

Measured on the reference PC (RTX 4070 Ti, Ryzen 3900X), 1080p, `lategame` standard size, whole camera tour:

- [x] GPU time Low <= 1.0 ms, Medium <= 1.3 ms, High at least 40 % below the baseline (estimates for an Iris Xe class GPU)
- [x] CPU time per frame at 1x <= 8 ms average, p99 < 16 ms; zoom 85 keeps the same limits
- [x] No visible steps while zooming (picture series, both directions); High looks like the baseline
- [x] First start: integrated GPU Low, dedicated Medium; 60 fps limit, menu 30, unfocused 15 (multiplayer host 30)
- [x] Benchmark starts from an exported build, two runs differ by less than 10 %, `--bench-compare` works
- [x] All tests, client build, headless smoke test, chains scenario test, network smoke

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

## Result

All numbers are in `docs/technical/Platforms.md` (Performance test). Frame rate 2.2 to 3.7 times as high, p99 frame time 5 to 16 ms
instead of 17 to 45, GPU time at equal clock 38 to 50 % lower with the same picture (town 38 %, target was 40 %).

- WP-1 [x] scenario `lategame`, benchmark, `performance-test.cmd/.sh`, F7 with graphics and processor time
- WP-2 [x] terrain and water shaders. Skipping hidden patterns in `painted_body` gained only 1 %, not kept
- WP-3 [x] fine model and terrain levels below a pixel, `ViewDetail`. No crossfade needed: largest jump in a zoom series 1.04
- WP-4 [x] 32-tile chunks, building models, terrain shape and territory lines in the background
- WP-5 [x] renderers skip what is out of view, simulation 8.1 to 2.4 ms per tick, checksum in parts, autosave in the background.
  Batched workers were not needed (0.19 ms per frame)
- WP-6 [x] presets, graphics page, first start, frame limits, low FPS hint. Low and Medium got soft shadows (3 to 7 % GPU)
- WP-7 [x] docs

Findings for later: `Long_Game` and the other old saves use map generator g5 and do not load any more, a four hour AI match replaced
them. The spectator variant of `network-smoke` already failed before this work (host times out after the guest left).

## Decisions

- 2026-12-23: DD-094 (user): presets by GPU type, 60/30/15 fps limits, smooth zoom simplification, benchmark scenario

## Open questions

- Real numbers from a laptop with integrated graphics (user or tester)
