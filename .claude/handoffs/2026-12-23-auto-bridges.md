# Roads build bridges over rivers by themselves

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none

## Goal

Drawing any road or quay across a river builds the bridge too, so nobody has to pick a bridge tool (DD-093).

## Acceptance criteria

- [x] Road and quay get a wooden bridge, paved road and plazas a stone bridge with their speed
- [x] Paved road or plaza over another bridge replaces it at full price, a plain road keeps a stone bridge
- [x] Bridge tool, button and key B are gone, the tooltip shows bridges, cost and missing goods
- [x] `dotnet test` green, client builds, smoke, chains scenario and TCP network test pass

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/RoadTypes.cs` `KindOn`: which bridge a road kind becomes on a river
- `src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs` `CheckRoads`: kind and cost per tile
- `client/scripts/World/Art/RoadMeshes.cs` `StoneBridge`, picture: `--art-lab=coast`

## Decisions

- Two stone kinds (`PavedBridge`, `PlazaBridge`), because all plazas share one speed. Different plaza speeds would need one each.
- `placeRoad` keeps its shape. The AI still sends river tiles as `RoadKind.Bridge`.
- Every river tile on the path becomes a bridge, also along the river, as with the old bridge tool.
- Save format 19, protocol 27. The new price changes the content hash, so older saves do not load.

## Result

- The smoke test draws a road from bank to bank. The default map has no river near the start, so it skips this step there; use
  `--map proc_isles_g6_rand_ns_4_7_a_lh` to cover it.
- Steam transport not checked.
