---
name: orchestrator
description: Default working mode for any non-trivial task in this repo (multi-step, touches more than 2 files, needs exploration, or will take more than ~15 tool calls). Writes the goal and plan to a handoff doc in .claude/handoffs/ BEFORE doing work, splits it into work packages, delegates self-contained packages to subagents, and keeps the handoff current so work survives token limits and new sessions. Use also when the user says "orchestrate", "plan this", "big task", or asks for a feature/system from the GDD.
---

# Orchestrator

Goal: finish large tasks with a small main-thread context, and make every task resumable
from one file. The handoff doc is the source of truth, not the conversation.

## 0. Triage (decide in one thought, don't write about it)

- **Trivial** (question, one-file edit, < ~5 tool calls): just do it. No handoff.
- **Non-trivial**: follow the steps below.
- First, check `.claude/handoffs/INDEX.md` for an `active` handoff on the same topic.
  If one exists → use the `resume` skill instead of starting over.

## 1. Write the handoff FIRST

Before reading code in depth or changing anything:

1. Create `.claude/handoffs/YYYY-MM-DD-<short-slug>.md` from
   [handoff-template.md](handoff-template.md). Fill in: goal, acceptance criteria, constraints,
   context pointers, work packages. Leave unknowns as open questions. Don't guess them.
   If the user makes design decisions along the way, record them with the `design-decision` skill.
2. Add one line to `.claude/handoffs/INDEX.md`: `- [active] <date> <slug>: <one-line goal>`.

Gather only enough context to write the plan. Use `grep -n` on headings and symbols, not full reads.
If the plan needs real exploration, make that **WP-0 (Explore)** and delegate it.

## 2. Work packages

Split the work into packages (WP-1, WP-2, …). Each one has a clear result, its files, and a check
(test name, build, or a manual check). A good package fits in one subagent run of about 30 tool calls.

Delegate a package to a subagent when it is **self-contained** and **context-heavy**: it reads many
files, produces long output (test runs, search sweeps), or is independent of other packages.
Do it inline when it is small, needs the conversation's nuance, or is a decision for the user.

| Package kind | Agent |
|---|---|
| Find code / map a system | `Explore` |
| Design or trade-off analysis | `Plan` |
| Implement + test a package | `task-worker` (reads the handoff itself) |
| Independent second opinion on a diff | `general-purpose` with the diff, not your conclusion |

Packages with no dependencies between them go in **one message with several Agent calls** (parallel).
Packages that touch the same files run one after another.

## 3. Brief subagents through the handoff, not the prompt

Use [subagent-brief.md](subagent-brief.md). The brief names the handoff path and the WP id, and
adds only what's missing from the doc. The subagent writes its own result into the handoff
(`Result:` block under its WP) and returns at most 15 lines. Don't copy file contents into briefs.

## 4. After each package: checkpoint

- Set the WP status (`[x]` done, `[~]` partial, `[!]` blocked + why).
- Update **Next step** at the top of the handoff so a fresh session knows what to do next.
- Add decisions to the **Decisions** log (one line each, with the reason).
- Verify with the `verify` skill. Don't trust a subagent's "tests pass" without a check
  when the package changed simulation code.
- If it's green, commit the package together with the handoff update and push (rules: "Git" in CLAUDE.md).
  Message e.g. `feat(trade): load cargo per trade route stop instruction`.

Checkpoint **before** any long step. Assume the context can end at any tool call.

## 5. Finish

- Run the full `verify` skill once.
- Set the handoff `Status: done`. In INDEX.md change `[active]` to `[done]`.
  Move the file to `.claude/handoffs/archive/` once nothing refers to it anymore.
- Report to the user: what changed, what was verified, open questions. Link the handoff.
- Commit the final handoff/INDEX change and push. Every package should already be pushed by now.

## Token hygiene (always)

- `docs/GameDesignDocument.md` has 3,500 lines. Never read all of it. Run
  `grep -n "^#" docs/GameDesignDocument.md`, then `Read` with offset/limit for the section you need.
- Use grep/glob before Read. Read files with offset/limit when they're larger than ~300 lines.
- Don't re-read a file you just edited. Don't paste file contents back to the user.
- Filter build and test output (see `verify`). Show only failures and summaries.
- Keep subagent results short. If you need detail, read the handoff `Result:` block.
- Use paths with line numbers as pointers (`src/.../GameSimulation.cs:120-180`), not quotes.
