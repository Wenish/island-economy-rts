using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Pipeline step 2: advances buildings under construction (ascending id) and applies completion
/// effects (<see cref="ConstructionRules.OnCompleted"/>). Under construction a building does nothing.</summary>
public sealed class ConstructionSystem : ISimulationSystem
{
    private readonly List<BuildingState> _completed = [];

    public string Name => "Construction";

    public void Update(GameSimulation sim)
    {
        _completed.Clear();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Construction != ConstructionState.UnderConstruction) continue;
            if (--b.ConstructionTicksRemaining <= 0) _completed.Add(b);
        }
        foreach (var b in _completed) ConstructionRules.OnCompleted(sim, b, sim.Content.GetBuilding(b.DefId));
        if (_completed.Count > 0) sim.Grid.UpdateConnectivityFlags();
    }
}
