# Trade offers show how much was traded through them

Status: active
Created: 2026-12-24 · Updated: 2026-12-24
Next step: WP-1

## Goal

The player sees for each own trade offer how many tons were sold or bought through it and for how many coins (DD-108).

## Acceptance criteria

- [ ] Every trade at an offer (players, AI, market carts, routes, Free Trader's ship) counts on that offer, saved and equal on all peers
- [ ] Trade menu and the Trading Post's offers tab show the totals of own offers, the last trade is in the tooltip
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, smoke test passes, checked in pictures

## Constraints

- Counting rules in the simulation, the client only reads.
- New fields on `TradeOfferState` are optional: save format stays 19, protocol 33.
- Totals stay when price or limit change, start again when the offer switches between Sell and Buy, end with Remove.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/TradeOfferRules.cs` `Settle`: every trade between players
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/FreeTraderShipSystem.cs` `ExecuteTrades`: the Free Trader's ship
- `client/scripts/UI/Panels/TradeOfferWindow.cs`, `BuildingPanel.Storage.cs` `OffersTab`

## Work packages

### WP-1 Totals in the simulation [ ]
Agent: inline
Check: `TradeOfferTotalsTests`, full test run

### WP-2 Windows [ ]
Agent: inline
Depends on: WP-1
Check: client build, smoke test, `--scenario economy2 --fleet-shots=<dir> --fleet-shots-only=trade` pictures

## Decisions

- 2026-12-24: DD-108, see `docs/DesignDecisions.md`
