# Visual analysis

Input: two art direction boards (2026-12-23) and the running game before the migration. The boards define the
direction. The old game defines camera, scale, island layout and readability. Buildings on the boards are not copied,
only the principles below.

## What the references do

| Aspect | Observation | Principle we take |
|---|---|---|
| Composition | A compact island on a wide calm sea, every object fully visible | Diorama: objects sit *on* a board, nothing is cropped by effects |
| Camera | Orthographic-looking, about 45° yaw and 45 to 55° pitch | Keep ours (yaw 45°, pitch 52°, orthographic) |
| Building mass | Roof is 45 to 60 % of the visible height, walls are short | Steep roofs, low walls, small footprint use, wide eaves |
| Building edges | Dark eaves boards, timber posts, stone base, light window frames | Every wall has a base, corners and an eaves line |
| Roofs | Terracotta rows of tiles, tone differs from tile to tile, darker towards the eaves | Tile rows with per-tile tone, slate for official buildings |
| Setting | Each building stands on its own ragged patch of grass and dirt with bushes and crates | No slabs. Soft ground patch and 2 to 5 props per building |
| Trees | Round crowns made of 4 to 7 lumps, yellow-green on top, dark blue-green below, few conifers | Clustered crowns, strong top to bottom gradient, 15 to 20 % conifers |
| Rocks | Few large planes, warm light side, cool dark side, grass at the foot | Chunky facets, no noise detail |
| Ground | Yellow-green lawn with soft olive and sunlit patches, worn dirt paths with ragged edges | Low-frequency colour, no visible grid, frayed transitions |
| Coast | Sand strip, boulders in groups, white foam line, turquoise shelf, deep blue | Four clear bands. The sand strip was replaced by a steep coast (DD-089, below) |
| Water | Medium saturated blue with thin light strokes in irregular groups | Sparse painted strokes, no repeating pattern, no mirror gloss |
| Light | Warm sun from the upper left, soft short shadows, cool ambient, dark contact shadows | One warm sun, light blue fill, contact occlusion |
| Colour | Orange roofs against green land and blue sea | Roofs are the strongest accent, everything else is calmer |
| Detail | Detail sits on buildings, ground and water stay calm | Detail budget: buildings > props > vegetation > ground > sea |

## Readability per zoom

| View height (tiles) | Must be readable |
|---|---|
| 7 to 15 (close) | Windows, props, workers, painted strokes |
| 26 (default) | Building type from silhouette, roof colour, one signature prop; goods on carts |
| 50 to 85 (far) | Roof colour clusters, forest, fields, coast, ships. Strokes fade out so nothing shimmers |

## Gap of the old look

1. Tile grid visible in ground colour, coast, rivers and the shelf (stair steps).
2. Regular dotted wave pattern on a grey-green sea.
3. Dark grey slab under every building, so towns look like loose tiles.
4. Untextured boxes, thin flat roofs, no eaves, few windows.
5. Nearly no shadows: shadow distance 140 was shorter than the camera distance 150.
6. Trees are cones and diamonds, mountains carry one boulder per tile.
7. Castles, walls, gates and palisades used a placeholder box.
8. Fields are rows of thin spikes.

## Consequences for the implementation

- The world is procedural C# geometry with vertex colours. The painted look therefore belongs in shaders that know which
  *surface* they paint, plus a building kit that always adds base, corners, eaves and openings.
- Coast, rivers and ground need smooth masks instead of per-tile colours. Gameplay tiles stay untouched.
- One central style file holds colours, light and shader values.

## Coast compared with Anno 1602 (DD-089)

| Anno 1602 | First version of the painted world | Consequence |
|---|---|---|
| Land lies about half a house above the sea, the earth face is always visible | 0.62 tiles above the sea, 0.26 of them lost in a sand ramp | 1.30 tiles of drop. The sea was lowered, not the land raised, so models and mountains stay as they are |
| Shore is a dark, narrow, rough band | Light, flat, wide sand: the brightest and calmest area on screen, it looks like building land | Dark ochre face and rubble. Steep, rough and dark means "not here" |
| Edge of the turf is a clear line | Meadow fades into sand | Overhanging turf with a shaded edge below |
| Thin light rim in the water | Thick white outline around the island | Thin foam with gaps, the coast itself is the outline |
| Harbour walls drop straight into the sea | Piers just above the water | Decks 0.64 above the sea on long piles, quay walls down to the sea floor |
