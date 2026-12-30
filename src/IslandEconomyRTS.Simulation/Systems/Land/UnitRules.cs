using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-071/DD-074: shared land unit rules: limits, order queue, formation slots.</summary>
public static class UnitRules
{
    public const int MaxUnitsPerCommand = 64;
    public const int MaxOrdersPerUnit = 16;
    /// <summary>A unit has arrived within this distance of its final waypoint.</summary>
    public const double ArrivalRadius = 0.15;
    /// <summary>A unit that makes no progress for <see cref="ArriveWhenBlockedSeconds"/> within this distance of its
    /// final waypoint counts as arrived (its slot is taken).</summary>
    public const double BlockedArrivalDistance = 1.5;
    public const double ArriveWhenBlockedSeconds = 2.0;
    /// <summary>No progress for this long elsewhere: plan again (at most <see cref="MaxReplans"/> times per order).</summary>
    public const double ReplanAfterSeconds = 3.0;
    public const int MaxReplans = 3;
    /// <summary>Remaining path length must shrink by this much to count as progress.</summary>
    public const double ProgressEpsilon = 0.05;
    /// <summary>Path requests served per tick (oldest first) and the A* expansions they may spend; the first request
    /// of a tick is always served.</summary>
    public const int PathRequestsPerTick = 16;
    public const long PathExpansionsPerTick = 40_000;
    /// <summary>Separation moves each unit of an overlapping pair by at most this much per tick.</summary>
    public const double MaxSeparationPushPerTick = 0.06;
    /// <summary>A formation slot on a blocked tile snaps to the nearest passable tile within this radius.</summary>
    public const int SlotSnapRadius = 3;
    /// <summary>Line formation: slots per row when no width is given.</summary>
    public const int MaxLineWidth = 20;

    public static MilitaryDefinition Military(GameSimulation sim) => sim.Content.Military;

    public static UnitDefinition Def(GameSimulation sim, UnitState unit) => sim.Content.GetUnit(unit.DefId);

    /// <summary>Land units of the player (on land, aboard ships or healing).</summary>
    public static int CountUnits(GameState state, int ownerId)
    {
        var n = 0;
        foreach (var u in state.Units.Values)
            if (u.OwnerId == ownerId) n++;
        return n;
    }

    /// <summary>Units of the player still waiting in castle training queues.</summary>
    public static int CountQueuedUnits(GameState state, int ownerId)
    {
        var n = 0;
        foreach (var b in state.Buildings.Values)
            if (b.OwnerId == ownerId && b.Training is { } queue)
                foreach (var order in queue) n += order.Remaining;
        return n;
    }

    /// <summary>The player's units plus queued training: what counts towards <see cref="MilitaryDefinition.MaxUnitsPerPlayer"/>.</summary>
    public static int CountUnitsWithTraining(GameState state, int ownerId) => CountUnits(state, ownerId) + CountQueuedUnits(state, ownerId);

    /// <summary>The player's population meets the unit's unlock requirement (none = unlocked).</summary>
    public static bool IsUnlocked(GameSimulation sim, int playerId, UnitDefinition def) =>
        def.Unlock is not { } u || ConstructionRules.PlayerResidentsAtOrAbove(sim, playerId, u.TierId) >= u.MinResidents;

    /// <summary>Distance from a point to the edge of a building footprint (0 inside).</summary>
    public static double DistanceToFootprint(double x, double y, BuildingState b, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var dx = Math.Max(Math.Max(b.Origin.X - x, 0), x - (b.Origin.X + w));
        var dy = Math.Max(Math.Max(b.Origin.Y - y, 0), y - (b.Origin.Y + h));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Centre of a building footprint in tile units.</summary>
    public static (double X, double Y) FootprintCentre(BuildingState b, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return (b.Origin.X + w / 2.0, b.Origin.Y + h / 2.0);
    }

    /// <summary>Nearest passable tile next to a building for its owner's units (same island), or null.</summary>
    public static TilePos? GroundNextTo(GameSimulation sim, BuildingState b, BuildingDefinition def, int ownerId, int component = 0)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var (cx, cy) = FootprintCentre(b, def);
        var island = sim.Map.GetIslandIndex(b.Origin);
        if (island < 0) return null;
        return LandNavigation.For(sim).NearestPassable(cx, cy, (Math.Max(w, h) + 1) / 2 + 3, ownerId, island, component);
    }

    /// <summary>1..<see cref="MaxUnitsPerCommand"/> distinct own units standing on land.</summary>
    public static CommandResult CheckUnits(GameSimulation sim, int playerId, IReadOnlyList<int>? unitIds)
    {
        if (unitIds is null || unitIds.Count == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "no units");
        if (unitIds.Count > MaxUnitsPerCommand) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "too many units");
        if (unitIds.Distinct().Count() != unitIds.Count) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "duplicate unit ids");
        foreach (var id in unitIds)
        {
            if (!sim.State.Units.TryGetValue(id, out var u)) return CommandResult.Fail(CommandRejectReason.NotFound, $"unit {id}");
            if (u.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner, $"unit {id}");
            if (!u.IsOnLand) return CommandResult.Fail(CommandRejectReason.InvalidState, $"unit {id} is not on land");
        }
        return CommandResult.Ok;
    }

    // ---- orders ----

    /// <summary>Replaces (or appends to) the unit's orders. A unit without a running order starts the new one at once.</summary>
    public static void IssueOrder(GameSimulation sim, UnitState unit, UnitOrder order, bool append)
    {
        // Walking back to the post is no order of the player.
        if (append && unit.Orders.Count > 1 && unit.Orders[^1].Kind == UnitOrderKind.Return) unit.Orders.RemoveAt(unit.Orders.Count - 1);
        if (!append || unit.Orders.Count == 0 || unit.Orders[0].Kind == UnitOrderKind.Return)
        {
            ClearMovement(unit);
            unit.Orders.Add(order);
            RequestPath(sim, unit);
            return;
        }
        unit.Orders.Add(order);
    }

    /// <summary>Asks the movement system for a path to the current order's target; the unit waits until it is served.</summary>
    public static void RequestPath(GameSimulation sim, UnitState unit)
    {
        unit.PathRequested = true;
        unit.PathRequestTick = sim.State.Tick;
        unit.StuckTicks = 0;
        unit.BestDistance = 0;
    }

    /// <summary>Finishes the current order; a patrol leg goes back to the end of the queue. Starts the next order.</summary>
    public static void CompleteOrder(GameSimulation sim, UnitState unit)
    {
        if (unit.Orders.Count == 0) return;
        var done = unit.Orders[0];
        unit.Orders.RemoveAt(0);
        if (done.Kind == UnitOrderKind.Patrol && unit.Orders.Count > 0) unit.Orders.Add(done);
        if (done.Kind == UnitOrderKind.Return) unit.HasPost = false;
        unit.Waypoints.Clear();
        unit.WaypointIndex = 0;
        unit.PathRequested = false;
        unit.StuckTicks = 0;
        unit.BestDistance = 0;
        unit.Replans = 0;
        if (unit.Orders.Count > 0) RequestPath(sim, unit);
    }

    /// <summary>Drops all orders, the healing target, the ship to board and the post and stands still (attack targets are kept;
    /// see <see cref="Stop"/>).</summary>
    public static void ClearMovement(UnitState unit)
    {
        unit.HealTargetId = 0;
        unit.BoardShipId = 0;
        unit.HasPost = false;
        unit.Orders.Clear();
        unit.Waypoints.Clear();
        unit.WaypointIndex = 0;
        unit.PathRequested = false;
        unit.PathRequestTick = 0;
        unit.StuckTicks = 0;
        unit.BestDistance = 0;
        unit.Replans = 0;
    }

    /// <summary>Stop command: no orders, no attack target. The stance stays (DD-154).</summary>
    public static void Stop(UnitState unit)
    {
        ClearMovement(unit);
        LandCombatRules.ClearTarget(unit);
    }

    // ---- formation ----

    /// <summary>Formation slot offsets (lateral, depth) in tiles for <paramref name="count"/> units, row by row from the
    /// front row (largest depth) backwards, lateral ascending within a row; rows are centred on the target.
    /// <paramref name="width"/> = slots per row (0 = square block, or one line of up to <see cref="MaxLineWidth"/>).</summary>
    public static List<(double Lateral, double Depth)> FormationSlots(int count, UnitFormation formation, int width, double spacing)
    {
        var slots = new List<(double, double)>(count);
        if (count <= 0) return slots;
        var cols = width > 0 ? width
            : formation == UnitFormation.Line ? MaxLineWidth
            : (int)Math.Ceiling(Math.Sqrt(count));
        cols = Math.Clamp(cols, 1, count);
        var rows = (count + cols - 1) / cols;
        for (var r = 0; r < rows; r++)
        {
            var inRow = Math.Min(cols, count - r * cols);
            var depth = ((rows - 1) / 2.0 - r) * spacing;
            for (var c = 0; c < inRow; c++) slots.Add(((c - (inRow - 1) / 2.0) * spacing, depth));
        }
        return slots;
    }

    // ---- geometry ----

    public static double Distance(double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Path length still ahead: to the current waypoint, then along the remaining segments.</summary>
    public static double RemainingPathLength(UnitState unit)
    {
        if (unit.WaypointIndex < 1 || unit.WaypointIndex >= unit.Waypoints.Count) return 0;
        var wp = unit.Waypoints[unit.WaypointIndex];
        var len = Distance(unit.X, unit.Y, wp.X, wp.Y);
        for (var i = unit.WaypointIndex + 1; i < unit.Waypoints.Count; i++)
            len += Distance(unit.Waypoints[i - 1].X, unit.Waypoints[i - 1].Y, unit.Waypoints[i].X, unit.Waypoints[i].Y);
        return len;
    }

    /// <summary>Island index of the tile under the unit (-1 = water or outside).</summary>
    public static int IslandIndex(GameSimulation sim, UnitState unit)
    {
        var t = unit.Tile;
        return sim.Map.InBounds(t) ? sim.Map.GetIslandIndex(t) : -1;
    }

    public static void Notify(GameSimulation sim, UnitState unit, CommandRejectReason reason, string message) =>
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.Notification, unit.OwnerId) { EntityId = unit.Id, Reason = reason, Message = message });
}
