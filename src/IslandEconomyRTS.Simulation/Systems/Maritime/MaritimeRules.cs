using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

public enum HarbourKind
{
    Settlement,
    Trader,
}

/// <summary>A place ships can dock: a player's Trading Post (settlement) or a neutral trader.</summary>
public readonly record struct HarbourInfo(HarbourKind Kind, int Id, int OwnerId, TilePos DockTile, double DockingRange, int Slots)
{
    public double DockX => DockTile.X + 0.5;
    public double DockY => DockTile.Y + 0.5;
}

/// <summary>Shared maritime helpers: harbours, cargo, orders, finance booking. Mutating helpers may only be
/// called from command Execute or system Update.</summary>
public static class MaritimeRules
{
    /// <summary>Ships per Move/Stop/Queue command.</summary>
    public const int MaxShipsPerCommand = 64;
    /// <summary>Max queued orders per ship (shift-queue).</summary>
    public const int MaxOrdersPerShip = 16;
    /// <summary>Search radius when a move target is on land.</summary>
    public const int MoveTargetSnapRadius = 6;
    /// <summary>Distance at which a ship is considered arrived at a move target.</summary>
    public const double MoveArrivalRadius = 0.4;
    /// <summary>Distance to the dock tile at which a ship stops to dock (must be inside the docking range).</summary>
    public const double DockArrivalRadius = 1.2;
    /// <summary>Spacing of formation targets for multi-ship moves.</summary>
    public const double FormationSpacing = 1.5;

    // ---- harbours ----

    /// <summary>Resolves a harbour (settlement id or trader id). Settlements need a completed Trading Post.</summary>
    public static bool TryGetHarbour(GameSimulation sim, int harbourId, out HarbourInfo harbour)
    {
        harbour = default;
        if (sim.State.Settlements.TryGetValue(harbourId, out var settlement))
        {
            var dock = SettlementDockTile(sim, settlement);
            if (dock is null) return false;
            harbour = new HarbourInfo(HarbourKind.Settlement, settlement.Id, settlement.OwnerId, dock.Value,
                0, sim.Content.Balance.HarbourDockSlots);
            return true;
        }
        if (sim.State.Traders.TryGetValue(harbourId, out var trader))
        {
            var def = sim.Content.FindTrader(trader.DefId);
            if (def is null) return false;
            harbour = new HarbourInfo(HarbourKind.Trader, trader.Id, SimConstants.NoPlayer, trader.Dock, def.DockingRange, def.DockSlots);
            return true;
        }
        return false;
    }

    /// <summary>Docking range for a ship at a harbour (trader range for traders, ship range for Trading Posts).</summary>
    public static double DockingRange(in HarbourInfo harbour, ShipDefinition ship) =>
        harbour.Kind == HarbourKind.Trader ? harbour.DockingRange : ship.DockingRange;

    /// <summary>Dock tile of a settlement: the navigable tile in front of its Trading Post quay (DD-021; any orthogonally
    /// adjacent tile for posts founded before the facing rule) with the most open water around it (Chebyshev radius 2); ties keep the first in footprint-adjacency order. Null if the
    /// Trading Post is missing.</summary>
    public static TilePos? SettlementDockTile(GameSimulation sim, SettlementState settlement)
    {
        if (!sim.State.Buildings.TryGetValue(settlement.TradingPostBuildingId, out var tp)) return null;
        var def = sim.Content.FindBuilding(tp.DefId);
        if (def is null) return null;
        var nav = WaterNavigation.For(sim);
        return BestDockTile(nav, Footprint.FrontTiles(tp.Origin, def.Footprint.Width, def.Footprint.Height, tp.Rotation))
            ?? BestDockTile(nav, Footprint.AdjacentTiles(tp.Origin, def.Footprint.Width, def.Footprint.Height, tp.Rotation));
    }

    private static TilePos? BestDockTile(WaterNavigation nav, List<TilePos> candidates)
    {
        TilePos? best = null;
        var bestScore = -1;
        foreach (var t in candidates)
        {
            if (!nav.IsNavigable(t)) continue;
            var score = 0;
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                if (nav.IsNavigable(t.X + dx, t.Y + dy)) score++;
            if (score > bestScore) { bestScore = score; best = t; }
        }
        return best;
    }

    /// <summary>Ships currently docked at a harbour.</summary>
    public static int DockedCount(GameSimulation sim, int harbourId)
    {
        var n = 0;
        foreach (var s in sim.State.Ships.Values)
            if (s.DockedAtId == harbourId) n++;
        return n;
    }

    /// <summary>The settlement a ship is docked at if it belongs to <paramref name="playerId"/>.</summary>
    public static SettlementState? DockedOwnSettlement(GameSimulation sim, ShipState ship, int playerId)
    {
        if (ship.DockedAtId == 0 || !sim.State.Settlements.TryGetValue(ship.DockedAtId, out var s)) return null;
        return s.OwnerId == playerId ? s : null;
    }

    // ---- validation helpers ----

    public static CommandResult ValidateOwnShip(GameSimulation sim, int playerId, int shipId, out ShipState ship, out ShipDefinition def)
    {
        def = null!;
        if (!sim.State.Ships.TryGetValue(shipId, out ship!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"ship {shipId}");
        if (ship.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner, $"ship {shipId}");
        var d = sim.Content.FindShip(ship.DefId);
        if (d is null) return CommandResult.Fail(CommandRejectReason.InvalidState, $"unknown ship type {ship.DefId}");
        def = d;
        return CommandResult.Ok;
    }

    /// <summary>A storable good (not coins) known to the content.</summary>
    public static bool IsGood(GameSimulation sim, string? resource)
    {
        if (string.IsNullOrEmpty(resource)) return false;
        var r = sim.Content.FindResource(resource);
        return r is not null && !r.IsCurrency;
    }

    // ---- cargo ----

    /// <summary>How much more of <paramref name="resource"/> fits (partial slots of that good + empty slots).</summary>
    public static int FreeCargoSpace(ShipState ship, ShipDefinition def, string resource) =>
        FreeCargoSpace(ship.Cargo, def.SlotCapacity, resource);

    /// <summary>Slot list version of <see cref="FreeCargoSpace(ShipState, ShipDefinition, string)"/> (also market carts).</summary>
    public static int FreeCargoSpace(List<CargoSlot> cargo, int slotCapacity, string resource)
    {
        var free = 0;
        foreach (var slot in cargo)
        {
            if (slot.Resource is null || slot.Amount == 0) free += slotCapacity;
            else if (slot.Resource == resource) free += Math.Max(0, slotCapacity - slot.Amount);
        }
        return free;
    }

    /// <summary>Amount of <paramref name="resource"/> in a slot list (ships and market carts).</summary>
    public static int CargoAmount(List<CargoSlot> cargo, string? resource)
    {
        var total = 0;
        foreach (var slot in cargo)
            if (slot.Resource == resource) total += slot.Amount;
        return total;
    }

    public static int CargoTotal(ShipState ship)
    {
        var n = 0;
        foreach (var slot in ship.Cargo) n += slot.Amount;
        return n;
    }

    /// <summary>Adds up to <paramref name="amount"/>: fills slots holding the good first, then empty slots. Returns the amount added.</summary>
    public static int AddCargo(ShipState ship, ShipDefinition def, string resource, int amount) =>
        AddCargo(ship.Cargo, def.SlotCapacity, resource, amount);

    /// <summary>Slot list version of <see cref="AddCargo(ShipState, ShipDefinition, string, int)"/> (also market carts).</summary>
    public static int AddCargo(List<CargoSlot> cargo, int slotCapacity, string resource, int amount)
    {
        var left = amount;
        foreach (var slot in cargo)
        {
            if (left <= 0) break;
            if (slot.Resource != resource || slot.Amount <= 0) continue;
            var add = Math.Min(left, slotCapacity - slot.Amount);
            if (add <= 0) continue;
            slot.Amount += add;
            left -= add;
        }
        foreach (var slot in cargo)
        {
            if (left <= 0) break;
            if (slot.Resource is not null && slot.Amount > 0) continue;
            var add = Math.Min(left, slotCapacity);
            slot.Resource = resource;
            slot.Amount = add;
            left -= add;
        }
        return amount - left;
    }

    /// <summary>Removes exactly <paramref name="amount"/> (validated before), taking from the last slots first.</summary>
    public static void RemoveCargo(ShipState ship, string resource, int amount) => RemoveCargo(ship.Cargo, resource, amount);

    /// <summary>Slot list version of <see cref="RemoveCargo(ShipState, string, int)"/> (also market carts).</summary>
    public static void RemoveCargo(List<CargoSlot> cargo, string resource, int amount)
    {
        var have = 0;
        foreach (var s in cargo)
            if (s.Resource == resource) have += s.Amount;
        if (have < amount) throw new InvalidOperationException($"Cargo underflow for {resource}.");
        for (var i = cargo.Count - 1; i >= 0 && amount > 0; i--)
        {
            var slot = cargo[i];
            if (slot.Resource != resource) continue;
            var take = Math.Min(amount, slot.Amount);
            slot.Amount -= take;
            amount -= take;
            if (slot.Amount == 0) slot.Resource = null;
        }
    }

    // ---- orders / movement state ----

    /// <summary>Clears the current path and requests a new one for Orders[0] (if any).</summary>
    public static void ResetPath(GameSimulation sim, ShipState ship)
    {
        ship.Path.Clear();
        ship.PathIndex = 0;
        ship.PathUnreachable = false;
        ship.PathRequested = ship.Orders.Count > 0;
        ship.PathRequestTick = sim.State.Tick;
    }

    public static void Undock(ShipState ship)
    {
        ship.DockedAtId = 0;
        ship.WaitTicks = 0;
        ship.DockWaitSinceTick = 0;
    }

    /// <summary>Replaces (or appends to) the ship's orders. Manual orders suspend trade route participation. DD-155: a ship that only
    /// chases or returns on its own counts as idle, so an appended order starts at once.</summary>
    public static void IssueOrder(GameSimulation sim, ShipState ship, ShipOrder order, bool append)
    {
        if (!order.FromRoute && ship.TradeRouteId != 0) ship.RouteSuspendedByManualOrder = true;
        if (!append || ship.Orders.TrueForAll(static o => o.IsAutomatic))
        {
            ship.HasPost = false;
            ClearTransportPlan(ship);
            ship.Orders.Clear();
            ship.Orders.Add(order);
            if (ship.DockedAtId != 0 && !(order.IsDock && order.TargetId == ship.DockedAtId)) Undock(ship);
            ship.Activity = ShipActivity.Moving;
            ResetPath(sim, ship);
        }
        else
        {
            ship.Orders.Add(order);
        }
    }

    /// <summary>Drops all orders; the ship brakes (stays docked if docked).</summary>
    public static void StopShip(ShipState ship, bool manual)
    {
        if (manual && ship.TradeRouteId != 0) ship.RouteSuspendedByManualOrder = true;
        ship.HasPost = false;
        ClearTransportPlan(ship);
        ship.Orders.Clear();
        ship.Path.Clear();
        ship.PathIndex = 0;
        ship.PathRequested = false;
        ship.WaitTicks = 0;
        ship.DockWaitSinceTick = 0;
        ship.Activity = ship.DockedAtId != 0 ? ShipActivity.Docked : ShipActivity.Idle;
    }

    /// <summary>DD-072: forgets a planned boarding or landing (units waiting to board stop in the embark system).</summary>
    public static void ClearTransportPlan(ShipState ship)
    {
        ship.EmbarkPoint = null;
        ship.EmbarkLand = null;
        ship.DisembarkPoint = null;
        ship.DisembarkLand = null;
        ship.DisembarkTargetX = 0;
        ship.DisembarkTargetY = 0;
        ship.DisembarkUnitIds = null;
    }

    /// <summary>Order to sail to and dock at a harbour.</summary>
    public static ShipOrder DockOrder(in HarbourInfo harbour, bool fromRoute) => new()
    {
        Kind = harbour.Kind == HarbourKind.Trader ? ShipOrderKind.DockAtTrader : ShipOrderKind.DockAtSettlement,
        TargetId = harbour.Id,
        TargetX = harbour.DockX,
        TargetY = harbour.DockY,
        FromRoute = fromRoute,
    };

    /// <summary>Formation offset k (0 = centre, then rings of 8 at increasing distance) in fixed order.</summary>
    public static (double X, double Y) FormationOffset(int k)
    {
        if (k <= 0) return (0, 0);
        var ring = (k - 1) / 8 + 1;
        var idx = (k - 1) % 8;
        var d = TilePos.AllNeighbours[idx];
        return (d.X * FormationSpacing * ring, d.Y * FormationSpacing * ring);
    }

    // ---- finance (all coin flows go through FinanceRules.Book: ledger + debt limit) ----

    /// <summary>Refunds ship construction coins (cancelled build): treasury up, ShipConstruction ledger down.</summary>
    public static void RefundShipConstruction(PlayerState p, int coins)
    {
        if (coins <= 0) return;
        p.Treasury += coins;
        p.Finance.CurrentWindow.ShipConstruction -= coins;
        p.Finance.Lifetime.ShipConstruction -= coins;
    }

    // ---- trader ----

    public static TraderGoodDefinition? TraderGood(GameSimulation sim, TraderState trader, string resource) =>
        sim.Content.FindTrader(trader.DefId)?.Goods.FirstOrDefault(g => g.Resource == resource);

    /// <summary>Buys from the trader into the ship (validated before). Returns coins paid.</summary>
    public static int Buy(GameSimulation sim, PlayerState player, ShipState ship, ShipDefinition def, TraderState trader, TraderGoodDefinition good, int amount)
    {
        var cost = TransferFromTrader(ship, def, trader, good, amount);
        FinanceRules.Book(sim, player.Id, FinanceCategory.TradeExpense, cost);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.TradeExecuted, player.Id) { EntityId = ship.Id, Message = good.Resource, Value = -amount });
        return cost;
    }

    /// <summary>Sells from the ship to the trader (validated before). Returns coins received.</summary>
    public static int Sell(GameSimulation sim, PlayerState player, ShipState ship, TraderState trader, TraderGoodDefinition good, int amount)
    {
        var income = TransferToTrader(ship, trader, good, amount);
        FinanceRules.Book(sim, player.Id, FinanceCategory.TradeIncome, income);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.TradeExecuted, player.Id) { EntityId = ship.Id, Message = good.Resource, Value = amount });
        return income;
    }

    /// <summary>Most the trader sells of the good: its stock.</summary>
    public static int TraderSupply(TraderState trader, TraderGoodDefinition good) => Math.Max(0, trader.Stock.GetOrDefault(good.Resource));

    /// <summary>Most the trader accepts of the good: room up to its max stock, 0 if it does not buy it.</summary>
    public static int TraderDemand(TraderState trader, TraderGoodDefinition good) =>
        good.PlayerCanSell ? Math.Max(0, good.MaxStock - trader.Stock.GetOrDefault(good.Resource)) : 0;

    /// <summary>Goods part of a purchase (validated before: stock, cargo space): trader stock into the ship. Returns
    /// the price the buyer owes.</summary>
    public static int TransferFromTrader(ShipState ship, ShipDefinition def, TraderState trader, TraderGoodDefinition good, int amount)
    {
        trader.Stock[good.Resource] = trader.Stock.GetOrDefault(good.Resource) - amount;
        AddCargo(ship, def, good.Resource, amount);
        return amount * good.BuyPrice;
    }

    /// <summary>Goods part of a sale (validated before: cargo, trader demand): ship cargo into the trader stock.
    /// Returns the price the trader pays.</summary>
    public static int TransferToTrader(ShipState ship, TraderState trader, TraderGoodDefinition good, int amount)
    {
        RemoveCargo(ship, good.Resource, amount);
        trader.Stock[good.Resource] = trader.Stock.GetOrDefault(good.Resource) + amount;
        return amount * good.SellPrice;
    }
}
