# Island Economy RTS

Project guidance and development conventions.

Version 0.0.1 is playable. See README.md for setup and docs/technical for decisions,
save compatibility, platform verification and unresolved limitations.

## Architecture

- `src/IslandEconomyRTS.Simulation` is the pure C# authoritative simulation. It must not reference Godot.
- `client` contains scenes, C# presentation scripts, assets, and the Godot project reference.
- `tests/IslandEconomyRTS.Tests` contains simulation, protocol, snapshot, save game, and local transport tests.
- Gameplay mutations belong in `GameSimulation` and commands (GDD §28.5); UI and visual nodes must only submit commands. Human players and AI use the same commands.
- A fixed 20 Hz simulation tick owns match state (§28.6). Slow systems (taxes, population growth, needs) may run on longer intervals. Rendering, camera and UI stay independent of tick and game speed (§28.11).
- Content is data-driven (§28.8): resources, tiers, needs, buildings, recipes, fertility, islands, ships, units, AI difficulty, events.
- Population is simulated aggregated per residence, not as individual entities (§28.9).
- Game state must be serializable and versioned for save games (§23), including multiplayer saves.

## Art direction

- The 3D world has one style (DD-088). Before touching models, shaders, terrain or light read `docs/art-direction/asset-production-guide.md`, colours come only from `ArtStyle`.
- Check every visual change in a picture: `tools/build/art-shots.sh <dir> "38,38,10" --art-lab=sheet:<building id>` (needs a window).

## Commands

Run from the repository root. The root solution covers simulation, networking, Steam, tools and tests. Godot uses `client/IslandEconomyRTS.Client.sln`.

- `dotnet test IslandEconomyRTS.slnx --nologo`
- `dotnet build IslandEconomyRTS.slnx --nologo`
- `dotnet build client/IslandEconomyRTS.Client.csproj --nologo`
- Godot headless build: `tools/godot/Godot_mono.app/Contents/MacOS/Godot --headless --editor --path client --build-solutions --quit`
- Godot headless launch: `tools/godot/Godot_mono.app/Contents/MacOS/Godot --headless --path client --quit-after 2`

- Godot Quick Play regression: `tools/godot/Godot_mono.app/Contents/MacOS/Godot --headless --path client -- --smoke-test`
- Chains scenario end-to-end test: `tools/godot/Godot_mono.app/Contents/MacOS/Godot --headless --path client -- --scenario chains --scenario-test` (add `--screenshot=<dir>` in a windowed run)
- Two-process TCP regression: `tools/build/network-smoke.sh` (set GODOT on other systems)
- Release profile: `dotnet run -c Release --project tools/Benchmark -- --profile`

## Implementation checks

- Use nullable C#, English identifiers and stable iteration. No wall-clock time or unseeded RNG in game rules.
- Register commands and validate ownership on the host. Add tests for success, rejection and save continuation.
- Put balance in Simulation/Content/Data and maps in Simulation/Content/Maps. Update embedded content validation and tests. Changes affect content hashes.
- Keep stable entity references and save between ticks. Review save and protocol versions for every serialized change.
- Verify client changes through a headless build and smoke test. Test network changes through both transports. Record native and Steam checks separately.

## Multiplayer and Platforms

- Use host-authoritative command processing (§28.7; lockstep is still an open alternative, don't rule it out).
- Player identity is derived from the session; never trust a command payload as authentication.
- Protocol data is explicitly encoded; never serialize native Godot objects or memory layouts.
- Steam-specific code must remain isolated from offline simulation and transport tests.
- Windows x86_64, macOS arm64 and x86_64, and Linux x86_64 are mandatory targets (§29).

## Working Mode

- For every non-trivial task (multi-step, more than 2 files, or needs exploration), use the `orchestrator` skill: write the goal and plan to `.claude/handoffs/<date>-<slug>.md` **before** implementing, delegate self-contained work packages to subagents (`task-worker`, `Explore`, `Plan`), and update the handoff after each package.
- At session start, check `.claude/handoffs/INDEX.md`. If a matching handoff is `[active]`, continue it with the `resume` skill. Don't rebuild context from scratch.
- Keep context small: never read `docs/GameDesignDocument.md` in full (3,500 lines; grep `^#` for the section, then read with offset/limit), filter build and test output (`verify` skill), and don't re-read files you just edited.
- Domain skills: `sim-feature` (gameplay rules and commands), `game-content` (data and balancing), `godot-client` (presentation), `netcode` (protocol, transport, Steam), `determinism-perf`, `gdd-spec` (spec docs from the GDD), `design-decision`, `verify`.

## Design Decisions

- Whenever the user settles a game design or gameplay question (a rule, value, scope, or direction), record it right away with the `design-decision` skill: add an entry to `docs/DesignDecisions.md` and update the GDD section or detail spec it affects. This applies even when it comes up as a side remark during another task.
- Brainstorming, questions, and your own proposals aren't decisions until the user confirms them.

## Anno 1602 Feature Matrix

- `docs/research/Anno1602-FeatureMatrix.md` lists the full scope of an Anno 1602 endless game and how far and how each feature is implemented here.
- Keep it current: whenever a feature is implemented, extended or removed, or a design decision changes how it works, update its row (status, "So hier", reference) in the same commit or right after.
- Deliberate differences from Anno 1602 get the status `bewusst anders` with a one-line reason and the DD reference. Never quietly mark a deviation as `umgesetzt`.
- New features that Anno 1602 doesn't have at all go into the matrix table "Neu im Rework": `geplant` when decided, `umgesetzt`/`teilweise` once code exists.

## Git

- Commit and push every repo change right away, without asking. Group commits by logical change (one topic per commit, not one commit per file and not one giant commit).
- Commit on the current branch and push to its upstream (`git push`, or `git push -u origin <branch>` the first time).
- Commit message: Conventional Commits in English, `<type>(<scope>): <summary>` (types: feat, fix, refactor, test, docs, chore, perf, build, ci). Add a body only if the why isn't obvious.
- **No co-author or "Generated with Claude" lines** in commits or PRs. `.claude/settings.json` sets the attribution to empty; never add them by hand either.
- This also applies to Codex, GitHub Copilot and any other AI tool: no `Co-authored-by: Copilot` (or similar) trailers. Check the commit message before committing and remove any such trailer.
- Only commit code once `verify` is green. If tests fail, don't commit. Fix them first, or tell the user.
- Stage files explicitly (`git add <paths>`), never `git add -A` blindly. Never commit secrets, `.env*`, build output, or `tools/godot/`.
- In orchestrated tasks, the orchestrator commits after each finished work package (including the handoff update). Subagents don't commit.
- Never force-push, rewrite pushed history, or delete branches unless the user asks. If a push is rejected, `git pull --rebase` once. If conflicts remain, stop and ask.
