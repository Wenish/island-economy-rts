# Life in the residential areas

Status: active
Created: 2027-01-01 · Updated: 2027-01-01
Next step: WP-3 to WP-5, look at `--art-lab=residents` and tune models and poses

## Goal

Residents pass their time between the houses, matching tier and time of day, now and then a dog runs around. Every client sees the
same without any network traffic, and it hardly costs anything late in the game. Rules: DD-165.

## Acceptance criteria

- [ ] About one scene per 10 houses by day, a little more in the evening, a tenth of it at night, nearly nobody in rain and storms
- [ ] Men, women and children of all 5 tiers, pirates and natives, each with fitting activities; dogs
- [ ] Two simulations with the same state show the same people at the same tick, also after loading
- [ ] Nobody on buildings, fields, trees, bridges or in gates. Nobody out at a house with fire, plague, ruin, scaffold or without residents
- [ ] 5 to 12 people in view at normal zoom in a dense town
- [ ] Below 0.1 ms per frame in the town of `lategame`, no bench section more than 10 % slower
- [ ] No change in `src` (saves, protocol, content hash)
- [ ] Tests, client build, smoke test, chains scenario and network smoke green

## Constraints

- Client only. Decisions only from integer hashes, never from `Random`, the camera or the settings of the player
- `docs/art-direction/asset-production-guide.md`, colours from `ArtStyle`, no node per person, at most 250 triangles per person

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

### WP-3 People of the 5 tiers: models, poses, renderer, `--art-lab=residents` [ ]

### WP-4 Dogs and games of the children [ ]

### WP-5 Pirates, natives, night life [ ]

### WP-6 Smoke test, bench, amount in pictures, guide, feature matrix [ ]

## Decisions

- 2027-01-01: amount, people, night and scope chosen by the user (DD-165)
- 2027-01-01: the schedule lives in the client without Godot and is linked into the tests, so `src` stays unchanged

## Open questions

- none
