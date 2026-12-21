using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-071 healing: own wounded units walk to an own completed doctor or castle (<see cref="BuildingDefinition.Heals"/>),
/// enter it once they stand idle within <see cref="MilitaryDefinition.HealEnterDistance"/> of its footprint and it holds
/// fewer than <see cref="MilitaryDefinition.HealCapacityPerBuilding"/> units (otherwise they wait outside). Inside they are
/// hidden (<see cref="UnitState.HealingAtId"/>, not on land, no upkeep) and heal
/// <see cref="MilitaryDefinition.HealPercentPerSecond"/> % of their maximum hit points per second (rounded, at least 1),
/// then step out next to the building at full health. A lost building (removed, ruin, other owner, not completed)
/// releases its units at once.</summary>
public static class HealingRules
{
    /// <summary>Own completed intact healing building.</summary>
    public static bool IsHealingBuilding(GameSimulation sim, BuildingState b, int ownerId, out BuildingDefinition def)
    {
        def = sim.Content.FindBuilding(b.DefId)!;
        return def is { Heals: true } && b.OwnerId == ownerId && b.Construction == ConstructionState.Completed && !b.IsRuin;
    }

    public static int Occupants(GameState state, int buildingId)
    {
        var n = 0;
        foreach (var u in state.Units.Values)
            if (u.HealingAtId == buildingId) n++;
        return n;
    }

    /// <summary>Hit points healed per second.</summary>
    public static int HealPerSecond(GameSimulation sim, UnitDefinition def) =>
        Math.Max(1, (int)Math.Round(def.MaxHealth * UnitRules.Military(sim).HealPercentPerSecond / 100.0, MidpointRounding.AwayFromZero));

    /// <summary>Free ground next to the building in the unit's land area (the walking target of a healing unit).</summary>
    public static TilePos? Entry(GameSimulation sim, UnitState unit, BuildingState building, BuildingDefinition def)
    {
        var component = LandNavigation.For(sim).IslandComponentOf(unit.Tile);
        return component == 0 ? null : UnitRules.GroundNextTo(sim, building, def, unit.OwnerId, component);
    }

    /// <summary>Sends the unit to the building's <see cref="Entry"/> (it enters on arrival); none: the unit gives up.</summary>
    public static void Approach(GameSimulation sim, UnitState unit, BuildingState building, BuildingDefinition def)
    {
        if (Entry(sim, unit, building, def) is not { } entry)
        {
            unit.HealTargetId = 0;
            return;
        }
        UnitRules.IssueOrder(sim, unit, new UnitOrder { Kind = UnitOrderKind.Move, TargetX = entry.X + 0.5, TargetY = entry.Y + 0.5 }, append: false);
        unit.HealTargetId = building.Id;
    }

    /// <summary>Puts the unit back on land next to its position (or next to the building when known).</summary>
    public static void Release(GameSimulation sim, UnitState unit, BuildingState? building)
    {
        unit.HealingAtId = 0;
        unit.HealTargetId = 0;
        var nav = LandNavigation.For(sim);
        TilePos? free = null;
        if (building is not null && sim.Content.FindBuilding(building.DefId) is { } def)
            free = UnitRules.GroundNextTo(sim, building, def, unit.OwnerId);
        if (free is null && !nav.IsPassable(unit.Tile, unit.OwnerId))
        {
            var island = UnitRules.IslandIndex(sim, unit);
            if (island >= 0) free = nav.NearestPassable(unit.X, unit.Y, LandNavigation.TargetSnapRadius, unit.OwnerId, island);
        }
        if (free is { } t)
        {
            unit.X = t.X + 0.5;
            unit.Y = t.Y + 0.5;
        }
    }
}

/// <summary>Pipeline step 7b (after unit movement): healing entries, healing and exits; see <see cref="HealingRules"/>.</summary>
public sealed class HealingSystem : ISimulationSystem
{
    private readonly Dictionary<int, int> _occupants = new();

    public string Name => "Healing";

    public void Update(GameSimulation sim)
    {
        if (sim.State.Units.Count == 0) return;
        var mil = UnitRules.Military(sim);
        var heal = SimTime.IsDue(sim.State.Tick, SimConstants.TicksPerSecond);
        _occupants.Clear();
        foreach (var u in sim.State.Units.Values)
            if (u.HealingAtId != 0) _occupants[u.HealingAtId] = _occupants.GetValueOrDefault(u.HealingAtId) + 1;

        foreach (var unit in sim.State.Units.Values)
        {
            if (unit.HealingAtId != 0)
            {
                sim.State.Buildings.TryGetValue(unit.HealingAtId, out var inside);
                var def = UnitRules.Def(sim, unit);
                if (inside is null || !HealingRules.IsHealingBuilding(sim, inside, unit.OwnerId, out _))
                {
                    HealingRules.Release(sim, unit, inside);
                    continue;
                }
                if (heal) unit.Health = Math.Min(def.MaxHealth, unit.Health + HealingRules.HealPerSecond(sim, def));
                if (unit.Health >= def.MaxHealth)
                {
                    _occupants[inside.Id]--;
                    HealingRules.Release(sim, unit, inside);
                }
                continue;
            }
            if (unit.HealTargetId == 0 || !unit.IsOnLand) continue;
            if (!sim.State.Buildings.TryGetValue(unit.HealTargetId, out var target)
                || !HealingRules.IsHealingBuilding(sim, target, unit.OwnerId, out var targetDef)
                || unit.Health >= UnitRules.Def(sim, unit).MaxHealth)
            {
                unit.HealTargetId = 0;
                continue;
            }
            if (unit.Orders.Count > 0) continue;
            if (UnitRules.DistanceToFootprint(unit.X, unit.Y, target, targetDef) > mil.HealEnterDistance)
            {
                HealingRules.Approach(sim, unit, target, targetDef);
                continue;
            }
            var count = _occupants.GetValueOrDefault(target.Id);
            if (count >= mil.HealCapacityPerBuilding) continue;
            _occupants[target.Id] = count + 1;
            UnitRules.Stop(unit);
            unit.HealTargetId = 0;
            unit.HealingAtId = target.Id;
        }
    }
}
