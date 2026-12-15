---
name: resume
description: Continue interrupted work from a handoff doc in .claude/handoffs/. Use at the start of a session when the user says "weiter", "continue", "resume", "where were we", names a handoff, or when INDEX.md lists an active handoff matching the request.
argument-hint: "[handoff slug or path]"
---

# Resume from handoff

Rebuild context from the handoff only. Don't re-explore the codebase.

1. Open `.claude/handoffs/INDEX.md`. Pick the handoff named in `$ARGUMENTS`, or the single
   `[active]` one. If several are active and it's unclear which, ask the user and list them.
2. Read that handoff file completely. This is the only context to load in full.
3. Check that it still matches reality. Keep this cheap:
   - `git status --short` and `git log --oneline -5`
   - For WPs marked `[~]` or `[ ]` that list files, run `git diff --stat -- <files>` to see
     partial work that wasn't recorded.
   - If something doesn't match (e.g. files changed but no Result), note it under the WP first.
4. Read only the Context pointers the **next** WP needs, using the given line ranges.
5. Continue with the `orchestrator` skill from step 2, starting at the handoff's **Next step**.
6. Tell the user in 2–3 lines where the work stands and what you're doing next.
