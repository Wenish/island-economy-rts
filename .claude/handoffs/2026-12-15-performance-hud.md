# Performance HUD
Status: active
Created: 2026-12-15 · Updated: 2026-12-15
Next step: Implement and test the F7 HUD.

## Goal
Show FPS and multiplayer health under the top right toolbar on a debug key.

## Acceptance criteria
- [ ] Small optional panel with two lightweight ten-second graphs and current values.
- [ ] Tests, client build and headless smoke pass.

## Constraints
Keep measurement outside simulation, avoid extra traffic and hidden rendering.

## Context pointers
- client/scripts and src networking layers

## Work packages
### WP-0 Explore [x]
Agent: Explore
Files: client and src, read only
Do: Find real RTT or equivalent metrics for both roles and transports.
Check: Report verified call sites.
Result: SimDriver.cs:48–49 exposes TCP and Steam sessions. HostSession.cs:55 and ClientSession.cs:216 provide RTT, initially -1.

### WP-1 HUD [ ]
Agent: inline
Files: client/scripts, controls documentation
Do: Implement metrics, toggle and drawing.
Check: Full verification and smoke.
Result:

## Decisions
- 2026-12-15 Use the highest connected peer RTT on the host and host RTT on the client. F7 is free.

## Open questions
- None.
