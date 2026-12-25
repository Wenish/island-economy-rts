using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-066: roaming Free Trader ships (one per neutral trader island). Each ship prioritizes player Trading Posts
/// that have active, fair-priced <see cref="SettlementState.TradeOffers"/>, executing both Buy and Sell offers against
/// its home <see cref="TraderState"/> stock. When no fair offers are active, it cruises from harbour to harbour across
/// reachable settlements (and loops via its home trader island if only one settlement exists) so the world stays lively.
/// The static trader island remains fully usable by player ships.
/// DD-125: targets, waiting times and cruise courses are drawn from <see cref="GameState.TraderRng"/>, and ships avoid
/// harbours another Free Trader already heads for, so they spread out instead of sailing in a convoy.</summary>
public sealed class FreeTraderShipSystem : ISimulationSystem
{
    public const int MinDockStayTicks = 4 * SimConstants.TicksPerSecond;
    public const int MaxDockStayTicks = 9 * SimConstants.TicksPerSecond;
    public const int MinIdleTicks = 8 * SimConstants.TicksPerSecond;
    public const int MaxIdleTicks = 20 * SimConstants.TicksPerSecond;
    /// <summary>A new ship leaves its island after a random time up to this.</summary>
    public const int MaxFirstDepartureTicks = 15 * SimConstants.TicksPerSecond;

    /// <summary>Cruises from this distance on (tiles) sail a bow through a random point off the direct course.</summary>
    public const int MinBowDistance = 40;
    private const double MinBowShare = 0.08, MaxBowShare = 0.20;
    private const int BowTries = 4;
    private const int BowSnapRadius = 4;
    /// <summary>Open water needed around the bow point, so it never leads into a bay or close to a coast.</summary>
    private const int BowClearance = 4;
    /// <summary>The bow point counts as passed this many tiles ahead, before the ship would brake for it.</summary>
    private const double BowPassRadius = 6.0;

    /// <summary>Distance (tiles) at which a harbour is half as attractive as one next to the ship.</summary>
    private const int HalfWeightDistance = 64;
    private const int MaxWaitMinutes = 60;
    private const int TargetedWeightDivisor = 8;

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
            ship.TraderCooldownTicks = sim.State.TraderRng.Next(MaxFirstDepartureTicks + 1);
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

        if (ship.Orders.Count > 0)
        {
            PassBowPoint(sim, ship);
            return;
        }

        if (ship.PathUnreachable)
        {
            ship.PathUnreachable = false;
            ship.RouteTransferDone = false;
            ship.WaitTicks = 0;
            ship.TraderCooldownTicks = IdleTicks(sim);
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
                    ship.WaitTicks = sim.State.TraderRng.Next(MinDockStayTicks, MaxDockStayTicks + 1);
                    ship.TraderLastVisitedSettlementId = settlement.Id;
                    settlement.LastFreeTraderVisitTick = sim.State.Tick;
                    return;
                }
            }

            ship.RouteTransferDone = false;
            if (!SailToNextTarget(sim, ship, trader, traderDef)) SendHome(sim, ship, trader);
            return;
        }

        // Waiting at the home trader island or idle at sea: check for work after cooldown.
        ship.RouteTransferDone = false;
        if (ship.TraderCooldownTicks > 0)
        {
            ship.TraderCooldownTicks--;
            return;
        }

        if (SailToNextTarget(sim, ship, trader, traderDef)) return;

        if (!AtHome(ship, trader)) SendHome(sim, ship, trader);
        ship.TraderCooldownTicks = IdleTicks(sim);
    }

    private static int IdleTicks(GameSimulation sim) => sim.State.TraderRng.Next(MinIdleTicks, MaxIdleTicks + 1);

    /// <summary>Sails next to the home trader's dock without docking, so all its slots stay free for players.</summary>
    private static void SendHome(GameSimulation sim, ShipState ship, TraderState trader)
    {
        var nav = WaterNavigation.For(sim);
        if (nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3, nav.ComponentOf(trader.Dock)) is null) return;
        Cruise(sim, ship, MoveOrder(trader.Dock), trader.Dock);
    }

    private static ShipOrder MoveOrder(TilePos tile) => new()
    {
        Kind = ShipOrderKind.Move, TargetX = tile.X + 0.5, TargetY = tile.Y + 0.5, FromRoute = true,
    };

    /// <summary>DD-125: sails to <paramref name="goal"/>, on longer trips in a slight bow so ships do not share one lane.</summary>
    private static void Cruise(GameSimulation sim, ShipState ship, ShipOrder order, TilePos goal)
    {
        if (BowPoint(sim, ship, goal) is not { } bow)
        {
            MaritimeRules.IssueOrder(sim, ship, order, append: false);
            return;
        }
        MaritimeRules.IssueOrder(sim, ship, MoveOrder(bow), append: false);
        MaritimeRules.IssueOrder(sim, ship, order, append: true);
    }

    /// <summary>Random open water tile beside the middle of the direct course; null for short trips and narrow waters.</summary>
    private static TilePos? BowPoint(GameSimulation sim, ShipState ship, TilePos goal)
    {
        if (WaterNavigation.RequestCost(WaterNavigation.TileAt(ship.X, ship.Y), goal) < MinBowDistance) return null;
        var nav = WaterNavigation.For(sim);
        var rng = sim.State.TraderRng;
        var component = nav.ComponentOf(goal);
        var dx = goal.X + 0.5 - ship.X;
        var dy = goal.Y + 0.5 - ship.Y;
        for (var i = 0; i < BowTries; i++)
        {
            var along = 0.35 + rng.NextDouble() * 0.3;
            var side = MinBowShare + rng.NextDouble() * (MaxBowShare - MinBowShare);
            if (rng.Next(2) == 0) side = -side;
            var tile = WaterNavigation.TileAt(ship.X + dx * along - dy * side, ship.Y + dy * along + dx * side);
            if (nav.NearestNavigable(tile, BowSnapRadius, component) is { } point && IsOpenWater(nav, point)) return point;
        }
        return null;
    }

    private static bool IsOpenWater(WaterNavigation nav, TilePos p)
    {
        for (var y = -BowClearance; y <= BowClearance; y += BowClearance)
        for (var x = -BowClearance; x <= BowClearance; x += BowClearance)
            if (!nav.IsNavigable(p.X + x, p.Y + y)) return false;
        return true;
    }

    /// <summary>Goes on to the real target shortly before the bow point; a Move order would brake to a stop there.</summary>
    private static void PassBowPoint(GameSimulation sim, ShipState ship)
    {
        if (ship.Orders.Count < 2 || ship.Orders[0].Kind != ShipOrderKind.Move) return;
        var dx = ship.X - ship.Orders[0].TargetX;
        var dy = ship.Y - ship.Orders[0].TargetY;
        if (dx * dx + dy * dy <= BowPassRadius * BowPassRadius) ShipMovementSystem.CompleteOrder(sim, ship);
    }

    /// <summary>Settlements with a fair, executable offer come first and are reached directly; otherwise the ship cruises
    /// to any reachable settlement harbour. False without a target.</summary>
    private static bool SailToNextTarget(GameSimulation sim, ShipState ship, TraderState trader, TraderDefinition traderDef)
    {
        if (PickOfferHarbour(sim, ship, trader, traderDef) is { } offer)
        {
            MaritimeRules.IssueOrder(sim, ship, MaritimeRules.DockOrder(offer, fromRoute: true), append: false);
            return true;
        }
        if (PickCruiseHarbour(sim, ship) is not { } harbour) return false;
        Cruise(sim, ship, MaritimeRules.DockOrder(harbour, fromRoute: true), harbour.DockTile);
        return true;
    }

    /// <summary>Random harbour with a fair offer that no other Free Trader serves or heads for.</summary>
    private static HarbourInfo? PickOfferHarbour(GameSimulation sim, ShipState ship, TraderState trader, TraderDefinition traderDef)
    {
        var candidates = new List<HarbourInfo>();
        foreach (var settlement in sim.State.Settlements.Values)
            if (HasFairOffer(sim, trader, traderDef, settlement) && !IsTargetedByOtherTrader(sim, ship, settlement.Id)
                && TryGetReachableHarbour(sim, ship, settlement, out var harbour)) candidates.Add(harbour);
        return candidates.Count == 0 ? null : candidates[sim.State.TraderRng.Next(candidates.Count)];
    }

    /// <summary>Weighted random harbour: near ones and ones no Free Trader visited for long are likelier, ones another
    /// Free Trader heads for are unlikely. The last visited one is only taken when it is the only one.</summary>
    private static HarbourInfo? PickCruiseHarbour(GameSimulation sim, ShipState ship)
    {
        var from = WaterNavigation.TileAt(ship.X, ship.Y);
        var candidates = new List<(HarbourInfo Harbour, int Weight)>();
        HarbourInfo? last = null;
        var total = 0;
        foreach (var settlement in sim.State.Settlements.Values)
        {
            if (!TryGetReachableHarbour(sim, ship, settlement, out var harbour)) continue;
            if (settlement.Id == ship.TraderLastVisitedSettlementId)
            {
                last = harbour;
                continue;
            }
            var waited = sim.State.Tick - Math.Max(settlement.FoundedTick, settlement.LastFreeTraderVisitTick);
            var minutes = (int)Math.Clamp(waited / (60 * SimConstants.TicksPerSecond), 0, MaxWaitMinutes);
            var weight = (1 + minutes) * (1000 * HalfWeightDistance / (HalfWeightDistance + WaterNavigation.RequestCost(from, harbour.DockTile)));
            if (IsTargetedByOtherTrader(sim, ship, settlement.Id)) weight /= TargetedWeightDivisor;
            weight = Math.Max(1, weight);
            candidates.Add((harbour, weight));
            total += weight;
        }
        if (candidates.Count == 0) return last;

        var pick = sim.State.TraderRng.Next(total);
        foreach (var (harbour, weight) in candidates)
        {
            if (pick < weight) return harbour;
            pick -= weight;
        }
        return null;
    }

    /// <summary>Harbour of a settlement the ship can sail to; false for the one it is docked at.</summary>
    private static bool TryGetReachableHarbour(GameSimulation sim, ShipState ship, SettlementState settlement, out HarbourInfo harbour)
    {
        harbour = default;
        if (settlement.Id == ship.DockedAtId || !MaritimeRules.TryGetHarbour(sim, settlement.Id, out harbour)) return false;
        var nav = WaterNavigation.For(sim);
        return nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3, nav.ComponentOf(harbour.DockTile)) is not null;
    }

    private static bool IsTargetedByOtherTrader(GameSimulation sim, ShipState ship, int settlementId)
    {
        foreach (var other in sim.State.Ships.Values)
        {
            if (other.HomeTraderId <= 0 || other.Id == ship.Id) continue;
            if (other.DockedAtId == settlementId) return true;
            foreach (var order in other.Orders)
                if (order.IsDock && order.TargetId == settlementId) return true;
        }
        return false;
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
            TradeOfferRules.RecordTrade(sim, offer, amount, 0);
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
