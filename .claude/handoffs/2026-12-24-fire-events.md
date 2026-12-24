# Fire events: reliably urgent in the Events window

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

Every fire of the player shows as urgent in the Events window (N) and on the cards, for as long as it needs attention (DD-103).

## Acceptance criteria

- [x] Fires and plague that already run at match start or after loading are reported
- [x] Merged reports stay open until every building in them is solved, the jump leads to an open one
- [x] "burned down" is urgent until the ruin is gone
- [x] Tests green, client builds, smoke test covers the three points

## Constraints

- Client only: no change to simulation, protocol, saves or content hash

## Context pointers

- `client/scripts/UI/Hud/HudEvents.cs`, `client/scripts/UI/Hud/Notifications.cs`, `client/scripts/UI/Panels/EventLogWindow.cs`
- `ScenarioCatalog.Create` drains all events after the build, saves hold none

## Work packages

### WP-1 Client and smoke test [x]
Agent: inline

### WP-2 Docs (DD-103, GDD §26.10, feature matrix, ui-design README) [x]
Agent: inline

## Decisions

- 2026-12-24: DD-103, see `docs/DesignDecisions.md`

## Result

`Hud.ReportRunningDisasters` reports running fires and plague when the match opens. `OpenProblems` keeps one rule per building in a
merged entry or card. Smoke test step 8 covers it. Checked in pictures: scenario `disasters`, a save with two fires, a save where the
farm burns down after loading. The jump column of the Events rows is wider, long building names covered the time.

Not covered: ruins in a loaded save (the state does not tell fire from decay), fires that start while a guest is disconnected and
reconnects into the running match. Not run: Steam transport.
