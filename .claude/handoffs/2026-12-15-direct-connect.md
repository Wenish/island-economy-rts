# Steam-free direct connect
Status: active
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Expose existing TCP paths in normal builds.

## Goal
Host and join a match with two clients on one PC without Steam while keeping Steam available.

## Acceptance criteria
- [ ] Host and join via address and port with localhost defaults
- [ ] Two processes connected without Steam, Steam path preserved
- [ ] Tests and client build green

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
### WP-2 Client and verification [ ]
Agent: inline
Files: client, README.md and test tooling as needed
Check: verify, Quick Play and two-process smoke.

## Decisions
- 2026-12-15: support direct connection alongside Steam for local testing.

## Open questions
- Existing TCP sessions already support two local clients.
