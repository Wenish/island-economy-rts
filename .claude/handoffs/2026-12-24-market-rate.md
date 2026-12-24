# Market rate per good from real trades

Status: done
Created: 2026-12-24 · Updated: 2026-12-24
Next step: none

## Goal

The trade windows show a rough current rate per good, taken from trades that really happened. Without any trades they show the
Free Trader's prices as a starting point (DD-100).

## Acceptance criteria

- [x] Trades at Trading Post offers (players, AI, Free Trader's ship) feed one rate per good, saved and equal on all peers
- [x] Trade menu (table, goods list, editor), Free Trader window and foreign trade window show the rate or the trader's prices
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test passes, checked in pictures

## Constraints

- Rate rules in the simulation, the client only reads. Numbers in `balance.json` (content hash changes).
- New serialized field `GameState.Market`: optional, save format stays 19, protocol 30.
- The rate never changes a price by itself. Default offer prices stay the trader's prices (DD-061).

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/TradeOfferRules.cs` `Settle`: every trade between players
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/FreeTraderShipSystem.cs` `ExecuteTrades`: the Free Trader's ship
- `client/scripts/UI/Panels/TradeOfferWindow.cs`, `TraderWindow.cs`, `ForeignTradeWindow.cs`

## Work packages

### WP-1 Rate in the simulation [x]
Agent: inline
Check: `MarketRateTests`, full test run

### WP-2 Trade windows [x]
Agent: inline
Depends on: WP-1
Check: client build, smoke test, `--scenario economy2 --fleet-shots=<dir> --fleet-shots-only=trade` pictures

## Decisions

- 2026-12-24: DD-100, see `docs/DesignDecisions.md`
- 2026-12-24: deals at the trader island do not count, their price is fixed and already shown as the fallback
- 2026-12-24: the fill bar of a hold shares its width with the price, the amount was cut off next to a price before

## Result

`MarketRules` keeps the recent trades per good in `GameState.Market` and averages them, `MarketText` words them for the windows. All
tests, smoke test, chains scenario test and TCP network smoke pass (Windows, headless). Pictures checked for the trade menu, its goods
list, the Free Trader and a foreign Trading Post with cargo. Not pictured: a foreign post that has sell offers (the AI had none).
Not run: Steam transport, benchmark. Protocol is 30, save format stays 19.
