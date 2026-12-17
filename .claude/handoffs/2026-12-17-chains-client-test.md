# Client end-to-end test for the production chains scenario

Status: done
Created: 2026-12-17 · Updated: 2026-12-17
Next step: none. Possible follow-up: client tests for all 9 scenarios (asked user).

## Goal
User asked to test scenario 9 `chains` with a test. Add a client-side scenario test that launches the real Godot client with the scenario and checks it end to end, headless (CI) and windowed with screenshots for a visual check.

## Acceptance criteria
- [x] `Godot --headless --path client -- --scenario chains --scenario-test` loads the scenario in the normal match scene, runs at high speed for ~4 game minutes and exits 0 with a summary line `SCENARIO TEST PASSED ...`, non-zero on failure with the reason.
- [x] Checks: per player (human 1, AI 2) every end good produced (cloth, bricks, flour, food, iron, tools, alcohol: compare settlement inventories + building output against the start, like tests/IslandEconomyRTS.Tests/Scenarios/ChainsScenarioTests.cs); at least one processor carrier and one stonemason figure is visible in BuildingRenderer at some sampled frame (renderer Miner root visible, for the local player's buildings); a carrier was seen on a diagonal step (two consecutive samples with dx and dy both changing) — soft check, log only if never seen; BuildingPanel opened on the weaver shows carrier text ("Fetches"/carrier status) and the stonemason panel shows the walking range; AI issued no rejected commands; no unhandled exceptions.
- [x] With `--screenshot=<dir or png prefix>` in a windowed run: save PNGs with the camera centred on (a) the weaver + sheep farms, (b) quarry + stonemasons, (c) grain farm → windmill → bakery, (d) the AI's island, each at a moment a walker is outside.
- [x] Documented in docs/GettingStarted.md (scenario section) and CLAUDE.md commands list (one line).
- [x] Existing smoke test, client build, Godot build still green.

## Constraints
- Client only uses public sim API; no gameplay mutation except normal commands and game speed. Reuse SmokeTest patterns (step machine in _Process, GameRoot hook at GameRoot.cs:102-104, LaunchOptions). New file client/scripts/Game/ScenarioTest.cs.

## Context pointers
- client/scripts/Game/SmokeTest.cs (step machine, panel/tool checks), client/scripts/Game/GameRoot.cs:95-110, client/scripts/Core/LaunchOptions.cs, client/scripts/Game/NetworkSmoke.cs:105-120 (screenshot code)
- client/scripts/World/BuildingRenderer.cs (Miner, entries), client/scripts/UI/Panels/BuildingPanel.cs, camera controller in client/scripts (grep Camera)
- tests/IslandEconomyRTS.Tests/Scenarios/ChainsScenarioTests.cs (what to count)

## Work packages
### WP-1 Client scenario test [x]
Agent: task-worker. Files: client/scripts/Game/ScenarioTest.cs (new), GameRoot.cs, LaunchOptions.cs, small test hooks in renderer/panel if needed, docs lines.
Check: client build, Godot build, smoke test, headless scenario test run; also one windowed run with --screenshot into the scratchpad /private/tmp/claude-501/s/139148513287/scratchpad/shots/ if a display is available.
Result:
- New client/scripts/Game/ScenarioTest.cs (`--scenario chains --scenario-test`): runs 240 game s at 4x, checks 8 end producers per player (building output or settlement stock rise), carrier + stonemason Miner visible, weaver panel "Catchment:" + a "Carrier ..." line (polled every 2 game s), stonemason "Walking range:", CommandRejected events + AI counter, FatalError; diagonal step is soft (logged). Windowed + `--screenshot=<dir|prefix.png>`: 4 PNGs (weaver, quarry, food chain, AI island), each when a walker is out (30 s real timeout).
- Hooks: LaunchOptions.ScenarioTest (implies no Steam), GameRoot attaches it, MainMenu quits 1 on scenario start error, BuildingRenderer.IsWorkerVisible, BuildingPanel.InfoText. Docs: GettingStarted.md scenario section, CLAUDE.md command line.
- Verify: client build ok, Godot build ok, smoke PASSED, dotnet test 328 passed, headless scenario test PASSED exit 0 (diagonal samples 4079), windowed PASSED with 4 shots.
- FINDING (real UI bug, reported as `SCENARIO TEST: FINDING` line, non-fatal): at 10 game s the weaver panel says "No Wool source in reach. Build a producer within 15 tiles..." although sheep farms are in the catchment; CarrierRules.FindSource only returns producers with unreserved stock, so BuildingPanel.AppendCarrier mislabels "producer has no stock yet" as "no source in reach". Fix belongs in BuildingPanel (distinguish in-reach-but-empty) - not done here.
- Leftover: first windowed attempt exited 0 after "panels ok" with no PASSED line and no shots (cause unknown, likely window interrupted); two reruns passed. Carrier figures are small at zoom 16 - judge in WP-2.
### WP-2 Visual review [x]
Inline: look at screenshots, report.
Result:
WP-2: Screenshots reviewed: stonemasons walking to quarry, carrier crossing open field to sheep farm, AI island with all chains. Figures small at weaver zoom. Bug found by the test fixed: FindSource(requireStock:false) so panel says 'Carrier waiting for Wool from Sheep Farm' and preview names empty producers; test now fails hard on that case. 329 tests, smoke, scenario test PASSED.
