# Anno 1602 feature matrix

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none. User to settle the `abweichend` rows (list at the end of the matrix).

## Goal

One document listing the full scope of an Anno 1602 endless game (Endlosspiel) and, per feature,
how far and how it is implemented in this rework. Deliberate deviations from Anno 1602 must be
recordable as their own status. Process rules make sure the matrix is updated whenever features
are implemented or a design decision changes how something works.

## Acceptance criteria

- [ ] `docs/research/Anno1602-FeatureMatrix.md` exists (German, like the other research doc), grouped by area,
      one row per feature: Anno 1602 behaviour · status · how it is done here · reference (code/GDD/DD)
- [ ] Status legend includes "bewusst anders" (deliberate deviation) with the reason, plus umgesetzt / teilweise / geplant / nicht geplant
- [ ] Existing deviations (from DesignDecisions.md and GDD) are captured
- [ ] Maintenance rule in CLAUDE.md and in the skills that implement features or record decisions
      (sim-feature, game-content, godot-client, design-decision)
- [ ] Links from GDD §1.2 / research doc to the matrix

## Constraints

- Docs only, no code changes; no verify needed beyond link sanity.
- Never read the GDD in full (grep `^#`).
- Sources for Anno 1602: manual (mogelpower PDF), anno-capsu strategy guide, see docs/research/Anno1602.md.
- Status must reflect actual code, not just the GDD.

## Context pointers

- `docs/research/Anno1602.md` – existing building research (sources, building tables)
- `docs/DesignDecisions.md` – DD-001…DD-023, many "wie in Anno 1602" and deviations
- `docs/VerticalSlice-0.0.1.md` – 0.0.1 scope and "Out of scope" (line 162)
- `docs/GameDesignDocument.md` §1.2 (line 36) – reference list
- `src/IslandEconomyRTS.Simulation/{Systems,Commands,Content/Data,Ai}` – actual implementation

## Work packages

### WP-1 Anno 1602 scope research [x]
Agent: general-purpose (web)
Do: Full feature list of Anno 1602 (incl. Neue Inseln, neue Abenteuer only marked as addon) for the endless game, grouped by area, with sources. Write to scratchpad file.
Result: Done (manual, anno-capsu guide, GameStar 1998). Findings merged into the matrix incl. sources and open points.

### WP-2 Implementation status sweep [x]
Agent: Explore
Do: Per area, what the code implements, partial, missing; collect deliberate deviations from DDs/GDD.
Result: Done (report in conversation; if lost, re-run — findings go straight into the matrix in WP-3).
Key: 23 buildings, 14 goods, 2 tiers, 1 ship, Medium AI only, no military/diplomacy/natives/pirates/events,
deviations DD-005/007/008/011/012/015/016/021-023 + undocumented ones (build time, house sizes, island storage, debt, no fog).

### WP-4 done early [x]
Rules added to CLAUDE.md ("Anno 1602 Feature Matrix") and skills sim-feature, game-content, godot-client, design-decision. Not yet committed (commit with matrix).

### WP-3 Write matrix [x]
Result: docs/research/Anno1602-FeatureMatrix.md, 16 areas, statuses incl. `bewusst anders` and `abweichend` (undecided deviation). Links from GDD §1.2 and Anno1602.md.
Agent: inline
Depends on: WP-1, WP-2

### WP-4 Maintenance rules + links [x]
Agent: inline
Files: CLAUDE.md, .claude/skills/{sim-feature,game-content,godot-client,design-decision}/SKILL.md, docs/GameDesignDocument.md §1.2, docs/research/Anno1602.md

## Decisions

- 2026-12-18: User wants deviations recordable as explicit status — several things already differ from Anno 1602.

## Decisions (cont.)

- 2026-12-18: Added status `abweichend` for deviations without a recorded decision — keeps `bewusst anders` reserved for confirmed choices.

## Open questions

- 8–10 `abweichend` rows need a user decision (DD or align with Anno 1602).
