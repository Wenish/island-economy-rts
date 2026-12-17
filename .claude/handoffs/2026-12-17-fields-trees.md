# Planted fields and regrowing trees (DD-011)

Status: active
Created: 2026-12-17 · Updated: 2026-12-17
Next step: WP-0 explore, then refine WP-1..n

## Goal

Implement DD-011 (docs/DesignDecisions.md): like Anno 1602, the forester's worker walks to a grown tree in
range, fells it and carries wood back; every tree tile (natural or planted) then regrows by itself. The player
can plant trees on free tiles for coins. Crop farms (grain farm, sugarcane plantation; future crops data-driven)
need player-placed fields of their crop in range; the farmer walks to a ripe field, harvests, carries goods
back, the field regrows. Sheep/cattle farms keep grazing free grass. Generated maps start without fields;
scenarios may pre-place fields.

## Acceptance criteria

- [ ] Sim: tile vegetation state (tree / crop field with crop id + growth progress) is part of GameState,
      saved, in snapshots/protocol; versions bumped.
- [ ] Commands `PlantTree` and `PlaceField` (crop) with host validation: own territory, free buildable tile,
      fertility for the crop, coins; demolish/clear of a field or tree. Tests: success, rejection, save continuation.
- [ ] Forester: worker walks (FootPaths, diagonal per DD-010) to a grown tree in radius, fells it (wood +1 when
      back), tile becomes stump/sapling and regrows over time. No grown tree → building idles with a clear status.
- [ ] Grain farm / sugarcane plantation: farmer walks to a ripe field of the matching crop in radius, harvests,
      returns; field regrows. Fields no longer = free grass. Sheep/cattle unchanged.
- [ ] Building on trees/fields clears them (trees no longer permanently gone only via construction).
- [ ] Balance values (plant cost, growth seconds, harvest seconds) in Content/Data, validated, content hash updated.
- [ ] AI places fields (and trees if forest runs low) so medium AI still builds working chains.
- [ ] Chains scenario pre-places fields for player and AI; scenario tests (sim + client) still pass.
- [ ] Client: build menu entries "Tree" and per-crop "Field" (drag/paint over tiles like roads), visuals for
      tree growth stages and field growth stages, walking forester/farmer figures, building panel status.
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test + chains scenario test pass.

## Constraints

- Simulation pure C#, no Godot; deterministic, stable iteration, no wall clock (CLAUDE.md).
- UI only submits commands; AI uses the same commands.
- Review save + protocol versions for every serialized change; network change through both transports.
- GDD §8.1, §8.18, §10.1 (DD-011); DD-009 carriers, DD-010 diagonal walking, DD-008 stonemason walker model.
- Values are provisional balance proposals (user accepted defaults): tree plant ~5 coins, field ~5 coins
  (Anno 1602 research docs/research/Anno1602.md:57).

## Context pointers

- `src/IslandEconomyRTS.Simulation/State/GameState.cs:38-40` – ClearedForestTiles (to be replaced)
- `src/IslandEconomyRTS.Simulation/Content/Data/buildings.json` – forester/grain_farm/sugarcane naturalResource
- `src/IslandEconomyRTS.Simulation/Content/Data/natural_resources.json` – forest/field/pasture terrains
- `src/IslandEconomyRTS.Simulation/Systems/QuarryRules.cs` – existing walking worker model (stonemasons)
- `src/IslandEconomyRTS.Simulation/Systems/FootPaths.cs` – pedestrian paths
- (WP-0 fills in the rest)

## Work packages

### WP-0 Explore [ ]
Agent: Explore
Do: map natural-resource counting, worker walking (quarry/carrier), tile state, commands, save/protocol
versions, client rendering of forest/terrain and build tool, AI farm placement, scenario builder.
Result:

## Decisions

- 2026-12-17: Sheep/cattle stay on free grass; only the player plants trees; harvest by a walking worker;
  only scenarios pre-place fields — user answers, recorded as DD-011.

## Open questions

- none yet
