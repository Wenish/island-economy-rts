using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-071 castle training (pipeline step 7b, after unit movement). Castles in ascending id work off the head of
/// their queue unit by unit while completed and intact. A finished unit appears on the nearest passable tile next to the
/// castle (<see cref="UnitRules.GroundNextTo"/>; none free: it waits) and emits <see cref="SimEventType.UnitTrained"/>.</summary>
public sealed class TrainingSystem : ISimulationSystem
{
    public string Name => "Training";

    public void Update(GameSimulation sim)
    {
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Training is not { Count: > 0 } queue) continue;
            if (b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is not { TrainsUnits: true }) continue;
            var order = queue[0];
            if (order.TicksRemaining > 0) order.TicksRemaining--;
            if (order.TicksRemaining > 0) continue;
            if (sim.Content.FindUnit(order.UnitDefId) is not { } unitDef || !Spawn(sim, b, def, unitDef)) continue;
            order.Remaining--;
            if (order.Remaining > 0) order.TicksRemaining = order.TicksPerUnit;
            else
            {
                queue.RemoveAt(0);
                if (queue.Count == 0) b.Training = null;
            }
        }
    }

    private static bool Spawn(GameSimulation sim, BuildingState castle, BuildingDefinition def, UnitDefinition unitDef)
    {
        if (UnitRules.GroundNextTo(sim, castle, def, castle.OwnerId) is not { } tile) return false;
        var (cx, cy) = UnitRules.FootprintCentre(castle, def);
        var (x, y) = (tile.X + 0.5, tile.Y + 0.5);
        var heading = MarketCartRules.HeadingDegrees(cx, cy, x, y);
        var unit = GameSimulation.CreateUnit(sim.State, unitDef, castle.OwnerId, x, y, heading);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.UnitTrained, castle.OwnerId) { EntityId = unit.Id, Value = castle.Id, Message = unitDef.Id });
        return true;
    }
}
