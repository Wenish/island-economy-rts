using System.Globalization;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-156: cannonballs land (ascending id) and do their damage. Everything hostile to the owner of the ball is hit, own,
/// allied and neutral things never. Hostility counts now, not when the ball was fired.
/// <list type="bullet">
/// <item>Units and ships: damage × multiplier × <see cref="CannonballRules.DamageShare"/> of the distance from the impact to their
/// edge, at least 1.</item>
/// <item>Buildings: only the one the ball lands on, with full damage.</item>
/// </list>
/// Runs after the ships moved and before naval and land combat, so whoever fought something that falls here takes the next target
/// in the same tick (DD-154, DD-155): dead units and buildings stay the target of units until the land combat system replaces them.</summary>
public sealed class CannonballSystem : ISimulationSystem
{
    private readonly List<CannonballState> _due = [];
    private readonly List<(UnitState Unit, int KillerId)> _dead = [];
    private readonly List<(BuildingState Building, int AttackerId)> _destroyed = [];
    private readonly List<(ShipState Ship, int AttackerId, int AttackerOwnerId)> _sunk = [];
    private readonly List<(ShipState Loser, int WinnerId, int WinnerOwnerId)> _clashes = [];

    public string Name => "Cannonballs";

    public void Update(GameSimulation sim)
    {
        var state = sim.State;
        if (state.Cannonballs.Count == 0) return;
        foreach (var ball in state.Cannonballs.Values)
            if (ball.ImpactTick <= state.Tick) _due.Add(ball);
        if (_due.Count == 0) return;

        foreach (var ball in _due)
        {
            state.Cannonballs.Remove(ball.Id);
            Land(sim, ball);
        }
        foreach (var (b, attackerId) in _destroyed)
            if (!b.IsRuin) BuildingCombatRules.Destroy(sim, b, attackerId, keepTargets: true);
        foreach (var (ship, attackerId, ownerId) in _sunk) NavalCombatSystem.DestroyShip(sim, ship, attackerId, ownerId);
        foreach (var (unit, killerId) in _dead) LandCombatRules.KillUnit(sim, unit, killerId, keepTargets: true);
        foreach (var (loser, winnerId, ownerId) in _clashes)
            PirateClashRules.Surrender(sim, loser, state.Ships.TryGetValue(winnerId, out var winner) ? winner : null, ownerId);
        _due.Clear();
        _destroyed.Clear();
        _sunk.Clear();
        _dead.Clear();
        _clashes.Clear();
    }

    private void Land(GameSimulation sim, CannonballState ball)
    {
        var def = CannonballRules.Definition(sim);
        var unitDef = ball.UnitDefId is { } id ? sim.Content.FindUnit(id) : null;
        HitBuilding(sim, ball, unitDef);

        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.Health <= 0) continue;
            var share = CannonballRules.DamageShare(def, UnitRules.Distance(ball.ToX, ball.ToY, ship.X, ship.Y) - LandCombatRules.ShipHalfSize);
            if (share <= 0 || !DiplomacyRules.CanAttackShip(sim, ball.OwnerId, ship)) continue;
            HitShip(sim, ball, ship, LandCombatRules.Damage(ball.Damage, (unitDef?.VsShip ?? 1) * share));
        }

        foreach (var unit in sim.State.Units.Values)
        {
            if (!LandCombatRules.IsTargetable(unit)) continue;
            var share = CannonballRules.DamageShare(def, UnitRules.Distance(ball.ToX, ball.ToY, unit.X, unit.Y) - sim.Content.GetUnit(unit.DefId).Radius);
            if (share <= 0 || !DiplomacyRules.AreHostile(sim, ball.OwnerId, unit.OwnerId)) continue;
            var multiplier = ball.Source switch
            {
                CannonSource.Unit => unitDef?.MultiplierAgainstUnit(unit.DefId) ?? 1,
                CannonSource.Ship => sim.Content.Military.ShipVsUnitMultiplier,
                _ => 1,
            };
            if (sim.Grid.TerritoryOwnerAt(unit.Tile) == unit.OwnerId) RememberHit(sim, ball, unit.OwnerId);
            if (LandCombatRules.DamageUnit(sim, unit, LandCombatRules.Damage(ball.Damage, multiplier * share), ball.OwnerId, ball.ShooterId, byUnit: ball.Source == CannonSource.Unit))
                _dead.Add((unit, ball.ShooterId));
        }
    }

    private void HitBuilding(GameSimulation sim, CannonballState ball, UnitDefinition? unitDef)
    {
        var id = sim.Grid.BuildingAt(LandNavigation.TileAt(ball.ToX, ball.ToY));
        if (id == 0 || !sim.State.Buildings.TryGetValue(id, out var b) || !BuildingCombatRules.IsAttackable(sim, b, out var def)
            || BuildingCombatRules.Health(def, b) <= 0 || !DiplomacyRules.AreHostile(sim, ball.OwnerId, b.OwnerId)) return;
        if (SimConstants.IsPirate(ball.OwnerId) && SimConstants.IsPirate(b.OwnerId)) return; // DD-069: no nest wars between crews
        RememberHit(sim, ball, b.OwnerId);
        if (BuildingCombatRules.ApplyDamage(sim, def, b, LandCombatRules.Damage(ball.Damage, unitDef?.VsBuilding ?? 1), ball.OwnerId, ball.ShooterId))
            _destroyed.Add((b, ball.ShooterId));
    }

    /// <summary>DD-069: a crew hitting another crew's ship stops at <see cref="PirateClashRules.HealthFloor"/> (never heals);
    /// reaching it queues the loser's surrender.</summary>
    private void HitShip(GameSimulation sim, CannonballState ball, ShipState target, int damage)
    {
        var clash = PirateClashRules.IsClash(ball.OwnerId, target.OwnerId);
        var floor = clash ? PirateClashRules.HealthFloor(sim, target) : 0;
        target.Health = clash ? Math.Max(Math.Min(target.Health, floor), target.Health - damage) : Math.Max(0, target.Health - damage);
        target.LastAttackedByOwnerId = ball.OwnerId;
        target.LastAttackedTick = sim.State.Tick;
        target.LastAttackedByShipId = ball.Source == CannonSource.Ship ? ball.ShooterId : 0;
        sim.Emit(new SimEvent(sim.State.Tick, ball.Source == CannonSource.Building ? SimEventType.BuildingFired : SimEventType.ShipAttacked, ball.OwnerId)
        {
            EntityId = ball.ShooterId,
            Value = target.Id,
            Message = damage.ToString(CultureInfo.InvariantCulture),
        });
        if (target.Health <= 0) _sunk.Add((target, ball.ShooterId, ball.OwnerId));
        else if (clash && target.Health <= floor) _clashes.Add((target, ball.Source == CannonSource.Ship ? ball.ShooterId : 0, ball.OwnerId));
    }

    /// <summary>DD-076: towers go for the land unit that last hit something of their owner.</summary>
    private static void RememberHit(GameSimulation sim, CannonballState ball, int victimOwnerId)
    {
        if (ball.Source == CannonSource.Unit && sim.State.Units.TryGetValue(ball.ShooterId, out var shooter))
            (shooter.LastHitOwnerId, shooter.LastHitTick) = (victimOwnerId, sim.State.Tick);
    }
}
