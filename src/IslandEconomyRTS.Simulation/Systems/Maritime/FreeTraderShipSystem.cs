using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-066: roaming Free Trader ships (one per neutral trader island). Each ship prioritizes player Trading Posts
/// that have active, fair-priced <see cref="SettlementState.TradeOffers"/>, executing both Buy and Sell offers against
/// its home <see cref="TraderState"/> stock. When no fair offers are active, it cruises from harbour to harbour across
/// reachable settlements (and loops via its home trader island if only one settlement exists) so the world stays lively.
/// The static trader island remains fully usable by player ships.</summary>
public sealed class FreeTraderShipSystem : ISimulationSystem
{
    public const int DockStayTicks = 4 * SimConstants.TicksPerSecond;
    public const int IdleCooldownTicks = 10 * SimConstants.TicksPerSecond;

    public string Name => "FreeTraderShips";

    public void Initialize(GameSimulation sim) => EnsureTraderShips(sim);

    public void Update(GameSimulation sim)
    {
        EnsureTraderShips(sim);
        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.HomeTraderId <= 0) continue;
            StepShip(sim, ship);
        }
    }

    private static void EnsureTraderShips(GameSimulation sim)
    {
        if (sim.State.Traders.Count == 0 || sim.Content.Ships.Count == 0) return;
        foreach (var trader in sim.State.Traders.Values)
        {
            var exists = false;
            foreach (var s in sim.State.Ships.Values)
                if (s.HomeTraderId == trader.Id) { exists = true; break; }
            if (exists) continue;

            var def = sim.Content.FindShip("small_trading_ship") ?? sim.Content.Ships[0];
            var ship = GameSimulation.CreateShip(sim.State, def, SimConstants.NoPlayer,
                trader.Dock.X + 0.5, trader.Dock.Y + 0.5, 0);
            ship.HomeTraderId = trader.Id;
            ship.Name = "Free Trader";
        }
    }

    private static bool AtHome(ShipState ship, TraderState trader)
    {
        var dx = ship.X - (trader.Dock.X + 0.5);
        var dy = ship.Y - (trader.Dock.Y + 0.5);
        return dx * dx + dy * dy <= HomeRadius * HomeRadius;
    }

    private const double HomeRadius = 2.0;

    private static void StepShip(GameSimulation sim, ShipState ship)
    {
        if (!sim.State.Traders.TryGetValue(ship.HomeTraderId, out var trader)) return;
        var traderDef = sim.Content.FindTrader(trader.DefId);
        if (traderDef is null) return;

        // Never occupy one of the home trader's dock slots (also frees older saves that docked there).
        if (ship.DockedAtId == ship.HomeTraderId) MaritimeRules.Undock(ship);

        if (ship.Orders.Count > 0) return;

        if (ship.PathUnreachable)
        {
            ship.PathUnreachable = false;
            ship.RouteTransferDone = false;
            ship.WaitTicks = 0;
            ship.TraderCooldownTicks = IdleCooldownTicks;
            if (!AtHome(ship, trader)) SendHome(sim, ship, trader);
            return;
        }

        if (ship.WaitTicks > 0)
        {
            ship.WaitTicks--;
            return;
        }

        // Docked at a player settlement: execute fair trades, wait briefly, then move on.
        if (ship.DockedAtId != 0)
        {
            if (sim.State.Settlements.TryGetValue(ship.DockedAtId, out var settlement))
            {
                if (!ship.RouteTransferDone)
                {
                    ExecuteTrades(sim, trader, traderDef, settlement);
                    ship.RouteTransferDone = true;
                    ship.WaitTicks = DockStayTicks;
                    ship.TraderLastVisitedSettlementId = settlement.Id;
                    return;
                }
            }

            ship.RouteTransferDone = false;
            if (PickNextTarget(sim, ship, trader, traderDef, excludeSettlementId: ship.DockedAtId) is { } nextHarbour)
                MaritimeRules.IssueOrder(sim, ship, MaritimeRules.DockOrder(nextHarbour, fromRoute: true), append: false);
            else
                SendHome(sim, ship, trader);
            return;
        }

        // Waiting at the home trader island or idle at sea: check for work after cooldown.
        ship.RouteTransferDone = false;
        if (ship.TraderCooldownTicks > 0)
        {
            ship.TraderCooldownTicks--;
            return;
        }

        if (PickNextTarget(sim, ship, trader, traderDef, excludeSettlementId: 0) is { } targetHarbour)
        {
            MaritimeRules.IssueOrder(sim, ship, MaritimeRules.DockOrder(targetHarbour, fromRoute: true), append: false);
            return;
        }

        if (!AtHome(ship, trader)) SendHome(sim, ship, trader);
        ship.TraderCooldownTicks = IdleCooldownTicks;
    }

    /// <summary>Sails next to the home trader's dock without docking, so all its slots stay free for players.</summary>
    private static void SendHome(GameSimulation sim, ShipState ship, TraderState trader)
    {
        var nav = WaterNavigation.For(sim);
        if (nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3, nav.ComponentOf(trader.Dock)) is null) return;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder
        {
            Kind = ShipOrderKind.Move, TargetX = trader.Dock.X + 0.5, TargetY = trader.Dock.Y + 0.5, FromRoute = true,
        }, append: false);
    }

    /// <summary>Deterministic round-robin: prioritizes settlements with at least one fair, executable offer;
    /// otherwise falls back to any reachable settlement harbour so the ship cruises from harbour to harbour.</summary>
    private static HarbourInfo? PickNextTarget(GameSimulation sim, ShipState ship, TraderState trader,
        TraderDefinition traderDef, int excludeSettlementId)
    {
        return PickSettlementHarbour(sim, ship, trader, traderDef, excludeSettlementId, requireFairOffer: true)
            ?? PickSettlementHarbour(sim, ship, trader, traderDef, excludeSettlementId, requireFairOffer: false);
    }

    private static HarbourInfo? PickSettlementHarbour(GameSimulation sim, ShipState ship, TraderState trader,
        TraderDefinition traderDef, int excludeSettlementId, bool requireFairOffer)
    {
        var nav = WaterNavigation.For(sim);
        var shipTile = WaterNavigation.TileAt(ship.X, ship.Y);
        HarbourInfo? firstWrap = null;

        foreach (var settlement in sim.State.Settlements.Values)
        {
            if (settlement.Id == excludeSettlementId) continue;
            if (requireFairOffer && !HasFairOffer(sim, trader, traderDef, settlement)) continue;
            if (!MaritimeRules.TryGetHarbour(sim, settlement.Id, out var harbour)) continue;
            if (nav.NearestNavigable(shipTile, 3, nav.ComponentOf(harbour.DockTile)) is null) continue;

            if (settlement.Id > ship.TraderLastVisitedSettlementId) return harbour;
            firstWrap ??= harbour;
        }
        return firstWrap;
    }

    public static bool HasFairOffer(GameSimulation sim, TraderState trader, TraderDefinition traderDef, SettlementState settlement)
    {
        foreach (var offer in settlement.TradeOffers)
            if (ComputableAmount(sim, trader, traderDef, settlement, offer) > 0) return true;
        return false;
    }

    private static int ComputableAmount(GameSimulation sim, TraderState trader, TraderDefinition traderDef,
        SettlementState settlement, TradeOfferState offer)
    {
        var good = FindGood(traderDef, offer.Resource);
        if (good is null) return 0;
        var room = TradeOfferRules.OfferRoom(settlement, offer);
        if (room <= 0) return 0;

        var stock = trader.Stock.GetValueOrDefault(offer.Resource);
        if (offer.Mode == TradeOfferMode.Buy)
        {
            // The default Buy price (trader sellPrice) is accepted.
            if (offer.Price < good.SellPrice) return 0;
            var coins = sim.State.Players.TryGetValue(settlement.OwnerId, out var owner) ? Math.Max(0, owner.Treasury) : 0;
            return Math.Max(0, Math.Min(room, Math.Min(stock, coins / Math.Max(1, offer.Price))));
        }

        // The default Sell price (trader buyPrice) is accepted.
        if (offer.Price > good.BuyPrice) return 0;
        var traderRoom = Math.Max(0, good.MaxStock - stock);
        return Math.Max(0, Math.Min(room, traderRoom));
    }

    private static void ExecuteTrades(GameSimulation sim, TraderState trader, TraderDefinition traderDef, SettlementState settlement)
    {
        foreach (var offer in settlement.TradeOffers)
        {
            var amount = ComputableAmount(sim, trader, traderDef, settlement, offer);
            if (amount <= 0) continue;

            var stock = trader.Stock.GetValueOrDefault(offer.Resource);
            var coins = amount * offer.Price;
            MarketRules.Record(sim, offer.Resource, amount, offer.Price);
            if (offer.Mode == TradeOfferMode.Buy)
            {
                trader.Stock[offer.Resource] = stock - amount;
                ConstructionRules.AddToInventory(settlement, offer.Resource, amount);
                FinanceRules.Book(sim, settlement.OwnerId, FinanceCategory.TradeExpense, coins);
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.SettlementTradeExecuted, settlement.OwnerId)
                {
                    EntityId = settlement.Id, Message = offer.Resource, Value = -amount,
                });
            }
            else
            {
                trader.Stock[offer.Resource] = stock + amount;
                ConstructionRules.RemoveFromInventory(settlement, offer.Resource, amount);
                FinanceRules.Book(sim, settlement.OwnerId, FinanceCategory.TradeIncome, coins);
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.SettlementTradeExecuted, settlement.OwnerId)
                {
                    EntityId = settlement.Id, Message = offer.Resource, Value = amount,
                });
            }
        }
    }

    private static TraderGoodDefinition? FindGood(TraderDefinition def, string resource)
    {
        foreach (var g in def.Goods)
            if (g.Resource == resource) return g;
        return null;
    }
}
