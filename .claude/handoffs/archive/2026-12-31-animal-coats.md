# Black sheep and black and white cows

Status: done
Created: 2026-12-31 · Updated: 2026-12-31
Next step: None

## Goal

Herds also have black sheep and black and white cows. Every client shows the same animals at a farm without any network traffic.

## Acceptance criteria

- [x] Black sheep (also when shorn) and black and white cows in the mix, checked in a picture
- [x] The looks at a farm depend only on building id and herd size, not on when an animal came out
- [x] Smoke test covers it, client builds
- [x] DD-162, GDD, feature matrix and asset guide are up to date

## Constraints

- Presentation only: no change to simulation, protocol or saves (DD-091)
- Colours only from `ArtStyle` (DD-088)
- Positions and movement stay local to each client

## Context pointers

- `client/scripts/World/Herd.cs` `Look`, `Create`, `Add`, `SendHome`: the number of an animal was the count of animals outside,
  including those on the way home, so it depended on timing
- `client/scripts/World/Art/AnimalModels.cs` `CowCoats`; coat 2 is the draught ox of `BuildingModels.Farms.cs`, keep its index

## Work packages

### WP-1 Coats, fixed slots, smoke test [x]
Agent: inline
Check: client build, smoke test, `--art-lab=herds` picture

### WP-2 Docs [x]
Agent: inline
Result: DD-162, GDD 1.10, feature matrix and asset guide updated.

## Verification

1,930 tests passed, smoke test passed (includes `CheckLooks`), pictures checked, benchmark sections town and zoom without regression.
Not tested: two running clients side by side.
