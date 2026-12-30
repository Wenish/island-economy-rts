# Softer selection cue
Status: done
Created: 2026-12-30
Next step: Complete.
## Goal and acceptance criteria
Selection uses the approved book edit, a little quieter than placement.
## Constraints
Preserve placement and other sounds.
## Context pointers
client/assets/audio/ui, SoundCatalog.cs, Music/RTS-Select-20261230/round2/1.wav
## Work packages
### WP-1 [x]
Explore documentation references. Implement and document cue, check levels, client build and Godot smoke.
Result: Stereo Vorbis, approved edit reduced by 5.5 dB. K-weighted maximum over 50 ms is 2.2 dB below placement. Client build, Godot build and smoke passed. DD-142.
## Decisions
Frequent selection should stay quieter than building.
## Open questions
None.
