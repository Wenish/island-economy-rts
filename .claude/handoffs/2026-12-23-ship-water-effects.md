# Ship effects on the water

Status: done
Created: 2026-12-23 · Updated: 2026-12-23
Next step: none

## Goal

Selection ring, move marker and wake of a ship must sit visibly on the water. The wake must show how the ship turned, so the
ship feels like a part of the sea.

## Acceptance criteria

- [x] Ring, marker and wake are visible (pictures from two opposite camera sides, close and far)
- [x] The wake follows the sailed path and bends in turns; the ship heels in a turn
- [x] The wake freezes while the game is paused and follows the game speed
- [x] Client builds, smoke test and `dotnet test IslandEconomyRTS.slnx` green, pictures checked

## Constraints

- Presentation only, no simulation, protocol or save change
- Colours from `ArtStyle` (DD-088); one draw call for all wakes, no `_Process` per ship

## Context pointers

- `client/scripts/World/ShipRenderer.cs`: pose, bob, old rigid wake plane
- `client/scripts/World/SelectionRenderer.cs`: rings and order marker
- `client/scripts/World/Art/TerrainMaps.cs`: water materials (suspected cause: transparent sorting, no render priority)
- `client/scripts/Build/BuildTool.cs`: second, unused move marker at a fixed height

## Work packages

### WP-1 Screenshot tool and cause [x]
Agent: inline
Files: `client/scripts/Game/ShipShots.cs`, `GameRoot.cs`, `MainMenu.cs`, `LaunchOptions.cs`
Do: `--ship-shots=<dir>` sails a ship straight, turns it, saves pictures of ring, marker and wake.
Check: before pictures
Result: Before pictures: none of the three effects was visible. The transparent sea was drawn after them.

### WP-2 Rings and markers on the water [x]
Agent: inline
Files: `TerrainMaps.cs`, `SelectionRenderer.cs`, `Materials.cs`, `BuildTool.cs`, new shader
Check: pictures
Result: Render priorities for the water, `sea_mark.gdshader` for ring, order marker and trader ring (the trader ring floated above the sea; not checked in a picture). Unused marker in `BuildTool` removed.

### WP-3 Wake along the sailed path, heel in turns [x]
Agent: inline
Files: `ShipRenderer.cs`, new `WakeRenderer.cs`, `wake.gdshader`
Check: pictures, smoke test
Result: Wake mesh from the sailed path, one draw call; hull heels out of turns and swings back. Unit tests 1539, smoke, military scenario and TCP network smoke passed.

## Decisions

- 2026-12-23: fix the drawing order at the water materials, not per effect: every transparent effect at sea had the problem
- 2026-12-23: ages of the foam run on game time, so pause and 4x speed show the same track

## Open questions

- none
