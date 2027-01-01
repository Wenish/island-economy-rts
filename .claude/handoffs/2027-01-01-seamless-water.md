# Seamless water

Status: done

## Goal
The sea moves without hard edges, cut strokes or jumps (user screenshot: straight edge in the shallow water, cut strokes in open sea).

## Findings
- The edge is a one pixel colour jump along a tile axis that fades to 0 at one end: a noise cell disagrees with its neighbour about a corner.
- Suspect: `hash12` in `vnoise` (float, `fract` turns a rounding error into 0/1). Proven on the GPU (RTX 4070 Ti) by marking such cells.
- The sea clock jumps back to 0 after 3600 s, `TIME` too.

## Plan
1. [x] Reproduce: paint places red where the float hash and a corner from the neighbour cell differ.
2. [x] Integer hash for lattice points in `painterly.gdshaderinc` (`vnoise`, `vnoise3`, `cells`) and `paving.gdshaderinc`.
3. [x] Clocks of sea, wind and `TIME`: 4 hours.
4. [x] Art guide, pictures, performance test, tests, smoke test.

## Result
- Pixels at a noise seam in two test views of the sea: about 33,500 before, 0 after.
- 1968 tests passed, client builds, smoke test exit 0. Pictures: sea, storm, golden hour, night, island, rivers, mountain.
- Benchmark (`--freeze`, town_wide, mountain, coast, game of the user open beside it): GPU time within 1 to 3 %. Full tour not run.
- `sea_chart.gdshader` (start picture, does not move) keeps its own float hash.
