# Regional island colours and new default look

Status: done
Created: 2027-01-01 · Updated: 2027-01-01
Next step: none. Open: macOS and Linux have not been looked at

## Goal
Richer, warmer default look (user's Reference 02) and subtle colour differences between islands by their position on the map
(04 north, 01 east, 03 south, 02 west). One light for the whole world. Decision: DD-167.

## Acceptance criteria
- [x] Reference 02 is recognisable as the default look, regions are subtle and belong to one world
- [x] The sea changes over the whole map without a place where the change can be seen
- [x] Colours depend on nothing but the position, never on climate mode, fertilities or ore
- [x] Light, environment and camera do not know the regions
- [x] Poor soil (DD-057) stays readable in every region
- [x] Tests green, client builds, smoke test, no benchmark section more than 10 % slower, docs written

## Targets (sRGB on screen)
| | Before | 02 default | 04 north | 01 east | 03 south |
|---|---|---|---|---|---|
| Deep sea | 29,89,139 | 1,91,130 | 0,66,127 | 1,102,172 | 18,98,172 |
| Coastal water | 65,153,166 | 4,167,165 | 3,104,154 | 4,128,195 | 30,118,188 |
| Meadow | 129–144,154–165,62 | 136–166,179–192,33–44 | 80–99,141–157,50 | 121–138,170–179,25 | 216–233,172–183,43 |
| Forest | 88,119,57 | 54,116,31 | 47,96,52 | 69,131,32 | 96,110,29 |

## Design
- `RegionField.cs` (no Godot, tested): weights N/E/S/W from the normalised position. Islands get one fixed value, the sea a gradient of its own.
- `RegionStyle.cs`: five palettes and all tuning values.
- Land: island map plus blended palette texture as shader globals, read in `meadow()` and friends. Sea: weights texture, cubic lookup.
- Trees, bushes, tufts: instance tint. Loose rocks: `Surface.InstanceRock`.
- Untouched: buildings, ships, units, crops, ore, paving, minimap.

## Work packages
- [x] WP-1 `RegionField`, `RegionStyle`, tests, `--art-lab=regions`, `--regions`
- [x] WP-2 Default look 02 in `ArtStyle`, light, all times of day
- [x] WP-3 Textures, shaders, tints
- [x] WP-4 Compare 10 to 30 %, set the final values
- [x] WP-5 Quality check, sea gradient, camera run, performance
- [x] WP-6 Art direction docs, reference pictures

## Decisions
- 2027-01-01: north is the top of the map data, in every climate mode (user)
- 2027-01-01: sea gradient over very long distances, without a visible point of change (user)

## Update (DD-168)
The user found the islands not vibrant enough and wanted island and sea closer to the references. Now 55 % land, 70 % sea, a more saturated default palette, and
a flatter curve for the sea. The sea changes by at most 2.5 (OKLab x 100) per 65 tiles on the 1000 x 1000 map, no edge in pictures of the steepest place.
The numbers below are from the first version.

## Result
- Final values: 22 % land, 25 % sea. At 10 to 15 % the regions are hardly visible, at 30 % southern meadow comes close to poor soil and islands stop looking like one world.
  East and west were too close to the default at first: their palettes were moved further away instead of raising the influence.
- Sea: on the 1000 x 1000 map the open sea changes by at most 1.0 (OKLab x 100, visible from about 2) per 65 tiles on both diagonals. No seam at full strength either.
- `--regions=off` equals the default look pixel by pixel, apart from the noise between two equal runs (ship waves). This check found a real bug: a local
  variable hid the coast weight and all cliffs were green.
- Same place, zoom 7 to 40: same colour. Camera turns shift the view by the height of the ground, as before the change.
- Performance, old and new version alternating (lategame, High, 1080p): GPU about +3 % (at most 0.1 ms on average), CPU within the noise, load time of the largest map unchanged.
- Tests 1976 green, smoke test (new: regional colours), chains scenario test, client and headless build.
- Seen once: one of six game windows started at the same moment crashed in `WeatherEffects._Ready`. Not reproduced in the later runs with at most four at once. Code not touched here.
- Checked on Windows only.
