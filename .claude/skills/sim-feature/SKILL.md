---
name: sim-feature
description: Implement or change a gameplay rule in the authoritative C# simulation (src/IslandEconomyRTS.Simulation), such as island settlement and territory, construction, roads and transport jobs, production, island inventories, population growth/needs/tiers, finances and taxes, ships and cargo, trade routes, trading, diplomacy, combat, events, or victory. Covers the command → validation → tick → snapshot → test flow. Use whenever gameplay behaviour changes, or a new IGameCommand is added.
---

# Simulation feature workflow

## Rules (from CLAUDE.md, not negotiable)

- `src/IslandEconomyRTS.Simulation` must not reference Godot.
- State changes only inside `GameSimulation` (or systems it owns), triggered by a tick or an `IGameCommand`.
- The 20 Hz fixed tick (`GameSimulation.FixedDeltaSeconds`) owns match state. Slow systems run on
  their own intervals (§28.6). Game speed and pause scale all time-dependent systems consistently (§28.11).
- Player identity comes from the session, never from the command payload. `PlayerId` in a command is
  filled in by the host or transport layer.
- Population is aggregated per residence (§28.9). Don't create entities per resident.
- Inventories are per island (§7.3). Goods only move between islands by ship.

## Steps

1. **Spec**: find the GDD section (`grep -n "^#" docs/GameDesignDocument.md`), any spec in
   `docs/gameplay/`, and `docs/DesignDecisions.md`. If the rule is "separat spezifiziert" and no
   spec exists, use the `gdd-spec` skill first, or record the assumption in the handoff's Decisions.
2. **Locate**: `grep -rn` for the system in the sim. Check the tick order (documented in
   `docs/technical/Architecture.md` or `Simulation.md` once it exists). Put new logic in the right
   phase, and say why if you change the order.
3. **Command** (if player-facing): add a `sealed record XCommand(int PlayerId, …) : IGameCommand`
   (names from §28.5, e.g. `PlaceBuildingCommand`, `CreateTradeRouteCommand`). Handle it with
   **full validation first**: owner, entity exists, correct kind, territory and placement rules,
   state allows it, gold and goods available. Reject invalid commands with no partial mutation
   (return false). AI uses the same command (§21.5).
4. **Data before code**: costs, durations, recipes, consumption rates, capacities and stats go in
   definition tables (see `game-content`), not as magic numbers in the logic.
5. **Snapshot and save**: if the client must see the new state, extend the snapshot and the protocol
   together (`netcode` skill). New persistent state must also go into the save game (§23).
6. **Tests** in `tests/IslandEconomyRTS.Tests` (xUnit). At minimum:
   - Happy path across ticks (step N ticks, assert the outcome).
   - An invalid command is rejected and the state is unchanged.
   - Conservation: goods and gold are neither created nor lost by transport, cargo loading,
     trade or production unless the rule says so.
   - Determinism: two sims with the same seed and the same commands give the same state (when relevant).
   - Save → load → continue gives the same state as continuing directly (when state was added).
7. **Verify** with the `verify` skill.
8. **Feature matrix**: update the matching row(s) in `docs/research/Anno1602-FeatureMatrix.md`
   (status, "So hier", reference). If the rule deliberately differs from Anno 1602, use the status
   `bewusst anders` and name the reason and DD. Add a row if the feature isn't listed yet; a feature Anno 1602 doesn't have goes into the table
   "Neu im Rework".

## Pitfalls

- Don't mutate a `Dictionary` while iterating over it. Collect the changes, then apply them.
- When a building, warehouse, ship or harbour is removed, cancel or reassign the transport jobs,
  reservations and trade route stops that refer to it (§9.4, §14.7).
- Reserve goods and target capacity when a job or loading order is created, not when it's delivered.
- Trade routes must handle missing goods, full storage and lost harbours without stalling forever (§14.7).
- Unit and ship behaviour: an explicit player command overrides automatic behaviour (§18.4).
