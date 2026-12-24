# Movable windows

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

The player can drag the in-game windows by drag and drop (DD-102).

## Result

- `WindowFrame` turns the header into the drag handle, `UiWindow` keeps the place (until the match ends), the limits and
  the reset by double click. All windows get it from the base class.
- A click brings a window to the front (`Hud._Input`), `EscapeStack.Raise` keeps Esc in the same order.
- The map does not edge-scroll while a window is dragged (`CameraRig.HoldEdgeScroll`).
- `EventLogWindow` had its own old placement that reset the position 4 times a second. Removed.
- Check: `SmokeTest.CheckWindowDrag` drives the drag with real mouse events.

## Decisions

- 2026-12-24: Selection panels, build dock, map cluster, chat and modal dialogs stay docked. They are fixed parts of the HUD.
