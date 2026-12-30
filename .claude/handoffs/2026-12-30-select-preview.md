# Selection sound auditions
Status: active
Created: 2026-12-30
Next step: Compare processed samples.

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
### WP-2 Audition [ ]
Source, process and check five offline previews and the reference.
## Decisions
Use freely reusable effects for local comparison.
## Open questions
Which cue does the user prefer?

