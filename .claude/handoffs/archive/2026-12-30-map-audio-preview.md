# Map opening sound previews
Status: done
Created: 2026-12-30
Next step: Wait for user selection before integration.

## Goal
Offer five playable previews for M in a local folder. Wait for selection before changing the game.

## Acceptance criteria
- [x] Five distinct playable cues, checked for timing and levels.

## Work packages
### WP-1 Explore [x]
Check client map key and UI audio style, read only. Result from Explore: Hud.cs routes M to LargeMapOverlay.Toggle in Minimap.cs. Opening is silent. Existing cues use wood and book foley.
### WP-2 Inline [x]
Generate and verify previews in Music/RTS-Map-20261230.
Result: Auditioned all five trimmed WAVs, checked MP3 decoding and tested keyboard logic. 1 parchment, 2 wood, 3 compass, 4 sail, 5 atlas. No game changes.
## Open questions
Which cue will the player choose?
