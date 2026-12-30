# Walls and towers on the shore, higher walls, towers that join walls (DD-158)

Status: done
Created: 2026-12-31 · Updated: 2026-12-31
Next step: user answers the open question about ruins of walls

## Goal

Walls and towers can use every last building tile of an island, the shore included. What stands on the shore has a stone
foundation down to the sea floor instead of floating. Walls are higher, watchtowers look like a part of the wall they touch.

## Acceptance criteria

- [x] Wall, gate, city gate, palisade, wooden gate and watchtower are valid on beach tiles; houses and castles stay invalid
- [x] Foundation under every shore piece in the game and in the build preview, no gap, no floating, on all four sides
- [x] Walls, gates and palisades are clearly higher; tower base continues the wall's top and battlements
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test green, pictures checked

## Constraints

- DD-015 (beach reserved), DD-095 (stone quay, harbour ground at island level), DD-088 (style, colours only from `ArtStyle`)
- No change of footprints, costs, hit points; no new save fields
- Presentation never changes rules

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs` `TileStatusForBuilding` – beach rule
- `client/scripts/World/Art/ShoreDocks.cs` – pads (levelled ground) and docks (sea reaches the foot of the wall)
- `client/scripts/World/RoadRenderer.cs` – quay deck and quay walls per open side
- `client/scripts/World/Art/Buildings/BuildingModels.Military.cs` – models
- `client/scripts/Game/ArtLab.cs` – coast scene

## Work packages

### WP-1 Rule and data [x]
Agent: inline
Do: `beachAllowed` in `BuildingDefinition`, data, validator, placement, build menu text, tests
Check: `ShoreWallTests`

### WP-2 Foundation on the shore [x]
Agent: inline
Do: pads for shore pieces, quay deck and walls below them, preview, art lab scene `walls`
Check: pictures from all four sides

### WP-3 Models [x]
Agent: inline
Do: higher wall, gates, palisade; tower on a bastion with the wall's height and battlements
Check: pictures, footprint report of the art lab

### WP-4 Docs [x]
Agent: inline
Do: DD-158, GDD, MilitarySystem, art guide, matrix

## Decisions

- 2026-12-31: Gates and palisades count as part of the wall and may stand on the shore too — a wall without a gate on the shore would lock out own troops
- 2026-12-31: Tower footprint stays 2×2 — the user asked for looks, a new size would touch balance and saves
- 2026-12-31: Reuse the quay (DD-095) as foundation — same coast language, no second kind of sea wall

- 2026-12-31: Wall walk at 1.0 tiles (was 0.6), about the eaves of a settler house — no original screenshot with a wall was reachable;
  guides say towers fire over the wall, so the tower stands clearly above it. `BuildingModels.WallTop` is the one value to tune
- 2026-12-31: Castles keep their low yard walls — a higher wall would hide the yard

## Open questions

- Ruins of walls block everybody (`docs/design/LandNavigation.md` rule 3, `LandNavigation` checks only `BuildingAt`). With walls on the
  shore a fully walled island can no longer be conquered: nobody can land, not even after the wall is shot down. Proposal: ruins of
  walls, gates and palisades become passable. Then the AI also needs ships that open a breach (`MediumAi.Offense.Land`).
