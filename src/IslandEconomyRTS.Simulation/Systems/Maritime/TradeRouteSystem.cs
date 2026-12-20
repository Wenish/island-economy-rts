using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>Pipeline step 8b: trade route execution (GDD §14.6). For each unpaused route (id order) and each
/// assigned, not manually suspended ship (assignment order): sail to the current stop and dock (queueing like
/// any ship), transfer cargo once (all unload instructions, then all load instructions; best effort, never
/// waits for goods), stay docked for the loading time (units / loadUnitsPerSecond), then continue with the next
/// stop. Problems never stall a route: missing goods, full cargo/destination, missing funds, unreachable or
/// demolished stops are recorded as warnings on the stop and the ship moves on. Route warnings = union of stop
/// warnings + route-level problems (no ships, invalid ships); a RouteWarning event is emitted when one appears.</summary>
public sealed class TradeRouteSystem : ISimulationSystem
{
    private static readonly int WarningKinds = Enum.GetValues<RouteWarning>().Length;
    private readonly bool[] _flags = new bool[WarningKinds];
    private readonly List<RouteWarning> _scratch = [];

    public string Name => "TradeRoutes";

    public void Update(GameSimulation sim)
    {
        foreach (var route in sim.State.TradeRoutes.Values)
        {
            Array.Clear(_flags);
            for (var i = route.ShipIds.Count - 1; i >= 0; i--)
            {
                var id = route.ShipIds[i];
                if (sim.State.Ships.TryGetValue(id, out var s) && s.OwnerId == route.OwnerId && s.TradeRouteId == route.Id) continue;
                route.ShipIds.RemoveAt(i);
                _flags[(int)RouteWarning.InvalidShip] = true;
            }
            if (route.ShipIds.Count == 0) _flags[(int)RouteWarning.NoShips] = true;

            if (!route.Paused && route.Stops.Count > 0)
            {
                foreach (var shipId in route.ShipIds)
                {
                    var ship = sim.State.Ships[shipId];
                    if (ship.RouteSuspendedByManualOrder) continue;
                    var def = sim.Content.FindShip(ship.DefId);
                    if (def is not null) Run(sim, route, ship, def);
                }
            }

            foreach (var stop in route.Stops)
            {
                if (!StopValid(sim, route, stop, out _)) SetStopWarning(stop, RouteWarning.StopDemolished);
                foreach (var w in stop.Warnings) _flags[(int)w] = true;
            }
            PublishWarnings(sim, route);
        }
    }

    private static bool StopValid(GameSimulation sim, TradeRouteState route, TradeRouteStop stop, out HarbourInfo harbour)
    {
        if (!MaritimeRules.TryGetHarbour(sim, stop.TargetId, out harbour)) return false;
        return stop.Kind switch
        {
            RouteStopKind.Trader => harbour.Kind == HarbourKind.Trader,
            RouteStopKind.ForeignSettlement => harbour.Kind == HarbourKind.Settlement && harbour.OwnerId != route.OwnerId,
            _ => harbour.Kind == HarbourKind.Settlement && harbour.OwnerId == route.OwnerId,
        };
    }

    private static void Run(GameSimulation sim, TradeRouteState route, ShipState ship, ShipDefinition def)
    {
        var n = route.Stops.Count;
        var index = ((ship.RouteStopIndex % n) + n) % n;
        ship.RouteStopIndex = index;
        var stop = route.Stops[index];

        if (!StopValid(sim, route, stop, out var harbour))
        {
            SetStopWarning(stop, RouteWarning.StopDemolished);
            Advance(ship, n);
            return;
        }

        if (ship.DockedAtId == stop.TargetId && ship.Orders.Count == 0)
        {
            if (!ship.RouteTransferDone)
            {
                var units = Transfer(sim, route, stop, harbour, ship, def);
                ship.RouteTransferDone = true;
                ship.WaitTicks = units > 0 ? (int)Math.Ceiling(units / def.LoadUnitsPerSecond * SimConstants.TicksPerSecond) : 0;
                ship.Activity = units > 0 ? ShipActivity.Loading : ShipActivity.Docked;
            }
            else if (ship.WaitTicks > 0)
            {
                ship.WaitTicks--;
            }
            else
            {
                ship.Activity = ShipActivity.Docked;
                Advance(ship, n);
            }
            return;
        }

        if (ship.Orders.Count > 0) return; // underway (or queued at the dock)

        if (ship.PathUnreachable)
        {
            ship.PathUnreachable = false;
            SetStopWarning(stop, RouteWarning.Unreachable);
            Advance(ship, n);
            return;
        }
        var nav = WaterNavigation.For(sim);
        var from = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3, nav.ComponentOf(harbour.DockTile));
        if (from is null)
        {
            SetStopWarning(stop, RouteWarning.Unreachable);
            Advance(ship, n);
            return;
        }
        stop.Warnings.Remove(RouteWarning.Unreachable);
        MaritimeRules.IssueOrder(sim, ship, MaritimeRules.DockOrder(harbour, fromRoute: true), append: false);
    }

    private static void Advance(ShipState ship, int stopCount)
    {
        ship.RouteStopIndex = (ship.RouteStopIndex + 1) % stopCount;
        ship.RouteTransferDone = false;
        ship.RouteInstructionIndex = 0;
        ship.WaitTicks = 0;
    }

    /// <summary>Executes the stop's instructions (unloads first, then loads). Returns units moved. Replaces the
    /// stop's warnings with what happened on this visit.</summary>
    private static int Transfer(GameSimulation sim, TradeRouteState route, TradeRouteStop stop, in HarbourInfo harbour, ShipState ship, ShipDefinition def)
    {
        stop.Warnings.Clear();
        if (stop.Kind == RouteStopKind.ForeignSettlement) return TradeWithForeign(sim, stop, sim.State.Settlements[harbour.Id], ship, def);
        var moved = 0;
        var player = sim.State.Players[route.OwnerId];
        SettlementState? settlement = harbour.Kind == HarbourKind.Settlement ? sim.State.Settlements[harbour.Id] : null;
        TraderState? trader = harbour.Kind == HarbourKind.Trader ? sim.State.Traders[harbour.Id] : null;

        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Unload) continue;
            var have = ship.CargoAmount(ins.Resource);
            if (have == 0) continue;
            var want = ins.Amount > 0 ? Math.Min(ins.Amount, have) : have;
            int room;
            TraderGoodDefinition? good = null;
            if (settlement is not null)
            {
                room = ConstructionRules.FreeCapacity(settlement, ins.Resource);
                if (ins.MaxDestinationStock > 0) room = Math.Min(room, Math.Max(0, ins.MaxDestinationStock - settlement.GetAmount(ins.Resource)));
            }
            else
            {
                good = MaritimeRules.TraderGood(sim, trader!, ins.Resource);
                var stock = trader!.Stock.GetOrDefault(ins.Resource);
                room = good is null || !good.PlayerCanSell ? 0 : Math.Max(0, good.MaxStock - stock);
                if (ins.MaxDestinationStock > 0) room = Math.Min(room, Math.Max(0, ins.MaxDestinationStock - stock));
            }
            var amount = Math.Min(want, room);
            if (amount < want) AddWarning(stop, RouteWarning.DestinationFull);
            if (amount <= 0) continue;
            if (settlement is not null)
            {
                MaritimeRules.RemoveCargo(ship, ins.Resource, amount);
                ConstructionRules.AddToInventory(settlement, ins.Resource, amount);
            }
            else
            {
                MaritimeRules.Sell(sim, player, ship, trader!, good!, amount);
            }
            moved += amount;
        }

        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Load) continue;
            var onboard = ship.CargoAmount(ins.Resource);
            var space = MaritimeRules.FreeCargoSpace(ship, def, ins.Resource);
            var want = ins.Amount > 0 ? Math.Max(0, ins.Amount - onboard) : space;
            if (want == 0) continue;
            if (space < want)
            {
                if (ins.Amount > 0 || space == 0) AddWarning(stop, RouteWarning.CargoFull);
                want = space;
                if (want == 0) continue;
            }
            int available;
            TraderGoodDefinition? good = null;
            if (settlement is not null)
            {
                available = Math.Max(0, ConstructionRules.Available(settlement, ins.Resource) - ins.MinSourceStock);
            }
            else
            {
                good = MaritimeRules.TraderGood(sim, trader!, ins.Resource);
                available = good is null ? 0 : Math.Max(0, trader!.Stock.GetOrDefault(ins.Resource) - ins.MinSourceStock);
            }
            var amount = Math.Min(want, available);
            if (amount == 0 || (ins.Amount > 0 && amount < want)) AddWarning(stop, RouteWarning.MissingGoods);
            if (good is not null && amount > 0)
            {
                var affordable = player.Treasury > 0 ? player.Treasury / good.BuyPrice : 0;
                if (affordable < amount)
                {
                    AddWarning(stop, RouteWarning.InsufficientFunds);
                    amount = affordable;
                }
            }
            if (amount <= 0) continue;
            if (settlement is not null)
            {
                ConstructionRules.RemoveFromInventory(settlement, ins.Resource, amount);
                MaritimeRules.AddCargo(ship, def, ins.Resource, amount);
            }
            else
            {
                MaritimeRules.Buy(sim, player, ship, def, trader!, good!, amount);
            }
            moved += amount;
        }
        return moved;
    }

    /// <summary>DD-061 foreign settlement stop: Unload instructions sell into the settlement's Buy offers, then Load
    /// instructions buy from its Sell offers (<see cref="TradeOfferRules.TradeUpTo"/>). MinSourceStock and
    /// MaxDestinationStock further cap the amounts on top of the offer limits.</summary>
    private static int TradeWithForeign(GameSimulation sim, TradeRouteStop stop, SettlementState s, ShipState ship, ShipDefinition def)
    {
        var moved = 0;
        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Unload) continue;
            var have = ship.CargoAmount(ins.Resource);
            if (have == 0) continue;
            var want = ins.Amount > 0 ? Math.Min(ins.Amount, have) : have;
            if (ins.MaxDestinationStock > 0) want = Math.Min(want, Math.Max(0, ins.MaxDestinationStock - s.GetAmount(ins.Resource)));
            if (want == 0) continue;
            var amount = TradeOfferRules.TradeUpTo(sim, ship, def, s, ins.Resource, TradeOfferMode.Buy, want, out var limit);
            if (limit is { } w) AddWarning(stop, w);
            moved += amount;
        }

        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Load) continue;
            var space = MaritimeRules.FreeCargoSpace(ship, def, ins.Resource);
            var want = ins.Amount > 0 ? Math.Max(0, ins.Amount - ship.CargoAmount(ins.Resource)) : space;
            if (want == 0) continue;
            if (space < want)
            {
                if (ins.Amount > 0 || space == 0) AddWarning(stop, RouteWarning.CargoFull);
                want = space;
                if (want == 0) continue;
            }
            if (ins.MinSourceStock > 0) want = Math.Min(want, Math.Max(0, s.GetAmount(ins.Resource) - ins.MinSourceStock));
            if (want == 0)
            {
                AddWarning(stop, RouteWarning.MissingGoods);
                continue;
            }
            var amount = TradeOfferRules.TradeUpTo(sim, ship, def, s, ins.Resource, TradeOfferMode.Sell, want, out var limit);
            if (limit is { } w && (w is RouteWarning.NoOffer or RouteWarning.InsufficientFunds || amount == 0 || ins.Amount > 0)) AddWarning(stop, w);
            moved += amount;
        }
        return moved;
    }

    private static void AddWarning(TradeRouteStop stop, RouteWarning w)
    {
        if (!stop.Warnings.Contains(w)) stop.Warnings.Add(w);
    }

    private static void SetStopWarning(TradeRouteStop stop, RouteWarning w)
    {
        if (stop.Warnings.Count == 1 && stop.Warnings[0] == w) return;
        stop.Warnings.Clear();
        stop.Warnings.Add(w);
    }

    private void PublishWarnings(GameSimulation sim, TradeRouteState route)
    {
        _scratch.Clear();
        for (var i = 0; i < WarningKinds; i++)
            if (_flags[i]) _scratch.Add((RouteWarning)i);
        if (_scratch.SequenceEqual(route.Warnings)) return;
        foreach (var w in _scratch)
        {
            if (route.Warnings.Contains(w)) continue;
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.RouteWarning, route.OwnerId) { EntityId = route.Id, Message = w.ToString(), Value = (int)w });
        }
        route.Warnings.Clear();
        route.Warnings.AddRange(_scratch);
    }
}
