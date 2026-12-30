using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-074 land unit movement (pipeline step 7c, after ships). Per tick, in this order:
/// <list type="number">
/// <item>After a grid layout change, units standing on a blocked tile move to the nearest passable tile (rule 26).</item>
/// <item>Path requests are served oldest first (then by id) within <see cref="UnitRules.PathRequestsPerTick"/> and
/// <see cref="UnitRules.PathExpansionsPerTick"/>; waiting units stand still. No path: the unit stops (single-unit
/// commands notify the owner).</item>
/// <item>Each unit (ascending id) turns towards its next waypoint at the unit turn rate (waits while facing more than
/// 90° away, half speed beyond 45°) and walks at its speed (capped by the group speed of its order) times the tile
/// speed factor. A step onto a blocked tile is refused and the path planned again. When the layout changed, the
/// remaining path is checked with the unit radius and planned again if blocked.</item>
/// <item>Separation: overlapping units (centre distance below the sum of radii) on the same island are pushed apart in
/// ascending id order, at most <see cref="UnitRules.MaxSeparationPushPerTick"/> each, never onto blocked tiles. Fighting
/// units are not pushed by others (DD-154).</item>
/// <item>Progress: a unit that does not shorten its remaining path for <see cref="UnitRules.ArriveWhenBlockedSeconds"/>
/// near its final waypoint has arrived; elsewhere it plans again after <see cref="UnitRules.ReplanAfterSeconds"/>
/// (at most <see cref="UnitRules.MaxReplans"/> times, then it stops).</item>
/// </list></summary>
public sealed class UnitMovementSystem : ISimulationSystem
{
    private readonly List<UnitState> _requests = [];
    private readonly List<UnitState> _land = [];
    private readonly Dictionary<int, List<UnitState>> _buckets = new();
    private readonly Stack<List<UnitState>> _freeLists = new();
    private int _layoutVersion = int.MinValue;

    public string Name => "Units";

    public void Update(GameSimulation sim)
    {
        if (sim.State.Units.Count == 0) return;
        var nav = LandNavigation.For(sim);
        if (_layoutVersion != sim.Grid.LayoutVersion)
        {
            _layoutVersion = sim.Grid.LayoutVersion;
            EvictFromBlockedTiles(sim, nav);
        }
        ServePathRequests(sim, nav);
        foreach (var unit in sim.State.Units.Values)
        {
            unit.Speed = 0;
            if (unit.IsOnLand && unit.Orders.Count > 0 && !unit.Engaged) Step(sim, nav, unit);
        }
        Separate(sim, nav);
        foreach (var unit in sim.State.Units.Values)
            if (unit.IsOnLand && unit.Orders.Count > 0 && !unit.Engaged && !unit.PathRequested && unit.Waypoints.Count > 0) CheckProgress(sim, unit);
    }

    private static void EvictFromBlockedTiles(GameSimulation sim, LandNavigation nav)
    {
        foreach (var unit in sim.State.Units.Values)
        {
            if (!unit.IsOnLand || nav.IsPassable(unit.Tile, unit.OwnerId)) continue;
            var island = UnitRules.IslandIndex(sim, unit);
            if (island < 0) continue;
            if (nav.NearestPassable(unit.X, unit.Y, LandNavigation.TargetSnapRadius, unit.OwnerId, island) is not { } free) continue;
            unit.X = free.X + 0.5;
            unit.Y = free.Y + 0.5;
            if (unit.Orders.Count > 0) UnitRules.RequestPath(sim, unit);
        }
    }

    private void ServePathRequests(GameSimulation sim, LandNavigation nav)
    {
        _requests.Clear();
        foreach (var u in sim.State.Units.Values)
            if (u.PathRequested && u.Orders.Count > 0 && u.IsOnLand) _requests.Add(u);
            else u.PathRequested = false;
        if (_requests.Count == 0) return;
        _requests.Sort(static (a, b) => a.PathRequestTick != b.PathRequestTick ? a.PathRequestTick.CompareTo(b.PathRequestTick) : a.Id.CompareTo(b.Id));
        var startExpansions = nav.Stats.ExpansionsTotal;
        var served = 0;
        foreach (var unit in _requests)
        {
            if (served >= UnitRules.PathRequestsPerTick) break;
            if (served > 0 && nav.Stats.ExpansionsTotal - startExpansions >= UnitRules.PathExpansionsPerTick) break;
            served++;
            unit.PathRequested = false;
            var order = unit.Orders[0];
            var def = UnitRules.Def(sim, unit);
            var path = nav.FindPath(unit.X, unit.Y, order.TargetX, order.TargetY, unit.OwnerId, def.Radius);
            if (path is null && order.Kind == UnitOrderKind.Chase)
            {
                if (order.NotifyUnreachable) UnitRules.Notify(sim, unit, CommandRejectReason.Unreachable, "attack target unreachable");
                LandCombatRules.IgnoreTarget(sim, unit);
                LandCombatRules.DropTarget(sim, unit);
                continue;
            }
            if (path is null)
            {
                if (order.NotifyUnreachable) UnitRules.Notify(sim, unit, CommandRejectReason.Unreachable, "unit target unreachable");
                UnitRules.ClearMovement(unit);
                continue;
            }
            if (path.Count == 0)
            {
                UnitRules.CompleteOrder(sim, unit);
                continue;
            }
            unit.Waypoints.Clear();
            unit.Waypoints.Add(new LandPoint(unit.X, unit.Y));
            foreach (var (x, y) in path) unit.Waypoints.Add(new LandPoint(x, y));
            unit.WaypointIndex = 1;
            unit.CheckedLayoutVersion = sim.Grid.LayoutVersion;
            unit.StuckTicks = 0;
            unit.BestDistance = 0;
        }
    }

    private static void Step(GameSimulation sim, LandNavigation nav, UnitState unit)
    {
        const double dt = SimConstants.FixedDeltaSeconds;
        if (unit.PathRequested) return;
        if (unit.WaypointIndex < 1 || unit.WaypointIndex >= unit.Waypoints.Count)
        {
            UnitRules.RequestPath(sim, unit);
            return;
        }
        var def = UnitRules.Def(sim, unit);
        if (unit.CheckedLayoutVersion != sim.Grid.LayoutVersion)
        {
            unit.CheckedLayoutVersion = sim.Grid.LayoutVersion;
            if (!PathClear(nav, unit, def.Radius))
            {
                UnitRules.RequestPath(sim, unit);
                return;
            }
        }

        var wp = unit.Waypoints[unit.WaypointIndex];
        var dx = wp.X - unit.X;
        var dy = wp.Y - unit.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        var isFinal = unit.WaypointIndex == unit.Waypoints.Count - 1;
        if (isFinal && dist <= UnitRules.ArrivalRadius)
        {
            UnitRules.CompleteOrder(sim, unit);
            return;
        }
        var alignment = 1.0;
        if (dist > 1e-9)
        {
            var desired = MarketCartRules.HeadingDegrees(unit.X, unit.Y, wp.X, wp.Y);
            var diff = MarketCartRules.DeltaDegrees(unit.Rotation, desired);
            var maxTurn = UnitRules.Military(sim).TurnRateDegreesPerSecond * dt;
            unit.Rotation = MarketCartRules.NormalizeDegrees(unit.Rotation + Math.Clamp(diff, -maxTurn, maxTurn));
            var left = Math.Abs(MarketCartRules.DeltaDegrees(unit.Rotation, desired));
            alignment = left > 90 ? 0 : left > 45 ? 0.5 : 1.0;
        }

        var order = unit.Orders[0];
        var speed = order.MaxSpeed > 0 ? Math.Min(def.Speed, order.MaxSpeed) : def.Speed;
        var step = speed * nav.StepCostFactor(unit.X, unit.Y) * alignment * dt;
        if (step <= 0) return;
        double nx, ny;
        if (step >= dist) (nx, ny) = (wp.X, wp.Y);
        else (nx, ny) = (unit.X + dx / dist * step, unit.Y + dy / dist * step);
        if (!nav.IsPassable(LandNavigation.TileAt(nx, ny), unit.OwnerId))
        {
            UnitRules.RequestPath(sim, unit);
            return;
        }
        unit.X = nx;
        unit.Y = ny;
        unit.Speed = step / dt;
        if (step < dist) return;
        unit.WaypointIndex++;
        if (!isFinal) return;
        UnitRules.CompleteOrder(sim, unit);
        if (unit.Orders.Count == 0) unit.Speed = 0;
    }

    /// <summary>The way from the position along the remaining waypoints is free for the unit's radius.</summary>
    private static bool PathClear(LandNavigation nav, UnitState unit, double radius)
    {
        var (px, py) = (unit.X, unit.Y);
        for (var i = unit.WaypointIndex; i < unit.Waypoints.Count; i++)
        {
            var b = unit.Waypoints[i];
            if (!nav.LineOfSight(px, py, b.X, b.Y, unit.OwnerId, radius)) return false;
            (px, py) = (b.X, b.Y);
        }
        return true;
    }

    private static void CheckProgress(GameSimulation sim, UnitState unit)
    {
        var remaining = UnitRules.RemainingPathLength(unit);
        if (unit.BestDistance <= 0 || remaining < unit.BestDistance - UnitRules.ProgressEpsilon)
        {
            unit.BestDistance = remaining;
            unit.StuckTicks = 0;
            return;
        }
        unit.StuckTicks++;
        var end = unit.Waypoints[^1];
        var seconds = unit.StuckTicks * SimConstants.FixedDeltaSeconds;
        if (seconds >= UnitRules.ArriveWhenBlockedSeconds && UnitRules.Distance(unit.X, unit.Y, end.X, end.Y) <= UnitRules.BlockedArrivalDistance)
        {
            UnitRules.CompleteOrder(sim, unit);
            return;
        }
        if (seconds < UnitRules.ReplanAfterSeconds) return;
        if (unit.Replans >= UnitRules.MaxReplans)
        {
            UnitRules.CompleteOrder(sim, unit);
            return;
        }
        unit.Replans++;
        UnitRules.RequestPath(sim, unit);
    }

    // ---- separation ----

    private void Separate(GameSimulation sim, LandNavigation nav)
    {
        var map = sim.Map;
        foreach (var list in _buckets.Values)
        {
            list.Clear();
            _freeLists.Push(list);
        }
        _buckets.Clear();
        _land.Clear();
        foreach (var u in sim.State.Units.Values)
        {
            if (!u.IsOnLand) continue;
            var t = u.Tile;
            if (!map.InBounds(t)) continue;
            _land.Add(u);
            var key = map.Index(t);
            if (!_buckets.TryGetValue(key, out var bucket))
            {
                bucket = _freeLists.Count > 0 ? _freeLists.Pop() : [];
                _buckets[key] = bucket;
            }
            bucket.Add(u);
        }
        if (_land.Count < 2) return;

        foreach (var a in _land)
        {
            var ra = sim.Content.GetUnit(a.DefId).Radius;
            var ta = LandNavigation.TileAt(a.X, a.Y);
            for (var oy = -1; oy <= 1; oy++)
            for (var ox = -1; ox <= 1; ox++)
            {
                var nx = ta.X + ox;
                var ny = ta.Y + oy;
                if (!map.InBounds(nx, ny) || !_buckets.TryGetValue(ny * map.Width + nx, out var bucket)) continue;
                foreach (var b in bucket)
                {
                    if (b.Id <= a.Id) continue;
                    var rb = sim.Content.GetUnit(b.DefId).Radius;
                    var dx = b.X - a.X;
                    var dy = b.Y - a.Y;
                    var d2 = dx * dx + dy * dy;
                    var min = ra + rb;
                    if (d2 >= min * min) continue;
                    var d = Math.Sqrt(d2);
                    double ux, uy;
                    if (d < 1e-6)
                    {
                        var angle = (a.Id * 7919L + b.Id * 104729L) % 360 * Math.PI / 180.0;
                        (ux, uy) = (Math.Cos(angle), Math.Sin(angle));
                    }
                    else (ux, uy) = (dx / d, dy / d);
                    // DD-154: whoever fights keeps his place, the other one gives way alone.
                    var alone = a.Engaged != b.Engaged;
                    var push = Math.Min(UnitRules.MaxSeparationPushPerTick, alone ? min - d : (min - d) / 2);
                    if (!alone || !a.Engaged) TryShift(sim, nav, a, -ux * push, -uy * push);
                    if (!alone || !b.Engaged) TryShift(sim, nav, b, ux * push, uy * push);
                }
            }
        }
    }

    private static void TryShift(GameSimulation sim, LandNavigation nav, UnitState unit, double dx, double dy)
    {
        var from = unit.Tile;
        var to = LandNavigation.TileAt(unit.X + dx, unit.Y + dy);
        if (to != from && (!nav.IsPassable(to, unit.OwnerId) || sim.Map.GetIslandIndex(to) != sim.Map.GetIslandIndex(from))) return;
        unit.X += dx;
        unit.Y += dy;
    }
}
