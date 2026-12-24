# Number fields: typing and mouse wheel

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

Every number field can be typed in again and changes with the mouse wheel while it is focused or hovered (DD-110).

## Acceptance criteria

- [x] Typing, Enter / blur / click outside commits and clamps, Esc discards without closing the dialog
- [x] Wheel steps on hover and on focus, the list behind does not scroll, locked fields ignore it
- [x] A typed price counts when "Set offer" is clicked right away
- [x] Client build, tests and smoke test green, gallery checked in a picture

## Constraints

- `Stepper` keeps its public API.
- No commit per keystroke: the match setup regenerates the map on every change.
- Another session works on found-voyage in the same tree: stage only own files.

## Work packages

### WP-1 `NumberEdit` in the UI kit, `Stepper` uses it [x]
### WP-2 Treasury, seed and route editor amounts use `NumberEdit` [x]
### WP-3 Smoke test, gallery, kit README [x]

## Result

- Tests 1607 passed, client builds, smoke test step 23 (`client/scripts/Game/NumberInputCheck.cs`) sends real mouse and key events.
- Checked in pictures: UI gallery, singleplayer setup, route editor. The trade offer and ship sale dialogs were not tried by hand.
- Godot raises `TextChanged` at the end of the frame, so `NumberEdit` compares the text instead of relying on the signal.
