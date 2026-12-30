# Service substitutions
Status: done
Created: 2026-12-30
Next step: None.
## Goal
Match Anno 1602 public service replacements.
## Acceptance criteria
- [x] Church covers chapel within range, other confirmed replacements work.
- [x] Tests and client build green.
## Constraints
Use existing service definitions. No changes to unlocks.
## Context pointers
Content/Data/buildings.json:1023, Systems/EconomyPopulation.cs:460
## Work packages
### WP-0 Explore [x]
Agent: Explore. Check AI and client service consumers for bypasses, read only. Report paths.
Result: Extra services already supported in simulation and client. Two AI checks need adjustment.
### WP-1 Rules and tests [x]
Agent: inline. Verify original, update data and docs, test simulation and build client.
Result: DD-143 applied to data, AI and population scenario. 1810 Release tests passed and client builds.
## Decisions
- 2026-12-30: Church supplies chapel as in Anno 1602.
## Open questions
- Confirmed college replaces school (DD-143).
