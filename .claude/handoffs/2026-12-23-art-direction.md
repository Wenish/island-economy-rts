# Art direction and full visual migration

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none. Small open points at the end of WP-9

## Goal

Establish, validate, document and apply one coherent "hand-crafted miniature" art style to the whole 3D world
(modern Anno 1602 feel), so that future agents can add assets without rediscovering the style. GUI unchanged.

## Acceptance criteria

- [x] Art Lab (`--art-lab`) shows all representative categories in the real renderer, no GUI
- [x] `docs/art-direction/` has art-direction, asset-production-guide, technical-art-guide, asset-checklist
- [x] Every building id, terrain type, ship, unit, cart, effect uses the style; no placeholder box left
- [x] Reference screenshots in `docs/art-direction/references/`
- [x] `dotnet test` green, client builds, smoke + chains + military + pirates scenario tests pass

## Constraints

- Presentation only: simulation, footprints, save and protocol versions, content hash untouched
- GUI (HUD, minimap colours) unchanged; `Palette` UI and minimap colours stay as they are
- Building meshes must stay inside their footprint (`SmokeTest.cs` checks AABBs); mines keep their portal position
- Forward+ on Windows, macOS, Linux; no imported assets or new dependencies
- Untouched user change in the work tree: `client/icon.svg.import` (never stage it)

## Context pointers

- `docs/art-direction/visual-analysis.md`: reference analysis and gap to the old look
- `client/scripts/World/`: all world renderers; every mesh is built in C# with `MeshKit`
- `client/scripts/Game/GameRoot.cs`: renderer wiring, light and environment
- `client/scripts/Game/CameraShots.cs`: dev screenshots
- Windows Godot: `tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe`

## Work packages

Common rules for every migration package (WP-6a to WP-7c):
- Read `docs/art-direction/art-direction.md`, `asset-production-guide.md` and `asset-checklist.md` first. They are the brief. Then
  read `client/scripts/World/Art/Buildings/BuildingKit.cs`, `BuildingKit.Props.cs` (signatures) and one finished category
  file (`BuildingModels.Residences.cs` or `BuildingModels.Production.cs`) as the quality bar.
- The old model of an asset is in `client/scripts/World/BuildingMeshFactory.cs` (method named in its `Build` switch). Take over its
  idea and its placement constraints (piers, portals), not its shapes. Do not edit that file, except deleting nothing: the
  orchestrator removes it at the end.
- Render, look at the PNG with Read, improve. At least two rounds per asset, more for large ones. Also check the back once.
- Use `tools/build/art-shots.sh` with 6 to 10 ids per sheet so that a picture shows several assets. Lab positions are printed.
- Check at the end: client build, `ART LAB: OUTSIDE` empty for your ids, smoke test. Do not commit.
- If a guide is wrong or something is missing in it, note it under `Result:`.

### WP-0 Analysis, plan, baseline screenshots [x]
### WP-1 Foundation: ArtStyle, shaders, MeshKit surfaces, lighting, Art Lab [x]
### WP-2 Terrain, coast, water, rivers, waterfalls, mountains [x]
### WP-3 Vegetation, rocks, fields, meadow details [x]
### WP-4 Building kit, representative buildings, ships, bridges, smoke, validation sheet [x]
Done: all residences, church, marketplace, tavern, windmill, grain farm, sheep farm, tool smith, forester, trading post, fisherman's hut.
### WP-5 Documentation (docs/art-direction), DD-088, GDD §25 [x]

### WP-6a Workshops [x]
File `BuildingModels.Workshops.cs` (new, `RegisterWorkshops()`): building_bakery, building_butcher, building_weaver, building_tailor,
building_distillery, building_tobacco_workshop, building_stonemason, building_iron_smelter, building_swordsmith, building_gunsmith,
building_cannon_foundry (3x3), building_goldsmith, building_hunting_lodge (1x1, also used by a native building).
Result:
- All 13 workshops built in `BuildingModels.Workshops.cs`, registered in `BuildingModels.cs`. Triangles: 1x1 1,000, 2x2 1,100 to 2,450, foundry 4,600.
- New shared props in `BuildingKit.Props.cs`: `OpenShed`, `Rack`, `Drape`, `Cask`, `Heap`, `Grindstone`, `Cannon`, `CannonBarrel`. No new ArtStyle paints.
- Checked at zoom 8.5 to 10, at 26 and from behind. Client build 0 errors, no `OUTSIDE`, smoke test passed, 1539 tests passed.
- Guide gaps: (1) the lab has no option for the back view, a temporary edit of `ArtLab.cs` was used and removed. (2) Goods under a roof are
  invisible from the 52 degree camera, put them in front of it. (3) `Bronze` reads as wood on large parts, the foundry mixes in `Gold`.
  (4) Flat things built from `Lump` look like balls, use boxes, discs or `Drape`.

### WP-6b Farms, plantations, mines, mills [x]
File `BuildingModels.Farms.cs` (new, `RegisterFarms()`): building_cattle_farm, building_sugarcane_plantation, building_tobacco_plantation,
building_spice_plantation, building_vineyard, building_cotton_plantation, building_cocoa_plantation, building_water_mill, building_quarry (2x1),
building_iron_mine, building_gold_mine (2x1, portal at the front +Z, on a slope).
Result:
- All 11 models built in `BuildingModels.Farms.cs`, registered in `BuildingModels.cs`. Triangles: 2x2 1,910 to 2,750, tobacco barn 3,824,
  quarry 604, mines 1,612 and 1,714.
- New shared props in `BuildingKit.Props.cs`: `Tray`, `Basket`, `Cow`, `PaddleWheel` (turning, axle along Z), `OreCart`. No new ArtStyle paints.
- Checked at zoom 11, 26 and from behind, plus in the world: chains (mines, quarry, plantations with fields), economy2 (water mill, wheel over the river).
- Client build 0 errors, no `OUTSIDE`, smoke test passed. `dotnet test` not run (no simulation change).
- Weak spots: walking miners cover most of the portal, their figures come with WP-7b. The quarry has no owner's colour, like the mines.
- Guide gaps: (1) mines and the mill can only be judged in the world, useful cameras: chains `42,36,6` and `120,37,7`, economy2 `27,50,7`.
  (2) Mines need rock behind the tunnel too, the back is visible on thin mountains. (3) The lab does not print triangle counts.

### WP-6c Public and monuments [x]
Extend `BuildingModels.Public.cs`: building_chapel (2x1), building_school, building_doctor, building_fire_station, building_public_bath (4x3),
building_college (3x3), building_theatre (3x3), building_monument, building_ornamental_tree (1x1), building_palace (5x7),
building_cathedral (4x6), building_triumphal_arch (1x3).
Result:
- All 12 models built: seven civic ones in `BuildingModels.Public.cs`, tree (3 variants), monument, arch, palace, cathedral in the new `BuildingModels.Monuments.cs`.
- Triangles: 2x1 and 2x2 1,090 to 2,380, tree 1,024, arch 1,914, bath 3,434, theatre 3,690, college 4,460, cathedral 7,516, palace 11,508.
- New shared parts in `BuildingKit.Props.cs`: `Column`, `Steps`, `Portico`, `ArchBay`, `Dome`, `Balustrade`, `Disc`, `Clock`, `RoseWindow`, `Bell`, `Fountain`,
  `BoxHedge`, `Topiary`. No new ArtStyle paints, the sandstone is `StoneLight` mixed with `PlasterWarm`.
- Checked at zoom 3.4 to 12, at 26, from behind, some from the side, four large ones under construction. Client build 0 errors, no `OUTSIDE`, smoke test passed. `dotnet test` not run.
- Weak spots: the arch passage (along X) was only seen in the lab, not with a road. The fire engine leaving its gate was not watched in a match.
- Guide gaps: (1) the kit table lacks the parts above. (2) The camera hides bells under a roof: leave 0.3 to 0.4 open below it.
  (3) A roof that runs into a tower must end before it, otherwise eaves poke through the far side.

### WP-6d Military and harbour [x]
Files `BuildingModels.Military.cs` (new, `RegisterMilitary()`) and `BuildingModels.Harbour.cs`: building_watchtower, building_castle (3x3),
building_large_castle (4x4), building_fortress (5x5), building_wall, building_gate, building_city_gate (2x2), building_palisade,
building_wooden_gate, building_small_shipyard (3x3), building_large_shipyard (4x4), building_harbour_office, building_storage_extension.
Walls and palisades: check how neighbours connect and whether the client knows neighbours (rotation, corner pieces).
Result:
- All 13 models built: `BuildingModels.Military.cs` (new, 9) and `BuildingModels.Harbour.cs` (4), registered in `BuildingModels.cs`. New props in `BuildingKit.Props.cs`:
  `Battlement`, `Merlon`, `RoundTower`, `Loophole`, `Portcullis`, `StrawDummy`, `ArcheryTarget`, `WeaponRack`, `CannonBalls`, `Tent`, `HullOnStocks`, `Sheerlegs`, `RopeCoil`, `Anchor`, `SignalFlags`.
- Triangles: watchtower 3,060, castles 5,041 / 8,317 / 11,857, wall about 280, gate 1,036, city gate 2,084, palisade 792, wooden gate 1,292, shipyards 4,750 / 7,522, office 2,574, storage 1,990.
- Walls: the client knows no neighbours and one drag gives both legs of an L the same rotation. All 1 x 1 pieces fill the tile and look alike from four sides, gates have four arches. The city gate has a direction (passage along Z).
- Client build 0 errors, no `OUTSIDE` or missing model for these ids, smoke test and military scenario test passed. `dotnet test` not run. Seen at the coast in economy2 (`47,61,8`, `56.5,48,8`).
- The brief was wrong on one point: shipyards and office stand on land only (`PlacementCheck` rejects water tiles), so they have decks and a dock at the front edge, not piers over water.
- Weak spots: walls are one tile thick, thin ones need a neighbour mask in `BuildingRenderer`. A gate does not show open or closed. The lab island turns its shipyard and trading post inland (`ArtLab.Town`).
- Guide gaps: kit table lacks the parts above, no rule for pieces that join, "front row over water" holds only for trading post and hut.

### WP-7a Pirates, natives, ruin, neutral trader [x]
File `BuildingModels.Factions.cs` (new, `RegisterFactions()`): all `pirate:*` and `native:*` ids, `ruin` (any size),
`TraderRenderer.cs`.
Result: all `pirate:*` and `native:*` models and `ruin` in `BuildingModels.Factions.cs`, `.Pirates.cs`, `.Natives.cs`; new props in
`BuildingKit.Props.cs`; trader dock and house in `TraderRenderer.cs`; tarred, torn sails and skulls for pirate ships in `ShipModels.cs`.
Checks: client build 0 errors; lab: no OUTSIDE, no "has no model"; ruin 1x1 to 6x7 in 3 variants inside the footprint (temporary lab
loop, removed again); smoke test and pirates scenario test passed. `dotnet test` not run.
Over the triangle guide: pirate fisher 1,592 (1x1), fortified tower 5,116 (2x2).
Open: a native hut set to ruin did not show in the village picture (cause not checked); ruins always have tiles and a stone base, also for huts.
Lab gaps: no `id!ruin`, no ruin footprint check (smoke test checks variant 0 only), an unknown sheet id hangs the process.

### WP-7b Figures, carts, units, projectiles [x]
New `client/scripts/World/Art/FigureKit.cs`, then `BuildingRenderer.cs` (Miner, FireCart), `CartRenderer.cs`, `MarketCartRenderer.cs`,
`UnitRenderer.cs`, `ProjectileRenderer.cs`. Animation, poses and logic stay as they are, only meshes and materials change.

### WP-8 Effects: construction scaffolds, fire, plague banner, ambient life [x]
Done: `EffectMeshes.cs`, `ScaffoldMeshes.cs`, `AmbientRenderer.cs`, shaders `painted_construction`, `flame`, `gull`. Lab: `id!40`, `id!fire`, `id!plague`.
### WP-9 QA: remove old factory code, tests, performance, reference screenshots, feature matrix [x]
Result: old models removed from `BuildingMeshFactory.cs` (unknown visual ids get a plain house and a warning), references 01 to 10, matrix row.
User feedback worked in: docks carved into the shore (`ShoreDocks`), ground edges follow the tiles (`TILE_SHAPE`), raised building land
with a bank above the beach (`LandLevel`), tile grid only while building or by setting.
Checks: `dotnet test` 1539 passed, client build, smoke (also on the 1000 x 1000 map), chains, military and pirates scenario tests passed.
Open: walls are one tile thick (the client does not know neighbours), gates do not show open or closed, ruins always have tiles and a
stone base, pirate fisher and fortified tower are over the triangle guide, a native hut set to ruin was not visible in one picture.

## Decisions

- 2026-12-23: Stay fully procedural (C# meshes + shaders), no imported models or textures. The pipeline exists, works on
  all platforms, every asset is diffable and an agent can author and check it without a DCC tool.
- 2026-12-23: Painted look comes from shaders keyed by a per-face surface kind (roof tile, plaster, wood, ...), so
  all assets share the same strokes and palette.
- 2026-12-23: Organic coasts and ground come from smooth masks (cubic B-spline of the tile map) evaluated the same way
  in the height field and in the shaders. Gameplay tiles are not changed.

- 2026-12-23 (user): free curves were too far from the tiles. Edges now follow the tiles with soft corners, building land is raised.
- 2026-12-23: Earth and paved roads, field soil and building yards are painted by the terrain shader from per-tile textures. The road
  meshes and building slabs are gone, only quays, bridges and plazas are meshes.
- 2026-12-23: Camera distance now follows the zoom so that the shadow map covers the visible range (the old shadow distance
  was shorter than the camera distance, so there were nearly no shadows).

## Open questions

- none
