# Permanent building unlocks
Status: done
Created: 2026-12-30
Next step: None.
## Goal and acceptance
Buildings stay unlocked after population loss, including reload. Verify tests and client.
## Constraints and context
Authority in ConstructionRules.cs:99, GDD §5.8. Preserve unrelated work.
## Work packages
### WP-1 [x] Explore client and special conditions (Explore, read only)
Result: BuildPanelCatalog checks counts independently. Keep non-building gates live.
### WP-2 [x] Implement, document, test and verify (inline)
Result: DD-145, optional per-player peaks (format 20), replay protocol 41, client locks and AI. 1811 Release tests passed. 8 focused Debug tests passed including additional pre-tick demolition case. Client, headless build, smoke and TCP passed with resource cleanup warnings at exit.
## Decisions
2026-12-30 User confirmed permanent building unlocks.
