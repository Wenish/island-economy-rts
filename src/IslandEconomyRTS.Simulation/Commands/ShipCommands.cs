using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Shared planning for Move/Queue: one order per ship. Target (X, Y) in tile units; a land target snaps to
/// the nearest water tile centre (≤ <see cref="MaritimeRules.MoveTargetSnapRadius"/>). With several ships and
/// <c>Formation</c>, ship k (ascending id) gets formation offset k (rings of 8, 1.5 tiles apart), snapped to water
/// in the ship's water body; the plain target is the fallback. <c>DockAtId</c> != 0 sails to that harbour (own
/// settlement or neutral trader) and docks there instead. Fails with Unreachable if a ship cannot get there.</summary>
internal static class ShipOrderPlanner
{
    public static CommandResult Plan(GameSimulation sim, int playerId, IReadOnlyList<int>? shipIds, double x, double y, int dockAtId, bool formation,
        List<(ShipState Ship, ShipOrder Order)>? output)
    {
        var check = CheckShips(sim, playerId, shipIds);
        if (!check.Success) return check;
        if (!double.IsFinite(x) || !double.IsFinite(y)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "target");
        var nav = WaterNavigation.For(sim);

        HarbourInfo harbour = default;
        if (dockAtId != 0)
        {
            if (!MaritimeRules.TryGetHarbour(sim, dockAtId, out harbour)) return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"harbour {dockAtId}");
            if (harbour.Kind == HarbourKind.Settlement && harbour.OwnerId != playerId)
                return CommandResult.Fail(CommandRejectReason.NotOwner, "foreign harbour");
        }
        else if (!sim.Map.InBounds(WaterNavigation.TileAt(x, y)))
        {
            return CommandResult.Fail(CommandRejectReason.OutOfRange, "target outside the map");
        }

        var ordered = shipIds!.OrderBy(i => i).ToList();
        for (var k = 0; k < ordered.Count; k++)
        {
            var ship = sim.State.Ships[ordered[k]];
            var shipTile = WaterNavigation.TileAt(ship.X, ship.Y);
            ShipOrder order;
            if (dockAtId != 0)
            {
                if (!nav.IsReachable(nav.NearestNavigable(shipTile, 3) ?? shipTile, harbour.DockTile))
                    return CommandResult.Fail(CommandRejectReason.Unreachable, $"ship {ship.Id}");
                order = MaritimeRules.DockOrder(harbour, fromRoute: false);
            }
            else
            {
                var component = nav.ComponentOf(nav.NearestNavigable(shipTile, 3) ?? shipTile);
                if (!TryTarget(nav, x, y, component, out var tx, out var ty))
                    return CommandResult.Fail(CommandRejectReason.Unreachable, $"ship {ship.Id}");
                if (formation && ordered.Count > 1)
                {
                    var (ox, oy) = MaritimeRules.FormationOffset(k);
                    if (TryTarget(nav, x + ox, y + oy, component, out var fx, out var fy, snapRadius: 2)) { tx = fx; ty = fy; }
                }
                order = new ShipOrder { Kind = ShipOrderKind.Move, TargetX = tx, TargetY = ty };
            }
            output?.Add((ship, order));
        }
        return CommandResult.Ok;
    }

    public static CommandResult CheckShips(GameSimulation sim, int playerId, IReadOnlyList<int>? shipIds)
    {
        if (shipIds is null || shipIds.Count == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "no ships");
        if (shipIds.Count > MaritimeRules.MaxShipsPerCommand) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "too many ships");
        if (shipIds.Distinct().Count() != shipIds.Count) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "duplicate ship ids");
        foreach (var id in shipIds)
        {
            var r = MaritimeRules.ValidateOwnShip(sim, playerId, id, out _, out _);
            if (!r.Success) return r;
        }
        return CommandResult.Ok;
    }

    private static bool TryTarget(WaterNavigation nav, double x, double y, int component, out double tx, out double ty, int snapRadius = MaritimeRules.MoveTargetSnapRadius)
    {
        tx = x;
        ty = y;
        var tile = WaterNavigation.TileAt(x, y);
        if (component == 0) return false;
        if (nav.IsNavigable(tile) && nav.ComponentOf(tile) == component) return true;
        var snapped = nav.NearestNavigable(tile, snapRadius, component);
        if (snapped is null) return false;
        tx = snapped.Value.X + 0.5;
        ty = snapped.Value.Y + 0.5;
        return true;
    }
}

/// <summary>Moves ships to a target (replacing their orders). See <see cref="ShipOrderPlanner"/> for targets,
/// formation and docking. Pauses trade route participation of route ships until the route is resumed.</summary>
[GameCommand("moveShip")]
public sealed record MoveShipCommand(IReadOnlyList<int> ShipIds, double X, double Y, int DockAtId = 0, bool Formation = true) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, DockAtId, Formation, null);

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<(ShipState, ShipOrder)>();
        ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, DockAtId, Formation, plan);
        foreach (var (ship, order) in plan) MaritimeRules.IssueOrder(sim, ship, order, append: false);
    }
}

/// <summary>Shift-queue: appends a waypoint (or dock order) to each ship's orders; an idle ship starts at once.
/// Like a move, it pauses trade route participation.</summary>
[GameCommand("queueShip")]
public sealed record QueueShipCommand(IReadOnlyList<int> ShipIds, double X, double Y, int DockAtId = 0, bool Formation = true) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, DockAtId, Formation, null);
        if (!r.Success) return r;
        foreach (var id in ShipIds)
            if (sim.State.Ships[id].Orders.Count >= MaritimeRules.MaxOrdersPerShip)
                return CommandResult.Fail(CommandRejectReason.LimitReached, $"ship {id} order queue full");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<(ShipState, ShipOrder)>();
        ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, DockAtId, Formation, plan);
        foreach (var (ship, order) in plan)
        {
            // Route-driven orders are not the player's queue: start fresh.
            var append = ship.Orders.Count > 0 && !ship.Orders[0].FromRoute;
            MaritimeRules.IssueOrder(sim, ship, order, append);
            if (append && ship.TradeRouteId != 0) ship.RouteSuspendedByManualOrder = true;
        }
    }
}

/// <summary>Stops ships: clears their orders, they brake to a halt (a docked ship stays docked). Pauses trade route
/// participation of route ships until the route is resumed.</summary>
[GameCommand("stopShip")]
public sealed record StopShipCommand(IReadOnlyList<int> ShipIds) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => ShipOrderPlanner.CheckShips(sim, playerId, ShipIds);

    public void Execute(GameSimulation sim, int playerId)
    {
        foreach (var id in ShipIds.OrderBy(i => i)) MaritimeRules.StopShip(sim.State.Ships[id], manual: true);
    }
}
