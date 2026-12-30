# New warning sound for ui/warning

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: None. All 1,807 tests passed.

## Goal

Replace the failure drum behind `ui/warning` and the placement sound with Jonas's selected CC0 previews.

## Acceptance criteria

- [x] Six processed preview files exist outside the Godot project, with a note of source and character
- [x] Jonas picks a candidate (or asks for another round)
- [x] `ui/warning.ogg` is the chosen file; licenses updated; catalog test still finds the file
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds

## Constraints

- All audio CC0; no original Anno 1602 files (DD-135)
- Do not invent Godot `uid://` values; keep the existing `warning.ogg.import` uid
- Catalog id, 1500 ms cooldown and event mapping stay as they are
- `ui/urgent` stays the battle horn; stay distinct from `world/plague` and `world/harbour_bell`
- GDD §27.5, DD-135

## Context pointers

- `client/assets/audio/ui/warning.ogg` – current FunWithSound failure drum
- `client/assets/audio/LICENSES.md` – CC0 source table
- `tools/build/THIRD_PARTY_NOTICES.md` – same table for notices
- `client/scripts/Audio/SoundCatalog.cs:141` – Warning catalog entry
- `client/scripts/Audio/WorldMix.cs:316-322` – events that play Warning
- `tests/IslandEconomyRTS.Tests/Core/AudioTests.cs:18-37` – catalog files on disk

## Work packages

### WP-1 Handoff [x]
Agent: inline
Files: `.claude/handoffs/2026-12-30-warning-sound.md`, `.claude/handoffs/INDEX.md`
Do: Write this handoff and index line
Check: handoff exists
Result: Handoff and INDEX line written.

### WP-2 Candidates [x]
Depends on: WP-1
Agent: inline
Files: `tmp/warning-candidates/`
Do: License-check, download, trim to ~2 s, normalize, encode six stereo Ogg Vorbis previews
Check: six ogg files plus a README
Result: Round 1 field bells/drums rejected by Jonas. Round 2 is six short UI toast cues in `tmp/warning-candidates/`: desk ding, desk double, shop double, short chime, harpsichord fall, harpsichord step.

### WP-2b Mellow tweets [x]
Agent: inline
Files: `tmp/warning-candidates/round3/`
Do: Make short, lower pitched tweets using the documented CC0 birds source. Compare at the actual cooldown.
Check: Decode all previews and check duration, pitch and level.
Result: Six stereo Vorbis previews from DCPoke, Birds Singing 03.wav (CC0, https://freesound.org/people/DCPoke/sounds/387978/), via ambience/birds.ogg. Extracted calls at 2.528, 3.067–3.100 and 10.755 seconds, slowed with variable pitch, filtered and faded. 01 warm, 02 tup, 03 tweet, 04 duo, 05 low, 06 natural. Decoded at 44.1 kHz, 158–430 ms, dominant frequencies 590–929 Hz, peaks below 0.26.

### WP-2c Simple UI alerts [x]
Agent: inline
Files: `tmp/warning-candidates/round4/`
Do: Research notification UX and CC0 game UI packs. Select distinct, understated alerts without whistling.
Check: Compare levels, decode final previews and listen in sequence.
Result: Reviewed Microsoft UX sound guidance and Kenney Interface Sounds (CC0). Combined with existing Kenney wood and book samples. 01 soft, 02 double, 03 slide, 04 wood, 05 paper, 06 pulse. All six Ogg files decode at 44.1 kHz stereo, 227–402 ms. Verified WAV comparison against individual previews at 1500 ms intervals.

### WP-3 Pick and swap [x]
Depends on: WP-2
Agent: inline
Files: `client/assets/audio/ui/warning.ogg`, license docs
Do: Replace both shipped sounds, keep import UIDs, update licenses and exclude previews from the release.
Check: `Every_catalog_file_exists_on_disk`

Result: Both files byte-match the selections. Godot reimported both without metadata changes. Client and headless builds passed. Both smoke runs passed including sound checks. Godot reported a font and shaders still in use at shutdown.

## Decisions

- 2026-12-30: Jonas chose 01-soft for warnings and 04-wood for placement (DD-141).

- 2026-12-30: Jonas rejected round 3 as irritating whistles. Aim for a simple professional alert.

- 2026-12-30: Round 2 rejected. Try short, mellow tweets that stay comfortable on repeat.

- 2026-12-30: six mixed period candidates, swap only after Jonas picks — the current cue is a MIDI fail-sting and the choice is audible
- 2026-12-30: first round rejected — field bells and drums do not read as a UI toast warning; next round is short notification stings
