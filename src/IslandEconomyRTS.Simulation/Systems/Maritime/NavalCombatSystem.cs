using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-065: naval combat system. Armed ships (MountedCannons > 0) automatically fire broadsides at hostile
/// ships within AttackRange, prioritizing their explicit AttackTargetShipId. Sunk ships are removed with their cargo.
/// DD-069: ships also bombard hostile attackable buildings (explicit <see cref="ShipState.AttackTargetBuildingId"/>
/// first, otherwise the nearest one when no hostile ship is in range), and defensive buildings fire at the nearest
/// hostile ship in range (ascending building id, after the ships). Running building repairs advance here. Hostility
/// is the same as between ships. See <see cref="BuildingCombatRules"/>.</summary>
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
        List<(ShipState Target, int AttackerId)>? sunk = null;
        List<(BuildingState Target, int AttackerId)>? destroyed = null;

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
            var target = AcquireTarget(sim, ship, def, out var building);
            if (target is not null)
            {
                FireAtShip(sim, ship.OwnerId, ship.Id, target, damage, SimEventType.ShipAttacked, ref sunk);
            }
            else if (building is { } bt)
            {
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
            var target = AcquireShipTarget(sim, b, def, defense.Range);
            if (target is null) continue;
            FireAtShip(sim, b.OwnerId, b.Id, target, defense.Damage, SimEventType.BuildingFired, ref sunk);
            b.AttackCooldownTicks = Math.Max(1, SimTime.SecondsToTicks(defense.CooldownSeconds));
        }

        if (destroyed is not null)
            foreach (var (b, attackerId) in destroyed)
                if (!b.IsRuin) BuildingCombatRules.Destroy(sim, b, attackerId);

        if (sunk is null) return;
        var removed = new HashSet<int>();
        foreach (var (target, attackerId) in sunk)
        {
            if (!removed.Add(target.Id)) continue;
            DestroyShip(sim, target, attackerId);
        }
    }

    private HashSet<string> DefenseIds(ContentDatabase content)
    {
        if (ReferenceEquals(_defenseContent, content)) return _defenseIds;
        _defenseIds.Clear();
        foreach (var def in content.Buildings)
            if (def.Defense is not null) _defenseIds.Add(def.Id);
        _defenseContent = content;
        return _defenseIds;
    }

    private static void FireAtShip(GameSimulation sim, int ownerId, int attackerId, ShipState target, int damage, SimEventType type,
        ref List<(ShipState, int)>? sunk)
    {
        target.Health = Math.Max(0, target.Health - damage);
        sim.Emit(new SimEvent(sim.State.Tick, type, ownerId)
        {
            EntityId = attackerId,
            Value = target.Id,
            Message = damage.ToString(),
        });
        if (target.Health <= 0) (sunk ??= []).Add((target, attackerId));
    }

    /// <summary>Explicit ship target, explicit building target, nearest hostile ship, nearest hostile building.</summary>
    private ShipState? AcquireTarget(GameSimulation sim, ShipState ship, ShipDefinition def,
        out (BuildingState Building, BuildingDefinition Def)? building)
    {
        building = null;
        var rangeSq = def.AttackRange * def.AttackRange;
        if (ship.AttackTargetShipId != 0
            && sim.State.Ships.TryGetValue(ship.AttackTargetShipId, out var explicitTarget)
            && explicitTarget.Health > 0
            && DiplomacyRules.CanAttackShip(sim, ship.OwnerId, explicitTarget)
            && DistSq(ship, explicitTarget) <= rangeSq)
        {
            return explicitTarget;
        }

        if (ship.AttackTargetBuildingId != 0)
        {
            foreach (var d in _defenders)
            {
                if (d.Building.Id != ship.AttackTargetBuildingId) continue;
                if (IsBuildingTarget(sim, ship, d.Building, d.Def, def.AttackRange)) { building = d; return null; }
                break;
            }
        }

        ShipState? best = null;
        var bestDistSq = double.MaxValue;
        foreach (var candidate in sim.State.Ships.Values)
        {
            if (candidate.Id == ship.Id || candidate.Health <= 0) continue;
            if (!DiplomacyRules.CanAttackShip(sim, ship.OwnerId, candidate)) continue;
            var dSq = DistSq(ship, candidate);
            if (dSq > rangeSq) continue;
            if (dSq < bestDistSq || (dSq == bestDistSq && (best is null || candidate.Id < best.Id)))
            {
                bestDistSq = dSq;
                best = candidate;
            }
        }
        if (best is not null) return best;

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

    private static bool IsBuildingTarget(GameSimulation sim, ShipState ship, BuildingState b, BuildingDefinition def, double range) =>
        BuildingCombatRules.Health(def, b) > 0
        && AreHostile(sim, ship.OwnerId, b.OwnerId)
        && FleetRules.DistanceToFootprint(ship, b, def) <= range;

    private static ShipState? AcquireShipTarget(GameSimulation sim, BuildingState b, BuildingDefinition def, double range)
    {
        ShipState? best = null;
        var bestDist = double.MaxValue;
        foreach (var candidate in sim.State.Ships.Values)
        {
            if (candidate.Health <= 0 || !DiplomacyRules.CanAttackShip(sim, b.OwnerId, candidate)) continue;
            var dist = FleetRules.DistanceToFootprint(candidate, b, def);
            if (dist > range || dist >= bestDist) continue; // ascending id: the first of equal distance wins
            bestDist = dist;
            best = candidate;
        }
        return best;
    }

    private static void DestroyShip(GameSimulation sim, ShipState target, int attackerId)
    {
        sim.State.Ships.Remove(target.Id);
        foreach (var other in sim.State.Ships.Values)
        {
            if (other.AttackTargetShipId == target.Id) other.AttackTargetShipId = 0;
        }
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipDestroyed, target.OwnerId)
        {
            EntityId = target.Id,
            Value = attackerId,
            Message = target.DefId,
        });
    }

    private static double DistSq(ShipState a, ShipState b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        return dx * dx + dy * dy;
    }
}
