namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Pipeline step 1 (territory / road networks): recomputes road networks if roads or buildings
/// changed (dirty flag) and writes <see cref="State.BuildingState.IsRoadConnected"/> for all buildings.
/// Territory is recomputed immediately by the commands/completions that change it.</summary>
public sealed class GridSystem : ISimulationSystem
{
    public string Name => "Grid";

    public void Initialize(GameSimulation sim) => sim.Grid.Rebuild();

    public void Update(GameSimulation sim) => sim.Grid.UpdateConnectivityFlags();
}
