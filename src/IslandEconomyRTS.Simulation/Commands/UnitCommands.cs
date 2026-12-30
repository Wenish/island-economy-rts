using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-071/DD-074 group orders. The unit closest to the group centre leads: the target must be reachable for it
/// over land (a blocked target snaps to the nearest passable tile of its land area within
/// <see cref="LandNavigation.TargetSnapRadius"/>, otherwise Unreachable). Units in other land areas (other islands) are
/// left out. The formation faces along the leader's last path segment (or <c>DirX/DirY</c> when given) and is that of
/// the lowest-id unit (<c>block</c> or <c>line</c>, <c>Width</c> slots per row, 0 = automatic). Melee units take the
/// front rows, ranged units the back rows; within a row units keep their left-to-right order. Slots on blocked tiles
/// snap to the nearest passable tile (≤ <see cref="UnitRules.SlotSnapRadius"/>). With <c>Formation</c> the group walks
/// at the speed of its slowest unit, without it every unit walks at its own speed. Queued orders plan from the target
/// of each unit's last order.</summary>
internal static class UnitOrderPlanner
{
    public readonly record struct Slot(UnitState Unit, double X, double Y, double MaxSpeed);

    public static CommandResult Plan(GameSimulation sim, int playerId, IReadOnlyList<int>? unitIds, double x, double y, bool formation,
        double dirX, double dirY, int width, bool append, List<Slot>? output)
    {
        var check = UnitRules.CheckUnits(sim, playerId, unitIds);
        if (!check.Success) return check;
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(dirX) || !double.IsFinite(dirY))
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, "target");
        if (width < 0 || width > UnitRules.MaxUnitsPerCommand) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "width");
        if (!sim.Map.InBounds(LandNavigation.TileAt(x, y))) return CommandResult.Fail(CommandRejectReason.OutOfRange, "target outside the map");

        var units = unitIds!.OrderBy(i => i).Select(i => sim.State.Units[i]).ToList();
        if (append)
            foreach (var u in units)
                if (u.Orders.Count >= UnitRules.MaxOrdersPerUnit)
                    return CommandResult.Fail(CommandRejectReason.LimitReached, $"unit {u.Id} order queue full");

        var nav = LandNavigation.For(sim);
        var starts = new (double X, double Y, int Component)[units.Count];
        double cx = 0, cy = 0;
        for (var k = 0; k < units.Count; k++)
        {
            var u = units[k];
            var (sx, sy) = append && u.Orders.Count > 0 ? (u.Orders[^1].TargetX, u.Orders[^1].TargetY) : (u.X, u.Y);
            starts[k] = (sx, sy, ComponentAt(sim, nav, u, sx, sy));
            cx += sx;
            cy += sy;
        }
        cx /= units.Count;
        cy /= units.Count;
        var leader = 0;
        for (var k = 1; k < units.Count; k++)
            if (UnitRules.Distance(starts[k].X, starts[k].Y, cx, cy) < UnitRules.Distance(starts[leader].X, starts[leader].Y, cx, cy)) leader = k;
        var component = starts[leader].Component;
        var leaderUnit = units[leader];
        if (component == 0) return CommandResult.Fail(CommandRejectReason.Unreachable, $"unit {leaderUnit.Id} is stuck");

        double tx = x, ty = y;
        var targetTile = LandNavigation.TileAt(x, y);
        if (nav.IslandComponentOf(targetTile) != component || !nav.IsPassable(targetTile, playerId))
        {
            if (nav.NearestPassable(x, y, LandNavigation.TargetSnapRadius, playerId, null, component) is not { } snapped)
                return CommandResult.Fail(CommandRejectReason.Unreachable, "target is not reachable over land");
            (tx, ty) = (snapped.X + 0.5, snapped.Y + 0.5);
        }
        var leaderRadius = sim.Content.GetUnit(leaderUnit.DefId).Radius;
        if (nav.FindPath(starts[leader].X, starts[leader].Y, tx, ty, playerId, leaderRadius) is not { } path)
            return CommandResult.Fail(CommandRejectReason.Unreachable, "no way to the target");

        // Facing of the formation.
        double fx = dirX, fy = dirY;
        if (fx == 0 && fy == 0)
        {
            var (px, py) = path.Count >= 2 ? path[^2] : (starts[leader].X, starts[leader].Y);
            (fx, fy) = (tx - px, ty - py);
            if (Math.Abs(fx) < 1e-6 && Math.Abs(fy) < 1e-6) (fx, fy) = (tx - cx, ty - cy);
        }
        var flen = Math.Sqrt(fx * fx + fy * fy);
        if (flen < 1e-6) (fx, fy, flen) = (1, 0, 1);
        fx /= flen;
        fy /= flen;
        var (lx, ly) = (-fy, fx);

        var members = new List<int>();
        for (var k = 0; k < units.Count; k++)
            if (starts[k].Component == component) members.Add(k);
        if (output is null) return CommandResult.Ok;

        var maxSpeed = 0.0;
        if (formation && members.Count > 1) maxSpeed = members.Min(k => sim.Content.GetUnit(units[k].DefId).Speed);
        if (members.Count == 1)
        {
            output.Add(new Slot(units[members[0]], tx, ty, 0));
            return CommandResult.Ok;
        }

        var mil = UnitRules.Military(sim);
        var slots = UnitRules.FormationSlots(members.Count, units[0].Formation, width, mil.FormationSpacing);
        // Melee first, then front-most (along the facing), then id; rows keep left-to-right order.
        var ordered = members
            .OrderBy(k => sim.Content.GetUnit(units[k].DefId).Role)
            .ThenByDescending(k => starts[k].X * fx + starts[k].Y * fy)
            .ThenBy(k => units[k].Id)
            .ToList();
        var i = 0;
        while (i < slots.Count)
        {
            var rowDepth = slots[i].Depth;
            var end = i;
            while (end < slots.Count && slots[end].Depth == rowDepth) end++;
            var row = ordered.GetRange(i, end - i)
                .OrderBy(k => starts[k].X * lx + starts[k].Y * ly)
                .ThenBy(k => units[k].Id)
                .ToList();
            for (var j = 0; j < row.Count; j++)
            {
                var (lat, depth) = slots[i + j];
                var (sx, sy) = SnapSlot(nav, playerId, component, tx + fx * depth + lx * lat, ty + fy * depth + ly * lat, tx, ty);
                output.Add(new Slot(units[row[j]], sx, sy, maxSpeed));
            }
            i = end;
        }
        output.Sort(static (a, b) => a.Unit.Id.CompareTo(b.Unit.Id));
        return CommandResult.Ok;
    }

    /// <summary>Land area of the unit's planning start (a blocked start tile uses the nearest passable tile nearby).</summary>
    private static int ComponentAt(GameSimulation sim, LandNavigation nav, UnitState unit, double x, double y)
    {
        var tile = LandNavigation.TileAt(x, y);
        if (!sim.Map.InBounds(tile)) return 0;
        if (nav.IsPassable(tile, unit.OwnerId)) return nav.IslandComponentOf(tile);
        var island = sim.Map.GetIslandIndex(tile);
        if (island < 0) return 0;
        return nav.NearestPassable(x, y, LandNavigation.StartSnapRadius, unit.OwnerId, island) is { } free ? nav.IslandComponentOf(free) : 0;
    }

    private static (double X, double Y) SnapSlot(LandNavigation nav, int owner, int component, double x, double y, double fallbackX, double fallbackY)
    {
        var tile = LandNavigation.TileAt(x, y);
        if (nav.IslandComponentOf(tile) == component && nav.IsPassable(tile, owner)) return (x, y);
        return nav.NearestPassable(x, y, UnitRules.SlotSnapRadius, owner, null, component) is { } free
            ? (free.X + 0.5, free.Y + 0.5)
            : (fallbackX, fallbackY);
    }

    public static void Issue(GameSimulation sim, List<Slot> plan, UnitOrderKind kind, bool append)
    {
        var solo = plan.Count == 1;
        foreach (var slot in plan)
        {
            var unit = slot.Unit;
            if (!append) LandCombatRules.ClearTarget(unit);
            UnitRules.IssueOrder(sim, unit, new UnitOrder
            {
                Kind = kind, TargetX = slot.X, TargetY = slot.Y, MaxSpeed = slot.MaxSpeed, NotifyUnreachable = solo,
            }, append);
        }
    }
}

/// <summary>DD-071: moves units to a target in formation (replacing their orders). See <see cref="UnitOrderPlanner"/>.</summary>
[GameCommand("moveUnits")]
public sealed record MoveUnitsCommand(IReadOnlyList<int> UnitIds, double X, double Y, bool Formation = true, double DirX = 0, double DirY = 0, int Width = 0)
    : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, Formation, DirX, DirY, Width, append: false, null);

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<UnitOrderPlanner.Slot>();
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, Formation, DirX, DirY, Width, append: false, plan);
        UnitOrderPlanner.Issue(sim, plan, UnitOrderKind.Move, append: false);
    }
}

/// <summary>DD-071 shift-queue: appends a move to each unit's orders (at most <see cref="UnitRules.MaxOrdersPerUnit"/>);
/// an idle unit starts at once.</summary>
[GameCommand("queueUnits")]
public sealed record QueueUnitsCommand(IReadOnlyList<int> UnitIds, double X, double Y, bool Formation = true, double DirX = 0, double DirY = 0, int Width = 0)
    : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, Formation, DirX, DirY, Width, append: true, null);

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<UnitOrderPlanner.Slot>();
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, Formation, DirX, DirY, Width, append: true, plan);
        UnitOrderPlanner.Issue(sim, plan, UnitOrderKind.Move, append: true);
    }
}

/// <summary>DD-071: attack-move. Like <see cref="MoveUnitsCommand"/> (or queued with <c>Queue</c>), but the units engage
/// hostiles met on the way (target selection by the land combat system).</summary>
[GameCommand("attackMoveUnits")]
public sealed record AttackMoveUnitsCommand(IReadOnlyList<int> UnitIds, double X, double Y, bool Queue = false, bool Formation = true,
    double DirX = 0, double DirY = 0, int Width = 0) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, Formation, DirX, DirY, Width, Queue, null);

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<UnitOrderPlanner.Slot>();
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, Formation, DirX, DirY, Width, Queue, plan);
        UnitOrderPlanner.Issue(sim, plan, UnitOrderKind.AttackMove, Queue);
    }
}

/// <summary>DD-071: units patrol between their current position and their formation slot at (X, Y), forever (each leg
/// is re-queued when reached). Patrolling units engage hostiles like an attack-move.</summary>
[GameCommand("patrolUnits")]
public sealed record PatrolUnitsCommand(IReadOnlyList<int> UnitIds, double X, double Y) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, formation: true, 0, 0, 0, append: false, null);

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<UnitOrderPlanner.Slot>();
        UnitOrderPlanner.Plan(sim, playerId, UnitIds, X, Y, formation: true, 0, 0, 0, append: false, plan);
        foreach (var slot in plan)
        {
            var unit = slot.Unit;
            var (homeX, homeY) = (unit.X, unit.Y);
            LandCombatRules.ClearTarget(unit);
            UnitRules.IssueOrder(sim, unit, new UnitOrder { Kind = UnitOrderKind.Patrol, TargetX = slot.X, TargetY = slot.Y, MaxSpeed = slot.MaxSpeed }, append: false);
            UnitRules.IssueOrder(sim, unit, new UnitOrder { Kind = UnitOrderKind.Patrol, TargetX = homeX, TargetY = homeY, MaxSpeed = slot.MaxSpeed }, append: true);
        }
    }
}

/// <summary>DD-071: units stop where they are and drop their orders and attack targets. The stance stays (DD-154).</summary>
[GameCommand("stopUnits")]
public sealed record StopUnitsCommand(IReadOnlyList<int> UnitIds) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => UnitRules.CheckUnits(sim, playerId, UnitIds);

    public void Execute(GameSimulation sim, int playerId)
    {
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            UnitRules.Stop(unit);
        }
    }
}

/// <summary>DD-071: units stop and hold their position: stance <see cref="UnitStance.Hold"/>, they only fight
/// enemies in range and never chase. The stance stays until <see cref="SetUnitStanceCommand"/> changes it (DD-154).</summary>
[GameCommand("holdUnits")]
public sealed record HoldUnitsCommand(IReadOnlyList<int> UnitIds) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => UnitRules.CheckUnits(sim, playerId, UnitIds);

    public void Execute(GameSimulation sim, int playerId)
    {
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            UnitRules.Stop(unit);
            unit.Stance = UnitStance.Hold;
        }
    }
}

/// <summary>DD-154: sets what the units do about enemies on their own. Orders and explicit targets stay; an automatic target that
/// does not fit the stance is dropped by the land combat system on the next tick.</summary>
[GameCommand("setUnitStance")]
public sealed record SetUnitStanceCommand(IReadOnlyList<int> UnitIds, UnitStance Stance) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!Enum.IsDefined(Stance)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "stance");
        return UnitRules.CheckUnits(sim, playerId, UnitIds);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            unit.Stance = Stance;
            if (Stance != UnitStance.Defensive && unit.Orders.Count > 0 && unit.Orders[^1].Kind == UnitOrderKind.Return)
            {
                // The way back is always the last order: a chase in front of it goes on.
                if (unit.Orders.Count == 1) UnitRules.CompleteOrder(sim, unit);
                else unit.Orders.RemoveAt(unit.Orders.Count - 1);
            }
        }
    }
}

/// <summary>DD-071: units chase a hostile land unit and fight it until it dies or becomes unreachable (orders replaced,
/// in every stance). Attacking a pirate crew the player pays tribute to voids the tribute. DD-083: native
/// warriors only with <see cref="Confirmed"/> (war with that tribe; never in peaceful mode).</summary>
[GameCommand("attackUnit")]
public sealed record AttackUnitCommand(IReadOnlyList<int> UnitIds, int TargetUnitId, bool Confirmed = false) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var check = UnitRules.CheckUnits(sim, playerId, UnitIds);
        if (!check.Success) return check;
        if (!sim.State.Units.TryGetValue(TargetUnitId, out var target) || !LandCombatRules.IsTargetable(target))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"unit {TargetUnitId}");
        if (SimConstants.IsNative(target.OwnerId)) return NativeConflictRules.CheckAttack(sim, playerId, target.OwnerId, Confirmed);
        if (!DiplomacyRules.AreHostile(sim, playerId, target.OwnerId) && !PirateVisitRules.IsTributeTarget(sim, playerId, target.OwnerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "target is not hostile");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var owner = sim.State.Units[TargetUnitId].OwnerId;
        if (SimConstants.IsNative(owner)) NativeConflictRules.DeclareWar(sim, playerId, owner);
        PirateVisitRules.VoidTribute(sim, playerId, owner);
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            UnitRules.Stop(unit);
            unit.AttackTargetUnitId = TargetUnitId;
        }
    }
}

/// <summary>DD-071: units walk to a hostile attackable building (tower, castle, wall, gate, pirate defence building)
/// and fight it until it is destroyed or unreachable. Player Kontore, houses and production buildings cannot be
/// attacked (settlements are taken by conquest). DD-083: a native chief hut only with <see cref="Confirmed"/> (war with
/// that tribe; never in peaceful mode).</summary>
[GameCommand("attackBuildingUnits")]
public sealed record AttackBuildingUnitsCommand(IReadOnlyList<int> UnitIds, int TargetBuildingId, bool Confirmed = false) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var check = UnitRules.CheckUnits(sim, playerId, UnitIds);
        if (!check.Success) return check;
        if (!sim.State.Buildings.TryGetValue(TargetBuildingId, out var target))
            return CommandResult.Fail(CommandRejectReason.NotFound, $"building {TargetBuildingId}");
        if (!BuildingCombatRules.IsAttackable(sim, target, out var def) || BuildingCombatRules.Health(def, target) <= 0)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "building cannot be attacked");
        if (SimConstants.IsNative(target.OwnerId)) return NativeConflictRules.CheckAttack(sim, playerId, target.OwnerId, Confirmed);
        if (!DiplomacyRules.AreHostile(sim, playerId, target.OwnerId) && !PirateVisitRules.IsTributeTarget(sim, playerId, target.OwnerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "target is not hostile");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var owner = sim.State.Buildings[TargetBuildingId].OwnerId;
        if (SimConstants.IsNative(owner)) NativeConflictRules.DeclareWar(sim, playerId, owner);
        PirateVisitRules.VoidTribute(sim, playerId, owner);
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            UnitRules.Stop(unit);
            unit.AttackTargetBuildingId = TargetBuildingId;
        }
    }
}

/// <summary>DD-077: units attack a hostile ship (orders replaced). Units that can attack ships
/// keep the ship as target and walk to the shore point nearest to it (<see cref="LandCombatRules.ShorePoint"/>),
/// following the ship along the coast; they fire whenever it is in range. Other units of the selection only walk to
/// the shore point. At least one unit must be able to attack ships.</summary>
[GameCommand("attackShipUnits")]
public sealed record AttackShipUnitsCommand(IReadOnlyList<int> UnitIds, int ShipId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var check = UnitRules.CheckUnits(sim, playerId, UnitIds);
        if (!check.Success) return check;
        if (!sim.State.Ships.TryGetValue(ShipId, out var ship)) return CommandResult.Fail(CommandRejectReason.NotFound, $"ship {ShipId}");
        if (ship.Health <= 0) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "ship is sunk");
        if (!DiplomacyRules.CanAttackShip(sim, playerId, ship)) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "target is not hostile");
        if (!UnitIds.Any(id => sim.Content.GetUnit(sim.State.Units[id].DefId).CanAttackShips))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "no unit can attack ships");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var ship = sim.State.Ships[ShipId];
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            var def = sim.Content.GetUnit(unit.DefId);
            UnitRules.Stop(unit);
            if (def.CanAttackShips)
            {
                unit.AttackTargetShipId = ShipId;
                if (LandCombatRules.ReachDistance(def, unit.X, unit.Y, ship) > def.Range) LandCombatSystem.ChaseShip(sim, unit, ship, force: true);
            }
            else if (LandCombatRules.ShorePoint(sim, unit, ship) is { } p && UnitRules.Distance(unit.X, unit.Y, p.X, p.Y) > UnitRules.ArrivalRadius)
                UnitRules.IssueOrder(sim, unit, new UnitOrder { Kind = UnitOrderKind.Move, TargetX = p.X, TargetY = p.Y }, append: false);
        }
    }
}

/// <summary>DD-071: sets the formation (<c>block</c> or <c>line</c>) the units use for their next group order.</summary>
[GameCommand("setFormation")]
public sealed record SetFormationCommand(IReadOnlyList<int> UnitIds, UnitFormation Formation) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!Enum.IsDefined(Formation)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "formation");
        return UnitRules.CheckUnits(sim, playerId, UnitIds);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        foreach (var id in UnitIds.OrderBy(i => i)) sim.State.Units[id].Formation = Formation;
    }
}

/// <summary>Dev: spawns <see cref="Count"/> idle units of a type for <see cref="OwnerId"/> in a block around (X, Y) on
/// that island (slots on blocked tiles snap to the nearest passable tile within
/// <see cref="LandNavigation.TargetSnapRadius"/>). Respects the unit limit per player.</summary>
[GameCommand("dev.spawnUnits")]
public sealed record DevSpawnUnitsCommand(int OwnerId, string UnitDefId, int Count, double X, double Y) : IDevCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Players.ContainsKey(OwnerId)) return CommandResult.Fail(CommandRejectReason.UnknownPlayer, $"player {OwnerId}");
        if (sim.Content.FindUnit(UnitDefId) is null) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"unit {UnitDefId}");
        if (Count <= 0 || Count > UnitRules.MaxUnitsPerCommand) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "count");
        if (UnitRules.CountUnitsWithTraining(sim.State, OwnerId) + Count > UnitRules.Military(sim).MaxUnitsPerPlayer)
            return CommandResult.Fail(CommandRejectReason.LimitReached, "unit limit");
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !sim.Map.InBounds(LandNavigation.TileAt(X, Y)))
            return CommandResult.Fail(CommandRejectReason.OutOfRange);
        return Centre(sim) is null ? CommandResult.Fail(CommandRejectReason.InvalidPlacement, "no land nearby") : CommandResult.Ok;
    }

    private TilePos? Centre(GameSimulation sim)
    {
        var island = sim.Map.GetIslandIndex(LandNavigation.TileAt(X, Y));
        return island < 0 ? null : LandNavigation.For(sim).NearestPassable(X, Y, LandNavigation.TargetSnapRadius, OwnerId, island);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var nav = LandNavigation.For(sim);
        var def = sim.Content.GetUnit(UnitDefId);
        var centre = Centre(sim)!.Value;
        var island = sim.Map.GetIslandIndex(centre);
        var component = nav.IslandComponentOf(centre);
        var (cx, cy) = nav.IsPassable(LandNavigation.TileAt(X, Y), OwnerId) ? (X, Y) : (centre.X + 0.5, centre.Y + 0.5);
        foreach (var (lat, depth) in UnitRules.FormationSlots(Count, UnitFormation.Block, 0, UnitRules.Military(sim).FormationSpacing))
        {
            double x = cx + depth, y = cy + lat;
            var tile = LandNavigation.TileAt(x, y);
            if (!sim.Map.InBounds(tile) || nav.IslandComponentOf(tile) != component || !nav.IsPassable(tile, OwnerId))
                (x, y) = nav.NearestPassable(x, y, LandNavigation.TargetSnapRadius, OwnerId, island, component) is { } free
                    ? (free.X + 0.5, free.Y + 0.5)
                    : (cx, cy);
            GameSimulation.CreateUnit(sim.State, def, OwnerId, x, y, 0);
        }
    }
}
