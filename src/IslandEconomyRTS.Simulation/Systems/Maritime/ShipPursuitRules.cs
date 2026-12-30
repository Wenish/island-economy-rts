using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-155: warships (<see cref="ShipDefinition.Sight"/> > 0) with cannons aboard go after hostile ships on their own while
/// idle, on patrol or on an attack move. The chase is a <see cref="ShipOrderKind.Pursue"/> order in front of the current orders, so
/// a patrol or queue goes on afterwards. An idle Defensive ship stays within <see cref="ShipDefinition.IdleChaseDistance"/> of its
/// post and sails back there when nothing is left to fight. Ships never head for buildings or land units on their own. Runs every
/// <see cref="ScanIntervalTicks"/> ticks (staggered by id), at once when a target is gone.</summary>
public static class ShipPursuitRules
{
    public const int ScanIntervalTicks = 5;
    /// <summary>A running chase goes on this many tiles beyond the sight or chase limit that a new target must be inside of,
    /// so a ship at the limit does not turn back and forth.</summary>
    public const double KeepMargin = 2;
    /// <summary>Tiles another ship must be nearer than an automatic target out of range to replace it.</summary>
    public const double SwitchAdvantage = 1.5;
    /// <summary>Own ships within this distance are helped against ships that hit them.</summary>
    public const double HelpRadius = 8;
    public const double AttackerMemorySeconds = 5;
    /// <summary>Share of the attack range at which a ship stops in front of its target.</summary>
    public const double ApproachShare = 0.85;
    /// <summary>A ship this near its post does not sail back.</summary>
    private const double PostTolerance = 1;

    /// <summary>The stance in effect. Without a choice of the player warships are Defensive and armed merchants stand their ground.</summary>
    public static UnitStance StanceOf(ShipState ship, ShipDefinition def) =>
        ship.Stance ?? (def.Sight > 0 ? UnitStance.Defensive : UnitStance.Hold);

    /// <summary>Merchants never chase, so they only know <see cref="UnitStance.Hold"/> and <see cref="UnitStance.Passive"/>.</summary>
    public static bool AllowsStance(ShipDefinition def, UnitStance stance) =>
        def.MaxCannons > 0 && (def.Sight > 0 || stance is UnitStance.Hold or UnitStance.Passive);

    /// <summary>Changes the stance; a chase or way back that no longer fits ends, orders of the player stay.</summary>
    public static void SetStance(GameSimulation sim, ShipState ship, UnitStance stance)
    {
        ship.Stance = stance;
        if (stance is UnitStance.Hold or UnitStance.Passive) DropAutomatic(sim, ship);
        else if (stance == UnitStance.Normal)
        {
            ship.HasPost = false;
            if (Lead(ship) == ShipOrderKind.ReturnToPost) ShipMovementSystem.CompleteOrder(sim, ship);
        }
    }

    internal static void Update(GameSimulation sim)
    {
        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.OwnerId <= 0 || ship.MountedCannons <= 0 && !ship.HasPost && Lead(ship) != ShipOrderKind.Pursue) continue;
            var lead = Lead(ship);
            if (lead is not (null or ShipOrderKind.Patrol or ShipOrderKind.AttackMove or ShipOrderKind.Pursue or ShipOrderKind.ReturnToPost)) continue;
            var def = sim.Content.FindShip(ship.DefId);
            if (def is null || def.Sight <= 0) continue;
            if (!MayPursue(ship, def))
            {
                DropAutomatic(sim, ship);
                continue;
            }

            var chasing = lead == ShipOrderKind.Pursue;
            var leashed = StanceOf(ship, def) == UnitStance.Defensive && IsIdle(ship);
            var due = (sim.State.Tick + ship.Id) % ScanIntervalTicks == 0;
            var target = chasing && sim.State.Ships.TryGetValue(ship.Orders[0].TargetId, out var current)
                && IsTarget(sim, ship, def, current, leashed, KeepMargin) ? current : null;
            var lost = target is null && (chasing || (lead is null && ship.HasPost));
            if (!due && !lost) continue;
            if (target is not null && Distance(ship, target) <= def.AttackRange) continue;

            var best = Find(sim, ship, def, leashed);
            if (target is not null)
            {
                if (best is not null && best != target && Distance(ship, best) + SwitchAdvantage <= Distance(ship, target)) Pursue(sim, ship, best, leashed);
            }
            else if (best is not null) Pursue(sim, ship, best, leashed);
            else if (lost) GiveUp(sim, ship, chasing, leashed);
        }
    }

    private static ShipOrderKind? Lead(ShipState ship) => ship.Orders.Count > 0 ? ship.Orders[0].Kind : null;

    /// <summary>No order of the player is left.</summary>
    private static bool IsIdle(ShipState ship)
    {
        foreach (var o in ship.Orders)
            if (!o.IsAutomatic) return false;
        return true;
    }

    /// <summary>Route ships, docked ships and ships with land units aboard or a boarding or landing under way never chase.</summary>
    private static bool MayPursue(ShipState ship, ShipDefinition def) =>
        ship.Health > 0 && ship.MountedCannons > 0 && ship.TradeRouteId == 0 && ship.DockedAtId == 0
        && ship.EmbarkedCount == 0 && ship.EmbarkPoint is null && ship.DisembarkPoint is null
        && StanceOf(ship, def) is UnitStance.Normal or UnitStance.Defensive;

    private static ShipState? Find(GameSimulation sim, ShipState ship, ShipDefinition def, bool leashed)
    {
        ShipState? best = null;
        var bestDist = double.MaxValue;
        foreach (var candidate in sim.State.Ships.Values)
        {
            if (candidate.OwnerId == ship.OwnerId) continue;
            var dist = Distance(ship, candidate); // distance first: far cheaper than the hostility rules
            if (dist >= bestDist || !IsTarget(sim, ship, def, candidate, leashed, 0) || !Reachable(sim, ship, candidate)) continue;
            (best, bestDist) = (candidate, dist); // ascending id: the first of equal distance wins
        }
        return best is not null && FleetRules.RepairQueued(sim, ship.Id) ? null : best;
    }

    private static bool IsTarget(GameSimulation sim, ShipState ship, ShipDefinition def, ShipState target, bool leashed, double margin)
    {
        if (target.Health <= 0) return false;
        var dist = Distance(ship, target);
        if (dist > def.Sight + HelpRadius + margin) return false;
        if (leashed && ship.HasPost)
        {
            var (dx, dy) = (target.X - ship.PostX, target.Y - ship.PostY);
            // The ship itself stays within the chase distance: it stops this far in front of the target.
            var limit = def.IdleChaseDistance + def.AttackRange * ApproachShare - KeepMargin + margin;
            if (dx * dx + dy * dy > limit * limit) return false;
        }
        return DiplomacyRules.CanAttackShip(sim, ship.OwnerId, target) && NavalCombatSystem.MayEngage(sim, ship, target)
            && (dist <= def.Sight + margin || HasHitUs(sim, ship, target));
    }

    /// <summary>The ship hit this ship or an own ship nearby within the last seconds.</summary>
    private static bool HasHitUs(GameSimulation sim, ShipState ship, ShipState attacker)
    {
        var since = sim.State.Tick - SimTime.SecondsToTicks(AttackerMemorySeconds);
        foreach (var own in sim.State.Ships.Values)
            if (own.OwnerId == ship.OwnerId && own.LastAttackedByShipId == attacker.Id && own.LastAttackedTick >= since
                && Distance(ship, own) <= HelpRadius) return true;
        return false;
    }

    private static bool Reachable(GameSimulation sim, ShipState ship, ShipState target)
    {
        var nav = WaterNavigation.For(sim);
        var from = WaterNavigation.TileAt(ship.X, ship.Y);
        return nav.IsReachable(nav.NearestNavigable(from, 3) ?? from, WaterNavigation.TileAt(target.X, target.Y));
    }

    private static void Pursue(GameSimulation sim, ShipState ship, ShipState target, bool leashed)
    {
        if (Lead(ship) is ShipOrderKind.Pursue or ShipOrderKind.ReturnToPost) ship.Orders.RemoveAt(0);
        if (!leashed) ship.HasPost = false;
        else if (!ship.HasPost) (ship.HasPost, ship.PostX, ship.PostY) = (true, ship.X, ship.Y);
        Insert(sim, ship, new ShipOrder { Kind = ShipOrderKind.Pursue, TargetId = target.Id, TargetX = target.X, TargetY = target.Y });
    }

    private static void GiveUp(GameSimulation sim, ShipState ship, bool chasing, bool leashed)
    {
        if (chasing) ShipMovementSystem.CompleteOrder(sim, ship);
        if (leashed && ship.HasPost && Math.Abs(ship.X - ship.PostX) + Math.Abs(ship.Y - ship.PostY) > PostTolerance)
            Insert(sim, ship, new ShipOrder { Kind = ShipOrderKind.ReturnToPost, TargetX = ship.PostX, TargetY = ship.PostY });
        else ship.HasPost = false;
    }

    /// <summary>Unlike <see cref="MaritimeRules.IssueOrder"/> this keeps the orders of the player and does not suspend a route.</summary>
    private static void Insert(GameSimulation sim, ShipState ship, ShipOrder order)
    {
        ship.Orders.Insert(0, order);
        ship.Activity = ShipActivity.Moving;
        MaritimeRules.ResetPath(sim, ship);
    }

    private static void DropAutomatic(GameSimulation sim, ShipState ship)
    {
        if (ship.Orders.Count > 0 && ship.Orders[0].IsAutomatic) ShipMovementSystem.CompleteOrder(sim, ship);
        ship.HasPost = false;
    }

    private static double Distance(ShipState a, ShipState b) => UnitRules.Distance(a.X, a.Y, b.X, b.Y);
}
