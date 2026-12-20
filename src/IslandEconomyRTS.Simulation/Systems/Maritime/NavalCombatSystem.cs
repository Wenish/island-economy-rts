using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-065: naval combat system. Armed ships (MountedCannons > 0) automatically fire broadsides at hostile
/// ships within AttackRange, prioritizing their explicit AttackTargetShipId. Sunk ships are removed with their cargo.</summary>
public sealed class NavalCombatSystem : ISimulationSystem
{
    public const string CannonResourceId = "cannons";

    public string Name => "NavalCombat";

    /// <summary>DD-065/DD-067: pre-diplomacy hostility rule for humans and AI alike. Same player or same non-zero team
    /// are allied; neutral ships (owner 0, e.g. the roaming Free Trader) are never hostile; otherwise hostile.</summary>
    public static bool AreHostile(GameSimulation sim, int playerA, int playerB)
    {
        if (playerA == playerB || playerA <= 0 || playerB <= 0) return false;
        if (!sim.State.Players.TryGetValue(playerA, out var a) || !sim.State.Players.TryGetValue(playerB, out var b))
            return false;
        return !(a.Team > 0 && a.Team == b.Team);
    }

    public void Update(GameSimulation sim)
    {
        List<(ShipState Target, ShipState Attacker)>? sunk = null;

        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.AttackCooldownTicks > 0) ship.AttackCooldownTicks--;
            if (ship.Health <= 0 || ship.MountedCannons <= 0 || ship.AttackCooldownTicks > 0) continue;
            var def = sim.Content.FindShip(ship.DefId);
            if (def is null || def.DamagePerCannon <= 0 || def.AttackRange <= 0) continue;

            var target = AcquireTarget(sim, ship, def);
            if (target is null) continue;

            var damage = ship.MountedCannons * def.DamagePerCannon;
            target.Health = Math.Max(0, target.Health - damage);
            ship.AttackCooldownTicks = Math.Max(1, SimTime.SecondsToTicks(def.AttackCooldownSeconds));
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipAttacked, ship.OwnerId)
            {
                EntityId = ship.Id,
                Value = target.Id,
                Message = damage.ToString(),
            });

            if (target.Health <= 0)
            {
                (sunk ??= []).Add((target, ship));
            }
        }

        if (sunk is null) return;
        var removed = new HashSet<int>();
        foreach (var (target, attacker) in sunk)
        {
            if (!removed.Add(target.Id)) continue;
            DestroyShip(sim, target, attacker.Id);
        }
    }

    private static ShipState? AcquireTarget(GameSimulation sim, ShipState ship, ShipDefinition def)
    {
        var rangeSq = def.AttackRange * def.AttackRange;
        if (ship.AttackTargetShipId != 0
            && sim.State.Ships.TryGetValue(ship.AttackTargetShipId, out var explicitTarget)
            && explicitTarget.Health > 0
            && AreHostile(sim, ship.OwnerId, explicitTarget.OwnerId)
            && DistSq(ship, explicitTarget) <= rangeSq)
        {
            return explicitTarget;
        }

        ShipState? best = null;
        var bestDistSq = double.MaxValue;
        foreach (var candidate in sim.State.Ships.Values)
        {
            if (candidate.Id == ship.Id || candidate.Health <= 0) continue;
            if (!AreHostile(sim, ship.OwnerId, candidate.OwnerId)) continue;
            var dSq = DistSq(ship, candidate);
            if (dSq > rangeSq) continue;
            if (dSq < bestDistSq || (dSq == bestDistSq && (best is null || candidate.Id < best.Id)))
            {
                bestDistSq = dSq;
                best = candidate;
            }
        }
        return best;
    }

    private static void DestroyShip(GameSimulation sim, ShipState target, int attackerShipId)
    {
        sim.State.Ships.Remove(target.Id);
        foreach (var other in sim.State.Ships.Values)
        {
            if (other.AttackTargetShipId == target.Id) other.AttackTargetShipId = 0;
        }
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipDestroyed, target.OwnerId)
        {
            EntityId = target.Id,
            Value = attackerShipId,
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
