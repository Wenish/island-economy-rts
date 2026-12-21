using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-065: naval combat system. Armed ships (MountedCannons > 0) automatically fire broadsides at hostile
/// ships within AttackRange, prioritizing their explicit AttackTargetShipId. Sunk ships are removed with their cargo.
/// DD-069: ships also bombard hostile attackable buildings (explicit <see cref="ShipState.AttackTargetBuildingId"/>
/// first, otherwise the nearest one when no hostile ship is in range), and defensive buildings fire at the nearest
/// hostile ship in range (ascending building id, after the ships). Running building repairs advance here. Hostility
/// is the same as between ships. See <see cref="BuildingCombatRules"/>. A pirate ship's broadside at a player ship that
/// surrenders automatically becomes its surrender (<see cref="PirateSurrenderRules"/>); a player hitting a crew voids
/// the player's tribute to it.</summary>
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
            if (target is not null && PirateSurrenderRules.SurrendersTo(sim, ship, target))
            {
                PirateSurrenderRules.Surrender(sim, target, ship, manual: false);
                continue;
            }
            if (target is not null)
            {
                FireAtShip(sim, ship.OwnerId, ship.Id, ship, target, damage, SimEventType.ShipAttacked, ref sunk, ref clashes);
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
            var target = AcquireShipTarget(sim, b, def, defense.Range);
            if (target is null) continue;
            FireAtShip(sim, b.OwnerId, b.Id, null, target, defense.Damage, SimEventType.BuildingFired, ref sunk, ref clashes);
            b.AttackCooldownTicks = Math.Max(1, SimTime.SecondsToTicks(defense.CooldownSeconds));
        }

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
    }

    /// <summary>DD-069: whether the ship may open fire on <paramref name="candidate"/> beyond hostility: a ship under a
    /// white flag leaves pirates alone, and a crew ship on a fence trip only returns fire (owner that hit it within
    /// fence.returnFireSeconds).</summary>
    private static bool MayEngage(GameSimulation sim, ShipState ship, ShipState candidate)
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
        sim.Emit(new SimEvent(sim.State.Tick, type, ownerId)
        {
            EntityId = attackerId,
            Value = target.Id,
            Message = damage.ToString(),
        });
        if (target.Health <= 0) (sunk ??= []).Add((target, attackerId, ownerId));
        else if (clash && target.Health <= floor) (clashes ??= []).Add((target, attackerShip, ownerId));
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

        ShipState? best = null;
        var bestDistSq = double.MaxValue;
        foreach (var candidate in sim.State.Ships.Values)
        {
            if (candidate.Id == ship.Id || candidate.Health <= 0) continue;
            if (!DiplomacyRules.CanAttackShip(sim, ship.OwnerId, candidate)) continue;
            var dSq = DistSq(ship, candidate);
            if (dSq > rangeSq || !MayEngage(sim, ship, candidate)) continue;
            if (dSq < bestDistSq || (dSq == bestDistSq && (best is null || candidate.Id < best.Id)))
            {
                bestDistSq = dSq;
                best = candidate;
            }
        }
        if (best is not null || IsPeaceful(ship)) return best;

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
        BuildingCombatRules.Health(def, b) > 0
        && AreHostile(sim, ship.OwnerId, b.OwnerId)
        && !(SimConstants.IsPirate(b.OwnerId) && (SimConstants.IsPirate(ship.OwnerId) || ship.IsSurrendered(sim.State.Tick)))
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

    private static void DestroyShip(GameSimulation sim, ShipState target, int attackerId, int attackerOwnerId)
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
