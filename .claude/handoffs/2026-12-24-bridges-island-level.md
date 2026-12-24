# Bridges flush at island level

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none, done

## Goal

Bridges over rivers lie exactly at island level (LandLevel 0.62) and meet the road tile in front of them flush, with no step or gap. Presentation only.
Plan: /Users/jonasvoland/.claude/plans/kannst-du-nochmals-ran-nested-babbage.md

## Acceptance criteria

- [x] Bridge deck at LandLevel, road tile in front flat to its edge (abutment), no hole under the bridge end
- [x] Carts and carriers walk on the deck height
- [x] Smoke test checks deck and abutment height
- [x] Art shots of the coast lab look right; client builds, smoke test green
- [x] DD-096 recorded, asset guide + feature matrix updated

## Constraints

- Colours only from ArtStyle (DD-088), check visuals with art-shots
- No sim/save/protocol change

## Context pointers

- `client/scripts/World/RoadRenderer.cs:134-136` bridge placed on TileTop of river tile (too low)
- `client/scripts/World/Art/TerrainField.cs:265-280` wet lowering reaches into the land tile
- `client/scripts/World/TerrainHeights.cs:54-75` corner cache, TileTop
- `client/scripts/World/TerrainRenderer.cs:83-103` layout change → reshape
- `client/scripts/World/Art/RoadMeshes.cs:93-141` bridge meshes
- `client/scripts/Game/ArtLab.cs:227-234` coast lab with every bridge kind

## Work packages

### WP-1 Height field abutments + deck at LandLevel + meshes [x]
Agent: inline
Files: TerrainField, TerrainHeights, TerrainRenderer, RoadRenderer, RoadMeshes
Check: client build, art shots coast lab
Result: TerrainField.SetBridges keeps abutment tiles out of the river cut; TerrainHeights.TileTop/SurfaceAt = LandLevel on bridges; deck at LandLevel+0.03; RoadMeshes.Abutment for wood and stone. Coast lab shots from 4 sides: flush, no gap. Commit 8a6fe44.

### WP-2 Smoke test check [x]
Agent: inline
Files: client/scripts/Game/SmokeTest.cs
Check: --smoke-test
Result: BridgeGap check in step 3; smoke passes. Quick Play map has no river in the start territory, so the check is skipped there. Commit 34c5444.

### WP-3 Docs: DD-096, asset guide, GDD §9.2, feature matrix [x]
Agent: inline
Result: DD-096, GDD 0.48 §9.2, asset guide Bridges paragraph, matrix row Flüsse.

## Decisions

- 2026-12-24: Only abutment tiles next to bridges stay flat; other river banks unchanged — keep the river look, fix only the connection.

## Open questions

- Smoke bridge check only runs on maps with a river in the start territory.
