# Stone quay and harbour buildings at island level

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none, finished. Possible follow-ups: thin light kerb on side walls next to level land; steep single-tile slip ramp.

## Goal

The quay (road kind `Quay`, DD-015) is drawn as a timber walkway on piles that slopes down the coast bank, and harbour
buildings stand on a pad about 0.66 below the island plateau, so they look sunk. The user wants it like the Anno 1602
reference: a **stone quay** with a flat grey flagstone top **level with the island** and a masonry wall straight down to the
sea, and harbour buildings standing on the same level as the town. Our art style (DD-088, colours only from `ArtStyle`) stays.
Recorded as DD-095.

## Acceptance criteria

- [x] Quay road tiles: flat flagstone top at island level, stone wall down to the water on every open side, no timber, no ramp.
      Neighbouring quay tiles join without visible seams; walkers and carts walk on the paving.
- [x] All `RequiresCoast` buildings (trading post, fisherman's hut, small/large shipyard, harbour office, pirate and native
      coast buildings) stand at island level; their fronts reach the water (stone walls; wood only for the fisher landing
      and the shipyard slip, see Decisions).
- [x] Water mills unchanged.
- [x] Art shots of `--art-lab=coast` (all four quarter turns) and the harbour sheet look clean: no floating parts, no holes,
      no terrain poking through paving.
- [x] Client builds, Godot headless build, `--smoke-test` and `dotnet test IslandEconomyRTS.slnx` green.

## Constraints

- Presentation only: no simulation, content, save or protocol changes.
- Read `docs/art-direction/asset-production-guide.md` before touching models; colours only from `ArtStyle` (S.Stone,
  S.StoneDark, S.StoneLight, S.Cobble, wood paints for the landing/slip).
- Check every visual change in a picture with `tools/build/art-shots.sh` (needs a window). Keep before/after shots in the
  session scratchpad, not in the repo.
- Subagents don't commit.

## Context pointers

- `client/scripts/World/Art/ArtStyle.cs:233-247` – `LandLevel` 0.62, `SeaLevel` −0.68, `HarbourGround/HarbourBase` −0.09/−0.04,
  `MillGround/MillBase`, `HarbourDepth` 1.10 (piles/walls below base; too short once the base is at land level).
- `client/scripts/World/Art/ShoreDocks.cs:56-103` – `Base(def)` (coast buildings → HarbourBase), `Collect`: pads, mills, docks
  (land-mask lowering of front tiles; quay tiles next to sea lowered to `QuayLand` 90).
- `client/scripts/World/Art/TerrainField.cs:58-112,192-207` – `SetDocks`, `IsPad`, `PadBase`, `PadGround`, `Level()` pad blend.
- `client/scripts/World/TerrainHeights.cs:94-100,118-120,145-155` – `ClampedTop` (beach uses bank height), `QuayHeight`,
  `FootprintBase` (pads → PadBase).
- `client/scripts/World/RoadRenderer.cs:76,107,122-128` – quay layer, `Ramp` shear along `QuayHeight`.
- `client/scripts/World/Art/RoadMeshes.cs:13-20` – timber `Quay` mesh; `StoneBridge`/`Plaza` flagstones to reuse (lines 43-90).
- `client/scripts/World/CartRenderer.cs:96` – cart height on beach via `QuayHeight`.
- `client/scripts/World/Art/TerrainMaps.cs:269` – quay tiles in the shader road map.
- `client/scripts/World/Art/Buildings/BuildingModels.Harbour.cs` – `Pier`, `Quay` helper (122-128), TradingPost (63-104),
  FishermansHut, SmallShipyard (137-180), LargeShipyard (183-245), HarbourOffice (247-293).
- `client/scripts/World/Art/Buildings/BuildingModels.Pirates.cs:210-235` – tarred piles/quay at `HarbourDepth`.
- `client/scripts/World/TraderRenderer.cs:27-54` – free trader house/dock uses `HarbourBase`/`HarbourDepth`.
- `client/scripts/Game/ArtLab.cs:175-230` – `--art-lab=coast` scene (all waterfront buildings, quays on four sides).
- `docs/art-direction/asset-production-guide.md:62-66` – waterfront rules (deck 0.64 above sea → now ~1.3).
- Shot commands:
  - `tools/build/art-shots.sh <dir> "19,19,34,0;19,19,34,1;19,19,34,2;19,19,34,3" --art-lab=coast`
  - `tools/build/art-shots.sh <dir> "38,38,10" --art-lab=sheet:trading_post,fishermans_hut,small_shipyard,large_shipyard,harbour_office`
  - closer coast views, e.g. `"18,30,12"` (south harbours) — find positions from the lab's printed positions.

## Work packages

### WP-0 Design decision DD-095 [x]
Agent: inline
Do: DD-095 in `docs/DesignDecisions.md`, feature matrix rows.

### WP-1 Heights at island level + stone quay road piece [x]
Agent: task-worker
Files: ArtStyle.cs, ShoreDocks.cs, TerrainField.cs, TerrainHeights.cs, CartRenderer.cs, RoadRenderer.cs, RoadMeshes.cs,
TerrainMaps.cs (only if needed)
Do:
- `HarbourGround = LandLevel`; `HarbourBase` = the base a normal plateau building gets (look at `FootprintBase`/
  `BuildingRenderer.FootprintTransform` for non-pad buildings). `HarbourDepth` so walls/piles reach the sea floor from the
  new base (≈ base − `TerrainField.SeaFloorDeep`). Add a constant for the water line below the harbour base
  (e.g. `HarbourWater = SeaLevel − HarbourBase`) for models. Mills untouched.
- `ShoreDocks.Collect`: quay road tiles become pads too (flat ground at land level, not mills); sea-facing quay tiles
  stay lowered in the land mask so the sea reaches the wall foot (tune `QuayLand`, maybe 0).
- `TerrainField.Level`: beach tiles under a pad flat at land level up to their edge; plain beach beside keeps its bank.
- `TerrainHeights`: `ClampedTop`/`HeightAt` use pad height on pad tiles; remove `QuayHeight`. `CartRenderer:96` likewise.
- `RoadMeshes`: replace timber `Quay` with `QuayTop` (large grey flagstones like `Plaza(1)` / plaza bridge deck, top y = 0)
  and `QuayWall` (one tile wide ashlar face from y = 0 down to `−HarbourDepth`, courses in S.Stone/S.StoneDark, light
  coping course S.StoneLight on top, slightly darker band near the water line), facing +Z at z = +0.5.
- `RoadRenderer`: quay top layer flat at land level (no `Ramp`, delete it), wall layer with one instance per open side
  (neighbour not a quay, not plateau land, not a pad), rotated to the side; side mask in the signature.
Check: client build + Godot headless build; art shots of `--art-lab=coast` (4 turns) and `--art-lab=island` around the
quay at 39,15: flat paving flush with the island, walls to the water, carts/walkers on top, no seams.
Result:
- ArtStyle: HarbourGround = HarbourBase = LandLevel; new HarbourWater (1.30); HarbourDepth = base − TerrainField.SeaFloorDeep (2.25).
- ShoreDocks: quay tiles are harbour pads; QuayLand 0 (sea reaches the wall foot). TerrainField: separate mill mask (mills
  unchanged), harbour pads hard-flat at land level (edges toward bank/water drop under wall/model), plateau and unlowered pads
  ignore neighbouring dock lowering (no trench behind quays); IsHarbour(). TerrainHeights: ClampedTop → HarbourBase on harbour
  pads, QuayHeight removed; CartRenderer uses HeightAt on beach. RoadMeshes: QuayTop (3×3 flagstones) + QuayWall (ashlar 3/4
  block courses, period 1 tile, light coping, wet band, core to sea floor); RoadRenderer: flat top + 4 wall layers per open side, Ramp gone.
- Verify: client build, Godot headless build, --smoke-test PASSED, dotnet test 1565/1565 green.
- Shots: scratchpad/quay-before, quay-after (cam_19_19_34*, close/cam_40_15_6.png, close2/cam_18_33.png).
- For WP-2: all harbour models now stand at land level: trading post/harbour office/fisher/shipyard/pirate piers float ~1.3 above
  the water with long piles; fronts over lowered rows; pad sides toward plain bank drop (consider side walls). TraderRenderer still uses HarbourBase.

### WP-2 Harbour models at island level [x]
Depends on: WP-1
Agent: task-worker
Files: BuildingModels.Harbour.cs, BuildingModels.Pirates.cs, TraderRenderer.cs (and `BuildingModels.*` native fisher if it
has a pier)
Do: y = 0 is now island level, water ~1.3 below (`HarbourWater`).
- Trading post and harbour office: front row as stone quay (the `Quay(...)` helper, same flagstones/coping look as
  `RoadMeshes.QuayTop/QuayWall`); crane, bollards, crates on top.
- Fisherman's hut: stone wall at the front, steps down to a small timber landing (`Pier` with short piles) just above
  the water line.
- Small and large shipyard: yard at island level, slip as a ramp from the top down into the water with the hull on stocks
  on it; large shipyard dock walls in stone.
- Pirate and native coast buildings, free trader house: still meet the water, no floating piles.
Check: client build; art shots of `--art-lab=coast` (4 turns) and the harbour sheet.
Result:
- RoadMeshes: drawing shared as public `Flagstones(k, x0..x1, z0..z1, edges)` and `QuayFace(k, x0, x1, face, edge, ends, lift)`;
  QuayTop/QuayWall now call them (same look). Harbour.cs: new `StoneQuay` (flagstones + ashlar on open sides, 0.03 inside the
  footprint, optional raised top) and `SideWalls` (retaining walls beside the dry rows); old `Quay` helper removed.
- Trading post, harbour office: front row stone quay at y 0 with crane/bollards/goods; trading post yard thin cobbles. Fisher: stone
  edge, stone steps along it down to a timber landing 0.15 above the water. Small shipyard: hull on the yard, stone ramp with
  timber ways and sleepers down between two quay walls into the water, crane on a stone quay. Large shipyard: dock walls and
  left quay as StoneQuay (ashlar to the water), left retaining wall. Pirates: crib walls over the whole footprint from below the
  water, tarred posts; pirate fisher: board bulkhead, ladder, landing at the water. Native fisher: driven logs, notched-log ladder,
  pole landing, dugout floating. Trader: stone mole + quay head beside the dock tile (ships berth on open water).
- Verify: client build, Godot headless build, --smoke-test PASSED, dotnet test 1565/1565; lab: no OUTSIDE. Shots scratchpad/wp2-*.
- Budget: fisher hut 1271, pirate fisher 1493, native fisher 1479 triangles (1 x 1 budget 1500; hut sides one masonry block,
  pirate bulkhead fewer boards/posts/rungs, no basket). Leftovers: side-wall copings show as a light kerb beside harbour yards on level land; slip ramp is steep (one tile to drop 1.3). Guide waterfront paragraph still says "0.64 above" (WP-3).

### WP-3 Docs and final verify [x]
Depends on: WP-2
Agent: inline
Do: asset-production-guide waterfront paragraph, full verify (dotnet test, client build, headless build, smoke test).
Result: guide waterfront paragraph and asset table updated; client build, Godot headless build, smoke test PASSED, dotnet test 1565/1565.

## Decisions

- 2026-12-24: Stone where possible, wood only where needed (user): trading post and harbour office get the quay stone wall;
  fisher has a timber landing at the water with steps; shipyard slip ramps into the water.
- 2026-12-24: Quay and harbour ground at full island level (user: "eben mit der Insel"); walls ~1.3 tiles to the sea, in
  line with the steep coast of DD-089.
- 2026-12-24: Water mills keep their lowered ground (not asked for, they sit at river level).

## Open questions

- none
