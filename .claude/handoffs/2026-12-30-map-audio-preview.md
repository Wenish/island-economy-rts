# Map opening sound previews
Status: active
Created: 2026-12-30
Next step: Prepare local listening copies.

## Goal
Offer five playable previews for M in a local folder. Wait for selection before changing the game.

## Acceptance criteria
- [ ] Five distinct playable cues, checked for timing and levels.

## Work packages
### WP-1 Explore [x]
Check client map key and UI audio style, read only. Result from Explore: Hud.cs routes M to LargeMapOverlay.Toggle in Minimap.cs. Opening is silent. Existing cues use wood and book foley.
### WP-2 Inline [ ]
Generate and verify previews in Music/RTS-Map-20261230.
## Open questions
Which cue will the player choose?
