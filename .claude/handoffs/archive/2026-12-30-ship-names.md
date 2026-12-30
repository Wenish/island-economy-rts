# Ship names
Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: None.

## Goal
Automatically name merchant, war, transport, free trader and pirate ships with evocative period two-word names.
## Acceptance criteria
- [x] All roles covered, manual renaming and persistence preserved.
- [x] Solution tests and client build pass.
## Constraints
Deterministic simulation, existing game language.
## Context pointers
Commands/RenameCommands.cs, Systems/Maritime/FreeTraderShipSystem.cs
## Work packages
### WP-0 Explore [x]
Explore creation, persistence and UI naming paths read-only. Report paths and relevant tests.
Result: GameSimulation.CreateShip covers all spawns. Remove the free trader override and reuse generation in NameRules.FillDefaults. ShipPanel and ShipListWindow display existing names.
### WP-1 Feature [x]
Inline: document decision, implement generation and test all roles and persistence. Verify solution and client.
Result: DD-146, ShipNames.Generate at creation and blank-name load. 144 combinations per role. 1813 tests passed, client builds.
## Decisions
2026-12-30 User requires two words and five role-specific styles.
## Open questions
None.
