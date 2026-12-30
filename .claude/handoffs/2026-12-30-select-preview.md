# Selection sound auditions
Status: done
Created: 2026-12-30
Next step: Await the preferred cue.

## Goal and acceptance criteria
Provide five softer, quieter sounds with a direct comparison to the current cue.
## Constraints
Audition only. Leave the client unchanged.
## Context pointers
client/assets/audio/ui/select.ogg
## Work packages
### WP-1 Playback [x]
Explore playback paths and level for all three selection types. Check via source references.
Result: SelectionTool.cs lines 628-678 share select.ogg at 0 dB and 3% pitch variation per SoundCatalog.cs. Verified against source.
### WP-2 Audition [x]
Source, process and check five offline previews and the reference.
Result: Local Music/RTS-Select-20261230/index.html embeds six WAVs. Chrome scheduled 24 sources in rapid mode. WAV and MP3 decoded. Peaks below -7 dBFS for all five. No game changes.
Kenney Interface Sounds CC0 sources in order: bong_001 + back_004, drop_003, pluck_002 + back_002, maximize_008, glass_002 + bong_001.
## Decisions
Use freely reusable effects for local comparison.
## Open questions
Which cue does the user prefer?
