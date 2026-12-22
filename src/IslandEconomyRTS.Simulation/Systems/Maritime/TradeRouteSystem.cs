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
/// warnings + route-level problems (no ships, invalid ships); a RouteWarning event is emitted when one appears.
/// DD-083: native village stops (coastal chief hut) barter instead of trading. Market cart routes run in
/// <see cref="MarketCartRouteSystem"/>.</summary>
public sealed class TradeRouteSystem : ISimulationSystem
{
    internal static readonly int WarningKinds = Enum.GetValues<RouteWarning>().Length;
    private readonly bool[] _flags = new bool[WarningKinds];
    private readonly List<RouteWarning> _scratch = [];

    public string Name => "TradeRoutes";

    public void Update(GameSimulation sim)
    {
        foreach (var route in sim.State.TradeRoutes.Values)
        {
            if (route.Vehicle != TradeVehicle.Ship) continue;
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
                var valid = stop.Kind == RouteStopKind.NativeVillage
                    ? VillageStop(sim, stop, out var tribe, out _, out _) && tribe.Coastal
                    : StopValid(sim, route, stop, out _);
                if (!valid) SetStopWarning(stop, RouteWarning.StopDemolished);
                foreach (var w in stop.Warnings) _flags[(int)w] = true;
            }
            PublishWarnings(sim, route, _flags, _scratch);
        }
    }

    /// <summary>DD-083: the tribe of a native village stop is active with an intact chief hut (war is a barter warning,
    /// not a missing stop).</summary>
    internal static bool VillageStop(GameSimulation sim, TradeRouteStop stop, out NativeTribeState tribe, out SettlementState village,
        out BuildingState chiefHut)
    {
        village = null!;
        chiefHut = null!;
        tribe = sim.State.FindNativeTribe(stop.TargetId)!;
        if (tribe is null || tribe.Status == NativeTribeStatus.Destroyed) return false;
        if (Natives.NativeVillageRules.Village(sim.State, tribe) is not { } v
            || !sim.State.Buildings.TryGetValue(tribe.ChiefHutBuildingId, out var hut)
            || hut.Construction != ConstructionState.Completed || hut.IsRuin)
            return false;
        village = v;
        chiefHut = hut;
        return true;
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
        if (stop.Kind == RouteStopKind.NativeVillage)
        {
            RunVillage(sim, route, stop, ship, def);
            return;
        }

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

    /// <summary>DD-083 native village stop (coastal chief hut): docks at the village if it has a dock tile, else sails
    /// to the nearest water within barter range of the chief hut; barters once within range, then stays for the
    /// loading time like at a harbour.</summary>
    private static void RunVillage(GameSimulation sim, TradeRouteState route, TradeRouteStop stop, ShipState ship, ShipDefinition def)
    {
        var n = route.Stops.Count;
        if (!VillageStop(sim, stop, out var tribe, out var village, out var hut) || !tribe.Coastal)
        {
            SetStopWarning(stop, RouteWarning.StopDemolished);
            Advance(ship, n);
            return;
        }

        if (ship.Orders.Count == 0 && Natives.NativeTradeRules.CheckShipRange(sim, ship, def, tribe, hut).Success)
        {
            if (!ship.RouteTransferDone)
            {
                var units = BarterWithVillage(sim, route.OwnerId, stop, tribe, village, ship.Cargo, def.SlotCapacity);
                ship.RouteTransferDone = true;
                ship.WaitTicks = units > 0 ? (int)Math.Ceiling(units / def.LoadUnitsPerSecond * SimConstants.TicksPerSecond) : 0;
                ship.Activity = units > 0 ? ShipActivity.Loading : (ship.DockedAtId != 0 ? ShipActivity.Docked : ShipActivity.Idle);
            }
            else if (ship.WaitTicks > 0)
            {
                ship.WaitTicks--;
            }
            else
            {
                ship.Activity = ship.DockedAtId != 0 ? ShipActivity.Docked : ShipActivity.Idle;
                Advance(ship, n);
            }
            return;
        }

        if (ship.Orders.Count > 0) return;
        if (ship.PathUnreachable || ship.RouteTransferDone)
        {
            if (ship.PathUnreachable) SetStopWarning(stop, RouteWarning.Unreachable);
            ship.PathUnreachable = false;
            Advance(ship, n);
            return;
        }

        var nav = WaterNavigation.For(sim);
        var shipTile = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3);
        var component = shipTile is { } st ? nav.ComponentOf(st) : 0;
        if (component != 0 && MaritimeRules.TryGetHarbour(sim, village.Id, out var harbour) && nav.ComponentOf(harbour.DockTile) == component)
        {
            stop.Warnings.Remove(RouteWarning.Unreachable);
            MaritimeRules.IssueOrder(sim, ship, MaritimeRules.DockOrder(harbour, fromRoute: true), append: false);
            return;
        }
        var reach = def.DockingRange + Natives.NativeTradeRules.Def(sim).ShipRangeMargin;
        var hutDef = sim.Content.GetBuilding(hut.DefId);
        var (w, h) = Footprint.RotatedSize(hutDef.Footprint.Width, hutDef.Footprint.Height, hut.Rotation);
        var centre = new TilePos(hut.Origin.X + w / 2, hut.Origin.Y + h / 2);
        var target = component == 0 ? null : nav.NearestNavigable(centre, (int)Math.Ceiling(reach) + Math.Max(w, h), component);
        if (target is not { } t || Natives.NativeTradeRules.DistanceToFootprint(sim, t.X + 0.5, t.Y + 0.5, hut) > reach)
        {
            SetStopWarning(stop, RouteWarning.Unreachable);
            Advance(ship, n);
            return;
        }
        stop.Warnings.Remove(RouteWarning.Unreachable);
        MaritimeRules.IssueOrder(sim, ship,
            new ShipOrder { Kind = ShipOrderKind.Move, TargetX = t.X + 0.5, TargetY = t.Y + 0.5, FromRoute = true }, append: false);
    }

    /// <summary>DD-083 barter at a native village stop for any vehicle (ship or market cart), same rules as the barter
    /// commands (<see cref="Natives.NativeTradeRules"/>). Unload instructions deliver cloth or alcohol up to the
    /// village's barter demand (MaxDestinationStock caps the village stock), then Load instructions pick up the tribe's
    /// good from whole tons of credit and the real stock (MinSourceStock keeps that much in the village). Anything the
    /// village refuses is reported as <see cref="RouteWarning.NoBarter"/>. Replaces the stop's warnings. Returns the
    /// units moved.</summary>
    internal static int BarterWithVillage(GameSimulation sim, int ownerId, TradeRouteStop stop, NativeTribeState tribe,
        SettlementState village, List<CargoSlot> cargo, int slotCapacity)
    {
        stop.Warnings.Clear();
        if (tribe.IsAtWarWith(ownerId))
        {
            AddWarning(stop, RouteWarning.NoBarter);
            return 0;
        }
        var accepted = Natives.NativeTradeRules.Def(sim).AcceptedGoods;
        var moved = 0;
        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Unload) continue;
            if (!accepted.Contains(ins.Resource))
            {
                AddWarning(stop, RouteWarning.NoBarter);
                continue;
            }
            var have = MaritimeRules.CargoAmount(cargo, ins.Resource);
            if (have == 0) continue;
            var want = ins.Amount > 0 ? Math.Min(ins.Amount, have) : have;
            if (ins.MaxDestinationStock > 0) want = Math.Min(want, Math.Max(0, ins.MaxDestinationStock - village.GetAmount(ins.Resource)));
            if (want == 0) continue;
            var amount = Natives.NativeTradeRules.MaxDelivery(sim, tribe, ins.Resource, want);
            if (amount < want) AddWarning(stop, RouteWarning.NoBarter);
            if (amount <= 0) continue;
            Natives.NativeTradeRules.Deliver(sim, ownerId, tribe, village, cargo, ins.Resource, amount);
            moved += amount;
        }

        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Load) continue;
            if (ins.Resource != tribe.OfferResource)
            {
                AddWarning(stop, RouteWarning.NoBarter);
                continue;
            }
            var space = MaritimeRules.FreeCargoSpace(cargo, slotCapacity, ins.Resource);
            var want = ins.Amount > 0 ? Math.Max(0, ins.Amount - MaritimeRules.CargoAmount(cargo, ins.Resource)) : space;
            if (want == 0) continue;
            if (space < want)
            {
                if (ins.Amount > 0 || space == 0) AddWarning(stop, RouteWarning.CargoFull);
                want = space;
                if (want == 0) continue;
            }
            var amount = Natives.NativeTradeRules.MaxPickup(sim, tribe, ownerId, want);
            if (ins.MinSourceStock > 0) amount = Math.Min(amount, Math.Max(0, Natives.NativeTradeRules.Offer(sim, tribe) - ins.MinSourceStock));
            if (amount == 0 || (ins.Amount > 0 && amount < want)) AddWarning(stop, RouteWarning.NoBarter);
            if (amount <= 0) continue;
            Natives.NativeTradeRules.PickUp(sim, ownerId, tribe, village, cargo, slotCapacity, amount);
            moved += amount;
        }
        return moved;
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

    internal static void AddWarning(TradeRouteStop stop, RouteWarning w)
    {
        if (!stop.Warnings.Contains(w)) stop.Warnings.Add(w);
    }

    internal static void SetStopWarning(TradeRouteStop stop, RouteWarning w)
    {
        if (stop.Warnings.Count == 1 && stop.Warnings[0] == w) return;
        stop.Warnings.Clear();
        stop.Warnings.Add(w);
    }

    /// <summary>Sets the route warnings to the flagged kinds; emits a RouteWarning event for each new one.</summary>
    internal static void PublishWarnings(GameSimulation sim, TradeRouteState route, bool[] flags, List<RouteWarning> scratch)
    {
        scratch.Clear();
        for (var i = 0; i < flags.Length; i++)
            if (flags[i]) scratch.Add((RouteWarning)i);
        if (scratch.SequenceEqual(route.Warnings)) return;
        foreach (var w in scratch)
        {
            if (route.Warnings.Contains(w)) continue;
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.RouteWarning, route.OwnerId) { EntityId = route.Id, Message = w.ToString(), Value = (int)w });
        }
        route.Warnings.Clear();
        route.Warnings.AddRange(scratch);
    }
}
