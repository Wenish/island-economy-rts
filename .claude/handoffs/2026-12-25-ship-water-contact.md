# Resting ships sit in the water

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none

## Goal

A resting ship looked pasted onto the sea. It gets a dark edge on the water at the hull, a thin broken foam seam and faint rings that
run outwards in time with its bobbing. When it sails, seam and rings pass over into the wake, the dark edge stays (DD-128).
Presentation only.

## Acceptance criteria

- [x] Every ship type has the effect, close to its real waterline, also at a quay and in the F8 preview
- [x] No jump when a ship stops or leaves, nothing left behind by a sunk ship, clearly different from the selection ring
- [x] Tests, client build, smoke test green; fleet100 benchmark not more than 10 % slower

## Context pointers

- `client/scripts/World/ShipRenderer.cs`: pose, berth and sinking per frame
- `client/scripts/World/WakeRenderer.cs`: foam while sailing
- `client/assets/shaders/water.gdshader:132`: foam collar from the depth buffer. It only shows at the bow, because hulls narrow below the water

## Work packages

### WP-1 Effect [x]
Agent: inline
Files: `ShipHull.cs`, `ShipModels.cs`, `HullWaterRenderer.cs` (new), `hull_water.gdshader` (new), `Materials.cs`, `ShipFigure.cs`,
`ShipRenderer.cs`, `ShipPreview.cs`, `SmokeTest.cs`, `ShipShots.cs`
Check: `verify`, art lab scenes, `--ship-shots`, benchmark
Result: 1656 tests, client build and headless smoke test passed. Pictures checked: formation, four headings, quays, night, storm, stopping,
resting, leaving, F8 preview, sinking ships. Benchmark fleet100 against the state before: GPU at most +6 % (0.04 ms), CPU at most +6 %
(0.05 ms). Instance data is written in one buffer per type; two calls per ship cost twice as much. Lategame benchmark: no regression.

### WP-2 Docs [x]
Agent: inline
Files: DD-128, GDD §25.5, feature matrix, `ships.md`, `asset-production-guide.md`, reference picture
Result: done, picture 30-water-at-the-hull

### WP-3 Leaving and weather [x]
Agent: inline
Do: seam and rings stay in the water when a ship turns or leaves (they turned with the hull); weather changes the effect (DD-128 addition)
Files: `HullWaterRenderer.cs`, `hull_water.gdshader`, `painterly.gdshaderinc` (`swell_phase`), `water.gdshader`, `ShipHull.cs`, `ShipRenderer.cs`,
`ShipPreview.cs`, `SmokeTest.cs`, `ShipShots.cs`
Result: smoke test checks that rings stay behind and fade. Pictures: clear, fog, rain, storm from both sides, leaving in a real match. Benchmark: separate runs differ by
up to 24 %, so old and new were measured in turns, twice each: GPU within 1 %, CPU within 6 %.

## Decisions

- 2026-12-25: look and behaviour while sailing chosen by the user (DD-128)
- 2026-12-25: one MultiMesh per ship type with a skirt built from the waterline, instead of a distance function in the shader: exact fit, cheap
