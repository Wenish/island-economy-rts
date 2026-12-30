# Free Trader harbour: click and outline

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

A click on the trading house, mole or quay head of the Free Trader selects it, and the selection outlines the whole
harbour instead of a ring half under the quay.

## Acceptance criteria

- [x] Click on roof, front, mole and quay head opens the trader window in all four camera turns (smoke test)
- [x] Outline closed and at quay level (picture)
- [x] Tests green, client builds

## Constraints

- Presentation and input only, no change to simulation, saves or protocol.
- Right click with ships keeps the generous water area around the dock.

## Context pointers

- `client/scripts/World/TraderRenderer.cs`: model, click boxes and outline share one `Site`
- `client/scripts/Game/SelectionTool.cs`: `ClickSelect`, `HarbourAt`
- `client/scripts/World/SelectionRenderer.cs`: `UpdateTraderOutline`

## Work packages

### WP-1 Pick, outline, smoke check, picture [x]
Agent: inline
Result: `Site` shared by model, `Pick` and `Outline`; smoke test green with clicks from four sides, 1862 tests green, pictures `sel_trader` and `sel_trader_behind` checked.

## Decisions

- 2026-12-30: left click on open water beside the quay no longer selects the trader. Nothing stands there.
