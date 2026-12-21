using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-072: units board an own ship with transport slots. The ship sails on its own to the best embark point
/// near the units (<see cref="EmbarkPlanner.FindEmbarkPoint"/>; it stays where it is when it already lies within
/// <see cref="EmbarkPlanner.NearShipRadius"/> of one), the units walk to the land tile next to it and board there
/// (<see cref="EmbarkSystem"/>). Like any manual order it pauses the ship's trade route. Units on another island than
/// the group are left out with a notification. Rejected for foreign ships, ships without transport slots, a full
/// ship, or when no embark point is in reach.</summary>
[GameCommand("embarkUnits")]
public sealed record EmbarkUnitsCommand(IReadOnlyList<int> UnitIds, int ShipId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Plan(sim, playerId, out _, out _, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        Plan(sim, playerId, out var ship, out var members, out var point);
        var p = point!.Value;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = p.Water.X + 0.5, TargetY = p.Water.Y + 0.5 }, append: false);
        ship.EmbarkPoint = p.Water;
        ship.EmbarkLand = p.Land;

        var ids = members.Select(u => u.Id).ToList();
        var plan = new List<UnitOrderPlanner.Slot>();
        double lx = p.Land.X + 0.5, ly = p.Land.Y + 0.5;
        if (UnitOrderPlanner.Plan(sim, playerId, ids, lx, ly, formation: false, 0, 0, 0, append: false, plan).Success && plan.Count == members.Count)
            UnitOrderPlanner.Issue(sim, plan, UnitOrderKind.Move, append: false);
        else
            foreach (var u in members)
            {
                u.Stance = UnitStance.Normal;
                LandCombatRules.ClearTarget(u);
                UnitRules.IssueOrder(sim, u, new UnitOrder { Kind = UnitOrderKind.Move, TargetX = lx, TargetY = ly }, append: false);
            }
        foreach (var u in members) u.BoardShipId = ship.Id;
        foreach (var id in UnitIds.OrderBy(i => i))
            if (!ids.Contains(id)) UnitRules.Notify(sim, sim.State.Units[id], CommandRejectReason.Unreachable, "unit is on another island than the group");
    }

    private CommandResult Plan(GameSimulation sim, int playerId, out ShipState ship, out List<UnitState> members, out TransportPoint? point)
    {
        members = [];
        point = null;
        var check = UnitRules.CheckUnits(sim, playerId, UnitIds);
        if (!check.Success) { ship = null!; return check; }
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, ShipId, out ship, out var def);
        if (!r.Success) return r;
        if (def.UnitCapacity <= 0) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "ship carries no units");
        if (EmbarkRules.UsedSlots(sim, ship) >= def.UnitCapacity) return CommandResult.Fail(CommandRejectReason.LimitReached, "ship is full");

        var land = LandNavigation.For(sim);
        var units = UnitIds.OrderBy(i => i).Select(i => sim.State.Units[i]).ToList();
        var component = EmbarkPlanner.GroupComponent(sim, land, units);
        if (component == 0) return CommandResult.Fail(CommandRejectReason.Unreachable, "units are stuck");
        foreach (var u in units)
            if (EmbarkPlanner.UnitComponent(sim, land, u) == component) members.Add(u);
        point = EmbarkPlanner.FindEmbarkPoint(sim, ship, def, members, component);
        return point is null ? CommandResult.Fail(CommandRejectReason.Unreachable, "no embark point in reach of the ship") : CommandResult.Ok;
    }
}

/// <summary>DD-072: an own ship lands its passengers (<c>UnitIds</c> = those aboard to unload, null or empty = all) at
/// a land target. The ship sails to the landing point nearest the target (<see cref="EmbarkPlanner.FindLandingPoint"/>;
/// a target on water near the coast snaps to the nearest land, "unload here"); there the units step onto the land tile
/// next to it and walk to the target in formation. Like any manual order it pauses the ship's trade route.
/// Rejected for foreign ships, a ship without units aboard, or when no landing point is in reach.</summary>
[GameCommand("disembarkUnits")]
public sealed record DisembarkUnitsCommand(int ShipId, double X, double Y, IReadOnlyList<int>? UnitIds = null) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Plan(sim, playerId, out _, out _, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        Plan(sim, playerId, out var ship, out var point, out var target);
        var p = point!.Value;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = p.Water.X + 0.5, TargetY = p.Water.Y + 0.5 }, append: false);
        ship.DisembarkPoint = p.Water;
        ship.DisembarkLand = p.Land;
        var snapped = target != LandNavigation.TileAt(X, Y);
        ship.DisembarkTargetX = snapped ? target.X + 0.5 : X;
        ship.DisembarkTargetY = snapped ? target.Y + 0.5 : Y;
        ship.DisembarkUnitIds = UnitIds is { Count: > 0 } ids ? ids.OrderBy(i => i).ToList() : null;
    }

    private CommandResult Plan(GameSimulation sim, int playerId, out ShipState ship, out TransportPoint? point, out TilePos target)
    {
        point = null;
        target = default;
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, ShipId, out ship, out _);
        if (!r.Success) return r;
        if (!double.IsFinite(X) || !double.IsFinite(Y)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "target");
        if (!sim.Map.InBounds(LandNavigation.TileAt(X, Y))) return CommandResult.Fail(CommandRejectReason.OutOfRange, "target outside the map");
        if (ship.EmbarkedCount == 0) return CommandResult.Fail(CommandRejectReason.InvalidState, "no units aboard");
        if (UnitIds is { Count: > 0 } ids)
        {
            if (ids.Count > UnitRules.MaxUnitsPerCommand || ids.Distinct().Count() != ids.Count)
                return CommandResult.Fail(CommandRejectReason.InvalidArgument, "unit ids");
            foreach (var id in ids)
                if (!ship.EmbarkedUnitIds!.Contains(id)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"unit {id} is not aboard");
        }
        point = EmbarkPlanner.FindLandingPoint(sim, ship, X, Y, out target);
        return point is null ? CommandResult.Fail(CommandRejectReason.Unreachable, "no landing point in reach of the ship") : CommandResult.Ok;
    }
}
