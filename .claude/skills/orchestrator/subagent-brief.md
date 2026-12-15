# Subagent brief template

Keep briefs short. The handoff carries the context.

```
Handoff: .claude/handoffs/<file>.md: do WP-<n> "<name>".
Read the Goal, Constraints, Context pointers and WP-<n> in that file first.

Extra context not in the doc: <only if needed: user nuance, a ruled-out approach>
Scope: only the files listed in WP-<n>. If you have to go beyond that, stop and report.
Done when: <the WP's Check passes>

When finished:
1. Write a `Result:` block under WP-<n> in the handoff (≤10 lines: what changed,
   files, verification command + outcome, anything left over).
2. Set the WP marker: [x] done / [~] partial / [!] blocked (with the reason).
3. Return ≤15 lines: outcome, files changed, test result, open issues.
   Don't return diffs or file contents.
```

For `Explore` agents, which can't edit files, leave out step 1 and step 2. Ask for findings as
`path:line – meaning` lines, then write them into the handoff's Context pointers yourself.
