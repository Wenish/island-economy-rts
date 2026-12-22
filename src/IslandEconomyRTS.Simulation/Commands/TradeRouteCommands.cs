using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Cargo instruction in a route command (semantics: <see cref="CargoInstruction"/>).</summary>
public sealed record CargoInstructionSpec(string Resource, CargoAction Action, int Amount = 0, int MinSourceStock = 0, int MaxDestinationStock = 0);

/// <summary>Route stop in a route command: own settlement (Trading Post), neutral trader or foreign settlement.</summary>
public sealed record RouteStopSpec(RouteStopKind Kind, int TargetId, IReadOnlyList<CargoInstructionSpec> Instructions);

internal static class TradeRouteValidation
{
    public const int MinStops = 2;
    public const int MaxStops = 12;
    public const int MaxInstructionsPerStop = 8;
    public const int MaxNameLength = 40;
    public const int MaxRoutesPerPlayer = 32;

    public static CommandResult CheckRoute(GameSimulation sim, int playerId, int routeId, out TradeRouteState route)
    {
        if (!sim.State.TradeRoutes.TryGetValue(routeId, out route!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"route {routeId}");
        if (route.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        return CommandResult.Ok;
    }

    /// <summary>Checks name and stops of a route driven by <paramref name="vehicle"/>. Ship routes: own settlements,
    /// traders, foreign settlements and coastal native villages. DD-083 market cart routes: own and foreign settlements
    /// with an active Marketplace or Trading Post and native villages, all on one island.</summary>
    public static CommandResult CheckDefinition(GameSimulation sim, int playerId, string? name, IReadOnlyList<RouteStopSpec>? stops,
        TradeVehicle vehicle = TradeVehicle.Ship)
    {
        if (name is not null && name.Length > MaxNameLength) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "name too long");
        if (!Enum.IsDefined(vehicle)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "vehicle");
        if (stops is null || stops.Count < MinStops || stops.Count > MaxStops)
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"a route needs {MinStops} to {MaxStops} stops");
        string? routeIsland = null;
        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            if (stop is null) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}");
            NativeTribeState? tribe = null;
            if (stop.Kind == RouteStopKind.NativeVillage)
            {
                tribe = sim.State.FindNativeTribe(stop.TargetId);
                if (tribe is null || tribe.Status == NativeTribeStatus.Destroyed)
                    return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: native village {stop.TargetId}");
                if (vehicle == TradeVehicle.Ship && !tribe.Coastal)
                    return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: the chief hut is inland (use a market cart)");
            }
            else
            {
                var r = vehicle == TradeVehicle.Ship ? CheckShipStop(sim, playerId, stop, i) : CheckCartStop(sim, playerId, stop, i);
                if (!r.Success) return r;
            }
            if (vehicle == TradeVehicle.MarketCart)
            {
                var island = Systems.MarketCartRouteRules.StopIsland(sim, stop.Kind, stop.TargetId);
                routeIsland ??= island;
                if (island != routeIsland)
                    return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: all stops of a market cart route must be on one island");
            }
            var instructions = stop.Instructions ?? [];
            if (instructions.Count > MaxInstructionsPerStop) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: too many instructions");
            foreach (var ins in instructions)
            {
                if (ins is null || !MaritimeRules.IsGood(sim, ins.Resource))
                    return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: resource");
                if (!Enum.IsDefined(ins.Action) || ins.Amount < 0 || ins.MinSourceStock < 0 || ins.MaxDestinationStock < 0)
                    return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: instruction values");
                if (stop.Kind == RouteStopKind.Trader && MaritimeRules.TraderGood(sim, sim.State.Traders[stop.TargetId], ins.Resource) is null)
                    return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: trader does not trade {ins.Resource}");
                if (stop.Kind == RouteStopKind.ForeignSettlement && !Systems.TradeOfferRules.TryPriceRange(sim.Content, ins.Resource, out _, out _))
                    return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: {ins.Resource} cannot be traded");
                if (tribe is not null && ins.Action == CargoAction.Unload && !sim.Content.Natives.Trade.AcceptedGoods.Contains(ins.Resource))
                    return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: the tribe does not take {ins.Resource}");
                if (tribe is not null && ins.Action == CargoAction.Load && ins.Resource != tribe.OfferResource)
                    return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: the tribe offers only {tribe.OfferResource}");
            }
        }
        return CommandResult.Ok;
    }

    private static CommandResult CheckShipStop(GameSimulation sim, int playerId, RouteStopSpec stop, int i)
    {
        if (!MaritimeRules.TryGetHarbour(sim, stop.TargetId, out var harbour))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: harbour {stop.TargetId}");
        if (Core.SimConstants.IsPirate(harbour.OwnerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: pirate nest");
        if (Core.SimConstants.IsNative(harbour.OwnerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: native village (use a native village stop)");
        if (stop.Kind == RouteStopKind.Settlement && (harbour.Kind != HarbourKind.Settlement || harbour.OwnerId != playerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: not your settlement");
        if (stop.Kind == RouteStopKind.Trader && harbour.Kind != HarbourKind.Trader)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: not a trader");
        if (stop.Kind == RouteStopKind.ForeignSettlement && (harbour.Kind != HarbourKind.Settlement || harbour.OwnerId == playerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: not a foreign settlement");
        if (!Enum.IsDefined(stop.Kind)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: kind");
        return CommandResult.Ok;
    }

    /// <summary>DD-083: an own or another player's settlement with an active Marketplace or Trading Post.</summary>
    private static CommandResult CheckCartStop(GameSimulation sim, int playerId, RouteStopSpec stop, int i)
    {
        if (stop.Kind == RouteStopKind.Trader) return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: market carts cannot visit traders");
        if (stop.Kind is not (RouteStopKind.Settlement or RouteStopKind.ForeignSettlement))
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"stop {i}: kind");
        if (!sim.State.Settlements.TryGetValue(stop.TargetId, out var s))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: settlement {stop.TargetId}");
        if (stop.Kind == RouteStopKind.Settlement && s.OwnerId != playerId)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: not your settlement");
        if (stop.Kind == RouteStopKind.ForeignSettlement && (s.OwnerId == playerId || !sim.State.Players.ContainsKey(s.OwnerId)))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: not a foreign settlement");
        if (Systems.MarketCartRouteRules.Warehouse(sim, s, s.IslandId, 0, 0) is null)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"stop {i}: no Marketplace or Trading Post");
        return CommandResult.Ok;
    }

    /// <summary>DD-083: every cart of a market cart route stands on the island of <paramref name="stops"/>.</summary>
    public static CommandResult CheckCartsOnIsland(GameSimulation sim, TradeRouteState route, IReadOnlyList<RouteStopSpec> stops)
    {
        var island = Systems.MarketCartRouteRules.StopIsland(sim, stops[0].Kind, stops[0].TargetId);
        foreach (var id in route.CartIds)
            if (sim.State.MarketCarts.TryGetValue(id, out var cart) && cart.IslandId != island)
                return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"market cart {id} is on another island");
        return CommandResult.Ok;
    }

    public static List<TradeRouteStop> ToState(IReadOnlyList<RouteStopSpec> stops) =>
        stops.Select(s => new TradeRouteStop
        {
            Kind = s.Kind,
            TargetId = s.TargetId,
            Instructions = (s.Instructions ?? []).Select(i => new CargoInstruction
            {
                Resource = i.Resource,
                Action = i.Action,
                Amount = i.Amount,
                MinSourceStock = i.MinSourceStock,
                MaxDestinationStock = i.MaxDestinationStock,
            }).ToList(),
        }).ToList();

    /// <summary>Removes a ship from its route (if any) and stops route-driven orders.</summary>
    public static void Unassign(GameSimulation sim, ShipState ship)
    {
        if (ship.TradeRouteId != 0 && sim.State.TradeRoutes.TryGetValue(ship.TradeRouteId, out var old)) old.ShipIds.Remove(ship.Id);
        var routeDriven = ship.Orders.Count > 0 && ship.Orders[0].FromRoute;
        ship.TradeRouteId = 0;
        ship.RouteStopIndex = 0;
        ship.RouteSuspendedByManualOrder = false;
        ship.RouteTransferDone = false;
        ship.RouteInstructionIndex = 0;
        if (routeDriven || ship.Activity == ShipActivity.Loading) MaritimeRules.StopShip(ship, manual: false);
    }
}

/// <summary>Creates a trade route (ordered stops, ≥ 2) for the issuing player, driven by ships or (DD-083) market carts.
/// Vehicles are assigned separately.</summary>
[GameCommand("createTradeRoute")]
public sealed record CreateTradeRouteCommand(string? Name, IReadOnlyList<RouteStopSpec> Stops, TradeVehicle Vehicle = TradeVehicle.Ship) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (sim.State.TradeRoutes.Values.Count(r => r.OwnerId == playerId) >= TradeRouteValidation.MaxRoutesPerPlayer)
            return CommandResult.Fail(CommandRejectReason.LimitReached, "too many routes");
        return TradeRouteValidation.CheckDefinition(sim, playerId, Name, Stops, Vehicle);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var route = new TradeRouteState
        {
            Id = sim.State.AllocateEntityId(), OwnerId = playerId, Vehicle = Vehicle, Stops = TradeRouteValidation.ToState(Stops),
        };
        route.Name = string.IsNullOrWhiteSpace(Name) ? $"Route {route.Id}" : Name.Trim();
        sim.State.TradeRoutes[route.Id] = route;
    }
}

/// <summary>Replaces name and stops of a route (reorder = send the stops in the new order). Assigned ships keep
/// their stop index (wrapped) and redo the transfer at their current stop.</summary>
[GameCommand("updateTradeRoute")]
public sealed record UpdateTradeRouteCommand(int RouteId, string? Name, IReadOnlyList<RouteStopSpec> Stops) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = TradeRouteValidation.CheckRoute(sim, playerId, RouteId, out var route);
        if (!r.Success) return r;
        r = TradeRouteValidation.CheckDefinition(sim, playerId, Name, Stops, route.Vehicle);
        if (!r.Success || route.Vehicle != TradeVehicle.MarketCart) return r;
        return TradeRouteValidation.CheckCartsOnIsland(sim, route, Stops);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var route = sim.State.TradeRoutes[RouteId];
        if (!string.IsNullOrWhiteSpace(Name)) route.Name = Name.Trim();
        route.Stops = TradeRouteValidation.ToState(Stops);
        foreach (var id in route.ShipIds)
        {
            if (!sim.State.Ships.TryGetValue(id, out var ship)) continue;
            ship.RouteStopIndex %= route.Stops.Count;
            ship.RouteTransferDone = false;
            if (ship.Orders.Count > 0 && ship.Orders[0].FromRoute) MaritimeRules.StopShip(ship, manual: false);
        }
        foreach (var id in route.CartIds)
        {
            if (!sim.State.MarketCarts.TryGetValue(id, out var cart)) continue;
            cart.RouteStopIndex %= route.Stops.Count;
            cart.RouteTransferDone = false;
            cart.RouteWaitTicks = 0;
            if (!cart.RouteSuspendedByManualOrder && cart.Activity == MarketCartActivity.Moving) Systems.MarketCartRules.Stop(cart);
        }
    }
}

/// <summary>Deletes a route; its ships stop route work and stay where they are.</summary>
[GameCommand("deleteTradeRoute")]
public sealed record DeleteTradeRouteCommand(int RouteId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => TradeRouteValidation.CheckRoute(sim, playerId, RouteId, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        var route = sim.State.TradeRoutes[RouteId];
        foreach (var id in route.ShipIds.ToList())
            if (sim.State.Ships.TryGetValue(id, out var ship)) TradeRouteValidation.Unassign(sim, ship);
        foreach (var id in route.CartIds.ToList())
            if (sim.State.MarketCarts.TryGetValue(id, out var cart)) Systems.MarketCartRouteRules.Unassign(sim, cart);
        sim.State.TradeRoutes.Remove(RouteId);
    }
}

/// <summary>Assigns an own ship to a route (leaving its previous route). The ship starts at the first stop, or
/// at <see cref="StartStopIndex"/>. Re-assigning a suspended ship to its route resumes it.</summary>
[GameCommand("assignShipToRoute")]
public sealed record AssignShipToRouteCommand(int RouteId, int ShipId, int StartStopIndex = 0) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = TradeRouteValidation.CheckRoute(sim, playerId, RouteId, out var route);
        if (!r.Success) return r;
        if (route.Vehicle != TradeVehicle.Ship) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "market cart route");
        r = MaritimeRules.ValidateOwnShip(sim, playerId, ShipId, out _, out _);
        if (!r.Success) return r;
        if (StartStopIndex < 0 || StartStopIndex >= route.Stops.Count) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "start stop");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var route = sim.State.TradeRoutes[RouteId];
        var ship = sim.State.Ships[ShipId];
        TradeRouteValidation.Unassign(sim, ship);
        MaritimeRules.StopShip(ship, manual: false);
        ship.TradeRouteId = route.Id;
        ship.RouteStopIndex = StartStopIndex;
        route.ShipIds.Add(ship.Id);
    }
}

/// <summary>Removes an own ship from its route.</summary>
[GameCommand("unassignShipFromRoute")]
public sealed record UnassignShipFromRouteCommand(int ShipId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, ShipId, out var ship, out _);
        if (!r.Success) return r;
        return ship.TradeRouteId == 0 ? CommandResult.Fail(CommandRejectReason.InvalidState, "ship has no route") : CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => TradeRouteValidation.Unassign(sim, sim.State.Ships[ShipId]);
}

/// <summary>Pauses a route: its ships finish their current movement and then idle.</summary>
[GameCommand("pauseTradeRoute")]
public sealed record PauseTradeRouteCommand(int RouteId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => TradeRouteValidation.CheckRoute(sim, playerId, RouteId, out _);

    public void Execute(GameSimulation sim, int playerId) => sim.State.TradeRoutes[RouteId].Paused = true;
}

/// <summary>Resumes a paused route and every ship of it that was suspended by a manual order (their manual
/// orders are dropped; they continue at their current stop).</summary>
[GameCommand("resumeTradeRoute")]
public sealed record ResumeTradeRouteCommand(int RouteId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => TradeRouteValidation.CheckRoute(sim, playerId, RouteId, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        var route = sim.State.TradeRoutes[RouteId];
        route.Paused = false;
        foreach (var id in route.ShipIds)
        {
            if (!sim.State.Ships.TryGetValue(id, out var ship)) continue;
            if (!ship.RouteSuspendedByManualOrder) continue;
            ship.RouteSuspendedByManualOrder = false;
            ship.RouteTransferDone = false;
            MaritimeRules.StopShip(ship, manual: false);
        }
        foreach (var id in route.CartIds)
        {
            if (!sim.State.MarketCarts.TryGetValue(id, out var cart) || !cart.RouteSuspendedByManualOrder) continue;
            cart.RouteSuspendedByManualOrder = false;
            cart.RouteTransferDone = false;
            cart.RouteWaitTicks = 0;
            Systems.MarketCartRules.Stop(cart);
        }
    }
}

/// <summary>DD-083: assigns an own market cart to a market cart route (leaving its previous route). The cart must stand
/// on the route's island. It starts at the first stop, or at <see cref="StartStopIndex"/>. Re-assigning a suspended
/// cart resumes it.</summary>
[GameCommand("assignMarketCartToRoute")]
public sealed record AssignMarketCartToRouteCommand(int RouteId, int CartId, int StartStopIndex = 0) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = TradeRouteValidation.CheckRoute(sim, playerId, RouteId, out var route);
        if (!r.Success) return r;
        if (route.Vehicle != TradeVehicle.MarketCart) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "ship route");
        r = Systems.MarketCartRules.ValidateOwnCart(sim, playerId, CartId, out var cart);
        if (!r.Success) return r;
        if (Systems.MarketCartRouteRules.RouteIsland(sim, route) != cart.IslandId)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "the route's stops are on another island");
        if (StartStopIndex < 0 || StartStopIndex >= route.Stops.Count) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "start stop");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var route = sim.State.TradeRoutes[RouteId];
        var cart = sim.State.MarketCarts[CartId];
        Systems.MarketCartRouteRules.Unassign(sim, cart);
        Systems.MarketCartRules.Stop(cart);
        cart.TradeRouteId = route.Id;
        cart.RouteStopIndex = StartStopIndex;
        route.CartIds.Add(cart.Id);
    }
}

/// <summary>DD-083: removes an own market cart from its route.</summary>
[GameCommand("unassignMarketCartFromRoute")]
public sealed record UnassignMarketCartFromRouteCommand(int CartId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = Systems.MarketCartRules.ValidateOwnCart(sim, playerId, CartId, out var cart);
        if (!r.Success) return r;
        return cart.TradeRouteId == 0 ? CommandResult.Fail(CommandRejectReason.InvalidState, "market cart has no route") : CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => Systems.MarketCartRouteRules.Unassign(sim, sim.State.MarketCarts[CartId]);
}
