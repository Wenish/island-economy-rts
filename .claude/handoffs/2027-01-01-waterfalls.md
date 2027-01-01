# Waterfalls: from the mountains and into the sea

Status: done
Goal (user, 2027-01-01): rework the waterfalls that come from the mountains and those that fall into the sea. Particle effects are welcome
if they fit the art style, and the water in the air (spray, mist) should be visible.

## Plan
1. `SpringMeshes` becomes `WaterfallMeshes`: both kinds of fall get the same sheet of falling water (`waterfall.gdshader`), a mountain fall also
   a short stream above its lip, boulders and churned water at its foot.
2. Steeper drop at the mouths (`TerrainField.InlandSurface`), the painted rapids in `inland_water.gdshader` step back below the sheet.
3. Foam in the sea in front of a mouth redrawn (`river_foam` in `water.gdshader`).
4. `WaterfallMist`: soft mist and flying drops, one MultiMesh per chunk, all movement in `waterfall_mist.gdshader`.
5. Pictures (near, far, all sides, night, golden, storm), build, tests, smoke test, guide and feature matrix.

Presentation only: no rules, content, saves or protocol.

## Result
- All five steps done, recorded as DD-169. Before and after: `docs/art-direction/references/41-waterfalls-before-after.jpg`.
- Checked in pictures: `--art-lab=rivers` from all sides, golden hour, night, storm, zoom 5 to 50, and ten falls on
  `proc_isles_g7_rand_ns_4_7_a_lh`. 1976 tests, client build and smoke test passed.
- Building all falls takes 94 ms (67 falls) to 173 ms (287 falls, 1000 x 1000 map) in a debug build.
- Not run: full benchmark tour, chains scenario test.
