# Event log lifetime
Status: done
Created: 2026-12-30
Next step: None.

## Goal
Fix the four disposed VBoxContainer errors in the game log.

## Acceptance criteria
- [x] Event log refresh and tab changes keep valid controls.
- [x] Tests, client build and headless smoke pass.

## Constraints
Keep changes client-side. Preserve the existing icon import edit.

## Context pointers
client/scripts/UI/Panels/EventLogWindow.cs lines 315, 447, 567

## Work packages
### WP-1 Fix and verify event log refresh [x]
Inline implementation and headless regression check. Explore agent checks test entry points.

Result: Headless build and Quick Play passed including switching live events across frames. All 1706 tests passed. Separate renderer and UI leaks remain at headless shutdown.

## Decisions
Create facts controls per detail subtree and release unused footers. Refresh the stock dropdown in _Ready so its viewport is available.
