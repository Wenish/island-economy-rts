# Trading Post 3x3 with pier on the beach (DD-037)

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none (done)

## Goal

DD-037: Trading Post footprint 3x3. Front row (`Footprint.IsFrontRow`, 3 tiles) = pier (Steg), each tile Beach or
free sea (navigable, no building). Back 2x3 = building, buildable land of one settleable island (Grass/Beach/Forest),
free, unclaimed, no road. Dock rule unchanged (`FacesWater`). Auto-rotation unchanged.

## Acceptance criteria

- [ ] buildings.json trading_post footprint 3x3 (unrotated: width 3 along X, height 3, front = +Y row)
- [ ] CheckFoundSettlement: pier tile on grass/forest -> `PlacementTileStatus.QuayNeedsBeach`; back rows on sea -> Water
- [ ] MediumAi.SiteTilesOk mirrors the rule
- [ ] Tests: pier on beach valid, pier on sea valid, pier on grass rejected, building on sea rejected; save continuation
- [ ] Client mesh: 2x3 warehouse on plinth (back two rows), plank pier on piles in the front row; smoke test AABB ok
- [ ] verify green, Godot smoke + chains scenario green; feature matrix row "Kontor-Ausrichtung" updated

## Constraints

- No save format/protocol change: content hash changes (old saves rejected anyway).
- Fixture sites keep their origins: `Sites.TradingPost` (57,40) rot 3 -> building x57..58 (grass+beach), pier x59
  (shallow sea), front x60 sea. `SouthTradingPost` (46,62) rot 0 -> building y62..63, pier y64 (sea). Land footprint
  is identical to the old 3x2, so most test geometry stays valid. `BackCenter` stays the same tile.

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/PlacementCheck.cs:611-750` FacesWater / CheckFoundSettlement
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs:375-400` SiteTilesOk
- `src/IslandEconomyRTS.Simulation/World/Footprint.cs:38-85`
- `client/scripts/World/BuildingMeshFactory.cs` TradingPost(m, a, w, h)
- `tests/IslandEconomyRTS.Tests/Construction/FoundSettlementTests.cs`

## Work packages

### WP-1 Simulation rule, AI, content, tests [x]
Agent: inline
Result: footprint 3x3; CheckFoundSettlement: pier tile not beach -> QuayNeedsBeach, detail "pier must be on beach or
sea"; MediumAi.SiteTilesOk mirrors it. Tests: pier on beach (56,40) rot 3 + save round trip, pier on grass rejected;
non-coastal now rejected by the pier rule; facing test moved to (43,61) rot 0 (pier on beach, front partly beach);
unsettleable test searches a site with all tiles valid; dock X+3. 723/723, client build, Godot smoke + chains passed.

### WP-2 Client mesh 3x3 [x]
Agent: task-worker
Files: client/scripts/World/BuildingMeshFactory.cs only.
Do: TradingPost mesh for the 3x3 footprint (unrotated: X in [-1.5,1.5], Z in [-1.5,1.5], front/pier = +Z row,
i.e. Z in [0.5,1.5]): stone plinth + warehouse, office, flag on the back 2x3 (Z in [-1.5,0.5]); timber deck with
stringers, piles reaching ~0.6 below the deck, bollards on the front edge, crane, crates and barrel on the pier row.
Keep everything within the footprint AABB. Read the mesh size from the w/h arguments, don't hardcode 3x2.
Check: `dotnet build client/IslandEconomyRTS.Client.csproj --nologo` (Godot run is done by the orchestrator after WP-1).
Result: TradingPost mesh rewritten for 3x3 in client/scripts/World/BuildingMeshFactory.cs. Pier = front row
Z in [h/2-1, h/2] (derived from h). Plinth covers the back rows Z in [-h/2, h/2-1]. Warehouse 1.8x1.3 with a loading
door facing the pier, office 0.7x0.9, flag at the back, extra crate. Deck planks, stringers, piles (0.6 below the
deck), bollards, crane, crates and barrel are shifted onto the pier row. All parts stay within |x|,|z| <= 1.5.
Client build: 0 errors, 0 warnings. Leftover: Godot smoke/AABB check and a visual check are up to the orchestrator.

### WP-3 Docs: feature matrix [x]
Agent: inline

## Decisions

- 2026-12-18: building rows may include beach (beach is buildable land, DD-015 reserves it for coastal buildings,
  which the Trading Post is). Pier over sea stays allowed (DD-022).

## Open questions
