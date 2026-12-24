# Look up what an island offers

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-2

## Goal

The player reads at a glance what grows and what can be mined on an island: the click card shows the whole text, hovering an island on the minimap or the large map shows a card, the fertility icons are on the large map only (DD-115).

## Acceptance criteria

- [ ] A click on an island or mountain shows fertility and deposits uncut, the next click replaces the card
- [ ] Hovering an island on the minimap and the large map shows name, crops, iron and gold deposits
- [ ] An uncharted island shows only its name and the survey hint
- [ ] Fertility switch and icons are on the large map only
- [ ] Tests green, client builds, smoke test passes, checked in pictures

## Constraints

- Client only: no change to simulation, protocol or save format.
- Exploration reveals fertility and deposits per player (DD-006).

## Context pointers

- `client/scripts/Core/GameText.cs` `Survey`: text of the click card and the placement notes
- `client/scripts/UI/Hud/Notifications.cs` `NoticeCard`: the title was one cut line
- `client/scripts/UI/Minimap.cs` `Minimap`, `LargeMapOverlay`: hover, fertility icons

## Work packages

### WP-1 DD-115, GDD, feature matrix, guides [x]
Agent: inline

### WP-2 Island card on click [ ]
Agent: inline

### WP-3 Hover card, fertility switch on the large map, smoke test, pictures [ ]
Agent: inline
