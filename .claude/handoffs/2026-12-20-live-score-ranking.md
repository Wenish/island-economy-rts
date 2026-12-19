# Live score ranking

Status: done
Created: 2026-12-20 · Updated: 2026-12-20
Next step: none (done)

## Goal

Live points ranking of all players in the HUD (above the minimap, not overlapping the building menu).
Score = completed buildings (by effort) + residents (per tier weight) + 1 per produced good. Must grow slowly.

## Acceptance criteria

- [ ] ScoreRules tested (buildings, residents, produced goods, ruins/under construction excluded)
- [ ] HUD list right side above minimap, sorted desc, player colours, local player highlighted
- [ ] Construction menu shortened so both never overlap
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/ScoreRules.cs` – scoring (new)
- `PlayerState.GoodsProduced` – counter incremented in `EconomyProduction.Advance`
- `Content/Data/tiers.json` `scorePerResident`: 1,2,3,5,8
- Building points = max(1, round(coins / 50)) of buildCost
- `client/scripts/UI/Hud.cs` BuildConstructionMenu / BuildScoreboard

## Work packages

### WP-1 Simulation score + counter [ ]
### WP-2 HUD scoreboard + layout [ ]
### WP-3 Tests + verify [ ]

## Decisions

- 2026-12-20: Inline work, no subagents — small, tightly coupled change.
- 2026-12-20: Score is derived (not stored) except the produced-goods counter; no protocol bump needed (JSON state, additive field).
