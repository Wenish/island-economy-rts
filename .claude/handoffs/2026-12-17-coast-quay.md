# Coast tiles reserved for coastal buildings and quay (DD-015)

Status: active
Created: 2026-12-17 · Updated: 2026-12-17
Next step: WP-0 (Plan) – map the road system and write the concrete design into this handoff.

## Goal

As in Anno 1602, beach tiles are reserved for the coast: only coastal buildings (Trading Post,
Fisherman's Hut, Small Shipyard) and a new Kai (quay) may go there. Normal buildings and normal roads
are rejected on beach. Coastal buildings need at least one footprint tile directly adjacent to water
(the rest may extend onto beach or inland). The Kai is a road-like walkway placed tile by tile, only on
beach, and counts as road in the network (connection, carts, pedestrians). See DD-015 in
docs/DesignDecisions.md and GDD §9.2/§10.1.

## Acceptance criteria

- [ ] Non-coastal buildings rejected if any footprint tile is beach (tile status shown red in preview)
- [ ] Normal road rejected on beach; Kai accepted only on beach (own land, territory rules as roads)
- [ ] Coastal buildings still need ≥1 tile orthogonally adjacent to water; may cover beach + land
- [ ] Kai connects buildings like a road (IsFootprintConnected, carts, pathfinding)
- [ ] Kai cost from content data (reference: 15 coins + 2 bricks per tile, Anno 1602); demolish works
- [ ] Kai persisted in saves and snapshots/protocol (versions bumped as needed)
- [ ] AI (SettlementPlanner/MediumAi) and ScenarioBuilder/ScenarioCatalog still build working settlements:
      routes crossing beach use Kai tiles
- [ ] Client: Kai in build menu, preview, own visual distinct from road, minimap ok
- [ ] Tests: success, rejection, save continuation; `dotnet test IslandEconomyRTS.slnx` green, client builds,
      Godot smoke test + chains scenario test green

## Constraints

- Simulation stays Godot-free; gameplay mutations only via commands, host validates ownership.
- Content data-driven (Simulation/Content/Data); content hash changes are expected.
- Review save + protocol versions for serialized changes; network change → test both transports.
- Stable iteration, no unseeded RNG.

## Context pointers

- src/IslandEconomyRTS.Simulation/World/TerrainType.cs:23-25 – IsBuildable includes Beach
- src/IslandEconomyRTS.Simulation/World/TileMap.cs:163 – IsCoastal (land orthogonally next to water)
- src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs:182-240 (buildings), ~573-646 (trading post founding), road placement further down
- src/IslandEconomyRTS.Simulation/Commands/RoadCommands.cs – PlaceRoadCommand
- src/IslandEconomyRTS.Simulation/State/BuildingState.cs:135 – RoadState
- src/IslandEconomyRTS.Simulation/Ai/SettlementPlanner.cs, Ai/MediumAi.cs – AI placement/road routing
- src/IslandEconomyRTS.Simulation/Scenarios/ScenarioBuilder.cs, ScenarioCatalog.cs:390-411
- client/scripts/Build/BuildTool.cs, client/scripts/World/RoadRenderer.cs
- Map: src/IslandEconomyRTS.Simulation/Content/Maps/archipelago_01.json (beach bands 1–3 tiles wide)
- tests/IslandEconomyRTS.Tests/Economy/VegetationTests.cs:238 places a road on beach (will need update)

## Work packages

### WP-0 Design [ ]
Agent: Plan
Do: Map road state, placement, connectivity, pathfinding, costs, demolish, save/snapshot/protocol encoding,
AI road routing, scenario builders and client road tool/renderer. Decide the minimal Kai representation
(e.g. RoadState kind + command flag or separate command) and list every file/test to change, split into
WP-1 (simulation + content + saves/protocol + tests), WP-2 (AI + scenarios + test fixes), WP-3 (client).
Result:

### WP-1 Simulation rules + Kai [ ]
Agent: task-worker
Result:

### WP-2 AI, scenarios, existing tests [ ]
Depends on: WP-1
Agent: task-worker
Result:

### WP-3 Client [ ]
Depends on: WP-1
Agent: task-worker
Result:

## Decisions

- 2026-12-17: DD-015 recorded (user chose: new Kai piece; coastal building needs water contact, may extend inland).
- 2026-12-17: Anno 1602 research: manual p.30 confirms Kontor only on coast; fan wiki confirms Fischerhütte only on coast;
  fan data lists Pier/Kai, shipyards, fisher as water related; Kai usable as road (fan FAQ). Watchtowers only recommended at coast (manual p.58) → not coast-only.

## Open questions
