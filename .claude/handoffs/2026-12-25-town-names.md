# Renamed towns show up in the island info

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none

## Goal

After a player renames a town, the others see the new name on the large map and on the click card. The island name stays the title,
every town of a player is listed below it with its owner (DD-123).

## Acceptance criteria

- [x] Card on the large map and click card list "Town (owner)", an open card follows a rename
- [x] Uncharted islands show no towns, pirate nests and native villages are never listed
- [x] A test proves that names of towns and ships reach every client without a resync
- [x] Tests green, client builds, smoke test and TCP regression pass, checked in pictures

## Constraints

- Client only: no change to simulation, protocol or save format.
- The session of `2026-12-25-doorstep-hop.md` works in the same tree. Do not edit or stage its files.

## Context pointers

- Cause: the names were always replicated, the island info read only the fixed `IslandDefinition.Name`
- `client/scripts/Core/GameText.cs` `IslandSurvey.TownsOn`, `client/scripts/UI/Hud/IslandCard.cs`, `client/scripts/UI/Hud.cs` `ShowIslandInfo`

## Work packages

### WP-1 Client and smoke test [x]
Agent: inline

### WP-2 Replication test [x]
Agent: inline

### WP-3 Verify, pictures, docs [x]
Agent: inline

Result: 1642 tests, smoke test and two-process TCP regression pass, pictures checked (`--scenario chains --overlay-shots`). Steam was
not tested.
