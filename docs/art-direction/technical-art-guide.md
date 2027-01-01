# Technical art guide

How the look is produced. All world geometry is built in C# at start-up. There are no imported models or textures. That
keeps every asset readable in a diff, platform-independent and editable without a modelling program.

## Files

| Part | File |
|---|---|
| Palette, light values, level-of-detail limits, material factory | `client/scripts/World/Art/ArtStyle.cs` |
| Mesh builder: primitives, face data | `client/scripts/World/MeshKit.cs` |
| Shared materials | `client/scripts/World/Materials.cs` |
| All objects | `client/assets/shaders/painted.gdshader` |
| Ground | `client/assets/shaders/terrain.gdshader` |
| Sea | `client/assets/shaders/water.gdshader` |
| Rivers, lakes | `client/assets/shaders/inland_water.gdshader` |
| Waterfalls: water and boulders, spray | `client/scripts/World/Art/WaterfallMeshes.cs`, `waterfall.gdshader`, `client/scripts/World/WaterfallMist.cs`, `waterfall_mist.gdshader` |
| Water mill: wheel, water at it | `client/scripts/World/MillWheel.cs`, `painted_mill.gdshader`, `client/scripts/World/Art/MillWater.cs`, `mill_spray.gdshader`, `mill_wake.gdshader` |
| Ships: turning yards and tacking sails | `client/assets/shaders/painted_ship.gdshader`, `client/scripts/World/ShipFigure.cs` |
| Ship wakes | `client/scripts/World/WakeRenderer.cs`, `wake.gdshader` |
| Water at the hulls | `client/scripts/World/HullWaterRenderer.cs`, `hull_water.gdshader`, mesh from `ShipHull.Skirt` |
| Selection rings and order markers at sea | `sea_mark.gdshader`, `client/scripts/World/SelectionRenderer.cs` |
| Smoke | `smoke.gdshader` |
| Noise, meadow, coast functions for all shaders | `painterly.gdshaderinc` |
| Regional colours: where, which, how they get to the shaders | `client/scripts/World/Art/RegionField.cs`, `RegionStyle.cs`, `RegionLook.cs` |
| Smooth coast and rivers | `client/scripts/World/Art/TerrainField.cs` |
| Mountains: hand-written peaks, one mountain, all mountains of a map, paint | `client/scripts/World/Art/MountainShapes.cs`, `MountainModel.cs`, `MountainField.cs`, `mountain.gdshader` |
| Rocks in the open sea | `client/scripts/World/Art/MountainModel.Sea.cs`, `TerrainField.IsReef`, `sea_rock.gdshader` (shares `mountain_body.gdshaderinc`) |
| Ground textures from the map and the game state | `client/scripts/World/Art/TerrainMaps.cs` |
| Terrain mesh | `client/scripts/World/TerrainBuilder.cs`, `TerrainHeights.cs` |
| Sun, ambient light, occlusion, shadow range | `client/scripts/World/Art/WorldLight.cs` |
| Time of day and weather | `client/scripts/World/Atmosphere/`, colours in `client/scripts/World/Art/AirStyle.cs` |
| Fog and clouds, rain, lightning, ship lanterns | `atmosphere.gdshader`, `rain.gdshader`, `lightning.gdshader`, `lamp_pool.gdshader` |
| Sky of the photo mode: colours, quad behind everything, cloud painter | `client/scripts/World/Art/SkyStyle.cs`, `client/scripts/World/Atmosphere/SkyDome.cs`, `SkyPainter.cs`, `sky.gdshader`, `sky.gdshaderinc`, `client/assets/sky/` |
| Photo mode: camera, panel, paths | `client/scripts/Input/PhotoCamera.cs`, `CameraPath.cs`, `client/scripts/Game/PhotoMode.cs`, `client/scripts/UI/PhotoBar.cs` |
| Test scenes | `client/scripts/Game/ArtLab.cs` |

## Mesh data

`MeshKit` writes for every vertex:

| Channel | Content |
|---|---|
| `COLOR` | Paint colour (sRGB, converted in the shader) |
| `UV` | Position on the face in tiles, v upwards |
| `UV2` | Size of the face in tiles. Rotors: hub position |
| `CUSTOM0.r` | `Surface` number. Must match the `S_*` constants in `painted.gdshader` |
| `CUSTOM0.g` | Random value of the face |
| `CUSTOM0.b` | 1 = waving cloth |
| `CUSTOM0.a` | 1 = back side of a flag |

A MultiMesh passes a tint in `INSTANCE_CUSTOM.rgb` (used by `InstanceFoliage`) through `NatureRenderer.NewMultiMesh` and `Fill`.
Surface 0 of a building uses `Materials.Painted`, surface 1 is the accent mesh in white with
`Materials.ForPlayerColor`. Ships move and use `Materials.Ship` and `Materials.ForShip` instead ([ships](ships.md)).

To add a surface: append it to the `Surface` enum, add the same number to the shader, write the pattern with `uv` (tiles)
and fade it with `resolved(px, period)`.

## Patterns must fade

`px` is the size of a screen pixel in tiles. `resolved(px, period)` is 1 while a pattern with this period is clearly
visible and 0 when it would flicker. Every pattern finer than about 0.5 tiles is multiplied by it. Test at zoom 26, 50 and 85.

## Terrain

- Edges follow the tiles with slightly rounded corners, so players read from the ground where they can build, without the grid.
  `TerrainField.Tiles` mixes a flowing curve (cubic B-spline) with the tile shape, plus a little `Wobble`. The mix is one number:
  `TILE_SHAPE` (0 = curves, 1 = tiles) with `TILE_EDGE` for the sharpness. C# uses the masks for heights, the shaders for colours.
  **`TerrainField.Tiles`, `Cubic`, `Wobble`, `TileShape` and `TileEdge` must stay equal to `texture_tiles`, `texture_cubic`, `wobble`,
  `TILE_SHAPE` and `TILE_EDGE` in `painterly.gdshaderinc`**, otherwise wet stones and foam leave the coast line.
- `TerrainMaps` writes three textures with one texel per tile (and `flow_map`, see Water): coast (land, distance to land, inland water), ground
  (forest, beach, rock, dry soil) and usage (road coverage including approaches, paving weight, field, building yard). Roads, fields and yards
  are painted by the terrain shader from these. Changing the state updates texels, not meshes.
- **Paving belongs to the ground** (DD-149, `paving.gdshaderinc`). Paved roads end stone by stone: every cobble asks the usage map at its own middle
  whether it exists, so earth and grass reach between the outer stones. Plazas and marketplaces fill their tiles exactly. A fourth texture
  (`laid_map`, one texel per tile, read without a filter) holds the finish, the sides and corners where the area ends and the place in the
  marketplace. From this the shader draws border stones, round corners towards open land and tufts of grass. Between two finishes only the
  higher one gets the border.
- Joints are a darker tone of the stone itself, not one dark colour. Dark joints look like a line drawing.
- Heights (`ArtStyle`): building land is a plateau at `LandLevel` (0.62), the sea lies at `SeaLevel` (-0.68), rivers and lakes at
  `InlandWaterLevel` (0). To make the island higher or lower, move `SeaLevel`: everything on land keeps its height.
- Coast: terrain type `Beach` is the steep shore (DD-089). On generated maps it is always one tile deep. `TerrainField.Level` drops
  from the plateau to the rubble at the foot (`BankFrom`, `BankTo`, then `ShoreTop` to `ShoreLow`). The drop lies completely on the
  coast tile, because `BankTo` is below 0.5. The terrain shader colours by height between sea and land (`level`) and by slope.
- Harbour buildings get levelled ground at `HarbourGround`, water mills at `MillGround` (`ShoreDocks.Base`). Their models stand at
  `HarbourBase` and `MillBase`. Quays are sheared along the slope (`TerrainHeights.QuayHeight`).
- Never compare a height with 0 to find water. Use `TerrainHeights.WaterLevel` for the sea and `WaterAt(x, z)` where a river is possible.
- Mountains (DD-097): every connected group of rock tiles is one `MountainModel` with its own mesh. It consists of closed bodies that run into each
  other: the bank along the outline, the peaks and crags. The height at a point is the highest body
  there (`MountainField.Rise`), read from the same triangles that are drawn, so picking, bushes and ore stones always fit. The largest are about
  6 tiles high (`MaxRise`). The ground below is the normal terrain mesh with grass (`MountainField.Foot`), at `LandLevel` on the outline.
- Nothing may reach over the rock tiles. Peaks are fitted with `Reach` and `Inside`. The top of the bank is triangulated from its crest, and an
  outline that crosses itself has no area: `Bank` then moves the crest outwards until it works. Keep the insets of corners small.
- `Soften` rounds every body: faces are split twice and smoothed, the rim stays where it is. Normals are half smooth, half flat plane. All
  smooth looks like wax, all flat looks sharp.
- Mountain meshes are plain data until `ToMesh`, so models are built on all cores and rebuilt in the background when a site opens or closes.
- No loose boulders on mountains. Ore is a hint: streaks painted in the cracks (A of the coast map, `TerrainMaps.UpdateOre`) and a few small
  stones (`NatureMeshes.OreVein`). Both appear only on explored islands.
- Mines and quarries: `TerrainRenderer.CollectSites` passes them to `MountainField.SetSites`, which shapes the mountain around them.
  A site is a `Place`: the outline of the rock runs around its niche, half a tile deep, and the bank rises behind it as a higher wall. So everything stays one
  surface: never put a separate rock face in front of the mountain and never cut a hole into finished bodies, both leave gaps and overlaps. Peaks close to the
  niche are fitted again and step back. Where the mountain ends beside a site, the wall gets lower, and a narrow piece of rock left beside it stays low
  (`Ends`, `Arm`), or spikes and fins appear. Springs use the same way for the rock behind the waterfall. Demolition brings the old shape back.
  Reshaping takes about 10 ms, once per site.
- The rock changes beyond the tiles of the site. Whatever stands on a mountain must watch `MountainField.Version` and find its height again, as bushes
  and ore (`ScatterRenderer.Settle`) and territory lines do.
- Buildings on rock always stand at `LandLevel` (`TerrainHeights.FootprintBase`).
- Mountain outlines come from the simulation (`MountainOutline`, on Four Isles `tools/MapGen`). On Four Isles keep the number of rock tiles per
  island: the fertile ground is seeded from the number of green tiles, one tile more or less moves all of it. MapGen checks this.
- Chunks are 32 x 32 tiles. A dock, a mine or a quarry rebuilds them: `ShoreDocks` lowers the land mask under the front row of harbour buildings and
  quays, so water really lies under the piers. `TerrainRenderer` then rebuilds the chunks around the changed tiles. The game
  itself (`TerrainHeights`, picking, workers) keeps the old heights.
- The water line lies where the land mask is about 0.61 (`TerrainField.ShoreFrom` / `ShoreTo`). The foam thresholds in
  `water.gdshader` belong to these values: change both together.
- The tile grid shows only while a build tool is active or with the setting "Always show the tile grid" (`TerrainRenderer.GridWanted`,
  `--grid` for pictures). It is painted by the terrain shader (`grid_strength`): soft broken lines plus a light checker, weaker on roads and
  yards, none on fields, rock and water, faded out from far away.
- `TerrainBuilder.All` samples each point once and runs on all cores. A 1000 x 1000 map takes about 2 s in a debug build (`TerrainBuilder.Steps` is the main lever). Check
  `--map proc_isles_g7_rand_ns_10_1_80_lh --profile-load` after every change here.

## Water

Two surfaces. Rivers and lakes are a mesh of their own (`TerrainBuilder.BuildInlandWater`, `inland_water.gdshader`): level inland, falling to
the sea steeply at the edge of the island, where the sheet of a waterfall lies over it. It reaches under the banks, the shader cuts it at the bank line.

**Current** (DD-166). `RiverFlow.cs` works out from the terrain where every river comes from and where it goes, without Godot, so
`RiverFlowTests` follow it from source to sea. `TerrainMaps` uploads it as `flow_map`, one texel per tile, read without a filter: sides of
inflow and outflow, tiles since the source, place of a stone, kind and tiles to the mouth. The shader turns a place in the tile into
*along* and *across* the river (bends are quarter circles), so strokes run around corners without a seam. At a fork both ways are blended.

- **Strokes are comets:** round head downstream, long thin tail. So a still picture also shows the direction. Close up they are many and fine
  (`comets(…, 0.155, 1.6, 0.026)`: distance of the lanes, length of a cell, thickness), from afar few and bold. Speed: `pace`.
- **Never point a drifting pattern along a direction that changes from place to place** (slope of a mask, angle to the light). Far from the corner
  of the map it tears into hairs. `river_foam` in `water.gdshader` reads the side of the mouth from `flow_map` instead.
- **Lakes** are still: light shore, deep middle (`LakeDeep`). `lake_shape` is the distance from the banks as a smooth hill, its height lines have the
  shape of the lake. Along them run short waves towards the bank (`shore_waves`), where the rim swells and sinks. In open water small uneven rings
  appear in turn, widen, sway and fade (`lake_rings`). Rings alone look lost, and long closed lines look like a contour map: keep the pieces short and
  close to the bank. No straight strokes, they read as a current.
- **Where a river meets a lake** (`opening`) the strokes spread to all sides or gather from all sides, as water does at a real opening (hyperbolas
  around its two corners): straight ahead in the middle, bent beside it, along the shore at the edge. They get thinner and slower and are gone after
  about two tiles. Where a bank runs on beside the opening they only bend once the lake opens there. Shore waves and rings keep out of it.
- **Everything that moves on a lake dissolves in front of the bank** (`free`, `fade` in `fragment`), only the rim stays. Rivers keep their strokes up to
  the bank, the change lies in the opening.
- **Stones** lie where `RiverFlow.StoneAt` says. Shader (wake) and `ScatterRenderer` (stone) use the same place. Below bridges and mills there are none.
- **The rim** at the bank comes from the depth buffer like the collar of the sea, the dark strip beside it from the coast map, shifted towards the light.
- The wheel of a water mill turns with the river: `RiverFlow.RunsLeft` picks the model variant, `RotorBar(…, clockwise)` the direction.
- Check after every change: `tools/build/art-shots.sh <dir> "27,27,44;26,22,14;26,23,6;38,37,8;26,47,7" --art-lab=rivers`, also turned
  (`24,30,16,1`…`3`) and with `--atmosphere=night`, `golden` and `noon,rain`. The same spot with zoom 5 and 5.001 gives two pictures half a second apart.

**Waterfalls** (DD-169). `WaterfallMeshes` finds the springs (`TerrainHeights.SpringSide`) and the mouths (`RiverFlow`) and builds one mesh for all.

- **One sheet for both kinds.** On a mountain it follows the rock to the lip and falls in an arc, at the sea it lies on `TerrainField.InlandSurface`, so the two can
  never come apart. `UV` is the place in tiles, `UV2.x` the share of the way down.
- **Strands stretch on their way** because the pattern runs in time, not in distance (`run` grows with the root of the depth). Blue at the lip, white
  at the foot. The normal points mostly up, or sheets on the shady side turn grey.
- **The foot belongs to the water below:** churned patches are part of the sheet on rivers, in the sea `river_foam` in `water.gdshader` draws them with the rings.
- **Spray** is one static MultiMesh per chunk, the shader does all the moving. Mist is torn by noise and wider than high: plain soft lumps look like balls.
  It fades with the smoke (`ViewDetail.Smoke`), so low effects lose it earlier.
- Nothing grows where the stream runs (`TerrainHeights.InSpring`).
- Check: `tools/build/art-shots.sh <dir> "26,17,5;26,48.5,5;48,24,5;38,12,5,2" --art-lab=rivers`, also with `--atmosphere=golden`, `night` and `noon,storm`.

**Water mill** (DD-175). The wheel turns only while the mill grinds. `MillWheel` keeps the angle and the run (0 to 1) of each mill and hands both to the
shaders. All mills share one mesh (`MillWater`), the shaders do the moving.

- **One set of numbers:** `BuildingModels.MillHub`, `MillRadius`, `MillWidth`, `MillPaddles` place the wheel and its water. The river lies `LandLevel` (0.62) below the
  ground of the mill, so the wheel has to reach that deep.
- **Sheets** (`mill_spray.gdshader`): each point is where the water left the paddle a moment ago plus its fall, so the sheet trails the paddle in a curve. The
  pattern is fixed to the moment of leaving and falls with the water.
- **Splashes** count paddles from the angle of the wheel, drops and mist run on `TIME`. A drop knows how much water there was when it left the wheel.
- **Foam** (`mill_wake.gdshader`) ends within the two river tiles of the mill, because a bend may follow.
- Everything is computed for a river towards +X and mirrored at the end.
- Check: `tools/build/art-shots.sh <dir> "33.4,23.2,5;33.4,23.2,5,1;33.4,23.2,5,3;43.6,24.8,5,2;26,39,5,1" --art-lab=rivers` (the last mill stands still), also with
  `--atmosphere=golden`, `night` and `noon,storm`. Reference: `43-water-mill-wheel`.

The sea is one plane at `SeaLevel` (`water.gdshader`). Colour by distance to the shore, strokes from drifting noise, foam at the coast line, and a foam collar
where the depth buffer shows something just below the surface. Ships, piles and rocks get the collar for free.

## Regional colours

DD-167, rules in [art-direction](art-direction.md#default-look-and-regions).

- **Tune in `RegionStyle.cs` only.** Five palettes, written at full strength, `MaxInfluence` (land), `SeaInfluence`, a share for each kind of material,
  `ToneVariation`. To make one region stronger, move its palette further away from the default instead of raising the influence of all. Colours are
  mixed as linear light.
- **`RegionField.cs`** knows the map size and the tiles of the islands, nothing else, and has tests. Land: no region up to 0.10 of the way from the middle
  to the edge, full at 0.85. Sea: one `smoothstep` from the middle to the edge, flat at both ends.
- **`RegionLook.cs`** turns both into shader globals when `TerrainMaps` starts, and clears them when the match ends, so menus and previews show the default palette:
  - `region_rows`: number of the island, one texel for 2 x 2 tiles. Islands spread over the water to their neighbours.
  - `region_palette`: one row per island, one column per `RegionColour` (the same order as `R_*` in `painterly.gdshaderinc`).
  - `region_sea`: weights of the four regions, 128 x 128 half floats over the whole map, read with `texture_cubic`. Plain filtering shows creases on a slope this long.
- **In a shader** take a ground colour with `regional(R_GRASS, c_grass, row)`, `row = region_row(p)`, and water with `in_region(own, regions, region_water(p, map_size))`.
  A colour that stays the same everywhere is used directly. Do not name the local after something that exists: a local `shore` once hid the weight of
  the coast and turned all cliffs green.
- **Plants and loose stones** get a factor on their instance tint (`RegionLook.Crown`, `Fir`, `Herb`, `Stone`). `Surface.InstanceRock` is rock with such a tint.
- **No cost worth mentioning:** no extra material, draw call or pass, about 0.05 ms GPU at 1080p (RTX 4070 Ti), the same load time.
- **Compare** with `--regions=off` or a number, or with the slider in the F8 panel while the match runs (both give the strength on land, the sea follows in proportion). `off` must look exactly like the default palette:
  compare pictures with `--freeze` pixel by pixel after every shader change. Then `--art-lab=regions` with
  `"60,60,115;20,20,26;60,20,26;100,20,26;20,60,26;60,60,26;100,60,26;20,100,26;60,100,26;100,100,26"`. `--regions=1` shows hidden seams in the sea.

## Light and shadows

One directional light with an orthogonal shadow map. `CameraRig` keeps the camera close to the ground and calls
`WorldLight.FitShadows`, so the map covers exactly the visible range. The camera is orthographic, its distance does not
change the picture. If shadows vanish or get coarse, check `FitShadows` first.

**Contact shade** (DD-177). Tufts, flowers, pebbles and gravel cast no real shadow, there are thousands of them. Their meshes have a second surface instead: two
triangles with `contact_shade.gdshader`, which multiplies the ground with a soft spot. It is part of the MultiMesh, so it hides, shrinks and thins out with the thing
and costs one draw call per visible MultiMesh. It is drawn before the water, so no spot lies on a river. It fades with the size of a pixel, like the darker foot
of the details in `painted_body.gdshaderinc`, otherwise the meadow looks peppered from afar.

## Time of day and weather

Two systems that know nothing of each other (DD-117). `AtmosphereSchedule` derives both from the match seed and the tick, so nothing is
saved or sent. `DayPhases` blends the colour keys of the hour, `WeatherLook` changes the result by rain, fog and storm. `Atmosphere`
puts it all on the sun, the environment and the shader globals `air_*`, and holds what the debug panel (F8) sets by hand.

- **The clear afternoon is the reference.** All `air_*` defaults in `project.godot` are that moment and must change nothing. After work
  on a world shader compare pictures with `--freeze` before and after.
- **Every new material needs the air.** Lit shaders get sun and ambient light by themselves. Unlit ones multiply with `air_tint`, or they glow
  at night. Lit surfaces add `lamp_light(world)` as emission and pass their colour through `soaked` in the rain.
- **Lamps are a texture.** `LightMap` stamps finished buildings into a map with two texels per tile (`AirStyle.LampLight` says how
  bright). Never add real lamps, a town has thousands of buildings.
- **Windows follow the hour** (DD-148). `AtmosphereSchedule.WindowsAt` gives the share of lit windows for people still awake and people
  already up, `air_windows` carries both. `painted_body.gdshaderinc` compares them with two numbers per window, made from the place of the
  building with an integer hash. Float hashes round differently on every GPU, and all players must see the same windows.
- **Reflections are painted.** The camera is orthographic and sees the whole sea at one angle, so `light_path` and `sky_at` work with an
  invented eye above the picture. There are no screen space or planar reflections.
- **Patterns lie still in the world.** Never turn world coordinates by a direction that keeps changing, like the one to the sun: the pattern
  swings around the corner of the map and jumps far away from it. `light_strokes` uses fixed directions 15 degrees apart and fades
  between two of them.
- **Order of transparent things** (`Materials`): sea, wakes, then fog, rain and lightning (`AirPriority`), then marks, grid and borders. Whatever
  the player must read gets a higher priority than the air. Lit markers (build preview, reach) go through `Materials.Readable`, so they
  glow at night.
- **Light of a lantern lies on the water all around it** (`lamp_pool.gdshader`, addition to DD-117). It belongs to the world: a path that
  always points at the camera, like that of the moon, felt rigid on something as small as a ship. The pool is faint, uneven at the edge
  and full of short dabs that light up and go out in place (two layers of noise against each other). A smooth disc looks out of place,
  a connected web looks like lava, large opaque strokes look painted. Use `blend_premul_alpha` for light, plain mixing turns orange on
  grey water into pink. By day and in a storm the pool nearly goes.
- **Rough sea** is painted, the surface stays flat: `swell` in `water.gdshader` draws the waves from `air_sea` (lit back, dark face, torn foam).
  Only a storm breaks, rain gets the soft swell. Surf and the foam around rocks grow with it, ships pitch (`ShipRenderer`).
- **Noise counts its lattice points in integers** (`lattice`, `lattice3`, `lattice_pair` in `painterly.gdshaderinc`). Every cell works out its
  corners on its own, and the compiler may round a float hash differently for each. About one corner in a hundred jumped from 0 to 1: straight
  edges in the sea and cut strokes that drifted along. `hash12` and `hash22` are only for values that no neighbour cell works out again.
- **The clocks of sea and wind start over after 4 hours** (`Atmosphere.ClockSeconds`, `time_rollover_secs` for `TIME`), patterns jump at that moment.
- **Broad noise is baked** (`AirNoise`, read with `soft_noise`). The fog covers every pixel, `fbm` there costs more than all the rest.
- **Clocks of wind and sea are summed up in C#.** `TIME * speed` in a shader jumps when the speed changes.
- **Weather belongs to the world, never to the screen.** Rain that sticks to the picture while the island moves below makes people sick.
  Every stroke in `rain.gdshader` has a fixed place and size in the world, near ones run up to 30 % ahead of the ground (`PARALLAX`).
  While the camera moves fast the strokes fade to a fifth (`WeatherEffects.FollowCamera`).
- **Lightning** strikes at most every 8 seconds and fades softly, for people who are sensitive to flashes.
- Low effects: fewer strokes of rain, plain fog, no cloud shadows, no puddles.

## Photo mode and sky

The photo mode (F6, DD-170) is the only place with perspective, a sky, glow and depth of field. Reference: `42-photo-moods`.

- **The normal view must not change.** Everything for the photo mode sits in branches on `air_eye.w > 0.5`. After work on a shared shader
  compare frozen pictures of the normal view before and after.
- **Sky and light share their values.** `SkyStyle` has the sky colours for the same hours and weathers as `AirStyle`. The sea mirrors this
  sky (`sky_mirror`), far things fade into its horizon. There is no Godot sky: it would change the ambient light of the world. Sun and moon
  stand lower in the picture than the lamp that lights the world, in the same direction.
- **Clouds are painted once** by `SkyPainter` and saved as slope, height and shape. The shader lights them for every hour. After a change:
  `<godot> --headless --path client -- --no-steam --paint-sky=<dir>`, copy `clouds.png` and `deck.png` to `client/assets/sky/`, import.
- **Keep clouds soft.** Few large dabs, wide soft edges, a soft brush over everything at the end. Many small dabs look like popcorn, a surface
  with creases looks like crumpled paper, and both pull the eye away from the island.
- **Depth of field needs depth.** The sea writes none, so an opaque bed lies just below it in the photo mode (`TerrainRenderer.ShowHorizon`).
- The models are made for the view from above. Heights of 3 to 30 tiles look best, a wall at eye level is plain.
- Pictures: `--photo=x,z,height,yaw,pitch[,lens[,sun[,blur,sharp at]]][@<atmosphere>];... --screenshot=<dir>`, for example
  `--art-lab=island --photo="46,49,2.6,40,2,48@sunset;46,49,2.6,40,2,48@14.5,storm"`.
- Videos: `tools/build/trailer.sh <path.json> <output.avi|.mp4|.png> --scenario chains`. Saved paths are in `user://camera-paths`. `SIZE`
  and `FPS` set the format. Use `.png` for 4K, an AVI file ends at 4 GB.

## Movement

Everything that only looks alive runs in shaders from `TIME`: flags, leaves, mill sails, smoke, water. It costs no script time
and does not depend on the game speed. Movement with a meaning (walkers, carts, construction, ships) follows the simulation.

The simulation ticks 20 times a second, pictures come more often. Never place a figure at the plain tick position, it would jump:
- Draw it `1 - InterpolationAlpha` ticks in the past. Walkers with a path ask the rules for that moment (`GetCarrier`, `GetWorker` and
  `GetFireCart` take `behind`), things with a stored position keep the one from `BeforeTick`.
- Ease turns and steps in the ground with game time (`FrameTime.Ease`), never per frame.
- Drive legs by the distance walked, not by the clock, or the feet slide.

## Effects

- **Construction:** `painted_construction.gdshader` is the painted shader plus a cut at the instance parameter `built` (height in
  the model). `BuildingRenderer` sets it from the construction ticks. `ScaffoldMeshes` derives the scaffold from the finished
  model, so new buildings get both without extra work. Shared shader code is in `painted_body.gdshaderinc`.
- **Fire (DD-176):** `EffectMeshes.FlamesOn` spreads fires over the roof of any model, `SmokeRenderer` adds dark smoke at the highest ones. Ships and
  camp fires use `EffectMeshes.Blazes`. A fire is a set of round lumps: embers that stay, flames that rise, turn into drops and shrink away, and
  sparks. `flame.gdshader` moves them and paints by the place in the fire, not per lump: yellow heart, orange around it, red tips. Otherwise it
  looks like a heap of balls. Never root a flame to the ground and bend it, that looks like a tentacle. Check with `--art-lab=fire` and
  `sheet:<id>!fire` (`references/44-fire-before-after.jpg`).
- **Jet of water (DD-129):** fire carts at work add their jet to `SprayRenderer` in every frame, one MultiMesh for all drops. The age of a
  drop comes from the ticks the cart has worked, so it follows speed and pause. Check with `--art-lab=fire`.
- **Smoke:** `SmokeRenderer` fills one MultiMesh for the whole town, `smoke.gdshader` does the rest. The model names what burns
  (`SmokeKind`), the table `LookOf` turns that into number of puffs, size, density and shade (`ArtStyle.Smoke…`, instance
  colour). Fires stay darker and bigger than every kind. Against repetition every chimney has a seed (`INSTANCE_CUSTOM.a`) for
  its own speed, and every puff draws new size, height, drift and turn at each start. Never space puffs evenly or give all
  chimneys the same speed: rows of equal buildings then smoke in step.
- **Plague:** black flag on the ridge. **Gulls:** `AmbientRenderer`, one MultiMesh, the flight is in `gull.gdshader`.

## Level of detail

The camera zoom is `Camera3D.Size` in tiles. The camera is orthographic, so every object has the same scale and a fixed zoom limit
switches all of them in the same moment. The player must never see that (DD-094). There are no zoom limits any more:

- **Models and terrain:** `MeshKit` and `TerrainBuilder` bake many fine levels (`ImporterMesh.GenerateLods`). The engine takes the
  simplest one that differs from the full model by less than a number of pixels: Low 2, Medium 1, High 0.6, Ultra 0.25
  (`GraphicsSettings.Apply`). New models get this for free as long as they are built with `MeshKit`.
- **Small things** (tufts, flowers, animals, smoke, gulls): `ViewDetail` shrinks them away over a range of zoom, each with a rank of
  its own (`kept()` in `painterly.gdshaderinc`). Only when all are gone are they neither drawn nor computed.
- **Patterns:** multiply every fine pattern by `resolved()`.
- **Out of view:** ask `ViewDetail.Sees` before moving things, and split map-wide MultiMeshes into 32-tile chunks (`InstanceChunks`).

Check a change with a series of pictures in steps of 2 % zoom. The difference from picture to picture may not jump.

## Test tools

| Command | Purpose |
|---|---|
| `--art-lab=island` | Hand-made island with all categories, standing still |
| `--art-lab=sheet` | Every building side by side |
| `--art-lab=sheet:id,id` | Chosen buildings. `sheet:id#3` shows look 3 of a building with several looks |
| `--art-lab=residences` | All 25 houses: one row per tier, one column per look. `residences@2` turns them. Prints triangles and height |
| `sheet:id@2`, `sheet:id!40`, `id!fire`, `id!plague`, `id!closed` | Turned by two quarters, 40 % built, burning, infected, closed gate |
| `--art-lab=peaks` | The six members of the mountain family side by side |
| `--art-lab=range` | One island with lone, grouped and large mountains, in the forest, beside a town and a lake |
| `--art-lab=rivers` | One island with lakes, springs, forks, bends, mills, bridges and mouths on all sides |
| `--art-lab=regions` | The same island nine times: middle, four sides, four corners of the map (DD-167) |
| `--regions=off\|0.10` | Strength of the regional colours for comparisons |
| `--art-lab=reefs` | Rocks in the sea, every kind on every outline (DD-174) |
| `--art-lab=mountain` | Three mountains with mines and quarries on several sides |
| `--place=<building id>` | With `--camera`: placement preview at the camera position, for example a mine in the rock |
| `--art-lab=figures` | Units in four directions, wagons with goods, market carts |
| `--scenario military --unit-shots=<dir>` | Every land unit walking, fighting and dying as rows of 12 pictures. `--unit-motion=side\|front\|fight\|death` takes one motion only, run several at once to save time |
| `--no-gui`, `--camera=x,y,zoom;...`, `--screenshot=<dir>`, `--shot-size=1600x900` | Pictures |
| `--scenario chains --profile-client` | Frame time, draw calls, node count |
| `--profile-load` | Load time per part |
| `--quality=low\|medium\|high\|ultra`, `--gfx=shadows=Low,...` | Graphics of this run only. Pictures use High unless told otherwise |
| `--scenario lategame --bench` | Performance test, see [Platforms](../technical/Platforms.md#performance-test-dd-094) |
| `--atmosphere=<time>[,<weather>[,<strength>]]` | Fixed mood: an hour or `dawn`, `noon`, `afternoon`, `golden`, `sunset`, `night`, then `clear`, `rain`, `fog`, `storm`. `storm,strike` holds a lightning, `auto` follows the match. Pictures and benchmarks use the clear afternoon unless told otherwise |
| `--freeze` | The match stands still, for pictures and GPU comparisons of the same moment |

`tools/build/art-shots.sh` wraps them. Screenshots need a window, `--headless` renders nothing.

## Limits

- Presentation only: no simulation, content or save change for looks.
- Minimap and GUI colours are in `Core/Palette.cs` and are independent of `ArtStyle`.
- New shaders must work in the Forward+ renderer on Windows, macOS and Linux. Avoid compute and screen reading
  except the depth texture, which only the sea and the fog pass read.
