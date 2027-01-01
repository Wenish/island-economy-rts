# Art direction

**One sentence:** a hand-painted wooden toy town on a sunny island, photographed from above like a tabletop diorama.

Everything in the 3D world follows this document. The GUI has its own rules (`docs/ui-design/`). Read
[asset-production-guide.md](asset-production-guide.md) to build something, [technical-art-guide.md](technical-art-guide.md)
to change shaders, light or terrain, and [asset-checklist.md](asset-checklist.md) before you commit. The analysis behind
the rules is in [visual-analysis.md](visual-analysis.md). Reference pictures from the engine are in [references/](references/).

## Pillars

1. **Miniature, not reality.** Shapes are simplified and slightly too big: thick eaves, fat posts, large windows, chunky
   stones. If a part would be thinner than 0.02 tiles, leave it out or make it thicker.
2. **Painted, not textured.** Colour variation looks like brush work: rows of tiles with different tones, soft dabs,
   darker feet of walls. No photo textures, no roughness or metal shine, no fine noise.
3. **Roofs lead.** Roofs take 45 to 60 % of a building's visible height and carry the strongest colour. Ground and sea stay
   calm.
4. **Things sit in the landscape.** No slabs, no hard borders. Ragged yards, paths, bushes and stones connect a
   building to the ground. Coast, river, road and soil edges follow the tiles with soft corners and a brushed edge, so free building
   land can be read without the grid. The island stands high above the sea on a steep
   coast (DD-089), so nobody mistakes the shore for building land.
5. **Readable at default zoom.** At a view height of 26 tiles a player tells buildings apart by silhouette, roof colour
   and one signature prop.
6. **One family.** The same plaster, timber, stone, tile, thatch and leaves everywhere. Tiers and factions differ by the
   mix, not by new materials.

## Never

- Bloom, depth of field, vignette, mirror-like reflections, normal maps. Only the photo mode may use a soft glow and depth of field, both can be turned off (DD-170)
- Small or hard detail in the sky. Clouds are a few large, round heads that melt into each other: no swarms of little balls, no creases. The sky stays calmer than the world below it
- Fog, wet surfaces, sun and moon on the water outside of the atmosphere system (DD-117). They are painted like everything else
- Black areas. In daylight the darkest value is about 15 % brightness. The night is deep blue, never black: buildings, roads and coast stay readable
- Pure white, neon colours, snow as weather
- Colours written into asset code. All colours come from `ArtStyle`
- Grey or brown plates under buildings. The marketplace and quay walls are the only paved bases
- Sand strips or flat, paved looking ground at the shore
- Repeating patterns that reveal the tile grid (the soft painted grid lines appear only while building or by setting, see DD-088)
- Outlines or cel shading

## Light

One warm sun from the upper left of the default view (`ArtStyle.SunRotation`), soft shadows that fall to the right,
light blue fill from the sky and soft contact shadows. The image is mapped linearly, so palette colours appear on screen
nearly as authored on sunlit faces. Shaded faces are about 55 to 65 % as bright, never grey or black. Do not add lights to assets.
Fire, lanterns and embers use `Surface.Glow`, which is unlit.

This is the clear afternoon, and every asset is made and judged in it. Time of day and weather (DD-117) are laid over it by
one system for the whole world, so assets need nothing of their own.

| Mood | Colours and light |
|---|---|
| Noon, afternoon | The reference look |
| Golden hour | Low amber sun, long shadows, orange strokes on the sea |
| Sunset | Pink and orange towards the sun, violet away from it |
| Night | Deep blue moonlight, lit windows, warm pools of light around houses and lamps |
| Rain | Muted colours, wet dark ground, puddles, rings on the water |
| Fog | Pale banks over sea and lowland, summits stand out |
| Storm | Slate blue, rows of breaking waves with calmer water between them, surf on the coast, bent trees, rare lightning |

## Palette

Values are in `client/scripts/World/Art/ArtStyle.cs`. Hue families and their use:

| Family | Entries | Use |
|---|---|---|
| Terracotta | `RoofTile`, `RoofOrange`, `RoofBrown`, `RoofWine` | Default roof of houses, trade, crafts. `RoofWine` only on merchant houses |
| Slate | `RoofSlate`, `CopperGreen` | Church, aristocrats, metal trades, official buildings |
| Straw | `Thatch`, `Straw`, `Reed` | Pioneers, farms, fishers, natives |
| Shingle | `RoofShingle` | Forest and timber trades, sheds |
| Cream | `Plaster`, `PlasterWarm`, `PlasterWhite`, `PlasterRose`, `Timbered`, `Canvas` | Walls, sails, cloth |
| Timber | `TimberFrame`, `WoodDark`, `Wood`, `WoodLight` | Frames dark, boards medium, props and fences light |
| Stone | `StoneDark`, `Stone`, `StoneLight`, `Boulder` | Base dark, walls medium, trims light. Always warm grey |
| Green | `Leaf`, `LeafSun`, `LeafDark`, `Conifer`, `TreeTints` | Yellow-green in the sun, blue-green in the shade |
| Mountain | `MountainLight`, `MountainRock`, `MountainDark`, `Snow` | Only mountains and reefs. Warm grey, a little lighter than `Boulder` |
| Coast | `CliffLight`, `Cliff`, `CliffDark`, `ShoreStone`, `ShoreWet` | Steep shore only. Warm ochre, so it differs from the grey mountains |
| Sea | `WaterDeep`, `WaterMid`, `WaterShallow`, `Foam` | Only water. Teal, not navy |
| Owner | white in the accent mesh | Flags, awnings, banners, sail bands |

Rules of thumb: about 60 % landscape tones, 30 % cream and timber, 10 % roof and accent colours. Strong small accents
(flowers, shutters, goods) cover less than 3 % of a building. Every building shows its owner's colour at least once: a flag,
an awning or a banner. Homes may go without, except the richest two tiers.

## Default look and regions

The default look (DD-167, DD-168) is vibrant and cosy: lively green with sunlit yellow patches, deep forests, a teal sea with a wide turquoise shelf, warm earth and
coast. `references/39-default-look-before-after.jpg` shows the step from the look before it.

Islands and sea take the colours of the part of the map they lie in. A player sees where an island comes from, and every island must still belong to
the same world (`references/37-regions.jpg`, `38-region-islands.jpg`).

| Region | Meadow and trees | Earth, coast, rock | Water |
|---|---|---|---|
| Middle | Default palette | Default palette | Teal |
| North (top of the map, −Y) | Deeper, cooler green | Greyer. Violet and blue only in the dark tones | Darker blue |
| East | Fresh, lively green | Almost the default | Clear, strong blue |
| South | Golden and olive | Warm, poor soil turns brown | Bright blue |
| West | Cool, lush green | Sandy, light | Strongest turquoise |

- **Amount:** 55 % region on land, 70 % in the sea, the rest is the default palette. Between two directions both are mixed and share this amount.
  Above 70 % on land, southern meadow and poor soil look alike.
- **Vibrant, not neon:** meadow has a saturation of about 0.75 to 0.80 on screen, like the reference. Trees in the south are olive, never autumn orange.
- **Each material on its own:** meadow follows fully, leaves and coast 90 %, earth 80 %, rock 70 %. Never one filter over everything.
- **One palette per island,** from the middle of its tiles, with a tiny deviation of its own. No change inside an island.
- **The sea has no border.** It changes over the whole map, so slowly that there is no place where you could say it happens
  (`references/40-sea-across-the-map.jpg`).
- **Only the position counts,** never climate mode, fertilities or ore.
- **One light.** A region never touches sun, ambient light, shadows, exposure, environment, camera or a screen effect.
- **Never regional:** buildings and their gardens, ships, figures, animals, crops, ore, paving, owner colours, minimap.
- **Poor soil (DD-057) stays clearly apart from the meadow** in every region. The smoke test measures it.

## Shape language

- **Houses:** short walls, steep roof (ridge height at least 0.45 x house depth), eaves 0.09 and verges 0.07 beyond the
  walls, visible roof thickness, ridge tiles, dark stone base, posts at the corners, framed windows with a light sill.
- **Trees:** round crowns of 5 to 8 lumps on a short trunk, light above, dark and cool below. Four kinds. Firs stand in
  loose groups and are 15 to 20 % of a forest. About one tree in 80 is orange.
- **Rocks:** few large planes. Boulders lie in groups of two or three different sizes. At the coast only a few groups per island, most of the shore stays free.
- **Mountains** (DD-097): small mountains made by hand, heavy and cosy. See below.
- **Ground:** meadow with sunlit, normal and shaded patches 5 to 15 tiles wide. Paths are trodden earth with frayed edges.
- **Coast:** a steep drop, never a beach. From top to bottom: turf that hangs over in ragged tongues, a shaded edge, an ochre earth
  face with strata and gullies, a narrow foot of rubble and boulders, a dark wet band, a thin broken foam line. The face takes
  exactly the coast tile, building land is flat up to its last tile. Man-made shore (quay walls, piers on long piles) stands
  halfway between land and sea.
- **Rivers and lakes:** just below their banks, far above the sea. At the mouth they fall steeply into the sea. Waterfalls there and on the
  mountains tear into white strands on the way down, with soft mist and a few flying drops at the foot (DD-169).
- **Water:** four bands from the shore: thin foam, turquoise, blue, deep blue. Sparse light strokes in groups, still areas
  between them. Foam collars around everything that stands in the water.
- **Ships:** toy-like: short hulls with a coloured strake, big billowing sails, thick masts. Every type has its own outline (DD-126,
  [ships](ships.md)).
- **Figures and animals:** big heads, stubby limbs, one clear coat colour. Taller than realistic so that they read.

## Mountains

A mountain is a toy for a diorama, not a heap of rock: one clear main summit on broad shoulders, lower peaks that lean on it, and a bank of
rock that stands exactly on the edge of the rock tiles.

| Do | Don't |
|---|---|
| Broad and heavy: a peak is at least as wide as it is high | Needles, tents, combs of thin ribs |
| Round off edges, ridges and summits, like the tree crowns. The planes can still be read | Knife edges and hard triangles: everything else in the game is cosy |
| Start with a sheer bank along the tile outline, so a player sees where the mountain begins and where a mine fits | Rock that fades into the meadow, or a green slope that looks like building land |
| Mines and quarries shape the mountain: the rock runs around them and rises behind them as one surface | Rock slabs behind a portal, gaps, rock that sticks through blocks |
| Grass and bushes on ledges above the bank | Trees on rock (they look like forest that can be felled), loose boulders |
| Warm grey, light on top, darker on the bank and in gullies, few large brush strokes | Noise, marble veins, one colour for the whole mountain |
| Snow only on a few of the highest summits, small, with an uneven clear edge | Snow on small mountains or in general |
| Ore as short coloured streaks and a few small stones | Glowing crystals |

The family: small peak, tall peak, double peak, rocky ridge, forest mountain (lower, most grass, real forest around it), snowy peak.
`references/14-mountain-family.jpg` shows all six.

**Rocks in the open sea** (DD-174) are no mountains: they stand on the sea floor, have a notch and a dark wet foot with a line of weed at the water, layers of stone
on steep sides, broken shoulders and light tops. Seven kinds take turns on the map: stacks, skerries, arch, table with grass, fins, twins, needle. Never a base of
island ground under them. `references/43-sea-rocks.jpg` shows them from above and from the side.

## Social and faction identity

| Group | Materials | Signature |
|---|---|---|
| Pioneers | Logs and boards, thatch | Vegetable bed, firewood |
| Settlers | Half-timbering on fieldstone, brown shingles | Flower garden with fence, one chimney |
| Citizens | Stone below, brick above, red tiles | Outside stairs, round arches, oriel, stair tower |
| Merchants | Light stone, dark red tiles | Tall stepped and curved gables, goods, awning |
| Aristocrats | White plaster, slate and copper | Towers, domes and courts, formal garden, flag. Never a plain block |
| Crafts | Stone or plaster with a working yard | Tools and goods of the trade in front |
| Farms | Boards, thatch, fences | The crop or the animals |
| Military | `Stone` and `StoneDark`, timber hoardings, few red-brown roofs | Battlements, long banners |
| Pirates | `Driftwood`, `Tarred`, `PatchCanvas`, `Bone` | Crooked roofs, patches, skull flags |
| Natives | `Mud`, `Reed`, `Hide`, `Ochre`, `Bast` | Round huts with reed cones, totems, hides |

The five residence tiers (DD-120) also grow in height, from a ridge at about 1.0 to towers above 2.4. A tier has five houses that
differ in shape, never in wall material or roof colour. `references/23-residences.jpg` shows all 25.

## Detail budget

Detail decreases in this order: building fronts, props in yards, vegetation, ground, sea. A 2 x 2 building has 2 to 5
props. Leave some free yard around it, otherwise a dense town turns into noise.

| View height (tiles) | What must be visible |
|---|---|
| 7 to 15 | Windows, props, workers, brush strokes |
| 26 (default) | Building type, roof material, signature prop, goods on carts |
| 50 to 85 | Clusters of roofs, forests, fields, coast, ships. Small patterns have faded out |
