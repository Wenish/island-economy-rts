# Guide with building suggestions up to the first Citizen house

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none

## Goal

Playtest with a new player: the pointer of the guide was wrong far away from home, the open goods list gave no hint, a building was placed
where no road could reach it, and the guide ended too early. The guide now suggests working sites and goes on until the first Citizen
house, without the player running out of coins (DD-130, extends DD-118).

## Acceptance criteria

- [x] Pointer direction is right at any distance, the open goods list marks the row of the good
- [x] While the guide runs every picked building shows a site that works, with its road, the road tool shows the missing road
- [x] A test player who only follows the guide and builds exactly on the suggestions reaches the first Citizen house, treasury never < 0,
      on the standard map and on generated maps
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke tests pass, pictures looked at

## Constraints

- GDD §26.14. Suggestions are display only (no snapping, no click to accept). Without the guide nothing changes.
- Exploration: points to the next unknown island, never tells what grows there.
- Guide reads the simulation only. `GuideProgress`/`GuideSites` stay free of Godot (linked into the tests).
- AI behaviour must not change when the planner is extended.
- Packages one after another. `client/icon.svg.import` is not part of this work.

## Context pointers

- `client/scripts/UI/Guide/*`, `client/scripts/UI/Hud/HudGuide.cs`: rules, card, pointer, next control
- `src/IslandEconomyRTS.Simulation/Ai/SettlementPlanner.cs`: `FindSite`, `RoadToBuilding`, `FreeLand`, `PlantTiles`
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs` `NextHomeBuilding`, `BestFoundingSite`: order and sites that work
- `client/scripts/Build/BuildTool.cs`, `PreviewRenderer.cs`: placement preview
- Plantations of players do not plant their fields themselves (`EconomyProduction.CanAutoPlant`), so the guide needs a planting task
- Godot on this PC: `tools/godot/Godot_v4.8-stable_mono_win64/`

## Work packages

### WP-0 Decision DD-130, GDD §26.14 [x]
### WP-1 Pointer and goods list [x]
Result: `GuideEdge` (Godot-free, tested) replaces the mirroring, `GuideSpot.Label` names the click, a second `GuidePointer` above the
popup layer marks rows of open lists (`Dropdown.OpenRow`). 1671 tests, smoke test and guide pictures 15b to 15d fine.
### WP-2 Suggestions: `GuideSites`, planner additions, shared founding site [x]
Result: `GuideSites.Suggest(defId, settlement)` (up to 4 houses), `Road`, `RoadTo`, `Unconnected`, `CanReach`. `FoundingSites.Best` moved out of
`MediumAi`. Planner got `SiteFocus.Serve`, `Blocked`, `MustReach`, `CanReach`, `FullPlants`, roads `alongGrid`, defaults leave the AI as it was.
Test town of 24 houses with all services on 5 maps, 2 to 20 ms per suggestion, farms keep their pasture (worst 82 % on the standard map).
### WP-3 Show the suggestions in the build tool [x]
Result: `BuildTool.Suggest.cs` (second preview in brass, road, "No road possible", "Press R to turn"), set by `GuideController` through
`Hud.Suggest`. The pointer follows the first site or the start of the road. Founding uses `GuideSites.Founding` (`ColonyIsland` for part 2).
Pictures 08b to 09c, smoke test checks a suggestion.
### WP-4 Rules of part 2 with the money and land rules [x]
Result: 23 steps (`GuideProgress.Citizens.cs`, `GuideEconomy.cs` money, `GuideCrops.cs` which island grows what). `GuideCitizensTests` plays 8 maps,
a lively match, two colonies, no colony, loaded games. A survey of 216 generated maps and 29 lively matches reached the first Citizens in 30 to
56 min of game time (median 40, standard map 35), lowest treasury 236. The survey was a throwaway test.
Fixed on the way: a ship stuck in front of a rock (a4d4ba9).
### WP-5 Pointers of part 2, route editor, card [x]
Result: `HudGuide.cs` (load, dock, explore, plant, demolish, other island), `TradeRouteEditor.Guide.cs` `NextForRoute`, card counts both parts.
`--guide-shots=<dir> --guide-part2` plays part 2 in the client through the marked buttons (`GuidePartTwoShots`, `GuideFollower` shared with the
tests), 120 pictures looked at. The last step ends with its own card.
### WP-6 Feature matrix, GettingStarted, close [x]
Result: 1697 tests, client build, smoke test, network smoke test (TCP) green. Not clicked through in the client: two colonies (tests only), Steam.

## Decisions

- 2026-12-25: suggestions for every building while the guide runs, display only, unknown islands stay secret, own fire station step (user)
