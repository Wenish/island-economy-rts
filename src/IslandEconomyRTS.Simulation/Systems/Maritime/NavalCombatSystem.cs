using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-065: naval combat system. Armed ships (MountedCannons > 0) automatically fire broadsides at hostile
/// ships within AttackRange, prioritizing their explicit AttackTargetShipId. Sunk ships are removed with their cargo.
/// DD-069: ships also bombard hostile attackable buildings (explicit <see cref="ShipState.AttackTargetBuildingId"/>
/// first, otherwise the nearest one when no hostile ship is in range), and defensive buildings fire at the nearest
/// hostile ship in range (ascending building id, after the ships). Running building repairs advance here. Hostility
/// is the same as between ships. See <see cref="BuildingCombatRules"/>. A pirate ship's broadside at a player ship that
/// surrenders automatically becomes its surrender (<see cref="PirateSurrenderRules"/>); a player hitting a crew voids
/// the player's tribute to it. DD-071/DD-076: ships with no hostile ship to fire at hit the nearest hostile land unit
/// in range (damage × <see cref="MilitaryDefinition.ShipVsUnitMultiplier"/>) before buildings, and firing towers also
/// shoot land units (<see cref="AcquireTowerTarget"/>). Killed units are removed after all shots. DD-155: afterwards warships
/// go after hostile ships in sight (<see cref="ShipPursuitRules"/>).</summary>
public sealed class NavalCombatSystem : ISimulationSystem
{
    public const string CannonResourceId = "cannons";

    private readonly List<(BuildingState Building, BuildingDefinition Def)> _defenders = [];
    private readonly HashSet<string> _defenseIds = [];
    private ContentDatabase? _defenseContent;

    public string Name => "NavalCombat";

    /// <summary>DD-068: hostility is governed by <see cref="DiplomacyRules.AreHostile"/> (War between players; DD-069:
    /// pirates). Ship targets also go through <see cref="DiplomacyRules.CanAttackShip"/> (white flag).</summary>
    public static bool AreHostile(GameSimulation sim, int playerA, int playerB) =>
        DiplomacyRules.AreHostile(sim, playerA, playerB);

    public void Update(GameSimulation sim)
    {
        List<(ShipState Target, int AttackerId, int AttackerOwnerId)>? sunk = null;
        List<(BuildingState Target, int AttackerId)>? destroyed = null;
        List<(ShipState Loser, ShipState? Winner, int WinnerOwnerId)>? clashes = null;
        List<(UnitState Unit, int KillerId)>? deadUnits = null;

        _defenders.Clear();
        var defenseIds = DefenseIds(sim.Content);
        foreach (var b in sim.State.Buildings.Values)
        {
            if (!defenseIds.Contains(b.DefId) || !BuildingCombatRules.IsAttackable(sim, b, out var def)) continue;
            _defenders.Add((b, def));
            if (b.AttackCooldownTicks > 0) b.AttackCooldownTicks--;
            BuildingCombatRules.StepRepair(sim, b);
        }

        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.AttackCooldownTicks > 0) ship.AttackCooldownTicks--;
            if (ship.Health <= 0 || ship.MountedCannons <= 0 || ship.AttackCooldownTicks > 0) continue;
            var def = sim.Content.FindShip(ship.DefId);
            if (def is null || def.DamagePerCannon <= 0 || def.AttackRange <= 0) continue;

            var damage = ship.MountedCannons * def.DamagePerCannon;
            var target = AcquireTarget(sim, ship, def, out var building, out var unitTarget);
            if (target is not null && PirateSurrenderRules.SurrendersTo(sim, ship, target))
            {
                PirateSurrenderRules.Surrender(sim, target, ship, manual: false);
                continue;
            }
            if (target is not null)
            {
                FireAtShip(sim, ship.OwnerId, ship.Id, ship, target, damage, SimEventType.ShipAttacked, ref sunk, ref clashes);
            }
            else if (unitTarget is not null)
            {
                var unitDamage = LandCombatRules.Damage(damage, sim.Content.Military.ShipVsUnitMultiplier);
                if (LandCombatRules.DamageUnit(sim, unitTarget, unitDamage, ship.OwnerId, ship.Id)) (deadUnits ??= []).Add((unitTarget, ship.Id));
            }
            else if (building is { } bt)
            {
                if (SimConstants.IsPirate(bt.Building.OwnerId)) PirateVisitRules.VoidTribute(sim, ship.OwnerId, bt.Building.OwnerId);
                if (BuildingCombatRules.ApplyDamage(sim, bt.Def, bt.Building, damage, ship))
                    (destroyed ??= []).Add((bt.Building, ship.Id));
            }
            else continue;
            ship.AttackCooldownTicks = Math.Max(1, SimTime.SecondsToTicks(def.AttackCooldownSeconds));
        }

        foreach (var (b, def) in _defenders)
        {
            var defense = def.Defense!;
            if (!defense.CanFire || !b.Enabled || b.AttackCooldownTicks > 0 || BuildingCombatRules.Health(def, b) <= 0) continue;
            var target = AcquireTowerTarget(sim, b, def, defense.Range, out var unitTarget);
            if (target is not null)
                FireAtShip(sim, b.OwnerId, b.Id, null, target, defense.Damage, SimEventType.BuildingFired, ref sunk, ref clashes);
            else if (unitTarget is not null)
            {
                if (LandCombatRules.DamageUnit(sim, unitTarget, defense.Damage, b.OwnerId, b.Id)) (deadUnits ??= []).Add((unitTarget, b.Id));
            }
            else continue;
            b.AttackCooldownTicks = Math.Max(1, SimTime.SecondsToTicks(defense.CooldownSeconds));
        }

        LandCombatRules.KillAll(sim, deadUnits);

        if (destroyed is not null)
            foreach (var (b, attackerId) in destroyed)
                if (!b.IsRuin) BuildingCombatRules.Destroy(sim, b, attackerId);

        if (sunk is not null)
        {
            var removed = new HashSet<int>();
            foreach (var (target, attackerId, attackerOwnerId) in sunk)
            {
                if (!removed.Add(target.Id)) continue;
                DestroyShip(sim, target, attackerId, attackerOwnerId);
            }
        }

        if (clashes is not null)
            foreach (var (loser, winner, winnerOwnerId) in clashes)
                PirateClashRules.Surrender(sim, loser, winner, winnerOwnerId);

        ShipPursuitRules.Update(sim); // last, so a ship that sank its target goes on in the same tick
    }

    /// <summary>DD-069: whether the ship may open fire on <paramref name="candidate"/> beyond hostility: a ship under a
    /// white flag leaves pirates alone, and a crew ship on a fence trip only returns fire (owner that hit it within
    /// fence.returnFireSeconds).</summary>
    internal static bool MayEngage(GameSimulation sim, ShipState ship, ShipState candidate)
    {
        var tick = sim.State.Tick;
        if (ship.IsSurrendered(tick) && SimConstants.IsPirate(candidate.OwnerId)) return false;
        if (!IsPeaceful(ship)) return true;
        return candidate.OwnerId == ship.LastAttackedByOwnerId
            && tick - ship.LastAttackedTick <= SimTime.SecondsToTicks(sim.Content.Pirates.Fence.ReturnFireSeconds);
    }

    private static bool IsPeaceful(ShipState ship) =>
        ship.PirateTask == PirateShipTask.FenceTrip && SimConstants.IsPirate(ship.OwnerId);

    private HashSet<string> DefenseIds(ContentDatabase content)
    {
        if (ReferenceEquals(_defenseContent, content)) return _defenseIds;
        _defenseIds.Clear();
        foreach (var def in content.Buildings)
            if (def.Defense is not null) _defenseIds.Add(def.Id);
        _defenseContent = content;
        return _defenseIds;
    }

    /// <summary>One hit. DD-069: a crew hitting another crew's ship stops at <see cref="PirateClashRules.HealthFloor"/>
    /// (never heals); reaching it queues the loser's surrender.</summary>
    private static void FireAtShip(GameSimulation sim, int ownerId, int attackerId, ShipState? attackerShip, ShipState target, int damage,
        SimEventType type, ref List<(ShipState, int, int)>? sunk, ref List<(ShipState, ShipState?, int)>? clashes)
    {
        if (SimConstants.IsPirate(target.OwnerId)) PirateVisitRules.VoidTribute(sim, ownerId, target.OwnerId);
        var clash = PirateClashRules.IsClash(ownerId, target.OwnerId);
        var floor = clash ? PirateClashRules.HealthFloor(sim, target) : 0;
        target.Health = clash ? Math.Max(Math.Min(target.Health, floor), target.Health - damage) : Math.Max(0, target.Health - damage);
        target.LastAttackedByOwnerId = ownerId;
        target.LastAttackedTick = sim.State.Tick;
        target.LastAttackedByShipId = attackerShip?.Id ?? 0;
        sim.Emit(new SimEvent(sim.State.Tick, type, ownerId)
        {
            EntityId = attackerId,
            Value = target.Id,
            Message = damage.ToString(),
        });
        if (target.Health <= 0) (sunk ??= []).Add((target, attackerId, ownerId));
        else if (clash && target.Health <= floor) (clashes ??= []).Add((target, attackerShip, ownerId));
    }

    /// <summary>Explicit ship target (or the one being chased), explicit building target, nearest hostile ship, DD-071: nearest hostile land unit,
    /// nearest hostile building. DD-155: with the stance No attack only the target of a running attack order.</summary>
    private ShipState? AcquireTarget(GameSimulation sim, ShipState ship, ShipDefinition def,
        out (BuildingState Building, BuildingDefinition Def)? building, out UnitState? unit)
    {
        building = null;
        unit = null;
        var rangeSq = def.AttackRange * def.AttackRange;
        var order = ship.Orders.Count > 0 ? ship.Orders[0] : null;
        var passive = ShipPursuitRules.StanceOf(ship, def) == UnitStance.Passive;
        if (passive && order?.Kind is not (ShipOrderKind.AttackShip or ShipOrderKind.AttackBuilding)) return null;
        var explicitId = order?.Kind == ShipOrderKind.Pursue ? order.TargetId : ship.AttackTargetShipId;
        if (explicitId != 0
            && sim.State.Ships.TryGetValue(explicitId, out var explicitTarget)
            && explicitTarget.Health > 0
            && DiplomacyRules.CanAttackShip(sim, ship.OwnerId, explicitTarget)
            && MayEngage(sim, ship, explicitTarget)
            && DistSq(ship, explicitTarget) <= rangeSq)
        {
            return explicitTarget;
        }

        if (ship.AttackTargetBuildingId != 0 && !IsPeaceful(ship))
        {
            foreach (var d in _defenders)
            {
                if (d.Building.Id != ship.AttackTargetBuildingId) continue;
                if (IsBuildingTarget(sim, ship, d.Building, d.Def, def.AttackRange)) { building = d; return null; }
                break;
            }
        }

        if (passive) return null;
        ShipState? best = null;
        var bestDistSq = double.MaxValue;
        foreach (var candidate in sim.State.Ships.Values)
        {
            if (candidate.Id == ship.Id || candidate.Health <= 0) continue;
            var dSq = DistSq(ship, candidate); // distance first: far cheaper than the hostility rules
            if (dSq > rangeSq || !DiplomacyRules.CanAttackShip(sim, ship.OwnerId, candidate) || !MayEngage(sim, ship, candidate)) continue;
            if (dSq < bestDistSq || (dSq == bestDistSq && (best is null || candidate.Id < best.Id)))
            {
                bestDistSq = dSq;
                best = candidate;
            }
        }
        if (best is not null || IsPeaceful(ship)) return best;

        unit = NearestUnit(sim, ship.OwnerId, ship.X, ship.Y, def.AttackRange);
        if (unit is not null) return null;

        var bestDist = double.MaxValue;
        foreach (var d in _defenders)
        {
            if (!IsBuildingTarget(sim, ship, d.Building, d.Def, def.AttackRange)) continue;
            var dist = FleetRules.DistanceToFootprint(ship, d.Building, d.Def);
            if (dist >= bestDist) continue; // ascending id: the first of equal distance wins
            bestDist = dist;
            building = d;
        }
        return null;
    }

    /// <summary>DD-069: crews leave each other's buildings alone (no sinking, no nest wars), and a ship under a white
    /// flag does not bombard pirate buildings.</summary>
    private static bool IsBuildingTarget(GameSimulation sim, ShipState ship, BuildingState b, BuildingDefinition def, double range) =>
        FleetRules.DistanceToFootprint(ship, b, def) <= range
        && BuildingCombatRules.Health(def, b) > 0
        && AreHostile(sim, ship.OwnerId, b.OwnerId)
        && !(SimConstants.IsPirate(b.OwnerId) && (SimConstants.IsPirate(ship.OwnerId) || ship.IsSurrendered(sim.State.Tick)));

    /// <summary>DD-076 tower target: the hostile land unit in range that most recently hit something of the tower owner
    /// inside the owner's territory; otherwise the nearest hostile ship or land unit in range (equal distance: lower id).</summary>
    private static ShipState? AcquireTowerTarget(GameSimulation sim, BuildingState b, BuildingDefinition def, double range, out UnitState? unit)
    {
        unit = null;
        UnitState? attacker = null;
        foreach (var u in sim.State.Units.Values)
        {
            if (u.LastHitOwnerId != b.OwnerId || u.LastHitTick <= 0 || !LandCombatRules.IsTargetable(u)
                || !DiplomacyRules.AreHostile(sim, b.OwnerId, u.OwnerId)) continue;
            if (UnitRules.DistanceToFootprint(u.X, u.Y, b, def) - sim.Content.GetUnit(u.DefId).Radius > range) continue;
            if (attacker is null || u.LastHitTick > attacker.LastHitTick) attacker = u; // ascending id: lower id wins ties
        }
        if (attacker is not null)
        {
            unit = attacker;
            return null;
        }

        ShipState? best = null;
        var bestDist = double.MaxValue;
        var bestId = int.MaxValue;
        foreach (var candidate in sim.State.Ships.Values)
        {
            if (candidate.Health <= 0) continue;
            var dist = FleetRules.DistanceToFootprint(candidate, b, def);
            if (dist > range || dist >= bestDist) continue; // ascending id: the first of equal distance wins
            if (!DiplomacyRules.CanAttackShip(sim, b.OwnerId, candidate)) continue;
            (bestDist, best, bestId) = (dist, candidate, candidate.Id);
        }
        foreach (var u in sim.State.Units.Values)
        {
            if (u.OwnerId == b.OwnerId || !LandCombatRules.IsTargetable(u)) continue;
            var dist = UnitRules.DistanceToFootprint(u.X, u.Y, b, def) - sim.Content.GetUnit(u.DefId).Radius;
            if (dist > range || dist > bestDist || (dist == bestDist && u.Id > bestId)) continue;
            if (!DiplomacyRules.AreHostile(sim, b.OwnerId, u.OwnerId)) continue;
            (bestDist, bestId, unit) = (dist, u.Id, u);
            best = null;
        }
        return best;
    }

    /// <summary>DD-071: nearest hostile land unit within <paramref name="range"/> of a point (centre to the unit's edge;
    /// equal distance: lower id).</summary>
    private static UnitState? NearestUnit(GameSimulation sim, int ownerId, double x, double y, double range)
    {
        UnitState? best = null;
        var bestDist = double.MaxValue;
        foreach (var u in sim.State.Units.Values)
        {
            if (u.OwnerId == ownerId || !LandCombatRules.IsTargetable(u)) continue;
            var dist = UnitRules.Distance(x, y, u.X, u.Y) - sim.Content.GetUnit(u.DefId).Radius;
            if (dist > range || dist >= bestDist || !AreHostile(sim, ownerId, u.OwnerId)) continue;
            (bestDist, best) = (dist, u);
        }
        return best;
    }

    internal static void DestroyShip(GameSimulation sim, ShipState target, int attackerId, int attackerOwnerId)
    {
        sim.State.Ships.Remove(target.Id);
        foreach (var other in sim.State.Ships.Values)
        {
            if (other.AttackTargetShipId == target.Id) other.AttackTargetShipId = 0;
        }
        EmbarkRules.KillPassengers(sim, target, attackerId);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipDestroyed, target.OwnerId)
        {
            EntityId = target.Id,
            Value = attackerId,
            Message = target.DefId,
        });
        if (!SimConstants.IsPirate(attackerOwnerId) || target.OwnerId <= 0) return;
        var cargo = new List<(string Resource, int Amount)>();
        foreach (var slot in target.Cargo)
            if (slot.Resource is { } res && slot.Amount > 0) cargo.Add((res, slot.Amount));
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateShipSunk, target.OwnerId)
        {
            EntityId = target.Id,
            Value = attackerOwnerId,
            Message = target.DefId + ";" + PirateLootRules.Summary(cargo),
        });
    }

    private static double DistSq(ShipState a, ShipState b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        return dx * dx + dy * dy;
    }
}
