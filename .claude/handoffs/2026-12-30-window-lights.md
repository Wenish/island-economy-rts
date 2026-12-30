# Window lights follow the night
Status: done
Created: 2026-12-30
Next step: Complete.
## Goal and acceptance criteria
Only a part of the windows is lit at night: most in the evening, few deep in the night, some more before dawn but far fewer than in the evening. All clients see the same without network code. The afternoon picture stays the same.
## Constraints
Presentation only. Follows from tick and building position. Integer hash in the shader, float hashes differ between GPUs. Lanterns and light pools (`Lamps`) stay as they are.
## Context pointers
client/scripts/World/Atmosphere (AtmosphereSchedule, DayPhases, WeatherLook, Atmosphere), client/assets/shaders/painted_body.gdshaderinc
## Work packages
### WP-1 [x]
Curve `WindowsAt`, global `air_windows`, shader, tests, docs (DD-148), pictures, bench.
Result: Pictures of the test island and the lategame town at 19:24 to 05:24 and in a storm match the curve, two runs show the same windows, the afternoon is unchanged apart from a few antialiasing pixels. Tests, client build, Godot build and smoke passed. Bench on an RTX 4070 Ti, alternating runs: about 2 % more GPU time, below the spread between equal runs (7 %). Not compared on a second GPU.
## Decisions
Two independent groups: people still awake and people already up. Dark weather lights windows only by day.
## Open questions
None.
