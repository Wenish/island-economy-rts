# Client end-to-end test for the production chains scenario

Status: active
Created: 2026-12-17 · Updated: 2026-12-17
Next step: WP-1 (task-worker), then WP-2 inline (windowed run + screenshot review).

## Goal
User asked to test scenario 9 `chains` with a test. Add a client-side scenario test that launches the real Godot client with the scenario and checks it end to end, headless (CI) and windowed with screenshots for a visual check.

## Acceptance criteria
- [ ] `Godot --headless --path client -- --scenario chains --scenario-test` loads the scenario in the normal match scene, runs at high speed for ~4 game minutes and exits 0 with a summary line `SCENARIO TEST PASSED ...`, non-zero on failure with the reason.
- [ ] Checks: per player (human 1, AI 2) every end good produced (cloth, bricks, flour, food, iron, tools, alcohol: compare settlement inventories + building output against the start, like tests/IslandEconomyRTS.Tests/Scenarios/ChainsScenarioTests.cs); at least one processor carrier and one stonemason figure is visible in BuildingRenderer at some sampled frame (renderer Miner root visible, for the local player's buildings); a carrier was seen on a diagonal step (two consecutive samples with dx and dy both changing) — soft check, log only if never seen; BuildingPanel opened on the weaver shows carrier text ("Fetches"/carrier status) and the stonemason panel shows the walking range; AI issued no rejected commands; no unhandled exceptions.
- [ ] With `--screenshot=<dir or png prefix>` in a windowed run: save PNGs with the camera centred on (a) the weaver + sheep farms, (b) quarry + stonemasons, (c) grain farm → windmill → bakery, (d) the AI's island, each at a moment a walker is outside.
- [ ] Documented in docs/GettingStarted.md (scenario section) and CLAUDE.md commands list (one line).
- [ ] Existing smoke test, client build, Godot build still green.

## Constraints
- Client only uses public sim API; no gameplay mutation except normal commands and game speed. Reuse SmokeTest patterns (step machine in _Process, GameRoot hook at GameRoot.cs:102-104, LaunchOptions). New file client/scripts/Game/ScenarioTest.cs.

## Context pointers
- client/scripts/Game/SmokeTest.cs (step machine, panel/tool checks), client/scripts/Game/GameRoot.cs:95-110, client/scripts/Core/LaunchOptions.cs, client/scripts/Game/NetworkSmoke.cs:105-120 (screenshot code)
- client/scripts/World/BuildingRenderer.cs (Miner, entries), client/scripts/UI/Panels/BuildingPanel.cs, camera controller in client/scripts (grep Camera)
- tests/IslandEconomyRTS.Tests/Scenarios/ChainsScenarioTests.cs (what to count)

## Work packages
### WP-1 Client scenario test [ ]
Agent: task-worker. Files: client/scripts/Game/ScenarioTest.cs (new), GameRoot.cs, LaunchOptions.cs, small test hooks in renderer/panel if needed, docs lines.
Check: client build, Godot build, smoke test, headless scenario test run; also one windowed run with --screenshot into the scratchpad /private/tmp/claude-501/s/139148513287/scratchpad/shots/ if a display is available.
Result:
### WP-2 Visual review [ ]
Inline: look at screenshots, report.
Result:
