using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-083: what a market cart route stop resolves to on the cart's island: the building the cart drives to and
/// the settlement or tribe it trades with.</summary>
public readonly record struct CartRouteTarget(BuildingState Building, SettlementState Settlement, NativeTribeState? Tribe);

/// <summary>DD-083 market cart routes (docs/design/NativeSystem.md, "Automatische Routen"): stops on the cart's island
/// are an own settlement (load/unload at its nearest active Marketplace or Trading Post), another player's settlement
/// (buy/sell by its trade menu, DD-061) or a native village (barter at the chief hut).</summary>
public static class MarketCartRouteRules
{
    /// <summary>After an unreachable stop the cart waits this long before it plans the next one.</summary>
    public const int RetryDelayTicks = SimConstants.TicksPerSecond * 2;
    /// <summary>Approach tiles next to the target building tried per planning step (nearest first).</summary>
    public const int MaxApproachTries = 4;

    /// <summary>Island id of a stop (settlement or village island), or null if the target does not exist.</summary>
    public static string? StopIsland(GameSimulation sim, RouteStopKind kind, int targetId) => kind switch
    {
        RouteStopKind.Settlement or RouteStopKind.ForeignSettlement =>
            sim.State.Settlements.TryGetValue(targetId, out var s) ? s.IslandId : null,
        RouteStopKind.NativeVillage => sim.State.FindNativeTribe(targetId)?.IslandId,
        _ => null,
    };

    /// <summary>The island all stops of a market cart route lie on (that of the first stop).</summary>
    public static string? RouteIsland(GameSimulation sim, TradeRouteState route) =>
        route.Stops.Count == 0 ? null : StopIsland(sim, route.Stops[0].Kind, route.Stops[0].TargetId);

    /// <summary>The active warehouse of <paramref name="s"/> on island <paramref name="islandId"/> closest to the point
    /// (centre distance, ties by lower id). Null if none.</summary>
    public static BuildingState? Warehouse(GameSimulation sim, SettlementState s, string islandId, double x, double y)
    {
        if (s.IslandId != islandId) return null;
        BuildingState? best = null;
        var bestDist = double.MaxValue;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id || b.OwnerId != s.OwnerId || !MarketCartRules.IsActiveWarehouse(sim, b, out var def)) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var dx = b.Origin.X + w * 0.5 - x;
            var dy = b.Origin.Y + h * 0.5 - y;
            var d = dx * dx + dy * dy;
            if (d < bestDist) { bestDist = d; best = b; }
        }
        return best;
    }

    /// <summary>Resolves a stop for a cart of <paramref name="ownerId"/> at the point on island
    /// <paramref name="islandId"/>. False when the target is gone, on another island or of the wrong kind (traders are
    /// no cart stops). A tribe at war still resolves (the barter reports it).</summary>
    public static bool TryResolve(GameSimulation sim, int ownerId, TradeRouteStop stop, string islandId, double x, double y, out CartRouteTarget target)
    {
        target = default;
        switch (stop.Kind)
        {
            case RouteStopKind.Settlement:
            case RouteStopKind.ForeignSettlement:
            {
                if (!sim.State.Settlements.TryGetValue(stop.TargetId, out var s)) return false;
                var own = stop.Kind == RouteStopKind.Settlement;
                if (own ? s.OwnerId != ownerId : s.OwnerId == ownerId || !sim.State.Players.ContainsKey(s.OwnerId)) return false;
                if (Warehouse(sim, s, islandId, x, y) is not { } wh) return false;
                target = new CartRouteTarget(wh, s, null);
                return true;
            }
            case RouteStopKind.NativeVillage:
            {
                if (!TradeRouteSystem.VillageStop(sim, stop, out var tribe, out var village, out var hut) || tribe.IslandId != islandId) return false;
                target = new CartRouteTarget(hut, village, tribe);
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>Path to the nearest passable tile next to the building that can be reached (at most
    /// <see cref="MaxApproachTries"/> tiles, nearest to the cart first). Null if none.</summary>
    public static List<LandPoint>? ApproachPath(GameSimulation sim, MarketCartState cart, BuildingState building)
    {
        var def = sim.Content.GetBuilding(building.DefId);
        var island = MarketCartRules.IslandIndex(sim, cart);
        var candidates = new List<(double Dist, int Order, TilePos Tile)>();
        var order = 0;
        foreach (var t in Footprint.AdjacentTiles(building.Origin, def.Footprint.Width, def.Footprint.Height, building.Rotation))
        {
            order++;
            if (!MarketCartRules.IsPassable(sim, t, island, cart.OwnerId)) continue;
            var dx = t.X + 0.5 - cart.X;
            var dy = t.Y + 0.5 - cart.Y;
            candidates.Add((dx * dx + dy * dy, order, t));
        }
        candidates.Sort(static (a, b) => a.Dist != b.Dist ? a.Dist.CompareTo(b.Dist) : a.Order.CompareTo(b.Order));
        for (var i = 0; i < candidates.Count && i < MaxApproachTries; i++)
            if (MarketCartRules.PlanMove(sim, cart, candidates[i].Tile) is { } path) return path;
        return null;
    }

    /// <summary>Removes a cart from its route (if any); a route-driven drive stops.</summary>
    public static void Unassign(GameSimulation sim, MarketCartState cart)
    {
        if (cart.TradeRouteId != 0 && sim.State.TradeRoutes.TryGetValue(cart.TradeRouteId, out var old)) old.CartIds.Remove(cart.Id);
        var routeDriven = cart.TradeRouteId != 0 && !cart.RouteSuspendedByManualOrder && cart.Activity == MarketCartActivity.Moving;
        cart.TradeRouteId = 0;
        cart.RouteStopIndex = 0;
        cart.RouteSuspendedByManualOrder = false;
        cart.RouteTransferDone = false;
        cart.RouteWaitTicks = 0;
        if (routeDriven) MarketCartRules.Stop(cart);
    }

    /// <summary>A manual move or stop suspends the cart's route participation.</summary>
    public static void SuspendByManualOrder(MarketCartState cart)
    {
        if (cart.TradeRouteId != 0) cart.RouteSuspendedByManualOrder = true;
    }
}

/// <summary>DD-083: market cart route execution, after <see cref="MarketCartSystem"/>. For each unpaused market cart route
/// (id order) and each assigned, not manually suspended cart (assignment order): drive over the land of the island to a
/// tile next to the stop's building, transfer once within trade range (unloads first, then loads; best effort, never
/// waits for goods), stay for the loading time (units / marketCart.loadUnitsPerSecond), then continue with the next
/// stop. Own settlement: load/unload its inventory; foreign settlement: buy/sell by its trade menu; native village:
/// barter (<see cref="TradeRouteSystem.BarterWithVillage"/>). Problems never stall a route; they are stop warnings like
/// for ships (missing, unreachable stops; NoBarter), and route warnings are their union plus NoShips/InvalidShip for
/// missing or lost carts.</summary>
public sealed class MarketCartRouteSystem : ISimulationSystem
{
    private readonly bool[] _flags = new bool[TradeRouteSystem.WarningKinds];
    private readonly List<RouteWarning> _scratch = [];

    public string Name => "MarketCartRoutes";

    public void Update(GameSimulation sim)
    {
        foreach (var route in sim.State.TradeRoutes.Values)
        {
            if (route.Vehicle != TradeVehicle.MarketCart) continue;
            Array.Clear(_flags);
            for (var i = route.CartIds.Count - 1; i >= 0; i--)
            {
                var id = route.CartIds[i];
                if (sim.State.MarketCarts.TryGetValue(id, out var c) && c.OwnerId == route.OwnerId && c.TradeRouteId == route.Id) continue;
                route.CartIds.RemoveAt(i);
                _flags[(int)RouteWarning.InvalidShip] = true;
            }
            if (route.CartIds.Count == 0) _flags[(int)RouteWarning.NoShips] = true;

            if (!route.Paused && route.Stops.Count > 0)
            {
                foreach (var cartId in route.CartIds)
                {
                    var cart = sim.State.MarketCarts[cartId];
                    if (!cart.RouteSuspendedByManualOrder) Run(sim, route, cart);
                }
            }

            var island = route.CartIds.Count > 0 ? sim.State.MarketCarts[route.CartIds[0]].IslandId : MarketCartRouteRules.RouteIsland(sim, route);
            foreach (var stop in route.Stops)
            {
                if (island is null || !MarketCartRouteRules.TryResolve(sim, route.OwnerId, stop, island, 0, 0, out _))
                    TradeRouteSystem.SetStopWarning(stop, RouteWarning.StopDemolished);
                foreach (var w in stop.Warnings) _flags[(int)w] = true;
            }
            TradeRouteSystem.PublishWarnings(sim, route, _flags, _scratch);
        }
    }

    private static void Run(GameSimulation sim, TradeRouteState route, MarketCartState cart)
    {
        var n = route.Stops.Count;
        var index = ((cart.RouteStopIndex % n) + n) % n;
        cart.RouteStopIndex = index;
        var stop = route.Stops[index];
        if (cart.Activity == MarketCartActivity.Moving) return;
        if (!cart.RouteTransferDone && cart.RouteWaitTicks > 0)
        {
            cart.RouteWaitTicks--;
            return;
        }

        if (!MarketCartRouteRules.TryResolve(sim, route.OwnerId, stop, cart.IslandId, cart.X, cart.Y, out var target))
        {
            TradeRouteSystem.SetStopWarning(stop, RouteWarning.StopDemolished);
            Advance(cart, n);
            return;
        }

        if (MarketCartRules.InRange(sim, cart, target.Building, sim.Content.GetBuilding(target.Building.DefId)))
        {
            if (!cart.RouteTransferDone)
            {
                var units = Transfer(sim, route, stop, target, cart);
                cart.RouteTransferDone = true;
                cart.RouteWaitTicks = units > 0
                    ? (int)Math.Ceiling(units / MarketCartRules.Def(sim).LoadUnitsPerSecond * SimConstants.TicksPerSecond)
                    : 0;
            }
            else if (cart.RouteWaitTicks > 0)
            {
                cart.RouteWaitTicks--;
            }
            else
            {
                Advance(cart, n);
            }
            return;
        }

        if (cart.RouteTransferDone)
        {
            Advance(cart, n);
            return;
        }
        if (MarketCartRouteRules.ApproachPath(sim, cart, target.Building) is not { Count: > 0 } path)
        {
            TradeRouteSystem.SetStopWarning(stop, RouteWarning.Unreachable);
            Advance(cart, n);
            cart.RouteWaitTicks = MarketCartRouteRules.RetryDelayTicks;
            return;
        }
        stop.Warnings.Remove(RouteWarning.Unreachable);
        MarketCartRules.StartMove(sim, cart, path);
    }

    private static void Advance(MarketCartState cart, int stopCount)
    {
        cart.RouteStopIndex = (cart.RouteStopIndex + 1) % stopCount;
        cart.RouteTransferDone = false;
        cart.RouteWaitTicks = 0;
    }

    /// <summary>Executes the stop's instructions (unloads first, then loads). Returns units moved. Replaces the stop's
    /// warnings with what happened on this visit.</summary>
    private static int Transfer(GameSimulation sim, TradeRouteState route, TradeRouteStop stop, in CartRouteTarget target, MarketCartState cart)
    {
        var capacity = MarketCartRules.Def(sim).SlotCapacity;
        if (target.Tribe is { } tribe)
            return TradeRouteSystem.BarterWithVillage(sim, route.OwnerId, stop, tribe, target.Settlement, cart.Cargo, capacity);
        stop.Warnings.Clear();
        return stop.Kind == RouteStopKind.ForeignSettlement
            ? TradeWithForeign(sim, stop, target.Settlement, cart, capacity)
            : LoadAndUnload(stop, target.Settlement, cart, capacity);
    }

    private static int LoadAndUnload(TradeRouteStop stop, SettlementState s, MarketCartState cart, int capacity)
    {
        var moved = 0;
        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Unload) continue;
            var have = cart.CargoAmount(ins.Resource);
            if (have == 0) continue;
            var want = ins.Amount > 0 ? Math.Min(ins.Amount, have) : have;
            var room = ConstructionRules.FreeCapacity(s, ins.Resource);
            if (ins.MaxDestinationStock > 0) room = Math.Min(room, Math.Max(0, ins.MaxDestinationStock - s.GetAmount(ins.Resource)));
            var amount = Math.Min(want, room);
            if (amount < want) TradeRouteSystem.AddWarning(stop, RouteWarning.DestinationFull);
            if (amount <= 0) continue;
            MarketCartRules.RemoveCargo(cart, ins.Resource, amount);
            ConstructionRules.AddToInventory(s, ins.Resource, amount);
            moved += amount;
        }

        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Load) continue;
            var space = MaritimeRules.FreeCargoSpace(cart.Cargo, capacity, ins.Resource);
            var want = ins.Amount > 0 ? Math.Max(0, ins.Amount - cart.CargoAmount(ins.Resource)) : space;
            if (want == 0) continue;
            if (space < want)
            {
                if (ins.Amount > 0 || space == 0) TradeRouteSystem.AddWarning(stop, RouteWarning.CargoFull);
                want = space;
                if (want == 0) continue;
            }
            var available = Math.Max(0, ConstructionRules.Available(s, ins.Resource) - ins.MinSourceStock);
            var amount = Math.Min(want, available);
            if (amount == 0 || (ins.Amount > 0 && amount < want)) TradeRouteSystem.AddWarning(stop, RouteWarning.MissingGoods);
            if (amount <= 0) continue;
            ConstructionRules.RemoveFromInventory(s, ins.Resource, amount);
            MaritimeRules.AddCargo(cart.Cargo, capacity, ins.Resource, amount);
            moved += amount;
        }
        return moved;
    }

    /// <summary>DD-061 foreign settlement stop, like the ship version: Unload sells into its Buy offers, Load buys from
    /// its Sell offers (<see cref="TradeOfferRules.TradeUpTo(GameSimulation, int, int, List{CargoSlot}, int, SettlementState, string, TradeOfferMode, int, out RouteWarning?)"/>).</summary>
    private static int TradeWithForeign(GameSimulation sim, TradeRouteStop stop, SettlementState s, MarketCartState cart, int capacity)
    {
        var moved = 0;
        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Unload) continue;
            var have = cart.CargoAmount(ins.Resource);
            if (have == 0) continue;
            var want = ins.Amount > 0 ? Math.Min(ins.Amount, have) : have;
            if (ins.MaxDestinationStock > 0) want = Math.Min(want, Math.Max(0, ins.MaxDestinationStock - s.GetAmount(ins.Resource)));
            if (want == 0) continue;
            moved += TradeOfferRules.TradeUpTo(sim, cart.OwnerId, cart.Id, cart.Cargo, capacity, s, ins.Resource, TradeOfferMode.Buy, want, out var limit);
            if (limit is { } w) TradeRouteSystem.AddWarning(stop, w);
        }

        foreach (var ins in stop.Instructions)
        {
            if (ins.Action != CargoAction.Load) continue;
            var space = MaritimeRules.FreeCargoSpace(cart.Cargo, capacity, ins.Resource);
            var want = ins.Amount > 0 ? Math.Max(0, ins.Amount - cart.CargoAmount(ins.Resource)) : space;
            if (want == 0) continue;
            if (space < want)
            {
                if (ins.Amount > 0 || space == 0) TradeRouteSystem.AddWarning(stop, RouteWarning.CargoFull);
                want = space;
                if (want == 0) continue;
            }
            if (ins.MinSourceStock > 0) want = Math.Min(want, Math.Max(0, s.GetAmount(ins.Resource) - ins.MinSourceStock));
            if (want == 0)
            {
                TradeRouteSystem.AddWarning(stop, RouteWarning.MissingGoods);
                continue;
            }
            var amount = TradeOfferRules.TradeUpTo(sim, cart.OwnerId, cart.Id, cart.Cargo, capacity, s, ins.Resource, TradeOfferMode.Sell, want, out var limit);
            if (limit is { } w && (w is RouteWarning.NoOffer or RouteWarning.InsufficientFunds || amount == 0 || ins.Amount > 0))
                TradeRouteSystem.AddWarning(stop, w);
            moved += amount;
        }
        return moved;
    }
}
