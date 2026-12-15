namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>A simulation system run once per (unpaused) tick in the fixed pipeline order. Interval
/// systems check <see cref="Core.SimTime.IsDue"/> themselves.</summary>
public interface ISimulationSystem
{
    string Name { get; }

    /// <summary>Called once after the simulation is created or loaded: build derived caches from state.</summary>
    void Initialize(GameSimulation sim)
    {
    }

    void Update(GameSimulation sim);
}
