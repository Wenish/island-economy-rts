# Singleplayer setup: footer stays on screen

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

Adding AI opponents in the singleplayer setup never pushes the footer (Back, Start match) off the screen.

## Acceptance criteria

- [x] Header and footer fully visible with 1 to 10 players at 1920 x 1080 and 1280 x 720
- [x] "Add AI opponent" always reachable, a new row scrolls into view
- [x] Lobby layout unchanged
- [x] Client build, tests and smoke test green

## Context

- Cause: minimum heights of the players list (up to 5 rows) and the map panel (preview 376 px holds its own panel open,
  `FitSingleplayerPreview`) add up to more than the body height.
- Files: `client/scripts/Menu/MatchSetupScreen.cs`, `.Players.cs`, `.Settings.cs`, `MenuShots.cs`, `docs/ui-design/README.md`

## Work packages

### WP-1 Menu shots with 2, 5 and 10 players, before pictures [x]
### WP-2 `SetupColumn`, fixed add button, shrinking preview, scrolling map fields [x]
### WP-3 README frame 07, verify [x]

## Result

- `SetupColumn` (MatchSetupScreen.cs) reports only small minimum heights, the players list takes up to 5 rows of the free height.
- Checked in pictures (`--menu-shots`): 2, 5 and 10 players at both sizes, plus 1 player, Huge islands, a fixed map, removing and
  re-adding a slot and a colour change in a scrolled list at 1920 x 1080. Lobby pictures are pixel identical to before.
- Tests 1612 passed, client builds, smoke test passed.
- Not fixed, seen on the way: after switching from a generated to a fixed map the note about shared start stays (`_specNote`).
