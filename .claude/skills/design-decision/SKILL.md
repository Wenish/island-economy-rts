---
name: design-decision
description: Record a game design or gameplay decision the user has made in the central design docs. Trigger whenever the user states how something in the game should work, sets a rule, number, or scope ("Schiffe haben 4 Laderäume", "Piraten kommen nicht in v1", "Pioniere brauchen nur Fisch und Stoffe", "Wir machen Lockstep"), changes a previous decision, or answers an open design question, even if it comes up as a side remark during another task.
---

# Record a design decision

The user decides, Claude records. Document every decision **in the same turn** in which it is made,
before or along with any code that implements it.

## Is it a decision?

- Yes: the user states a rule, value, scope or direction as settled ("soll", "machen wir", "ist so").
- No: brainstorming, questions, "vielleicht", "was meinst du". Don't record those. If it's unclear,
  ask once: "Soll ich das als Entscheidung festhalten?"
- Your own proposals only become decisions after the user confirms them.

## Where it goes

1. **`docs/DesignDecisions.md`** (central log, always). Append one entry at the top of the list, using
   the format in that file: date, ID (`DD-NNN`, next number), title, decision, reason (if the user
   gave one, otherwise leave it out, don't invent one), affected GDD section(s), what it replaces.
2. **The source of truth for that topic**, so the docs never contradict each other:
   - If a detail spec exists for the topic (`docs/gameplay/`, `docs/game-modes/`, `docs/technical/`,
     `docs/design/`), update it there.
   - Otherwise, update the matching section in `docs/GameDesignDocument.md` directly. Find it with
     `grep -n "^#" docs/GameDesignDocument.md` and read only that section.
   - If the decision settles a row in GDD §33 "Open Design Decisions", set its status to
     `Decided (DD-NNN)`.
3. **GDD version**: for changes to the GDD itself, bump the minor version in the header table and add
   one line to §35 Document History. Do this once per session, not once per decision.
4. If a superseded decision exists in the log, mark it `Superseded by DD-NNN`. Don't delete it.
5. **Feature matrix** (`docs/research/Anno1602-FeatureMatrix.md`): if the decision touches a
   feature from Anno 1602, update its row. If the rework deliberately does it differently from
   Anno 1602, set the status `bewusst anders`, state in one line what differs and why, and
   reference the DD. Decisions that copy Anno 1602 ("wie in Anno 1602") keep or get the status of
   the actual implementation (`geplant` until code exists). A decision for a feature Anno 1602 doesn't
   have adds a row to the table "Neu im Rework" (`geplant` until code exists).

Write in German, like the GDD. Technical IDs (enum, class, command names) stay in English.

## Afterwards

- If code already contradicts the decision, list the places (`path:line`). If the user's current
  task doesn't cover them, add them as an open item in the active handoff, or ask the user.
- Commit and push the doc change right away (see "Git" in CLAUDE.md), e.g.
  `docs: record DD-012 trading ships have four cargo slots`.
- Tell the user in one line: `Festgehalten als DD-012 in docs/DesignDecisions.md (+ GDD §13.4).`
