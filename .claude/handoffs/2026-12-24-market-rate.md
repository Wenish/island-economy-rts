# Market rate per good from real trades

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-1

## Goal

The trade windows show a rough current rate per good, taken from trades that really happened. Without any trades they show the
Free Trader's prices as a starting point (DD-100).

## Acceptance criteria

- [ ] Trades at Trading Post offers (players, AI, Free Trader's ship) feed one rate per good, saved and equal on all peers
- [ ] Trade menu (table, goods list, editor), Free Trader window and foreign trade window show the rate or the trader's prices
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test passes, checked in pictures

## Constraints

- Rate rules in the simulation, the client only reads. Numbers in `balance.json` (content hash changes).
- New serialized field `GameState.Market`: optional, save format stays 19, protocol 30.
- The rate never changes a price by itself. Default offer prices stay the trader's prices (DD-061).

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/TradeOfferRules.cs` `Settle`: every trade between players
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/FreeTraderShipSystem.cs` `ExecuteTrades`: the Free Trader's ship
- `client/scripts/UI/Panels/TradeOfferWindow.cs`, `TraderWindow.cs`, `ForeignTradeWindow.cs`

## Work packages

### WP-1 Rate in the simulation [ ]
Agent: inline
Check: `MarketRateTests`, full test run

### WP-2 Trade windows [ ]
Agent: inline
Depends on: WP-1
Check: client build, smoke test, `--scenario chains --fleet-shots` pictures

## Decisions

- 2026-12-24: DD-100, see `docs/DesignDecisions.md`
- 2026-12-24: deals at the trader island do not count, their price is fixed and already shown as the fallback
