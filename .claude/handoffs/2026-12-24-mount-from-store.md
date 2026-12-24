# Mount cannons from the island store

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

A ship docked at an own Trading Post mounts cannons straight from the island store when its holds have none (DD-111).

## Acceptance criteria

- [x] Holds first, the store covers the rest, full holds do not matter
- [x] Only own Trading Post, only unreserved stock, rejection leaves the state unchanged
- [x] The ship panel enables the order and names the reason otherwise
- [x] Tests, client build and smoke test green

## Constraints

- Command payload and save format unchanged. Protocol 35, because replays differ from 34.
- AI code unchanged: it loads, then mounts.

## Work packages

### WP-1 `MountCannonsCommand`, protocol version, tests, docs [x]
### WP-2 `ShipPanel` tooltip and disabled reason [x]

## Result

- Tests 1612 passed, client builds, smoke test passed. The button was not clicked by hand in a window.
