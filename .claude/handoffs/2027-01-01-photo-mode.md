# Photo mode: painted skies, free camera, camera paths

Status: done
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
- Packages 1 to 3 (`81e41ca`): camera, sky, world seen flat.
- Clouds repainted after feedback from the user (`f1d440d`): first too many small balls, then a melted surface that looked like crumpled paper,
  now few large soft dabs.
- Packages 4 and 5 (`0655350`): panel, glow, blur, paths, `trailer.sh`. The size of a recording comes from the project settings only, so the script
  writes `client/override.cfg` while it runs.
- Checks: 1989 tests, smoke test with a step for F6, normal view unchanged in six moods (mean below 0.01), a ride of 10 seconds without jumps,
  4K pictures.
- Performance (RTX 4070 Ti, lategame, 1920 x 1080, High): normal view 228 and 213 FPS before, 235 and 222 after. Camera path in the photo mode
  134 FPS on High, 123 on Low.
- Open: macOS and Linux are not checked. MP4 output of `trailer.sh` is not checked (no ffmpeg here). Walls and smoke close to the eye are plain.
