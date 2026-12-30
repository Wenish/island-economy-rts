# Keep action costs visible
Status: done
Created: 2026-12-30
Next step: None.

## Goal
Players can plan purchases and upgrades even when short of coins or goods.

## Acceptance criteria
- [x] Ship and residence details and cost remain visible alongside the reason.
- [x] Tests, client build and Godot smoke pass.

## Constraints
Presentation only. Preserve eligibility and localization.

## Context pointers
client/scripts and docs/research/Anno1602-FeatureMatrix.md

## Work packages
### WP-0 Explore [x]
Explore agent, inspect existing screenshot and scenario options to verify blocked actions, report best path here. No code edits.
Result: GuideShots frame 17 shows an eligible residence. ScenarioTest only previews construction cards. Use UiGallery's tooltip examples with a disabled KitButton and --ui-gallery --screenshot=<path>. KitButton.cs drops details in both tooltip paths.
### WP-1 Implement and verify [x]
Inline, update action descriptions and feature matrix. Check build, tests, smoke and picture.

Result: KitButton retains tooltip details and adds an amber warning. Verified both examples in the gallery and a blocked upgrade in Quick Play. 1807 tests passed, client and Godot builds passed, smoke passed with shutdown resource errors.

## Decisions
Keep existing rules.

## Open questions
All KitButton actions with a disabled reason.
