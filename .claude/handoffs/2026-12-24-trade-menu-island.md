# Trade menu shows the right island and switches between own islands

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

The own trade menu never shows offers of another island, names its island clearly and switches between own islands (DD-112).

## Acceptance criteria

- [x] An island without offers shows the empty text, not the rows of the island shown before
- [x] Title, dropdown and offer editor name the same island, the dropdown lists every own island with its used offers
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test passes, checked in pictures

## Constraints

- Client only: no change to simulation, protocol or save format.
- The table keeps showing exactly one island.

## Context pointers

- `client/scripts/UI/Panels/TradeOfferWindow.cs` `Refresh`: `_listKey` was "" both after a switch and for an island without offers
- `client/scripts/UI/Panels/EconomyWindow.cs` `RefreshScope`: pattern for the island dropdown
- `client/scripts/UI/Panels/FleetWindowShots.cs`: pictures

## Work packages

### WP-1 Fix the stale table [x]
Agent: inline

### WP-2 Island in the title, dropdown in the header, pictures [x]
Agent: inline
Check: client build, smoke test, `--scenario chains --fleet-shots=<dir>` pictures

### WP-3 DD-112, GDD, feature matrix [x]
Agent: inline

## Decisions

- 2026-12-24: DD-112, see `docs/DesignDecisions.md`

## Result

The table key holds the settlement id, so an island without offers no longer keeps the rows of the island before. The title and the
offer editor name the island, the header dropdown (from two own islands on) lists every own island with used and available offers.
All 1612 tests and the smoke test pass (Windows, headless). Pictures of the switch there and back checked with `--scenario chains
--fleet-shots=<dir>` at 1920x1080, the island without offers also at 1280x720. Not run: Steam transport, network smoke (client only).
