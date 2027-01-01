# Fishing boats give way to ships (DD-173)

Status: done
Created: 2027-01-01 · Updated: 2027-01-01
Next step: none

## Goal

The small boats of the fishing huts row calmly aside when a ship would pass too close, and return to their route afterwards. The same on
every client, without network traffic, and cheap. Not every collision has to be avoided (fleets).

## Acceptance criteria

- [x] Offset per simulation tick from the state only, independent of frame rate, camera and ship prediction
- [x] No new state, no change to save, protocol, rules or output
- [x] Never over land, zero at the landing, no jumps, back to exactly zero after the ship
- [x] Tests green, client builds, smoke and chains scenario tests pass, pictures checked, own cost in the late game below 0.1 ms per frame

## Constraints

- Simulation must not reference Godot. Only `+ - * /` and square root, except for the heading of the ships.
- No allocations per tick; huts without a ship nearby cost next to nothing.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/FishingTrips.cs`: routes (DD-151)
- `client/scripts/World/FishingBoats.cs`, `WorkerFigure.cs` (`Sail`), `BuildingRenderer.cs`
- `SimDriver.BeforeTick`: raised before every tick on all clients

## Work packages

### WP-1 Logic and tests [x]
Files: `Systems/FishingGiveWay.cs`, `Systems/FishingTrips.cs`, `tests/.../Economy/FishingGiveWayTests.cs`
Result: `FishingGiveWay` + 6 tests. At most three routes are chosen per tick. About half a tile of water stays between boat and hull.

### WP-2 Display and lab scene [x]
Files: `BuildingRenderer.cs`, `FishingBoats.cs`, `WorkerFigure.cs`, `GameRoot.cs`, `ArtLab.Fishing.cs`
Result: lab scene `fishing:<seconds>,pass=<seconds>`, pictures checked 30, 2, 0 and -2 s before the ships.

### WP-3 Docs and final checks [x]
Result: 2,003 tests, smoke, chains and two-process network tests pass. The comparison of the late game benchmark was useless, because the sea
rocks (DD-174) were changed in the same working tree between the two runs. Measured alone in a clean checkout (`Boats.giveway` in the
frame profile): 0.04 to 0.08 ms per frame, single frames up to 3 ms. With 300 huts and 200 ships around one island 0.17 to 0.27 ms per tick.

## Decisions

- 2027-01-01: give way calmly, collisions in a crowd are fine, deterministic without traffic (user)
- 2027-01-01: offset on top of the route, stepped once per tick outside the match state. After loading or joining in the middle of a
  manoeuvre one boat can differ until the ship has passed (plan approved by user)

## Open questions

- none
