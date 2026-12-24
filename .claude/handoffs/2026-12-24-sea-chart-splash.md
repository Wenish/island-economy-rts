# Start picture and loading screen as an old sea chart

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

The game shows its own picture instead of the Godot logo while it starts, and the same sea chart with a sailing ship as progress while a match loads (DD-119).

## Acceptance criteria

- [x] Boot splash is the sea chart, it fades into the main menu without a jump
- [x] Starting or loading a match shows the chart at once, the ship moves on with every step, then it fades into the game
- [x] Errors while loading stay visible in the menu
- [x] Looks right at 1920 x 1080, 2560 x 1080, 1920 x 1200 and 1280 x 720
- [x] Tests, client build, Godot build, smoke test, chains test and network smoke pass

## Constraints

- Client only. The start of a match stays synchronous (network sessions change owner during the scene change).
- Nothing of it in headless or automated runs.
- One drawing for both (`SeaChart`), islands shared with `MenuBackdrop`.
- `NetworkSmoke.cs` and `EconomyWindow.*.cs` had foreign uncommitted changes at the start: do not touch or commit them.

## Work packages

### WP-1 SeaChart, `--splash-shots`, boot splash, fade into the menu [x]
Agent: inline

### WP-2 LoadingScreen in MatchLauncher, MatchSetupScreen and GameRoot [x]
Agent: inline

### WP-3 DD-119, feature matrix, UI design README [x]
Agent: inline

## Result

- Look changed on request while working: hand-drawn old map on paper instead of the dark chart.
- Every loading step paints with `RenderingServer.ForceDraw`, because building a match blocks the main thread.
- Checked in a window at 3440 x 1440: splash, fade into the menu, broken save, Quick Play, restart, back to the menu. Tests 1632 passed, smoke, chains and network smoke passed.
- The Windows release export shows the picture too. Not checked: macOS and Linux.
