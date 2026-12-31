# Life in the residential areas

Status: done
Created: 2027-01-01 · Updated: 2027-01-01
Next step: none

## Goal

Residents pass their time between the houses, matching tier and time of day, now and then a dog runs around. Every client sees the
same without any network traffic, and it hardly costs anything late in the game. Rules: DD-165.

## Acceptance criteria

- [x] About one scene per 10 houses by day, a little more in the evening, a tenth of it at night, nearly nobody in rain and storms
- [x] Men, women and children of all 5 tiers, pirates and natives, each with fitting activities; dogs
- [x] Two simulations with the same state show the same people at the same tick, also after loading
- [x] Nobody on buildings, fields, trees, bridges or in gates. Nobody out at a house with fire, plague, ruin, scaffold or without residents
- [x] 5 to 12 people in view at normal zoom in a dense town
- [x] Below 0.1 ms per frame in the town of `lategame`, no bench section more than 10 % slower
- [x] No change in `src` (saves, protocol, content hash)
- [x] Tests, client build, smoke test, chains scenario and network smoke green

## Constraints

- Client only. Decisions only from integer hashes, never from `Random`, the camera or the settings of the player
- `docs/art-direction/asset-production-guide.md`, colours from `ArtStyle`, no node per person, at most 250 triangles per person (not kept: up to 640 with prop and seat, see Result)

## Context pointers

- `client/scripts/World/Atmosphere/AtmosphereSchedule.cs`: hours and weather, linked into the tests
- `src/IslandEconomyRTS.Simulation/Systems/FishingTrips.cs`: model for a deterministic show (DD-151)
- `client/scripts/World/UnitBatch.cs`, `UnitFigure.cs`, `UnitMotion.cs`: parts, legs, poses
- `client/scripts/World/AnimalBatch.cs`, `Art/AnimalModels.cs`: dogs
- `client/scripts/World/Doorstep.cs`, `PuffRenderer.cs`: coming and going (DD-122)
- `client/scripts/World/WildlifeRenderer.cs`: renderer with culling, its lab and smoke test

## Work packages

### WP-1 Decision, docs, bench before the change [x]

### WP-2 Schedule `World/Residents/StreetLife.cs` and `StreetLifeTests` [x]

### WP-3 People of the 5 tiers: models, poses, renderer, `--art-lab=residents` [x]

### WP-4 Dogs and games of the children [x]

### WP-5 Pirates, natives, night life [x]

### WP-6 Smoke test, bench, amount in pictures, guide, feature matrix [x]

## Decisions

- 2027-01-01: amount, people, night and scope chosen by the user (DD-165)
- 2027-01-01: the schedule lives in the client without Godot and is linked into the tests, so `src` stays unchanged

## Open questions

- none

## Result

- Town of `lategame` (`--atmosphere=17.5`, zoom 26): 10 people in view. At 23 h and in rain nobody at the moment of the picture
- Tests: 1943 green, smoke, chains and network smoke too. Share of houses with people out in a test town: noon 0.098, evening 0.126, night 0.009, rain 0.009
- Bench on High: `Residents` 0.08 to 0.09 ms per frame. CPU of `town` 3.62 -> 3.57 to 3.64 ms, `town_wide` 3.08 -> 3.32 to 3.36 ms (+8 to 9 %)
- Empty parts in `UnitBatch` and `AnimalBatch` are hidden now, which saves draw calls for units and animals too. `--bench-hide` also stops the
  renderer: those that set their own visibility came back in the next frame
- The figures are made while the match loads (87 ms in a debug build), once per session
- Commits: schedule first, then people, dogs, games, pirates and natives together, because they share the same files
