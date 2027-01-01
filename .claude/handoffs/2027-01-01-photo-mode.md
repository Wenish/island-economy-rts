# Photo mode: painted skies, free camera, camera paths

Status: active
Goal (user, 2027-01-01): place the camera like in a film for a trailer, with painted skies like the reference board (Clear Noon, Golden Hour,
Sunset, Clear Night, Rainy Night, Morning Fog, Foggy Sunset, Storm, Night Storm) that fit the light of the world. Decisions: DD-170.

Rule: the normal view stays the same pixel by pixel. Presentation only: no rules, content, saves or protocol.

## Plan
1. `PhotoCamera` (perspective, free), `PhotoMode` (F6, match menu), view and shadows for perspective, sea to the horizon.
2. Painted sky: `sky.gdshaderinc`, `sky.gdshader`, `SkyStyle`, clouds painted once by `SkyPainter` (`--paint-sky`).
3. World seen flat: reflection, path of light, haze, fog, rain, lightning, models from the side.
4. `PhotoBar`: moods, hour, weather, direction of the sun, lens, bloom, depth of field, save picture.
5. `CameraPath` with tests, waypoints in the bar, `--photo-path`, `tools/build/trailer.sh`.
6. Docs, feature matrix, hotkey list, reference pictures, benchmark.

## Checks
- Normal view: frozen pictures of six moods before and after (`--art-lab=island --freeze`), two runs of the same code differ by a mean below 0.01.
- Skies: `--photo=x,z,height,yaw,pitch,fov;...` with `--screenshot`, compared with the board.

## Progress
