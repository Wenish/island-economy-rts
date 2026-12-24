# Assign route on the ship panel leads straight to a route

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

Assign route on the ship panel always does something visible: an opaque list of routes, or the editor with a new route that takes the ships on save (DD-114).

## Acceptance criteria

- [x] Without ship routes the button opens the editor on an empty new route
- [x] With routes the list is opaque, a pick assigns the selected ships, New route opens the editor
- [x] A new route takes the waiting ships on save, also through the unsaved changes dialogs
- [x] Tests green, client builds, smoke test passes, checked in pictures

## Constraints

- Client only: no change to simulation, protocol or save format.

## Context pointers

- `client/scripts/UI/Panels/ShipPanel.cs` `PickRoute`: the popup had no panel behind it
- `client/scripts/UI/Panels/TradeRouteEditor.cs` `NewRouteForShips`, `AdoptCreatedRoute`: waiting ships and the created route
- Check: `--scenario chains --fleet-shots=<dir> --fleet-shots-only=assign` (needs a window), exits with 1 when a step fails

## Work packages

### WP-1 List, new route for ships, smoke test, pictures [x]
Agent: inline

### WP-2 DD-114, GDD, feature matrix [x]
Agent: inline
