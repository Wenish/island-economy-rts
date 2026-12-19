# Fire outbreaks wait for local fire-station readiness (DD-051)

Status: done
Created: 2026-12-19 · Updated: 2026-12-19
Next step: none — DD-051 and the fire-outbreak gate are complete.

## Goal

Random fires may only start after the player has unlocked the fire station and the affected
settlement itself meets the station's unlock population requirement. A large settlement
elsewhere must not expose a small settlement to fire.

## Acceptance criteria

- [x] DD-051, GDD §19.1 and the feature matrix describe the rule.
- [x] Random ignition skips settlements whose local population is below the fire station unlock.
- [x] A globally unlocked player still has no fire in a small local settlement.
- [x] Fire starts normally once the local settlement meets the threshold.
- [x] Existing fire spread, extinguishing, determinism and save continuation remain intact.
- [x] `dotnet test IslandEconomyRTS.slnx` green; client builds. Godot not needed (no client or scene code changed).

## Constraints

- Simulation remains pure C#, deterministic, stable-iteration and fixed-tick.
- Reuse the fire station's data-driven unlock requirement; do not duplicate the 15-settler value.
- Direct `FireRules.Ignite` remains available for tests/scenarios and existing fires continue.
- GDD §19.1 and DD-051 are authoritative.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/FireSystem.cs` – random ignition loop and existing fire rules.
- `src/IslandEconomyRTS.Simulation/Systems/ConstructionRules.cs` – player-wide and settlement-local population helpers.
- `src/IslandEconomyRTS.Simulation/Content/Data/buildings.json` – fire station unlock requirement.
- `tests/IslandEconomyRTS.Tests/Disasters/FireTests.cs` – ignition determinism and fire behaviour coverage.

## Work packages

### WP-1 Record rule [x]
Agent: inline
Files: design docs, feature matrix, handoff index
Do: record DD-051 and update the matching GDD section, history and feature matrix.
Check: documentation diffs are internally consistent.
Result:
DD-051 added; GDD §19.1, version history and the Feuer matrix row now describe the local gate.

### WP-2 Add and verify local ignition gate [x]
Agent: inline
Files: `FireSystem.cs`, `ConstructionRules.cs`, `FireTests.cs`
Do: gate random ignition by both player unlock and the affected settlement's local unlock population.
Check: focused FireTests, then full verify skill.
Result:
Added a data-driven `IsUnlockedInSettlement` helper and cached eligible settlement IDs once per fire check.
Random ignition uses that cache; direct ignition/spread behavior is unchanged. Added focused gate and RNG tests.
Focused FireTests: 13 passed. Full suite: 972 passed. Client build: 0 errors, 0 warnings.

## Decisions

- 2026-12-19: Fire outbreaks require the player's fire-station unlock and the affected settlement's own population requirement (DD-051).

## Open questions

- None.
