# Look up what an island offers

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

The player reads at a glance what grows and what can be mined on an island: the click card shows the whole text, hovering an island on the minimap or the large map shows a card, the fertility icons are on the large map only (DD-115).

## Acceptance criteria

- [x] A click on an island or mountain shows fertility and deposits uncut, the next click replaces the card
- [x] Hovering an island on the large map shows (minimap dropped again, DD-116) name, crops, iron and gold deposits
- [x] An uncharted island shows only its name and the survey hint
- [x] Fertility switch and icons are on the large map only
- [x] Tests green, client builds, smoke test passes, checked in pictures

## Constraints

- Client only: no change to simulation, protocol or save format.
- Exploration reveals fertility and deposits per player (DD-006).

## Context pointers

- `client/scripts/Core/GameText.cs` `Survey`: text of the click card and the placement notes
- `client/scripts/UI/Hud/Notifications.cs` `NoticeCard`: the title was one cut line
- `client/scripts/UI/Minimap.cs` `Minimap`, `LargeMapOverlay`: hover, fertility icons

- Check: `--scenario chains --overlay-shots=<dir> --shot-size=1280x720` (needs a window) saves `island_*.png`, `CheckIslandInfo` in the smoke test
- `NoticeCard.MeasureHeight`: a new card has no width yet, its wrapped text measured 401 px and never fitted on small screens

## Work packages

### WP-1 DD-115, GDD, feature matrix, guides [x]
Agent: inline

### WP-2 Island card on click [x]
Agent: inline

### WP-3 Hover card, fertility switch on the large map, smoke test, pictures [x]
Agent: inline

### WP-4 Card on the large map only, rounded icon ground (DD-116) [x]
Agent: inline
