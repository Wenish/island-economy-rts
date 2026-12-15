# Standalone hybrid test builds
Status: done
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Native Windows and Intel Mac trials when available.
## Goal
Deliver local standalone ZIPs of the current hybrid multiplayer game.
## Acceptance criteria
- [x] Both archives contain runnable game, matching runtime and Steam libraries.
- [x] Verify ZIPs, macOS signing, application smoke and TCP smoke. Report Windows runtime availability.
## Constraints
Keep binary artifacts local and out of git. Preserve older distribution ZIPs.
## Context pointers
- tools/build/export.sh and client/export_presets.cfg
## Work packages
### WP-1 Packaging [x]
Agent: inline plus Explore
Files: ignored build directory
Do: Export, verify and deliver both archives. Explore checks standalone requirements read-only.
Check: Verify test suite and packaged client.
Result: tools/build/export.sh --require-steam macos windows produced build/dist/IslandEconomyRTS-0.0.1-dev.76bf0ba-{macos-universal,windows-x86_64}.zip. ZIP CRCs, assemblies, runtime, notices, Steam libraries and executable architectures verified. macOS ad hoc signature, standalone arm64 headless Quick Play and two-process TCP passed (42 replay steps, no resyncs). 269 tests passed.
## Decisions
- Use project Release presets for both targets.
## Open questions
- No Windows runtime on this Mac. Live Steam requires a project App ID.
