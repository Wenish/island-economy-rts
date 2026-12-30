# Road joins
Status: done
Created: 2026-12-30
Follow-up: repeat the performance comparison with no other game client running.
## Goal
Improve adjoining road surfaces including quay.
## Acceptance criteria
- Continuous adjacent and mixed surfaces, verified visually, tests and client green.
## Constraints
Presentation only, preserve ArtStyle.
## Context pointers
client/scripts/World/RoadRenderer.cs and Art/RoadMeshes.cs
## Work packages
### WP-0 [x] Explore
Identify all road variants and visual test options, read only. Check against content and client references.
Result: TerrainMaps.cs:272 and terrain.gdshader:73 split surface coverage. ArtLab.FillCoast covers all except Plaza3.
### WP-1 [x] Inline
Improve meshes and renderer, update matrix, verify builds, tests, pictures and benchmark.
Result: Unified terrain coverage, world-space cobbles and deck clearance. Quays and bridges omit internal barriers. Bridge meshes cached by kind and exposed sides to avoid extra draws.
Checked ArtLab coast at 14,11 / 18,32 / 33,18 / 27,29 / 23,24 and overview 19,19. Client and headless editor built, smoke passed, 1814 tests passed.
Performance: initial separate rails exceeded the far view p95 threshold twice. Merged meshes reduced far draws from 973 to 966 and p95 from 8.33 to 7.88 ms vs 7.42 baseline. Battle and mountain exceeded tolerance on first merged run. Another game client running throughout.
Warm repeat only flagged far GPU 1.89 to 2.09 ms. Logs and captures in %TEMP%/roadjoins. User requested commit and push with this benchmark result outstanding.
