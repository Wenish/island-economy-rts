using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>Pipeline step 7 (ships/navigation). Serves path requests within the per-tick budget
/// (<see cref="WaterNavigation.RequestsPerTick"/> and <see cref="WaterNavigation.RequestDistancePerTick"/>, oldest
/// request first, then ship id) and moves ships:
/// continuous position in tile units, heading turns at most turnRate·dt, speed changes by acceleration,
/// braking towards the final target. Ships react in the tick a command arrives: while the path is pending
/// they already steer towards the target. Ships never collide with each other (no permanent blocking);
/// a step into land is refused (speed 0) so the ship turns in place towards its waypoint.
/// Arrival: Move orders complete within <see cref="MaritimeRules.MoveArrivalRadius"/>; dock orders stop near
/// the dock tile and switch to <see cref="ShipActivity.Docking"/> (the harbour system docks or queues them).</summary>
public sealed class ShipMovementSystem : ISimulationSystem
{
    private const double WaypointRadius = 0.9;
    private const double MinApproachSpeed = 0.4;
    private const double SlideSpeed = 1.0;
    /// <summary>Ticks between two new paths of a ship that is stuck.</summary>
    private const int StuckRetryTicks = SimConstants.TicksPerSecond;
    private readonly List<ShipState> _requests = [];

    public string Name => "Ships";

    public void Update(GameSimulation sim)
    {
        var nav = WaterNavigation.For(sim);
        ServePathRequests(sim, nav);
        foreach (var ship in sim.State.Ships.Values)
        {
            var def = sim.Content.FindShip(ship.DefId);
            if (def is null) continue;
            Step(sim, nav, ship, def);
        }
    }

    private void ServePathRequests(GameSimulation sim, WaterNavigation nav)
    {
        _requests.Clear();
        foreach (var s in sim.State.Ships.Values)
            if (s.PathRequested && s.Orders.Count > 0) _requests.Add(s);
            else s.PathRequested = false;
        _requests.Sort(static (a, b) => a.PathRequestTick != b.PathRequestTick ? a.PathRequestTick.CompareTo(b.PathRequestTick) : a.Id.CompareTo(b.Id));
        var served = 0;
        var spent = 0;
        foreach (var ship in _requests)
        {
            if (served >= WaterNavigation.RequestsPerTick) break;
            var order = ship.Orders[0];
            var goal = WaterNavigation.TileAt(order.TargetX, order.TargetY);
            var cost = WaterNavigation.RequestCost(WaterNavigation.TileAt(ship.X, ship.Y), goal);
            if (served > 0 && spent + cost > WaterNavigation.RequestDistancePerTick) break;
            spent += cost;
            served++;
            ship.PathRequested = false;
            var goalComponent = nav.ComponentOf(goal);
            var start = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3, goalComponent);
            var path = start is null || goalComponent == 0 ? [] : nav.FindPath(start.Value, goal);
            if (path.Count == 0)
            {
                ship.PathUnreachable = true;
                if (!order.IsAutomatic) sim.Emit(new SimEvent(sim.State.Tick, SimEventType.Notification, ship.OwnerId)
                {
                    EntityId = ship.Id, Reason = CommandRejectReason.Unreachable, Message = "ship target unreachable",
                });
                CompleteOrder(sim, ship);
                continue;
            }
            ship.Path.Clear();
            ship.Path.AddRange(path);
            ship.PathIndex = Math.Min(1, path.Count - 1);
        }
        nav.Stats.RequestsLastTick = served;
        nav.Stats.RequestsTotal += served;
        nav.Stats.PendingRequests = _requests.Count - served;
    }

    internal static void Step(GameSimulation sim, WaterNavigation nav, ShipState ship, ShipDefinition def)
    {
        const double dt = SimConstants.FixedDeltaSeconds;
        if (ship.Orders.Count == 0 || ship.Activity is ShipActivity.Docking or ShipActivity.WaitingForDock)
        {
            // Brake and drift; no steering.
            ship.Speed = Math.Max(0, ship.Speed - def.Acceleration * 2 * dt);
            if (ship.Orders.Count == 0 && ship.Activity == ShipActivity.Moving) ship.Activity = ShipActivity.Idle;
            Advance(nav, ship, dt);
            return;
        }

        var order = ship.Orders[0];
        if (order.Kind is ShipOrderKind.AttackShip or ShipOrderKind.Pursue)
        {
            if (!sim.State.Ships.TryGetValue(order.TargetId, out var target) || target.Health <= 0
                || !DiplomacyRules.CanAttackShip(sim, ship.OwnerId, target))
            {
                if (order.Kind == ShipOrderKind.AttackShip) ship.AttackTargetShipId = 0;
                CompleteOrder(sim, ship);
                return;
            }
            if (order.Kind == ShipOrderKind.AttackShip) ship.AttackTargetShipId = target.Id;
            var distToTarget = Dist(ship.X, ship.Y, target.X, target.Y);
            if (distToTarget <= def.AttackRange * ShipPursuitRules.ApproachShare)
            {
                ship.Speed = Math.Max(0, ship.Speed - def.Acceleration * 2 * dt);
                Advance(nav, ship, dt);
                return;
            }
            var moved = Dist(order.TargetX, order.TargetY, target.X, target.Y);
            if (moved > 2.0)
            {
                order.TargetX = target.X;
                order.TargetY = target.Y;
                MaritimeRules.ResetPath(sim, ship);
            }
        }
        else if (order.Kind == ShipOrderKind.AttackBuilding)
        {
            if (!sim.State.Buildings.TryGetValue(order.TargetId, out var target)
                || !BuildingCombatRules.IsAttackable(sim, target, out var targetDef)
                || !NavalCombatSystem.AreHostile(sim, ship.OwnerId, target.OwnerId))
            {
                if (ship.AttackTargetBuildingId == order.TargetId) ship.AttackTargetBuildingId = 0;
                CompleteOrder(sim, ship);
                return;
            }
            ship.AttackTargetBuildingId = target.Id;
            if (FleetRules.DistanceToFootprint(ship, target, targetDef) <= def.AttackRange * 0.85)
            {
                ship.Speed = Math.Max(0, ship.Speed - def.Acceleration * 2 * dt);
                Advance(nav, ship, dt);
                return;
            }
        }
        if (order.IsDock && ship.DockedAtId == order.TargetId)
        {
            // Already docked there.
            CompleteOrder(sim, ship);
            return;
        }
        if (ship.DockedAtId != 0) MaritimeRules.Undock(ship);
        ship.Activity = ShipActivity.Moving;

        var isFinal = ship.PathRequested || ship.Path.Count == 0 || ship.PathIndex >= ship.Path.Count - 1;
        double tx, ty;
        while (true)
        {
            if (isFinal) { tx = order.TargetX; ty = order.TargetY; break; }
            var wp = ship.Path[ship.PathIndex];
            tx = wp.X + 0.5;
            ty = wp.Y + 0.5;
            if (Dist(ship.X, ship.Y, tx, ty) > WaypointRadius) break;
            ship.PathIndex++;
            isFinal = ship.PathIndex >= ship.Path.Count - 1;
        }

        var dist = Dist(ship.X, ship.Y, tx, ty);
        var arrival = order.IsDock ? MaritimeRules.DockArrivalRadius : MaritimeRules.MoveArrivalRadius;
        if (isFinal && !ship.PathRequested && dist <= arrival)
        {
            ship.Speed = 0;
            if (order.IsDock)
            {
                ship.Activity = ShipActivity.Docking;
            }
            else
            {
                CompleteOrder(sim, ship);
            }
            return;
        }

        // Turn.
        var desired = Math.Atan2(ty - ship.Y, tx - ship.X);
        var diff = WrapAngle(desired - ship.Rotation);
        var maxTurn = def.TurnRateDegreesPerSecond * Math.PI / 180.0 * dt;
        ship.Rotation = WrapAngle(ship.Rotation + Math.Clamp(diff, -maxTurn, maxTurn));
        var absDiff = Math.Abs(WrapAngle(desired - ship.Rotation));

        // Speed.
        var desiredSpeed = FleetRules.MaxSpeed(sim, ship, def) * (absDiff > Math.PI / 3 ? 0.2 : absDiff > Math.PI / 8 ? 0.6 : 1.0);
        if (isFinal)
            desiredSpeed = Math.Min(desiredSpeed, Math.Max(MinApproachSpeed, Math.Sqrt(2 * def.Acceleration * Math.Max(0, dist - arrival * 0.5))));
        ship.Speed = ship.Speed < desiredSpeed
            ? Math.Min(desiredSpeed, ship.Speed + def.Acceleration * dt)
            : Math.Max(desiredSpeed, ship.Speed - def.Acceleration * 2 * dt);
        var (x, y) = (ship.X, ship.Y);
        Advance(nav, ship, dt);
        // Slid off its path in front of a rock and heading straight at it: turning does not help, only a new path does.
        if (!ship.PathRequested && absDiff < Math.PI / 8 && Dist(x, y, ship.X, ship.Y) < MinApproachSpeed * dt / 10
            && sim.State.Tick - ship.PathRequestTick >= StuckRetryTicks) MaritimeRules.ResetPath(sim, ship);
    }

    /// <summary>Moves along the heading. A step into a non-navigable tile slides along the coast (only the X or
    /// only the Y component, at reduced speed); if both are blocked the step is refused (speed 0) and the ship turns
    /// in place, so it never gets stuck on a corner.</summary>
    private static void Advance(WaterNavigation nav, ShipState ship, double dt)
    {
        if (ship.Speed <= 0) return;
        var mx = Math.Cos(ship.Rotation) * ship.Speed * dt;
        var my = Math.Sin(ship.Rotation) * ship.Speed * dt;
        if (!nav.IsNavigable(WaterNavigation.TileAt(ship.X, ship.Y)) || Free(nav, ship, ship.X + mx, ship.Y + my))
        {
            ship.X += mx;
            ship.Y += my;
            return;
        }
        var slideX = Math.Abs(mx) >= Math.Abs(my);
        for (var attempt = 0; attempt < 2; attempt++, slideX = !slideX)
        {
            var nx = slideX ? ship.X + mx : ship.X;
            var ny = slideX ? ship.Y : ship.Y + my;
            if ((slideX ? mx : my) == 0 || !Free(nav, ship, nx, ny)) continue;
            ship.X = nx;
            ship.Y = ny;
            ship.Speed = Math.Min(ship.Speed, SlideSpeed);
            return;
        }
        ship.Speed = 0;
    }

    private static bool Free(WaterNavigation nav, ShipState ship, double x, double y)
    {
        var next = WaterNavigation.TileAt(x, y);
        return next == WaterNavigation.TileAt(ship.X, ship.Y) || nav.IsNavigable(next);
    }

    /// <summary>Removes Orders[0] (or rotates it to the back for Patrol); starts the next order or goes idle.</summary>
    internal static void CompleteOrder(GameSimulation sim, ShipState ship)
    {
        if (ship.Orders.Count > 0)
        {
            var finished = ship.Orders[0];
            ship.Orders.RemoveAt(0);
            if (finished.Kind == ShipOrderKind.Patrol && ship.Orders.Count > 0)
                ship.Orders.Add(finished);
            if (finished.Kind == ShipOrderKind.ReturnToPost) ship.HasPost = false;
        }
        ship.Path.Clear();
        ship.PathIndex = 0;
        if (ship.Orders.Count > 0)
        {
            ship.Activity = ShipActivity.Moving;
            MaritimeRules.ResetPath(sim, ship);
        }
        else
        {
            ship.PathRequested = false;
            ship.Activity = ship.DockedAtId != 0 ? ShipActivity.Docked : ShipActivity.Idle;
        }
    }

    private static double Dist(double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double WrapAngle(double a)
    {
        while (a > Math.PI) a -= 2 * Math.PI;
        while (a < -Math.PI) a += 2 * Math.PI;
        return a;
    }
}
