# Fishing boats stay in at night and in storms (DD-153)

Status: active
Created: 2026-12-30 · Updated: 2026-12-30
Next step: WP-1

## Goal

At night (20:30 to 5:30) and in storms the boats of DD-151 lie at the landing and the fisher fishes from the shore. Same for all clients,
no network traffic, no change to state, save or output.

## Acceptance criteria

- [ ] No boat is out at any moment of a night or storm, boats go out in clear daylight, rain and fog
- [ ] The decision holds for a whole production cycle, also after loading and for pirates without rum
- [ ] It follows the schedule of the match, not the settings of the player; `--atmosphere` and the debug panel overrule it
- [ ] All tests, client build, smoke and chains scenario tests pass, pictures checked, coast and harbour at most 10 % slower

## Work packages

### WP-1 Cycle window, schedule, display, tests [ ]
Files: `Systems/FishingTrips.cs`, `Atmosphere/AtmosphereSchedule.cs`, `Atmosphere/Atmosphere.cs`, `FishingBoats.cs`, `GameRoot.cs`, `SmokeTest.cs`, tests

### WP-2 Pictures and benchmark [ ]

## Decisions

- 2026-12-30: the match decides, not the picture of the single player (user)

## Open questions

- none
