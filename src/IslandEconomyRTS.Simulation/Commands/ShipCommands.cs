using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Shared planning for Move/Queue: one order per ship. Target (X, Y) in tile units; a land target snaps to
/// the nearest water tile centre (≤ <see cref="MaritimeRules.MoveTargetSnapRadius"/>). With several ships and
/// <c>Formation</c>, ship k (ascending id) gets formation offset k (rings of 8, 1.5 tiles apart), snapped to water
/// in the ship's water body; the plain target is the fallback. <c>DockAtId</c> != 0 sails to that harbour (any
/// player's Trading Post, DD-061, or a neutral trader; DD-069: never a pirate nest) and docks there instead. Fails with
/// Unreachable if a ship cannot get there.</summary>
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
            if (SimConstants.IsPirate(harbour.OwnerId)) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "ships cannot dock at a pirate nest");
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

/// <summary>DD-155: like <see cref="MoveShipCommand"/> to a point, but warships fight hostile ships they see on the way and then sail
/// on (<see cref="ShipPursuitRules"/>). Other ships just sail there.</summary>
[GameCommand("attackMoveShips")]
public sealed record AttackMoveShipsCommand(IReadOnlyList<int> ShipIds, double X, double Y, bool Queue = false, bool Formation = true) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, dockAtId: 0, Formation, null);
        if (!r.Success || !Queue) return r;
        foreach (var id in ShipIds)
            if (sim.State.Ships[id].Orders.Count >= MaritimeRules.MaxOrdersPerShip)
                return CommandResult.Fail(CommandRejectReason.LimitReached, $"ship {id} order queue full");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<(ShipState, ShipOrder)>();
        ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, dockAtId: 0, Formation, plan);
        foreach (var (ship, order) in plan)
        {
            order.Kind = ShipOrderKind.AttackMove;
            ship.AttackTargetShipId = 0;
            ship.AttackTargetBuildingId = 0;
            // Route-driven orders are not the player's queue: start fresh.
            MaritimeRules.IssueOrder(sim, ship, order, append: Queue && ship.Orders.Count > 0 && !ship.Orders[0].FromRoute);
        }
    }
}

/// <summary>DD-155: sets what armed ships do about enemies on their own. Orders stay. Ships that never chase
/// (<see cref="ShipDefinition.Sight"/> 0) only take <see cref="UnitStance.Hold"/> and <see cref="UnitStance.Passive"/>.</summary>
[GameCommand("setShipStance")]
public sealed record SetShipStanceCommand(IReadOnlyList<int> ShipIds, UnitStance Stance) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!Enum.IsDefined(Stance)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "stance");
        var r = ShipOrderPlanner.CheckShips(sim, playerId, ShipIds);
        if (!r.Success) return r;
        foreach (var id in ShipIds)
            if (!ShipPursuitRules.AllowsStance(sim.Content.GetShip(sim.State.Ships[id].DefId), Stance))
                return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"ship {id} cannot take this stance");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        foreach (var id in ShipIds.OrderBy(i => i)) ShipPursuitRules.SetStance(sim, sim.State.Ships[id], Stance);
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
        foreach (var id in ShipIds.OrderBy(i => i))
        {
            var ship = sim.State.Ships[id];
            ship.AttackTargetShipId = 0;
            ship.AttackTargetBuildingId = 0;
            MaritimeRules.StopShip(ship, manual: true);
        }
    }
}

/// <summary>DD-065: mounts (Delta > 0) or unmounts (Delta &lt; 0) cannons between ship cargo and broadside mounts.
/// DD-111: docked at the player's own Trading Post, cannons missing in the cargo come straight from the unreserved
/// island stock, without needing cargo space. Unmounted cannons always go into the cargo.</summary>
[GameCommand("mountCannons")]
public sealed record MountCannonsCommand(int ShipId, int Delta) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (Delta == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "delta must be non-zero");
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, ShipId, out var ship, out var def);
        if (!r.Success) return r;
        if (Delta > 0)
        {
            if (ship.MountedCannons + Delta > def.MaxCannons)
                return CommandResult.Fail(CommandRejectReason.LimitReached, $"max cannons {def.MaxCannons}");
            var dock = MaritimeRules.DockedOwnSettlement(sim, ship, playerId);
            var stock = dock is null ? 0 : ConstructionRules.Available(dock, NavalCombatSystem.CannonResourceId);
            if (ship.CargoAmount(NavalCombatSystem.CannonResourceId) + stock < Delta)
                return CommandResult.Fail(CommandRejectReason.InsufficientResources, "not enough cannons in cargo or island stock");
        }
        else
        {
            var unmount = -Delta;
            if (ship.MountedCannons < unmount)
                return CommandResult.Fail(CommandRejectReason.InvalidArgument, "not enough mounted cannons");
            if (MaritimeRules.FreeCargoSpace(ship, def, NavalCombatSystem.CannonResourceId) < unmount)
                return CommandResult.Fail(CommandRejectReason.LimitReached, "cargo full");
        }
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var ship = sim.State.Ships[ShipId];
        var def = sim.Content.GetShip(ship.DefId);
        if (Delta > 0)
        {
            var fromCargo = Math.Min(Delta, ship.CargoAmount(NavalCombatSystem.CannonResourceId));
            if (fromCargo > 0) MaritimeRules.RemoveCargo(ship, NavalCombatSystem.CannonResourceId, fromCargo);
            if (fromCargo < Delta)
                ConstructionRules.RemoveFromInventory(MaritimeRules.DockedOwnSettlement(sim, ship, playerId)!, NavalCombatSystem.CannonResourceId, Delta - fromCargo);
            ship.MountedCannons += Delta;
        }
        else
        {
            var unmount = -Delta;
            ship.MountedCannons -= unmount;
            MaritimeRules.AddCargo(ship, def, NavalCombatSystem.CannonResourceId, unmount);
        }
    }
}

/// <summary>DD-065: orders ships to pursue and engage a hostile ship.</summary>
[GameCommand("attackShip")]
public sealed record AttackShipCommand(IReadOnlyList<int> ShipIds, int TargetShipId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = ShipOrderPlanner.CheckShips(sim, playerId, ShipIds);
        if (!r.Success) return r;
        if (!sim.State.Ships.TryGetValue(TargetShipId, out var target) || target.Health <= 0)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"ship {TargetShipId}");
        if (!NavalCombatSystem.AreHostile(sim, playerId, target.OwnerId) && !PirateVisitRules.IsTributeTarget(sim, playerId, target.OwnerId))
            return CommandResult.Fail(CommandRejectReason.NotOwner, "target is not hostile");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var target = sim.State.Ships[TargetShipId];
        PirateVisitRules.VoidTribute(sim, playerId, target.OwnerId);
        foreach (var id in ShipIds.OrderBy(i => i))
        {
            var ship = sim.State.Ships[id];
            ship.AttackTargetShipId = TargetShipId;
            ship.AttackTargetBuildingId = 0;
            var order = new ShipOrder
            {
                Kind = ShipOrderKind.AttackShip,
                TargetId = TargetShipId,
                TargetX = target.X,
                TargetY = target.Y,
            };
            MaritimeRules.IssueOrder(sim, ship, order, append: false);
        }
    }
}

/// <summary>DD-069: orders ships to sail into range of a hostile attackable building (tower, pirate trading post) and
/// bombard it. Each ship sails to the water tile nearest the building centre in its own water body. DD-083: a native
/// chief hut only with <see cref="Confirmed"/> (war with that tribe; never in peaceful mode).</summary>
[GameCommand("attackBuilding")]
public sealed record AttackBuildingCommand(IReadOnlyList<int> ShipIds, int TargetBuildingId, bool Confirmed = false) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Plan(sim, playerId, null);

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<(ShipState, ShipOrder)>();
        Plan(sim, playerId, plan);
        var owner = sim.State.Buildings[TargetBuildingId].OwnerId;
        if (SimConstants.IsNative(owner)) Systems.Natives.NativeConflictRules.DeclareWar(sim, playerId, owner);
        PirateVisitRules.VoidTribute(sim, playerId, owner);
        foreach (var (ship, order) in plan)
        {
            ship.AttackTargetShipId = 0;
            ship.AttackTargetBuildingId = TargetBuildingId;
            MaritimeRules.IssueOrder(sim, ship, order, append: false);
        }
    }

    private CommandResult Plan(GameSimulation sim, int playerId, List<(ShipState, ShipOrder)>? output)
    {
        var r = ShipOrderPlanner.CheckShips(sim, playerId, ShipIds);
        if (!r.Success) return r;
        if (!sim.State.Buildings.TryGetValue(TargetBuildingId, out var target))
            return CommandResult.Fail(CommandRejectReason.NotFound, $"building {TargetBuildingId}");
        if (!BuildingCombatRules.IsAttackable(sim, target, out var def))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "building cannot be attacked");
        if (SimConstants.IsNative(target.OwnerId))
        {
            var native = Systems.Natives.NativeConflictRules.CheckAttack(sim, playerId, target.OwnerId, Confirmed);
            if (!native.Success) return native;
        }
        else if (!NavalCombatSystem.AreHostile(sim, playerId, target.OwnerId) && !PirateVisitRules.IsTributeTarget(sim, playerId, target.OwnerId))
            return CommandResult.Fail(CommandRejectReason.NotOwner, "target is not hostile");
        var nav = WaterNavigation.For(sim);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, target.Rotation);
        var centre = new TilePos(target.Origin.X + w / 2, target.Origin.Y + h / 2);
        foreach (var id in ShipIds.OrderBy(i => i))
        {
            var ship = sim.State.Ships[id];
            var shipDef = sim.Content.GetShip(ship.DefId);
            var shipTile = WaterNavigation.TileAt(ship.X, ship.Y);
            var component = nav.ComponentOf(nav.NearestNavigable(shipTile, 3) ?? shipTile);
            var water = component == 0 ? null : nav.NearestNavigable(centre, Math.Max(2, (int)shipDef.AttackRange), component);
            if (water is null) return CommandResult.Fail(CommandRejectReason.Unreachable, $"ship {id}");
            output?.Add((ship, new ShipOrder
            {
                Kind = ShipOrderKind.AttackBuilding,
                TargetId = TargetBuildingId,
                TargetX = water.Value.X + 0.5,
                TargetY = water.Value.Y + 0.5,
            }));
        }
        return CommandResult.Ok;
    }
}

/// <summary>DD-065: orders ships to patrol continuously between their current position and (X, Y).</summary>
[GameCommand("patrolShip")]
public sealed record PatrolShipCommand(IReadOnlyList<int> ShipIds, double X, double Y) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, dockAtId: 0, formation: false, null);

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<(ShipState, ShipOrder)>();
        ShipOrderPlanner.Plan(sim, playerId, ShipIds, X, Y, dockAtId: 0, formation: false, plan);
        foreach (var (ship, moveOrder) in plan)
        {
            ship.AttackTargetShipId = 0;
            ship.AttackTargetBuildingId = 0;
            var leg1 = new ShipOrder { Kind = ShipOrderKind.Patrol, TargetX = moveOrder.TargetX, TargetY = moveOrder.TargetY };
            var leg2 = new ShipOrder { Kind = ShipOrderKind.Patrol, TargetX = ship.X, TargetY = ship.Y };
            MaritimeRules.IssueOrder(sim, ship, leg1, append: false);
            MaritimeRules.IssueOrder(sim, ship, leg2, append: true);
        }
    }
}
