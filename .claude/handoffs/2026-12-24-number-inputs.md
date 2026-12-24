# Number fields: typing and mouse wheel

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-1

## Goal

Every number field can be typed in again and changes with the mouse wheel while it is focused or hovered (DD-110).

## Acceptance criteria

- [ ] Typing, Enter / blur / click outside commits and clamps, Esc discards without closing the dialog
- [ ] Wheel steps on hover and on focus, the list behind does not scroll, locked fields ignore it
- [ ] A typed price counts when "Set offer" is clicked right away
- [ ] Client build, tests and smoke test green, gallery checked in a picture

## Constraints

- `Stepper` keeps its public API.
- No commit per keystroke: the match setup regenerates the map on every change.
- Another session works on found-voyage in the same tree: stage only own files.

## Work packages

### WP-1 `NumberEdit` in the UI kit, `Stepper` uses it [ ]
### WP-2 Treasury, seed and route editor amounts use `NumberEdit` [ ]
### WP-3 Smoke test, gallery, kit README [ ]
