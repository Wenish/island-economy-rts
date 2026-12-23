---
name: verify
description: Build and test the project with token-efficient, filtered output, covering dotnet tests, the client build, and the Godot headless build. Use after any code change, before reporting a task done, and when the user asks to "test", "build", "check", or "verify".
argument-hint: "[sim|client|godot|all]"
---

# Verify (filtered output)

Run only what the change touched (`$ARGUMENTS`, default `all`). Show failures, never the full logs.
If a solution or project below doesn't exist yet, say so instead of reporting it as passed.

```bash
# sim / tests
DOTNET_CLI_UI_LANGUAGE=en dotnet test IslandEconomyRTS.slnx --nologo -v q 2>&1 | grep -E "error|Failed|Passed!|Failed!|Total tests" | head -40

# single test
DOTNET_CLI_UI_LANGUAGE=en dotnet test IslandEconomyRTS.slnx --nologo -v q --filter "FullyQualifiedName~<Name>" 2>&1 | tail -15

# client
DOTNET_CLI_UI_LANGUAGE=en dotnet build client/IslandEconomyRTS.Client.csproj --nologo -v q -clp:ErrorsOnly 2>&1 | tail -20

# godot (headless C# build of the Godot project)
tools/godot/Godot_mono.app/Contents/MacOS/Godot --headless --build-solutions --quit 2>&1 | grep -iE "error|SCRIPT ERROR" | head -20
```

Changes to shaders, light, renderers or simulation systems also need the performance test before and after (needs a window, nothing
else running): build with `-p:Optimize=true --no-incremental`, then `--scenario lategame --bench --quality=high --bench-quit
--bench-out=<new.json> --bench-compare=<old.json>`. It exits with 1 when a section got more than 10 % slower. See
`docs/technical/Platforms.md`.

`all` = sim + client. Add `godot` only when scenes or `.tscn`/`project.godot` changed.

## On failure

1. Show the first error only, with `path:line` and the message.
2. If the output got cut off, rerun just the failing test with `--filter`, not the whole suite.
3. Fix the root cause. Never skip, delete, or weaken a test to get green. If a test is
   wrong, say so and explain why.

## Reporting

One line per scope, e.g. `tests: 24 passed · client: builds · godot: not run (no scene changes)`.
If a scope wasn't run, say that. Don't claim it passed.
