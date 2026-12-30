# Fishing boats stay in at night and in storms (DD-153)

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

At night (20:30 to 5:30) and in storms the boats of DD-151 lie at the landing and the fisher fishes from the shore. Same for all clients,
no network traffic, no change to state, save or output.

## Acceptance criteria

- [x] No boat is out at any moment of a night or storm, boats go out in clear daylight, rain and fog
- [x] The decision holds for a whole production cycle, also after loading and for pirates without rum
- [x] It follows the schedule of the match, not the settings of the player; `--atmosphere` and the debug panel overrule it
- [x] All tests, client build, smoke and chains scenario tests pass, pictures checked, coast and harbour at most 10 % slower

## Work packages

### WP-1 Cycle window, schedule, display, tests [x]
Files: `Systems/FishingTrips.cs`, `Atmosphere/AtmosphereSchedule.cs`, `Atmosphere/Atmosphere.cs`, `FishingBoats.cs`, `GameRoot.cs`, `SmokeTest.cs`, tests
Result: 1,832 tests, smoke and chains scenario tests pass. `FishingTrips.Cycle` gives the window, `Atmosphere.KeepsBoatsIn` decides.

### WP-2 Pictures and benchmark [x]
Result: `--art-lab=fishing` checked at night, in storm and rain; the line passes the moored boat. Coast and harbour, three runs each in turn
with 005cad2: no measurable difference (coast 2.76 against 2.88 ms CPU, harbour 2.65 against 2.77 ms).

## Decisions

- 2026-12-30: the match decides, not the picture of the single player (user)

## Open questions

- none
