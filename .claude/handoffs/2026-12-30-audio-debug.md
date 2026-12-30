# Audio debug panel (F9)

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: —

## Goal

A separate F9 debug window for music and sounds: live tracks, a one-shot log, isolated playback, stable copyable names. Presentation only. Headless and smoke stay silent.

## Acceptance criteria

- [x] F9 opens the panel in a dev match; F8 has a button; Esc closes it
- [x] Live music, ambience layers, world loops and buses
- [x] One-shot log with played and rejected events, filters, copy
- [x] Solo a sound or a bus, then back to the game mix without restarting players
- [x] Stable names such as `ambience/harbour` and `ui/click_2`, one-click copy
- [x] Tests, client build, Godot smoke green

## Constraints

- Client never changes game state
- Debug mutes do not write AppSettings
- Automated runs stay silent and do not open the panel

## Context pointers

- `client/scripts/Audio/`
- `client/scripts/UI/AudioDebugPanel.cs`, `client/scripts/UI/DebugPanel.cs`, `client/scripts/Game/MatchControls.cs`
- DD-139, GDD §28.14

## Work packages

### WP-1 Core [x]
Agent: inline
Files: `Audio/AudioCue.cs`, `Audio/AudioDebug.cs`, hooks in AudioManager, MusicPlayer, AmbienceMixer, WorldAudio, SoundBank
Result: Stable keys, ring log, solo state, players report starts and rejections.

### WP-2 Panel [x]
Agent: inline
Files: `UI/AudioDebugPanel.cs`, MatchControls, DebugPanel
Result: F9 window, F8 button, Esc close, copy, solo, bus solo, back to game mix.

### WP-3 Docs and verify [x]
Agent: inline
Files: DD-139, GDD §28.14, GettingStarted, feature matrix
Result: tests 1807 passed · client builds · Godot headless build · smoke passed
