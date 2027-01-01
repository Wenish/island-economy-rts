# Grounded details: gravel, pebbles, flowers, grass

Status: done
Goal (user, 2027-01-01): small stones at the river bank and flowers, stones and grass on the meadow look as if they float, and the gravel looks
too much like a pattern. Ground them, a very cheap shadow would help. The user approved the plan and chose: gravel in about half as many spots, each
of 3 to 7 single stones. Meadow details keep their number.

## Plan
1. `TerrainBuilder.GroundAt`: height of the ground as drawn. `ScatterRenderer` uses it.
2. Gravel: single stones at the water line, tilted with the bank, a third in the ground.
3. Reeds on the lowest ground below the clump, no meadow details on the slope of a bank.
4. Models: stalks for blossoms, pebbles and blades start below the ground.
5. `contact_shade.gdshader`: soft spot as a second surface of the detail meshes, darker foot in `painted_body.gdshaderinc`.
6. Smoke test for the heights, DD-177, feature matrix, art guides, picture before and after.
7. Check: pictures of all sides, night and rain, benchmark before and after.

Presentation only: no rules, content, saves or protocol.

## Result
- All steps done. Before and after: `docs/art-direction/references/45-grounded-details-before-after.jpg`.
- Meadow details that would stand on the falling edge of a bank move onto the level ground instead of being left out, so their number stays the same.
- The shade fades out while zooming out: at zoom 44 it looked like dark dots on the meadow.
- Checked in pictures: banks from all four sides, night, rain, bridges, a mill, zoom 8 to 66. Flicker while moving was not checked in a video. Coast and harbours show no problem either.
- 2003 tests, client build, Godot headless build and smoke test passed on Windows. Not run: macOS and Linux.
- Benchmark (High, sections town and forest only) old against new: no regression, 7 to 8 more draw calls.
