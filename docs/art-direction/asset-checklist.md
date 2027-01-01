# Asset checklist

Go through it with a fresh picture at zoom 10 and 26 on screen.

## Picture

- [ ] Recognisable at zoom 26 without a label. The signature prop is visible from the default side
- [ ] Next to three other assets on the sheet it is not brighter, darker, more colourful or more detailed than they are
- [ ] Roof is steep, thick, has eaves and a ridge, and dominates
- [ ] All four sides have openings or details. Nothing important is visible only from behind
- [ ] Dark stone base, corner posts or trims, framed windows
- [ ] Two to five props, not evenly spaced, some free yard
- [ ] Owner's colour is visible (not required for the first three residence tiers, nature and mines)
- [ ] No plate under the building, nothing floats, nothing sinks in
- [ ] No black areas, no pure white, no glossy spots
- [ ] No flicker when zooming from 7 to 85
- [ ] Landscape only: looks right in every region (`--art-lab=regions`), and `--regions=off` shows the default palette

## Mountains

- [ ] Heavy and round, no needle, no knife edge, from all four sides (`--art-lab=peaks`)
- [ ] The bank shows at zoom 26 where the mountain starts, also with the build grid on
- [ ] No thin rims, slabs or blades where bodies meet
- [ ] Rock runs around mines and quarries without gaps, spikes or rock through the blocks, seen from all four sides (`--art-lab=mountain`)
- [ ] Neighbouring mountains look different. Snow is rare

## Code

- [ ] Only `ArtStyle` paints, no `new Color`, no `Palette`
- [ ] Parts from `BuildingKit`, repeated props moved into it
- [ ] Registered with the correct visual id. `--art-lab=sheet:<id>` prints neither `OUTSIDE` nor `has no model`
- [ ] Walls and posts reach `BuildingKit.Sink` below ground
- [ ] Triangle count within the limits of the production guide
- [ ] No node, light or material per instance

## Run

- [ ] `dotnet build client/IslandEconomyRTS.Client.csproj --nologo`
- [ ] Smoke test (`--smoke-test`) passes: checks all footprints and the mine portal
- [ ] For new categories: scenario tests and a picture in `docs/art-direction/references/`
