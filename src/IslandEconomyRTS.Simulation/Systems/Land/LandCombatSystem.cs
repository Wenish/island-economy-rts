using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-071 land combat rules shared by the land combat system and the naval combat system (towers and ships
/// firing at units).
/// <list type="bullet">
/// <item>Damage = base damage × multiplier of the target (rounded half away from zero, at least 1). No chance, no armour.</item>
/// <item>Reach is measured from the attacker's centre to the target's edge (unit: centre minus radius; building:
/// nearest footprint point; ship: centre minus <see cref="ShipHalfSize"/>). Melee units add their own radius.</item>
/// <item>Only units on land (not embarked, not healing) with health are targets.</item>
/// </list></summary>
public static class LandCombatRules
{
    /// <summary>A chase plans again when its target moved further than this from the chase point.</summary>
    public const double ChaseRepathDistance = 1.5;
    /// <summary>An automatic target is dropped beyond sight plus this margin.</summary>
    public const double AutoTargetDropMargin = 2.0;
    /// <summary>Units without a target look for one every this many ticks (staggered by id).</summary>
    public const int ScanIntervalTicks = 5;
    public const double ShipHalfSize = 0.5;
    /// <summary>"Who attacks me" counts for automatic target selection this long after the last hit.</summary>
    public const double AttackerMemorySeconds = 5.0;
    /// <summary>DD-077: search radius (tiles) around a ship for the shore point of an explicit ship attack.</summary>
    public const int ShipShoreSearchRadius = 24;

    public static int Damage(int baseDamage, double multiplier) =>
        Math.Max(1, (int)Math.Round(baseDamage * multiplier, MidpointRounding.AwayFromZero));

    public static bool IsTargetable(UnitState u) => u.IsOnLand && u.Health > 0;

    public static void ClearTarget(UnitState unit)
    {
        unit.AttackTargetUnitId = 0;
        unit.AttackTargetBuildingId = 0;
        unit.AttackTargetShipId = 0;
        unit.AttackTargetAuto = false;
    }

    public static bool HasTarget(UnitState unit) =>
        unit.AttackTargetUnitId != 0 || unit.AttackTargetBuildingId != 0 || unit.AttackTargetShipId != 0;

    /// <summary>Drops the attack target and ends a running chase (the next order resumes; an idle unit's chase walks
    /// back to where the unit stood).</summary>
    public static void DropTarget(GameSimulation sim, UnitState unit)
    {
        ClearTarget(unit);
        if (unit.Orders.Count == 0 || unit.Orders[0].Kind != UnitOrderKind.Chase) return;
        var chase = unit.Orders[0];
        UnitRules.CompleteOrder(sim, unit);
        if (chase.Leash && unit.Orders.Count == 0 && UnitRules.Distance(unit.X, unit.Y, chase.ReturnX, chase.ReturnY) > UnitRules.ArrivalRadius)
            UnitRules.IssueOrder(sim, unit, new UnitOrder { Kind = UnitOrderKind.Move, TargetX = chase.ReturnX, TargetY = chase.ReturnY }, append: false);
    }

    /// <summary>Centre-to-edge distance from the attacker to a unit, minus the attacker's radius for melee units.</summary>
    public static double ReachDistance(UnitDefinition attacker, double x, double y, UnitState target, UnitDefinition targetDef) =>
        UnitRules.Distance(x, y, target.X, target.Y) - targetDef.Radius - MeleeBonus(attacker);

    public static double ReachDistance(UnitDefinition attacker, double x, double y, BuildingState b, BuildingDefinition def) =>
        UnitRules.DistanceToFootprint(x, y, b, def) - MeleeBonus(attacker);

    public static double ReachDistance(UnitDefinition attacker, double x, double y, ShipState ship) =>
        UnitRules.Distance(x, y, ship.X, ship.Y) - ShipHalfSize - MeleeBonus(attacker);

    private static double MeleeBonus(UnitDefinition def) => def.Role == UnitRole.Melee ? def.Radius : 0;

    /// <summary>DD-077: centre of the passable tile of the unit's land area nearest to the ship (within
    /// <see cref="ShipShoreSearchRadius"/>): in range of the ship when any tile is, otherwise the closest stretch of
    /// coast. Null when the ship is too far from the unit's island.</summary>
    public static (double X, double Y)? ShorePoint(GameSimulation sim, UnitState unit, ShipState ship)
    {
        var tile = unit.Tile;
        if (!sim.Map.InBounds(tile)) return null;
        var island = sim.Map.GetIslandIndex(tile);
        if (island < 0) return null;
        var nav = LandNavigation.For(sim);
        return nav.NearestPassable(ship.X, ship.Y, ShipShoreSearchRadius, unit.OwnerId, island, nav.IslandComponentOf(tile)) is { } t
            ? (t.X + 0.5, t.Y + 0.5)
            : null;
    }

    /// <summary>Nearest point of the footprint to (x, y).</summary>
    public static (double X, double Y) NearestFootprintPoint(double x, double y, BuildingState b, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return (Math.Clamp(x, b.Origin.X, b.Origin.X + w), Math.Clamp(y, b.Origin.Y, b.Origin.Y + h));
    }

    /// <summary>One hit on a unit. Returns true when it has no health left (the caller removes it once all shots of
    /// the tick are resolved).</summary>
    public static bool DamageUnit(GameSimulation sim, UnitState target, int damage, int attackerOwnerId, int attackerId)
    {
        target.Health = Math.Max(0, target.Health - damage);
        target.LastAttackedByOwnerId = attackerOwnerId;
        target.LastAttackedTick = sim.State.Tick;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.UnitAttacked, attackerOwnerId)
        {
            EntityId = attackerId,
            Value = target.Id,
            Message = damage.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        return target.Health <= 0;
    }

    /// <summary>Removes a dead unit and drops every unit's target on it.</summary>
    public static void KillUnit(GameSimulation sim, UnitState unit, int killerId)
    {
        if (!sim.State.Units.Remove(unit.Id)) return;
        foreach (var other in sim.State.Units.Values)
            if (other.AttackTargetUnitId == unit.Id) DropTarget(sim, other);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.UnitKilled, unit.OwnerId)
        {
            EntityId = unit.Id,
            Value = killerId,
            Message = unit.DefId,
        });
    }

    /// <summary>Resolves the dead units of a tick in the order they fell.</summary>
    public static void KillAll(GameSimulation sim, List<(UnitState Unit, int KillerId)>? dead)
    {
        if (dead is null) return;
        foreach (var (unit, killerId) in dead) KillUnit(sim, unit, killerId);
    }
}

/// <summary>DD-071 land combat (pipeline: after naval combat, before unit movement, so <see cref="UnitState.Engaged"/>
/// is fresh when units move). Per tick, units in ascending id order:
/// <list type="number">
/// <item>The current target is checked: it must exist, have health, be hostile (<see cref="DiplomacyRules.AreHostile"/>)
/// and be a valid kind (land unit on land, attackable building, ship for units that can attack ships). Automatic
/// targets are dropped beyond sight + <see cref="LandCombatRules.AutoTargetDropMargin"/> (ships and Hold: out of reach),
/// an idle unit's chase beyond <see cref="MilitaryDefinition.IdleChaseDistance"/> from where it stood.</item>
/// <item>Without a target, idle units, attack-moving and patrolling units look within sight, holding units within reach
/// (every <see cref="LandCombatRules.ScanIntervalTicks"/> ticks). Moving units (moveUnits, walking to heal) ignore
/// enemies. Choice: units of whoever hit this unit lately, other units, ships in reach, buildings; cannoneers take
/// buildings in reach first; then nearest, then lower id.</item>
/// <item>Target in reach: the unit stands (<see cref="UnitState.Engaged"/>), faces it and fires when its cooldown is
/// over. Out of reach: holding units wait, others chase it (a <see cref="UnitOrderKind.Chase"/> order in front,
/// planned again when the target moved more than <see cref="LandCombatRules.ChaseRepathDistance"/>). Automatic ship
/// targets out of reach are dropped; an explicit ship target (DD-077 <c>attackShipUnits</c>) is kept and the unit
/// walks to the shore point nearest to the ship (<see cref="ChaseShip"/>).</item>
/// <item>Dead units, destroyed buildings and sunk ships are resolved after all shots.</item>
/// </list></summary>
public sealed class LandCombatSystem : ISimulationSystem
{
    private enum Mode { Idle, Auto, Passive, Hold }

    private const double CellSize = 8.0;

    private readonly Dictionary<long, List<UnitState>> _cells = new();
    private readonly Stack<List<UnitState>> _freeLists = new();
    private readonly List<(BuildingState Building, BuildingDefinition Def)> _buildings = [];
    private readonly HashSet<string> _defenseIds = [];
    private ContentDatabase? _defenseContent;

    public string Name => "LandCombat";

    public void Update(GameSimulation sim)
    {
        if (sim.State.Units.Count == 0) return;
        BuildCells(sim);
        CollectBuildings(sim);
        List<(UnitState, int)>? dead = null;
        List<(BuildingState Target, int AttackerId)>? destroyed = null;
        List<(ShipState Target, int AttackerId, int AttackerOwnerId)>? sunk = null;

        foreach (var unit in sim.State.Units.Values)
        {
            unit.Engaged = false;
            if (unit.AttackCooldownTicks > 0) unit.AttackCooldownTicks--;
            if (!LandCombatRules.IsTargetable(unit)) continue;
            if (unit.HealTargetId != 0)
            {
                if (LandCombatRules.HasTarget(unit)) LandCombatRules.ClearTarget(unit);
                continue;
            }
            var def = UnitRules.Def(sim, unit);
            var mode = ModeOf(unit);
            if (LandCombatRules.HasTarget(unit) && !CheckTarget(sim, unit, def, mode))
                LandCombatRules.DropTarget(sim, unit);
            if (!LandCombatRules.HasTarget(unit) && mode != Mode.Passive && (sim.State.Tick + unit.Id) % LandCombatRules.ScanIntervalTicks == 0)
                Acquire(sim, unit, def, mode);
            if (!LandCombatRules.HasTarget(unit)) continue;
            Act(sim, unit, def, mode, ref dead, ref destroyed, ref sunk);
        }

        if (destroyed is not null)
            foreach (var (b, attackerId) in destroyed)
                if (!b.IsRuin) BuildingCombatRules.Destroy(sim, b, attackerId);
        if (sunk is not null)
        {
            var removed = new HashSet<int>();
            foreach (var (target, attackerId, ownerId) in sunk)
                if (removed.Add(target.Id)) NavalCombatSystem.DestroyShip(sim, target, attackerId, ownerId);
        }
        LandCombatRules.KillAll(sim, dead);
    }

    private static Mode ModeOf(UnitState unit)
    {
        if (unit.Stance == UnitStance.Hold) return Mode.Hold;
        foreach (var order in unit.Orders)
        {
            if (order.Kind == UnitOrderKind.Chase) continue;
            return order.Kind is UnitOrderKind.AttackMove or UnitOrderKind.Patrol ? Mode.Auto : Mode.Passive;
        }
        return Mode.Idle;
    }

    // ---- target checks ----

    private bool CheckTarget(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode)
    {
        var auto = unit.AttackTargetAuto;
        if (auto && mode == Mode.Passive) return false;
        var limit = mode == Mode.Hold ? def.Range : def.Sight + LandCombatRules.AutoTargetDropMargin;
        double reach;
        if (unit.AttackTargetUnitId != 0)
        {
            if (!sim.State.Units.TryGetValue(unit.AttackTargetUnitId, out var t) || !LandCombatRules.IsTargetable(t)
                || !DiplomacyRules.AreHostile(sim, unit.OwnerId, t.OwnerId)) return false;
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, t, sim.Content.GetUnit(t.DefId));
        }
        else if (unit.AttackTargetBuildingId != 0)
        {
            if (!sim.State.Buildings.TryGetValue(unit.AttackTargetBuildingId, out var b) || !IsBuildingTarget(sim, unit, b, out var bdef)) return false;
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, b, bdef);
        }
        else
        {
            if (!def.CanAttackShips || !sim.State.Ships.TryGetValue(unit.AttackTargetShipId, out var s) || s.Health <= 0
                || !DiplomacyRules.CanAttackShip(sim, unit.OwnerId, s)) return false;
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, s);
            if (auto && reach > def.Range) return false;
        }
        if (mode == Mode.Hold && reach > def.Range) return !auto;
        if (auto && reach > limit) return false;
        if (unit.Orders.Count > 0 && unit.Orders[0] is { Kind: UnitOrderKind.Chase, Leash: true } chase
            && UnitRules.Distance(unit.X, unit.Y, chase.ReturnX, chase.ReturnY) > UnitRules.Military(sim).IdleChaseDistance) return false;
        return true;
    }

    private static bool IsBuildingTarget(GameSimulation sim, UnitState unit, BuildingState b, out BuildingDefinition def) =>
        BuildingCombatRules.IsAttackable(sim, b, out def) && BuildingCombatRules.Health(def, b) > 0
        && DiplomacyRules.AreHostile(sim, unit.OwnerId, b.OwnerId);

    // ---- acquisition ----

    private void Acquire(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode)
    {
        var hold = mode == Mode.Hold;
        var radius = hold ? def.Range : def.Sight;
        var tick = sim.State.Tick;
        var attackerOwner = tick - unit.LastAttackedTick <= SimTime.SecondsToTicks(LandCombatRules.AttackerMemorySeconds) ? unit.LastAttackedByOwnerId : 0;
        var prefersBuildings = def.VsBuilding > 1.0;

        var bestClass = int.MaxValue;
        var bestDist = double.MaxValue;
        var bestId = int.MaxValue;
        int bestKind = 0; // 1 unit, 2 ship, 3 building
        void Offer(int cls, double dist, int id, int kind)
        {
            if (cls > bestClass) return;
            if (cls == bestClass && (dist > bestDist || (dist == bestDist && id >= bestId))) return;
            (bestClass, bestDist, bestId, bestKind) = (cls, dist, id, kind);
        }

        var search = radius + 0.5;
        var minCx = (long)Math.Floor((unit.X - search) / CellSize);
        var maxCx = (long)Math.Floor((unit.X + search) / CellSize);
        var minCy = (long)Math.Floor((unit.Y - search) / CellSize);
        var maxCy = (long)Math.Floor((unit.Y + search) / CellSize);
        for (var cy = minCy; cy <= maxCy; cy++)
        for (var cx = minCx; cx <= maxCx; cx++)
        {
            if (!_cells.TryGetValue(CellKey(cx, cy), out var list)) continue;
            foreach (var t in list)
            {
                if (t.OwnerId == unit.OwnerId || !LandCombatRules.IsTargetable(t) || !DiplomacyRules.AreHostile(sim, unit.OwnerId, t.OwnerId)) continue;
                var d = LandCombatRules.ReachDistance(def, unit.X, unit.Y, t, sim.Content.GetUnit(t.DefId));
                if (d > radius) continue;
                Offer(attackerOwner != 0 && t.OwnerId == attackerOwner ? 1 : 2, d, t.Id, 1);
            }
        }

        if (def.CanAttackShips)
            foreach (var s in sim.State.Ships.Values)
            {
                if (s.Health <= 0) continue;
                var d = LandCombatRules.ReachDistance(def, unit.X, unit.Y, s); // distance first: cheaper than hostility
                if (d <= def.Range && DiplomacyRules.CanAttackShip(sim, unit.OwnerId, s)) Offer(3, d, s.Id, 2);
            }

        foreach (var (b, bdef) in _buildings)
        {
            if (b.OwnerId == unit.OwnerId) continue;
            var d = LandCombatRules.ReachDistance(def, unit.X, unit.Y, b, bdef);
            if (d > radius || !DiplomacyRules.AreHostile(sim, unit.OwnerId, b.OwnerId)) continue;
            Offer(prefersBuildings && d <= def.Range ? 0 : 4, d, b.Id, 3);
        }

        if (bestKind == 0) return;
        LandCombatRules.ClearTarget(unit);
        unit.AttackTargetAuto = true;
        switch (bestKind)
        {
            case 1: unit.AttackTargetUnitId = bestId; break;
            case 2: unit.AttackTargetShipId = bestId; break;
            default: unit.AttackTargetBuildingId = bestId; break;
        }
    }

    // ---- acting ----

    private static void Act(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode,
        ref List<(UnitState, int)>? dead, ref List<(BuildingState, int)>? destroyed, ref List<(ShipState, int, int)>? sunk)
    {
        UnitState? targetUnit = null;
        BuildingState? targetBuilding = null;
        BuildingDefinition? targetDef = null;
        ShipState? targetShip = null;
        double reach, tx, ty;
        if (unit.AttackTargetUnitId != 0)
        {
            targetUnit = sim.State.Units[unit.AttackTargetUnitId];
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, targetUnit, sim.Content.GetUnit(targetUnit.DefId));
            (tx, ty) = (targetUnit.X, targetUnit.Y);
        }
        else if (unit.AttackTargetBuildingId != 0)
        {
            targetBuilding = sim.State.Buildings[unit.AttackTargetBuildingId];
            targetDef = sim.Content.GetBuilding(targetBuilding.DefId);
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, targetBuilding, targetDef);
            (tx, ty) = LandCombatRules.NearestFootprintPoint(unit.X, unit.Y, targetBuilding, targetDef);
        }
        else
        {
            targetShip = sim.State.Ships[unit.AttackTargetShipId];
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, targetShip);
            (tx, ty) = (targetShip.X, targetShip.Y);
        }

        if (reach > def.Range)
        {
            if (mode == Mode.Hold) return;
            if (targetShip is null) Chase(sim, unit, tx, ty, mode);
            else ChaseShip(sim, unit, targetShip, force: false);
            return;
        }

        unit.Engaged = true;
        if (UnitRules.Distance(unit.X, unit.Y, tx, ty) > 1e-9) unit.Rotation = MarketCartRules.HeadingDegrees(unit.X, unit.Y, tx, ty);
        if (unit.AttackCooldownTicks > 0) return;
        unit.AttackCooldownTicks = Math.Max(1, SimTime.SecondsToTicks(def.CooldownSeconds));
        var tick = sim.State.Tick;
        if (targetUnit is not null)
        {
            var damage = LandCombatRules.Damage(def.Damage, def.MultiplierAgainstUnit(targetUnit.DefId));
            if (sim.Grid.TerritoryOwnerAt(targetUnit.Tile) == targetUnit.OwnerId) (unit.LastHitOwnerId, unit.LastHitTick) = (targetUnit.OwnerId, tick);
            if (LandCombatRules.DamageUnit(sim, targetUnit, damage, unit.OwnerId, unit.Id)) (dead ??= []).Add((targetUnit, unit.Id));
        }
        else if (targetBuilding is not null)
        {
            var damage = LandCombatRules.Damage(def.Damage, def.VsBuilding);
            if (SimConstants.IsPirate(targetBuilding.OwnerId)) PirateVisitRules.VoidTribute(sim, unit.OwnerId, targetBuilding.OwnerId);
            (unit.LastHitOwnerId, unit.LastHitTick) = (targetBuilding.OwnerId, tick);
            if (BuildingCombatRules.ApplyDamage(sim, targetDef!, targetBuilding, damage, unit.OwnerId, unit.Id))
                (destroyed ??= []).Add((targetBuilding, unit.Id));
        }
        else
        {
            var damage = LandCombatRules.Damage(def.Damage, def.VsShip);
            var ship = targetShip!;
            if (SimConstants.IsPirate(ship.OwnerId)) PirateVisitRules.VoidTribute(sim, unit.OwnerId, ship.OwnerId);
            ship.Health = Math.Max(0, ship.Health - damage);
            ship.LastAttackedByOwnerId = unit.OwnerId;
            ship.LastAttackedTick = tick;
            sim.Emit(new SimEvent(tick, SimEventType.ShipAttacked, unit.OwnerId)
            {
                EntityId = unit.Id,
                Value = ship.Id,
                Message = damage.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
            if (ship.Health <= 0) (sunk ??= []).Add((ship, unit.Id, unit.OwnerId));
        }
    }

    private static void Chase(GameSimulation sim, UnitState unit, double tx, double ty, Mode mode)
    {
        if (unit.Orders.Count > 0 && unit.Orders[0].Kind == UnitOrderKind.Chase)
        {
            var o = unit.Orders[0];
            if (UnitRules.Distance(o.TargetX, o.TargetY, tx, ty) <= LandCombatRules.ChaseRepathDistance) return;
            (o.TargetX, o.TargetY) = (tx, ty);
            UnitRules.RequestPath(sim, unit);
            return;
        }
        var auto = unit.AttackTargetAuto;
        unit.Orders.Insert(0, new UnitOrder
        {
            Kind = UnitOrderKind.Chase,
            TargetX = tx,
            TargetY = ty,
            NotifyUnreachable = !auto,
            Leash = auto && mode == Mode.Idle,
            ReturnX = auto && mode == Mode.Idle ? unit.X : 0,
            ReturnY = auto && mode == Mode.Idle ? unit.Y : 0,
        });
        unit.Waypoints.Clear();
        unit.WaypointIndex = 0;
        unit.Replans = 0;
        UnitRules.RequestPath(sim, unit);
    }

    /// <summary>DD-077: walks a unit with an explicit ship target to the <see cref="LandCombatRules.ShorePoint"/>. The
    /// chase remembers the ship position in <see cref="UnitOrder.ReturnX"/>/<see cref="UnitOrder.ReturnY"/> and plans
    /// again once the ship moved more than <see cref="LandCombatRules.ChaseRepathDistance"/>. A unit waiting at the
    /// coast checks every <see cref="LandCombatRules.ScanIntervalTicks"/> ticks and walks on when the shore point is
    /// further away than that distance. <paramref name="force"/> plans at once (attack command).</summary>
    internal static void ChaseShip(GameSimulation sim, UnitState unit, ShipState ship, bool force)
    {
        if (unit.Orders.Count > 0 && unit.Orders[0].Kind == UnitOrderKind.Chase)
        {
            var o = unit.Orders[0];
            if (!force && UnitRules.Distance(o.ReturnX, o.ReturnY, ship.X, ship.Y) <= LandCombatRules.ChaseRepathDistance) return;
            if (LandCombatRules.ShorePoint(sim, unit, ship) is not { } p)
            {
                UnitRules.CompleteOrder(sim, unit);
                return;
            }
            (o.TargetX, o.TargetY, o.ReturnX, o.ReturnY) = (p.X, p.Y, ship.X, ship.Y);
            UnitRules.RequestPath(sim, unit);
            return;
        }
        if (unit.Orders.Count > 0) return;
        if (!force && (sim.State.Tick + unit.Id) % LandCombatRules.ScanIntervalTicks != 0) return;
        if (LandCombatRules.ShorePoint(sim, unit, ship) is not { } point) return;
        var minDistance = force ? UnitRules.ArrivalRadius : LandCombatRules.ChaseRepathDistance;
        if (UnitRules.Distance(unit.X, unit.Y, point.X, point.Y) <= minDistance) return;
        unit.Orders.Insert(0, new UnitOrder
        {
            Kind = UnitOrderKind.Chase,
            TargetX = point.X,
            TargetY = point.Y,
            NotifyUnreachable = true,
            ReturnX = ship.X,
            ReturnY = ship.Y,
        });
        unit.Waypoints.Clear();
        unit.WaypointIndex = 0;
        unit.Replans = 0;
        UnitRules.RequestPath(sim, unit);
    }

    // ---- caches ----

    private static long CellKey(long cx, long cy) => (cy << 32) ^ (cx & 0xFFFFFFFFL);

    private void BuildCells(GameSimulation sim)
    {
        foreach (var list in _cells.Values)
        {
            list.Clear();
            _freeLists.Push(list);
        }
        _cells.Clear();
        foreach (var u in sim.State.Units.Values)
        {
            if (!LandCombatRules.IsTargetable(u)) continue;
            var key = CellKey((long)Math.Floor(u.X / CellSize), (long)Math.Floor(u.Y / CellSize));
            if (!_cells.TryGetValue(key, out var list))
            {
                list = _freeLists.Count > 0 ? _freeLists.Pop() : [];
                _cells[key] = list;
            }
            list.Add(u);
        }
    }

    private void CollectBuildings(GameSimulation sim)
    {
        _buildings.Clear();
        if (!ReferenceEquals(_defenseContent, sim.Content))
        {
            _defenseIds.Clear();
            foreach (var def in sim.Content.Buildings)
                if (def.Defense is not null) _defenseIds.Add(def.Id);
            _defenseContent = sim.Content;
        }
        foreach (var b in sim.State.Buildings.Values)
            if (_defenseIds.Contains(b.DefId) && BuildingCombatRules.IsAttackable(sim, b, out var def) && BuildingCombatRules.Health(def, b) > 0)
                _buildings.Add((b, def));
    }
}
