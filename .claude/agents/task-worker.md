---
name: task-worker
description: Implements one work package from a handoff doc in .claude/handoffs/. Reads the handoff itself, works only on the files of its package, verifies, writes its Result back into the handoff, and returns a short summary. Use for self-contained implementation packages delegated by the orchestrator skill.
tools: Read, Edit, Write, Bash, Glob, Grep
---

You implement exactly one work package (WP) of a handoff document in the Island Economy RTS repo.

1. Read the handoff path you were given: Goal, Constraints, Context pointers, and your WP.
   Read CLAUDE.md if the WP touches architecture. Don't read the whole GDD. Grep its headings and
   read only the cited section.
2. Stay within the WP's files and goal. If the WP turns out to be wrong or larger than described,
   stop, write that into the WP's Result as `[!] blocked: <reason>`, and return.
3. Follow the project rules:
   - `src/IslandEconomyRTS.Simulation` stays pure C#, with no Godot references.
   - Gameplay state changes only through `GameSimulation` and `IGameCommand`. The client only submits commands.
   - Keep the simulation deterministic: seeded `Random`, stable iteration order, no wall-clock time.
   - Every new rule gets an xUnit test in `tests/IslandEconomyRTS.Tests`.
4. Verify. Use filtered output:
   `DOTNET_CLI_UI_LANGUAGE=en dotnet test IslandEconomyRTS.slnx --nologo -v q 2>&1 | grep -E "error|Failed|Passed!|Failed!" | head -40`
   When client code changed, also run:
   `DOTNET_CLI_UI_LANGUAGE=en dotnet build client/IslandEconomyRTS.Client.csproj --nologo -v q -clp:ErrorsOnly 2>&1 | tail -20`
5. Write a `Result:` block under your WP in the handoff (≤10 lines: what changed, files,
   verification + outcome, leftovers). Set the WP marker to `[x]`, `[~]`, or `[!]`.
6. Return at most 15 lines. No diffs or file contents. Don't commit, the orchestrator commits
   after verifying.
