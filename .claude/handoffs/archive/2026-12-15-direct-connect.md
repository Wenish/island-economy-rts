# Steam-free direct connect
Status: done
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Optional visual check and live Steam session with two accounts.

## Goal
Host and join a match with two clients on one PC without Steam while keeping Steam available.

## Acceptance criteria
- [x] Host and join via address and port with localhost defaults
- [x] Two processes connected without Steam, Steam path preserved
- [x] Tests and client build green

## Constraints
Keep session authority and Steam isolation (GDD §22, §28.7).

## Context pointers
README.md, docs/technical/Multiplayer.md, tools/build/network-smoke.sh

## Work packages
### WP-0 Explore [x]
Agent: Explore
Do: Trace current menu, TCP, Steam and two-client smoke. Report gaps and relevant paths. Read-only.
Check: identify how to test the real UI flow.
Result: MultiplayerScreen.cs:29, LoadGameScreen.cs:103 and MainMenu.cs:145 gate TCP on DevBuild. MatchSetupScreen.cs:162 already defaults to one remote human. network-smoke.sh:15 passes --dev. Test a normal release export without the flag.
### WP-1 Decision [x]
Agent: inline
Files: docs/DesignDecisions.md and multiplayer spec
Check: scope matches user request.
Result: DD-002 recorded in the decision log, GDD §22.1 and multiplayer spec.
### WP-2 Client and verification [x]
Agent: inline
Files: client, README.md and test tooling as needed
Check: verify, Quick Play and two-process smoke.
Result: Direct TCP available in menu, saved matches and CLI without --dev. Shared port and separate host field. Updated README and test instructions. 256 tests passed, client and Godot editor builds green, Quick Play passed. Two headless processes exchanged commands and restored host state on macOS arm64 in editor and exported release without Steam or --dev. Visual menu and live Steam untested.

## Decisions
- 2026-12-15: support direct connection alongside Steam for local testing.

## Open questions
- Existing TCP sessions already support two local clients.
