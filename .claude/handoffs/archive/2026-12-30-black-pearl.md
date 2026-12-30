# Black Pearl
Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: None.
## Goal
Allow Black Pearl in the random pirate draw.
## Acceptance criteria
Exactly one additional pirate name, duplicate protection, green suite and client build.
## Constraints
Keep deterministic generation and manual renaming.
## Context pointers
ShipNames.cs, RenameTests.cs, DD-146.
## Work packages
### WP-0 Explore [x]
Read-only review of test coverage for special names in RenameTests.cs.
Result: Merchant names use Pearl. Check the pirate-only exception and exhaust all 145 pirate names.
### WP-1 Implementation [x]
Inline change ShipNames, tests and docs. Run verify.
Result: DD-147. 145 pirate names including Black Pearl. 1814 tests passed, client builds.
## Decisions
2026-12-30 Black Pearl can appear by chance.
## Open questions
None.
