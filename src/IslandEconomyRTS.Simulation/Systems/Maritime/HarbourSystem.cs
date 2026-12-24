using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>Pipeline step 8a (docking). Ships that stopped at a dock (<see cref="ShipActivity.Docking"/>) dock when
/// they are within docking range and the harbour has a free slot; otherwise they wait nearby
/// (<see cref="ShipActivity.WaitingForDock"/>) in FIFO order (arrival tick, then ship id). Slots:
/// balance.harbourDockSlots for Trading Posts, trader.dockSlots for neutral traders. Ships of all players share the
/// slots of a Trading Post (DD-061: foreign ships dock to trade by its offers).</summary>
public sealed class HarbourSystem : ISimulationSystem
{
    private readonly SortedDictionary<int, List<ShipState>> _arrivals = new();

    public string Name => "Harbours";

    public void Update(GameSimulation sim)
    {
        foreach (var list in _arrivals.Values) list.Clear();
        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.Activity is not (ShipActivity.Docking or ShipActivity.WaitingForDock)) continue;
            if (ship.Orders.Count == 0 || !ship.Orders[0].IsDock) { ship.Activity = ShipActivity.Idle; continue; }
            var order = ship.Orders[0];
            var def = sim.Content.FindShip(ship.DefId);
            if (def is null || !MaritimeRules.TryGetHarbour(sim, order.TargetId, out var harbour))
            {
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.Notification, ship.OwnerId)
                {
                    EntityId = ship.Id, Reason = CommandRejectReason.InvalidTarget, Message = "harbour no longer available",
                });
                ShipMovementSystem.CompleteOrder(sim, ship);
                continue;
            }
            var dx = ship.X - harbour.DockX;
            var dy = ship.Y - harbour.DockY;
            var range = MaritimeRules.DockingRange(harbour, def);
            if (dx * dx + dy * dy > range * range)
            {
                // Drifted out of range: approach again.
                ship.Activity = ShipActivity.Moving;
                continue;
            }
            if (ship.DockWaitSinceTick == 0) ship.DockWaitSinceTick = sim.State.Tick;
            if (!_arrivals.TryGetValue(harbour.Id, out var arrivals)) _arrivals[harbour.Id] = arrivals = [];
            arrivals.Add(ship);
        }

        foreach (var (harbourId, arrivals) in _arrivals)
        {
            if (arrivals.Count == 0) continue;
            MaritimeRules.TryGetHarbour(sim, harbourId, out var harbour);
            arrivals.Sort(static (a, b) => a.DockWaitSinceTick != b.DockWaitSinceTick ? a.DockWaitSinceTick.CompareTo(b.DockWaitSinceTick) : a.Id.CompareTo(b.Id));
            var free = harbour.Slots - MaritimeRules.DockedCount(sim, harbourId);
            foreach (var ship in arrivals)
            {
                if (free > 0)
                {
                    free--;
                    ship.DockedAtId = harbourId;
                    ship.Speed = 0;
                    ship.DockWaitSinceTick = 0;
                    sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipArrived, ship.OwnerId) { EntityId = ship.Id, Value = harbourId });
                    ShipMovementSystem.CompleteOrder(sim, ship);
                }
                else
                {
                    ship.Activity = ShipActivity.WaitingForDock;
                }
            }
        }
    }
}

/// <summary>Pipeline step 7a: ship upkeep (upkeepPerMinute, charged every balance.shipUpkeepIntervalSeconds with
/// fractional carry per ship), booked via FinanceRules.Book (recoverable debt, clamped at balance.debtLimit).</summary>
public sealed class ShipUpkeepSystem : ISimulationSystem
{
    public string Name => "ShipUpkeep";

    public void Update(GameSimulation sim)
    {
        var interval = Core.SimTime.SecondsToTicks(sim.Content.Balance.ShipUpkeepIntervalSeconds);
        if (!Core.SimTime.IsDue(sim.State.Tick, interval)) return;
        var minutes = Core.SimTime.TicksToSeconds(interval) / 60.0;
        foreach (var ship in sim.State.Ships.Values)
        {
            var def = sim.Content.FindShip(ship.DefId);
            if (def is null || !sim.State.Players.TryGetValue(ship.OwnerId, out var player)) continue;
            ship.UpkeepRemainder += def.UpkeepPerMinute * minutes;
            var coins = (int)Math.Floor(ship.UpkeepRemainder + 1e-9);
            if (coins <= 0) continue;
            ship.UpkeepRemainder -= coins;
            FinanceRules.Book(sim, player.Id, FinanceCategory.ShipUpkeep, coins);
        }
    }
}

/// <summary>Pipeline step 10: neutral trader restock (restockPerMinute per good every
/// balance.traderRestockIntervalSeconds, fractional carry). DD-104: the stock only refills to
/// <see cref="RestTarget"/>, and what players sold on top drains back to it at balance.traderSurplusDrainFactor of that
/// rate, so the trader keeps both goods to sell and room to buy.</summary>
public sealed class TraderRestockSystem : ISimulationSystem
{
    public string Name => "TraderRestock";

    /// <summary>Stock the trader returns to by itself: balance.traderRestStockShare of maxStock, at least 1.</summary>
    public static int RestTarget(Content.ContentDatabase content, Content.TraderGoodDefinition good) =>
        Math.Min(good.MaxStock, Math.Max(1, (int)Math.Floor(good.MaxStock * content.Balance.TraderRestStockShare + 1e-9)));

    public void Update(GameSimulation sim)
    {
        var interval = Core.SimTime.SecondsToTicks(sim.Content.Balance.TraderRestockIntervalSeconds);
        if (!Core.SimTime.IsDue(sim.State.Tick, interval)) return;
        var minutes = Core.SimTime.TicksToSeconds(interval) / 60.0;
        foreach (var trader in sim.State.Traders.Values)
        {
            var def = sim.Content.FindTrader(trader.DefId);
            if (def is null) continue;
            foreach (var good in def.Goods)
            {
                var stock = trader.Stock.GetOrDefault(good.Resource);
                var target = RestTarget(sim.Content, good);
                if (stock == target) { trader.RestockRemainder[good.Resource] = 0; continue; }
                var surplus = stock > target;
                var rate = good.RestockPerMinute * (surplus ? sim.Content.Balance.TraderSurplusDrainFactor : 1);
                var acc = trader.RestockRemainder.GetOrDefault(good.Resource) + rate * minutes;
                var moved = (int)Math.Floor(acc + 1e-9);
                acc -= moved;
                stock = surplus ? Math.Max(target, stock - moved) : Math.Min(target, stock + moved);
                if (stock == target) acc = 0;
                trader.Stock[good.Resource] = stock;
                trader.RestockRemainder[good.Resource] = acc;
            }
        }
    }
}
